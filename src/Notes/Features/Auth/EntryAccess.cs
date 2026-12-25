using System.Security.Claims;
using Notes.Features.Bridges;
using Notes.Features.OwnFiles;
using Notes.Features.ZippedFolders;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Passwords;
using Notes.Features.Permissions;

namespace Notes.Features.Auth;

// What the permissions mean, and which operation needs which, is specified in docs/development/security-specification.md. Keep the two in step.
// Where they come from (the configuration files) is specified in docs/administration/permissions.md.

/// <summary>
/// What may be done with the contents of an entry: seeing them, and changing them. Each level includes the one before. The entry's name
/// is not part of it: that is seen by whoever may read the directory it is in.
/// </summary>
public enum ReadAccess
{
    /// <summary>
    /// The entry is listed by its name, but can't be opened, downloaded, selected, copied, moved, renamed or deleted, and copies and downloads
    /// of the directories it is in leave it out. What is inside a directory like this is hidden completely.
    /// </summary>
    None,

    /// <summary>The entry may be opened, downloaded, selected and copied.</summary>
    Read,

    /// <summary>Also the contents of the file may be changed (saved). Means nothing more than <see cref="Read"/> for a directory.</summary>
    ReadAndWrite,
}

/// <summary>Whether an entry may come into existence at its path, and go away from it again. Each level includes the one before.</summary>
public enum CreateAccess
{
    /// <summary>Nothing may be created at the path, and what is there may not be removed.</summary>
    None,

    /// <summary>An entry may be created at the path (new file or directory, upload, destination of a copy, move or rename).</summary>
    Create,

    /// <summary>Also the entry at the path may be removed (deleted, or the source of a move or rename).</summary>
    CreateAndDelete,
}

/// <summary>
/// Whether the earlier states of an entry may be seen (read-only). Each level includes the one before. Seeing one also needs
/// <see cref="ReadAccess.Read"/>, now and then.
/// </summary>
public enum HistoryAccess
{
    /// <summary>Only the entry as it is now.</summary>
    None,

    /// <summary>Earlier states, as long as there is an entry at the path now.</summary>
    Existing,

    /// <summary>Also the earlier states of a path where nothing is now (a deleted, moved or renamed entry).</summary>
    ExistingAndDeleted,
}

/// <summary>
/// What may be done with the configuration of an entry (<c>?config</c>). Each level includes the one before. Both also need the entry to be
/// openable, see <see cref="AccessTree.GetConfigAccess"/>. Never about the permissions: those are for admins only.
/// </summary>
public enum ConfigAccess
{
    /// <summary>The entry has no configuration, as far as the user is told.</summary>
    None,

    /// <summary>The configuration may be opened (without the hashes of passwords).</summary>
    Read,

    /// <summary>It may also be saved.</summary>
    ReadAndWrite,
}

/// <summary>
/// What may be done with the keywords of an entry, which say how others can mention it. Each level includes the one before. Both also need the
/// entry to be openable, see <see cref="AccessTree.GetKeywordsAccess"/>. Not about using them: whoever may read the entry can.
/// </summary>
public enum KeywordsAccess
{
    /// <summary>The entry has no keywords to look at, as far as the user is told.</summary>
    None,

    /// <summary>What is set about them may be seen.</summary>
    Read,

    /// <summary>It may also be changed.</summary>
    ReadAndWrite,
}

/// <summary>
/// Everything a user may do with one path. More may be added here; it is all found out by a single <see cref="IEntryAccess.GetAccess"/>.
/// </summary>
/// <param name="Listed">
/// Whether the entry is shown in the listing of its directory. An entry that isn't is still opened by its address if it may be read; one that
/// may neither be read nor is listed is hidden, and answered like a missing path (see <see cref="AccessTree.IsKnown(ClaimsPrincipal, string)"/>).
/// </param>
public sealed record EntryAccessInfo(ReadAccess Read, CreateAccess Create, HistoryAccess History = HistoryAccess.None, bool Listed = true,
    ConfigAccess Config = ConfigAccess.None, KeywordsAccess Keywords = KeywordsAccess.None)
{
    public static EntryAccessInfo None { get; } = new(ReadAccess.None, CreateAccess.None);

    /// <summary>
    /// The contents may be seen. Whether the entry can be opened also depends on the directories above it, see <see cref="AccessTree.CanOpen"/>.
    /// </summary>
    public bool CanRead => Read >= ReadAccess.Read;

    public bool CanWrite => Read >= ReadAccess.ReadAndWrite;

    public bool CanCreate => Create >= CreateAccess.Create;

    public bool CanDelete => Create >= CreateAccess.CreateAndDelete;

    /// <summary>
    /// Earlier states may be seen (of an entry that exists now). Read always comes first: without it, the history isn't there either.
    /// </summary>
    public bool CanViewHistory => History >= HistoryAccess.Existing && CanRead;
}

