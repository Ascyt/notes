using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Keywords.Editing;

/// <summary>
/// What of the <c>.keywords.json</c> of a directory a user is shown, and what becomes of the rest when they save it
/// (docs/development/security-specification.md, Keywords), as <see cref="ConfigForUsers"/> has it for a configuration: not the entries of files
/// that aren't listed for them, that they may not read, or whose own keywords they may not open as they open the directory's.
/// </summary>
public sealed class KeywordsForUsers(AccessTree tree, ArchivedFolders archives, ConfigTexts texts)
{
    public bool SeesAll(ClaimsPrincipal user) => tree.CanManageConfiguration(user);

    public bool MayChange(ClaimsPrincipal user, string physicalPath) => tree.GetKeywordsAccess(user, physicalPath) == KeywordsAccess.ReadAndWrite;

    public string ShownTo(ClaimsPrincipal user, string directory, string text) => ConfigText.WithoutFiles(text, IsHiddenFrom(user, directory));

    /// <summary>
    /// What the user sent, with the entries of the saved text (null if there is none) that they weren't shown put back as they are. An entry for
    /// a file they aren't shown is an error, the same as one for a file that isn't there; but an entry they were shown may stay without its file.
    /// </summary>
    public ParseResult<string> Complete(ClaimsPrincipal user, string directory, string sent, string? saved)
    {
        Func<string, bool> isHidden = IsHiddenFrom(user, directory);
        IReadOnlyList<string> before = saved is null ? [] : ConfigText.FileNames(saved) ?? [];
        // (The files of a zipped directory are in its archive)
        IReadOnlySet<string>? existing = archives.IsZipped(directory) ? null : FolderConfigStore.FileNamesOf(directory);
        List<string> errors = [.. (ConfigText.FileNames(sent) ?? []).Index()
            .Where(name => isHidden(name.Item)
                || (existing?.Contains(name.Item) == false && !before.Contains(name.Item, StringComparer.OrdinalIgnoreCase)))
            .Select(name => texts.NoSuchFile($"{ConfigParser.FilesKey}[{name.Index}].{ConfigParser.NameKey}", name.Item))];
        if (errors.Count > 0)
            return ParseResult<string>.Failed(errors);

        foreach (string name in before.Where(isHidden))
            if (ConfigText.TakeFile(saved!, name) is var (_, entry))
                sent = ConfigText.PutBackFile(ConfigText.WithFiles(sent), entry)
                    ?? throw new InvalidOperationException("The keywords the user isn't shown can't be put back.");
        return ParseResult<string>.Ok(sent);
    }

    private Func<string, bool> IsHiddenFrom(ClaimsPrincipal user, string directory)
    {
        if (SeesAll(user))
            return _ => false;
        KeywordsAccess access = tree.GetKeywordsAccess(user, directory);
        // (No file has a name that isn't valid, which is an error that the parser tells of)
        return name => PathService.IsValid(name) && tree.GetAccess(user, Path.Combine(directory, name), isDirectory: false) is var info
            && !(info.Listed && info.CanRead && info.Keywords >= access);
    }
}
