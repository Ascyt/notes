using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Helpers;

namespace Notes.Features.Configuration;

/// <summary>What a user sent as the configuration of a folder, made complete (<see cref="ConfigForUsers.Complete"/>).</summary>
/// <param name="PutBack">The names of the files whose entries were missing in it, as the user isn't shown them.</param>
public sealed record CompletedConfig(string Text, IReadOnlyList<string> PutBack);

/// <summary>
/// What of a folder's configuration a user is shown, and what becomes of the rest when they save it (docs/development/security-specification.md,
/// Config). Admins get all of it. Anyone else doesn't get the entries of files that aren't listed for them, that they may not read, or whose own
/// configuration they may not open as they open the folder's; nor, unless they may change it, the hashes of passwords.
/// </summary>
public sealed class ConfigForUsers(AccessTree tree, IPathService paths, ConfigTexts texts)
{
    /// <summary>The text of a folder's configuration as the user is shown it.</summary>
    public string ShownTo(ClaimsPrincipal user, string folder, string text)
    {
        if (tree.CanManageConfiguration(user))
            return text;
        ConfigAccess access = tree.GetConfigAccess(user, folder);
        foreach (string name in ConfigText.FileNames(text) ?? [])
            if (!MaySee(user, folder, name, access) && ConfigText.TakeFile(text, name) is var (without, _))
                text = without;
        return WithoutHashes(access, text);
    }

    /// <summary>The text of the configuration of a single file (its entry without the name) as the user, who may open it, is shown it.</summary>
    public string FileShownTo(ClaimsPrincipal user, string file, string text)
        => WithoutHashes(tree.GetConfigAccess(user, file), text);

    /// <summary>Those of the names of files in the folder that the user is shown the entries of.</summary>
    public IReadOnlySet<string> ShownNames(ClaimsPrincipal user, string folder, IEnumerable<string> names)
    {
        bool isAdmin = tree.CanManageConfiguration(user);
        ConfigAccess access = tree.GetConfigAccess(user, folder);
        return names.Where(name => isAdmin || MaySee(user, folder, name, access)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What the user sent for the folder, with the entries of the saved configuration (null if there is none) that they weren't shown put back
    /// as they are. So are those with a password that are missing in it: what is shown to them may have changed since (they unlocked the file),
    /// and a password is only removed by removing it from its entry. What they send for a file they aren't shown is an error, the same as for
    /// one that isn't there.
    /// </summary>
    public ParseResult<CompletedConfig> Complete(ClaimsPrincipal user, string folder, string sent, string? saved)
    {
        if (tree.CanManageConfiguration(user) || ConfigText.FileNames(sent) is not { } sentNames)
            return ParseResult<CompletedConfig>.Ok(new CompletedConfig(sent, []));

        IReadOnlySet<string> shown = ShownNames(user, folder, [.. sentNames, .. saved is null ? [] : ConfigText.FileNames(saved) ?? []]);
        List<string> errors = [.. sentNames.Index().Where(name => !shown.Contains(name.Item)).Select(name
            => texts.NoSuchFile($"{ConfigParser.FilesKey}[{name.Index}].{ConfigParser.NameKey}", name.Item))];
        if (errors.Count > 0)
            return ParseResult<CompletedConfig>.Failed(errors);

        List<string> putBack = [];
        FolderConfig? before = saved is null ? null : ConfigParser.ParseFolder(saved, existingFiles: null).Value;
        foreach (FileEntry file in before?.Files ?? [])
            if ((!shown.Contains(file.Name) || (file.PasswordHash is not null && !sentNames.Contains(file.Name, StringComparer.OrdinalIgnoreCase)))
                && ConfigText.TakeFile(saved!, file.Name) is var (_, entry))
            {
                sent = ConfigText.PutBackFile(sent, entry)
                       ?? throw new InvalidOperationException("The entries the user isn't shown can't be put back into the configuration.");
                putBack.Add(file.Name);
            }
        return ParseResult<CompletedConfig>.Ok(new CompletedConfig(sent, putBack));
    }

    /// <summary>The entries (physical paths) as a message lists them, in quotes. Those the user may not know of are only said to be there.</summary>
    public string Named(ClaimsPrincipal user, IEnumerable<string> physicalPaths)
        => Named(user, physicalPaths, paths.ToVirtualPath);

    /// <summary>The same, for names of entries in the folder (physical).</summary>
    public string NamedIn(ClaimsPrincipal user, string folder, IEnumerable<string> names)
        => Named(user, names.Select(name => Path.Combine(folder, name)), path => Path.GetFileName(path));

    private string Named(ClaimsPrincipal user, IEnumerable<string> physicalPaths, Func<string, string> nameOf)
    {
        bool isAdmin = tree.CanManageConfiguration(user);
        List<string> all = [.. physicalPaths];
        List<string> known = [.. all.Where(path => isAdmin || (tree.IsKnown(user, path) && tree.GetAccess(user, path).Listed))];
        IEnumerable<string> names = known.Select(path => $"'{nameOf(path)}'");
        return string.Join(", ", known.Count == all.Count ? names : names.Append(texts.EntriesNotNamed));
    }

    /// <summary>
    /// Whether the user, who may open the configuration of the folder in this way, is shown the entry of the file (which need not be there).
    /// One a password locks can't be read, so its entry isn't shown either.
    /// </summary>
    private bool MaySee(ClaimsPrincipal user, string folder, string name, ConfigAccess access)
    {
        // (No file has such a name, which is an error that the parser tells of)
        if (!PathService.IsValid(name))
            return true;
        EntryAccessInfo info = tree.GetAccess(user, Path.Combine(folder, name), isDirectory: false);
        return info.Listed && info.CanRead && info.Config >= access;
    }

    private static string WithoutHashes(ConfigAccess access, string text)
        => access == ConfigAccess.ReadAndWrite ? text : ConfigText.HideHashes(text) ?? "";
}