/// <summary>
/// The single place that decides what a user may do with a path inside the entries. Everything else asks here (mostly through
/// <see cref="AccessTree"/>), so restricting files or directories only means changing the implementation.
/// </summary>
public interface IEntryAccess
{
    /// <summary>
    /// What the user may do with the path. The path need not exist: asking for one that doesn't is how the app finds out whether something
    /// may be created there. Must answer the same for the same user and path whether or not something exists there.
    /// </summary>
    EntryAccessInfo GetAccess(ClaimsPrincipal user, string physicalPath);

    /// <summary>
    /// The same, for a path the caller knows to be a directory (or not) because it just listed it. That saves looking at the disk for each
    /// of the thousands of entries a listing or a walk goes through.
    /// </summary>
    EntryAccessInfo GetAccess(ClaimsPrincipal user, string physicalPath, bool isDirectory)
        => GetAccess(user, physicalPath);

    /// <summary>
    /// What the user could do with the path if the entries were as <paramref name="snapshot"/> has them (an earlier state, see the history),
    /// decided by the same rules. The path need not exist there either.
    /// </summary>
    EntryAccessInfo GetAccess(ClaimsPrincipal user, string physicalPath, IConfigSnapshot snapshot);

    /// <summary>
    /// Whether the user may see and change everything that is set for each folder and file, the permissions among it, rather than just live by
    /// it: whether they are an admin. Answered once for all of the entries: it is not up to the entry. (Others may be given the
    /// configuration or the keywords of single entries: <see cref="EntryAccessInfo.Config"/>, <see cref="EntryAccessInfo.Keywords"/>.)
    /// </summary>
    bool CanManageConfiguration(ClaimsPrincipal user);
}

