using System.Security.Claims;
using System.Text;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.Download;
using Notes.Features.Configuration;
using Notes.Features.Keywords.Editing;
using Notes.Features.OwnFiles;

namespace Notes.Features.Components.Archive;

/// <summary>
/// The app's own files that go into a download as an archive (docs/development/security-specification.md, Settings in archives): what the user
/// may see of each on its page.
/// </summary>
public sealed class DownloadedOwnFiles(AccessTree tree, FolderConfigStore configs, OwnFileStore files, ConfigForUsers configForUsers,
    KeywordsForUsers keywordsForUsers, EntryLocations locations)
{
    /// <summary>Whether the user gets such a file of the directory (physical), which they may open, if it has one.</summary>
    public bool MayGet(ClaimsPrincipal user, string directory, OwnFile file)
        => file == OwnFile.Permissions ? tree.CanManageConfiguration(user) && tree.CanOpen(user, directory)
            : file == OwnFile.Configuration ? tree.GetConfigAccess(user, directory) >= ConfigAccess.Read && (IsValid(directory, file) || tree.CanManageConfiguration(user))
            : file == OwnFile.Keywords ? tree.GetKeywordsAccess(user, directory) >= KeywordsAccess.Read && (IsValid(directory, file) || tree.CanManageConfiguration(user))
            : tree.CanOpen(user, directory);

    // (In one that isn't, what isn't for the user can't be found)
    private bool IsValid(string directory, OwnFile file)
        => configs.Get(directory) is var state && (file == OwnFile.Keywords ? state.KeywordsErrors.Count == 0 : !state.IsInvalid);

    /// <summary>The file as it goes into the archive, or null if the directory has none, or none for the user.</summary>
    public ZipFileEntry? EntryOf(ClaimsPrincipal user, string directory, OwnFile file)
    {
        if (!files.MayHave(directory, file) || !MayGet(user, directory, file))
            return null;
        FileInfo onDisk = new(files.PathOf(directory, file));
        return !onDisk.Exists ? null : new ZipFileEntry(file.Name, onDisk.LastWriteTime, () => new MemoryStream(Encoding.UTF8.GetBytes(TextFor())));

        string TextFor()
        {
            string text = (file == OwnFile.Configuration ? configs.ReadText(directory) : file == OwnFile.Keywords ? configs.ReadKeywordsText(directory)
                : file == OwnFile.Permissions ? configs.ReadPermsText(directory) : files.ReadText(directory, file)) ?? "";
            return file == OwnFile.Configuration ? configForUsers.ShownTo(user, directory, text)
                : file == OwnFile.Keywords ? keywordsForUsers.ShownTo(user, directory, text) : text;
        }
    }

    /// <summary>The kinds of which the user would get at least one, in any of the entries (physical paths) or below, as far as is known.</summary>
    /// <param name="mayHaveMore">Directories (physical) whose files can't be known now, as they are zipped: any kind they could get there counts.</param>
    public IReadOnlyList<OwnFile> KindsIn(ClaimsPrincipal user, IReadOnlyList<string> topLevel, IReadOnlyList<string> mayHaveMore)
        // (A location that couldn't be looked through may have any, too)
        => [.. OwnFile.All.Where(file => mayHaveMore.Concat(topLevel.Where(top => !files.Knows(top))).Any(directory => MayGet(user, directory, file))
            || files.Index.With(file).Any(directory => topLevel.Any(top => locations.IsSameOrInside(directory, top)
                && tree.IsReachedFrom(user, directory, top)) && tree.CanOpen(user, directory) && MayGet(user, directory, file)))];
}