/// <summary>
/// Decides from the <c>.perms.json</c> of each folder (docs/administration/permissions.md). Admins may do anything; for everyone else the permissions
/// come from the nearest entries that say anything about them, looking at the file's own entry first, then at its folder, then at the folders
/// above it, going up only past entries with <c>inherit: true</c> (the first one with <c>inherit: false</c> is the last one looked at). What
/// nothing says anything about is denied, and so is everything under a folder whose
/// permissions or configuration are invalid. The folders above are those of the entries: above a bridge comes the directory it is mounted in.
/// </summary>
/// <remarks>
/// Before all of that, a path that a password locks (<see cref="PasswordLocks"/>) gets nothing, admins included: a password is there so that
/// only those who know it see what it protects.
/// </remarks>
/// <remarks>
/// A locked user (<see cref="Locking.LockedUsers"/>) keeps what they may read and see of the history, but writes, creates and deletes nothing,
/// and changes no configuration and no keywords.
/// </remarks>
public sealed class EntryAccess(EntryLocations locations, FolderConfigStore store, PasswordLocks passwordLocks, RequestLookups? lookups = null,
    Locking.LockedUsers? lockedUsers = null) : IEntryAccess
{
    private static readonly EntryAccessInfo Everything = new(ReadAccess.ReadAndWrite, CreateAccess.CreateAndDelete, HistoryAccess.ExistingAndDeleted,
        Config: ConfigAccess.ReadAndWrite, Keywords: KeywordsAccess.ReadAndWrite);

    public bool CanManageConfiguration(ClaimsPrincipal user)
        => user.IsInRole(AppAccess.AdminRole);

    public EntryAccessInfo GetAccess(ClaimsPrincipal user, string physicalPath)
        => Resolve(user, physicalPath, store.Get,
            isDirectory: path => locations.IsShownDirectory(path) || (lookups?.IsDirectory(path) ?? Directory.Exists(path)));

    public EntryAccessInfo GetAccess(ClaimsPrincipal user, string physicalPath, bool isDirectory)
        => Resolve(user, physicalPath, store.Get, isDirectory: _ => isDirectory);

    public EntryAccessInfo GetAccess(ClaimsPrincipal user, string physicalPath, IConfigSnapshot snapshot)
        => Resolve(user, physicalPath, snapshot.FolderConfigOf, snapshot.IsDirectory);

    /// <param name="configOf">The settings of a folder (physical path).</param>
    /// <param name="isDirectory">Whether the path (physical) is a directory.</param>
    private EntryAccessInfo Resolve(ClaimsPrincipal user, string physicalPath, Func<string, FolderConfigState> configOf, Func<string,
        bool> isDirectory)
    {
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(physicalPath));
        // (Looked at once: it may be the disk)
        bool directory = isDirectory(path);
        // A path a password locks gets nothing, but is listed as the permissions say: the lock is no reason to show it
        bool locked = passwordLocks.IsLocked(path, configOf, directory);

        // The archive of an archived folder is no entry, for admins neither: what is in it is (once it is unzipped), with the permissions and
        // passwords of its own. Otherwise a download of the directory around it would hand it out whole. Its name is reserved (no user's file
        // has it), so this doesn't depend on the folder's configuration, which may be about to change (archiving turned off).
        if (ArchivedFolder.IsArchiveFileName(Path.GetFileName(path)) && !directory)
            return EntryAccessInfo.None;

        bool isEntry = !OwnFile.IsSettingsFile(Path.GetFileName(path)) && locations.Contains(path);
        PrincipalSet principals = PrincipalSet.Of(user);
        List<PermsBlock>? layers = isEntry ? FindLayers(path, configOf, directory) : null;

        // Admins may do everything, but are shown in listings what the lists say for their principals (unless they ask for all, ?showUnlisted)
        if (CanManageConfiguration(user))
        {
            bool listedForAdmin = layers is null || DecideListed(layers, principals);
            return (locked ? EntryAccessInfo.None : Everything) with { Listed = listedForAdmin };
        }

        // The files with the settings are for admins only, and what isn't part of the entries (also what a bridge hides) is for nobody
        // else; neither is anything under invalid ones
        if (layers is null)
            return EntryAccessInfo.None;

        // Each level is decided by the first layer that says anything about the user
        ReadAccess read = layers.Select(perms => perms.DecideRead(principals)).FirstOrDefault(decision => decision is not null) ?? ReadAccess.None;
        CreateAccess create = layers.Select(perms => perms.DecideCreate(principals)).FirstOrDefault(decision => decision is not null)
            ?? CreateAccess.None;
        HistoryAccess history = layers.Select(perms => perms.DecideHistory(principals)).FirstOrDefault(decision => decision is not null)
            ?? HistoryAccess.None;
        ConfigAccess config = layers.Select(perms => perms.DecideConfig(principals)).FirstOrDefault(decision => decision is not null)
            ?? ConfigAccess.None;
        KeywordsAccess keywords = layers.Select(perms => perms.DecideKeywords(principals)).FirstOrDefault(decision => decision is not null)
            ?? KeywordsAccess.None;
        bool listed = DecideListed(layers, principals);
        if (locked)
            return EntryAccessInfo.None with { Listed = listed };
        // A locked user only reads
        if (lockedUsers?.IsLocked(user) == true)
            return new EntryAccessInfo(read > ReadAccess.Read ? ReadAccess.Read : read, CreateAccess.None, history, listed,
                config > ConfigAccess.Read ? ConfigAccess.Read : config, keywords > KeywordsAccess.Read ? KeywordsAccess.Read : keywords);
        return new EntryAccessInfo(read, create, history, listed, config, keywords);
    }

    /// <summary>
    /// Whether the entry is listed for the user, by the first layer that says anything about it. Listed if none does: shown as it was before
    /// there were any listed lists (see <see cref="Configuration.Migrations.AddDefaultListed"/>).
    /// </summary>
    private static bool DecideListed(List<PermsBlock> layers, PrincipalSet principals)
        => layers.Select(perms => perms.DecideListed(principals)).FirstOrDefault(decision => decision is not null) ?? true;

    /// <summary>
    /// The permissions that apply to the path, the most specific first: the entry of the file (a directory has none, its own folder is
    /// its entry), then the folder and each folder above it, stopping after the first one with <c>inherit: false</c>. Null if one of those is
    /// invalid.
    /// </summary>
    private List<PermsBlock>? FindLayers(string path, Func<string, FolderConfigState> configOf, bool isDirectory)
    {
        List<PermsBlock> layers = [];
        string folder = path;

        // A directory is its own folder. Any other path (a file, or one that doesn't exist yet) has the entry its folder has for its name.
        if (!isDirectory)
        {
            folder = locations.ParentOf(path)!;
            FolderConfigState parent = configOf(folder);
            if (parent.IsClosed)
                return null;

            if (parent.Perms?.FindFile(Path.GetFileName(path)) is { } ownPerms)
            {
                layers.Add(ownPerms);
                if (!ownPerms.Inherit)
                    return layers;
            }
        }

        while (true)
        {
            FolderConfigState state = configOf(folder);
            if (state.IsClosed)
                return null;

            if (state.Perms is not null)
            {
                layers.Add(state.Perms.Perms);
                if (!state.Perms.Perms.Inherit)
                    return layers;
            }

            // Up to the root, across the bridges
            if (locations.ParentOf(folder) is not { } above)
                return layers;
            folder = above;
        }
    }
}

/// <summary>
/// Ends an operation that the user may not do. The message is shown to them, so it must not name anything inside a directory they may not read.
/// </summary>
public sealed class AccessDeniedException(string message) : Exception(message);
