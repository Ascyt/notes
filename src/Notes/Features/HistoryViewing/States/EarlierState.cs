using System.Text;
using LibGit2Sharp;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.History;
using Notes.Features.OwnFiles;

namespace Notes.Features.HistoryViewing.States;

/// <summary>An entry of an earlier state.</summary>
/// <param name="GitPath">Its path relative to the root, with "/" ("" for the root), spelled as the history has it.</param>
/// <param name="Target">The directory's tree or the file's blob in the repository.</param>
public sealed record EarlierEntry(string GitPath, bool IsDirectory, GitObject Target)
{
    public string Name => GitPath.Split('/')[^1];

    /// <summary>The file's contents, null for a directory.</summary>
    public Blob? Blob => Target as Blob;
}

/// <summary>
/// The entries as one commit of the history has them (docs/development/history-specification.md): their entries, and the settings that were
/// in force, for <see cref="Auth.IEntryAccess"/> to decide by. Names are looked up as the app does, without case. The files with the settings
/// and the app's own data are no entries of it.
/// </summary>
public sealed class EarlierState : IConfigSnapshot, IDisposable
{
    private readonly Repository _repository;
    private readonly bool _ownsRepository;
    private readonly Commit _commit;
    private readonly HistoryPaths _paths;
    private readonly Func<Blob?, Blob?, FolderConfigState> _readSettings;

    /// <summary>What <see cref="FindEntry"/> found for each path asked for: the permissions ask for the same paths again and again.</summary>
    private readonly Dictionary<string, EarlierEntry?> _foundEntries = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="ownsRepository">Whether the repository is disposed with the state (otherwise whoever opened it disposes it).</param>
    /// <param name="readSettings">What a folder's configuration file and permissions file of the history say (each null if there is none).</param>
    internal EarlierState(Repository repository, bool ownsRepository, Commit commit, HistoryPaths paths, Func<Blob?, Blob?,
        FolderConfigState> readSettings)
    {
        _repository = repository;
        _ownsRepository = ownsRepository;
        _commit = commit;
        _paths = paths;
        _readSettings = readSettings;
    }

    /// <summary>When the state was committed. It is the state for every time after this, up to the next commit.</summary>
    public DateTimeOffset CommitTime => _commit.Author.When;

    /// <summary>The id of the commit (its full hash, in lower case), by which <c>?commit=</c> asks for it.</summary>
    public string CommitId => _commit.Sha;

    /// <summary>The message of the commit: a keyword for why it was made (see <see cref="CommitKeywords"/>).</summary>
    public string CommitMessage => _commit.Message.Trim();

    /// <summary>
    /// The name of who the commit is by (see <see cref="HistoryAuthor"/>). Their email or id is never shown, so it isn't read either.
    /// </summary>
    public string AuthorName => _commit.Author.Name;

    /// <summary>
    /// The state before this one (of the commit's parent), or null for the first. It reads from the same repository, so it is valid as long as
    /// this one is.
    /// </summary>
    public EarlierState? OpenPrevious()
        => _commit.Parents.FirstOrDefault() is { } parent ? new EarlierState(_repository, ownsRepository: false, parent, _paths,
            _readSettings) : null;

    /// <summary>
    /// The files that are different in this state than in an older one (null: before the first, when there was nothing), at the path or below
    /// it (git paths, spelled as either state has them). What is no entry (the files with the settings, links) may be among them.
    /// </summary>
    public IReadOnlyList<string> FilesChangedSince(EarlierState? older, string gitPath)
    {
        EarlierEntry? now = FindEntry(gitPath);
        EarlierEntry? then = older?.FindEntry(gitPath);
        // The same object has the same contents, all the way down: nothing below it needs to be looked at (this is most commits)
        if (now?.Target.Id == then?.Target.Id)
            return [];

        List<string> changed = [];
        // A file is the change itself (also one that became a directory, or the other way round)
        if (now?.Blob is not null || then?.Blob is not null)
            changed.Add(now?.GitPath ?? then!.GitPath);

        // A directory: what differs below it, which git finds by comparing the two trees (a missing one is empty)
        if (now?.Target is Tree || then?.Target is Tree)
        {
            string directory = (now?.Target is Tree ? now : then)!.GitPath;
            using TreeChanges changes = _repository.Diff.Compare<TreeChanges>(then?.Target as Tree, now?.Target as Tree,
                new CompareOptions { Similarity = SimilarityOptions.None });
            changed.AddRange(changes.Select(change => directory == "" ? change.Path : directory + "/" + change.Path));
        }

        return changed;
    }

    public string ToGitPath(string physicalPath) => _paths.ToGitPath(physicalPath);

    public string ToPhysicalPath(string gitPath) => _paths.ToPhysicalPath(gitPath);

    /// <summary>The entry at the path (git path, <c>""</c> for the root), or null if there was none.</summary>
    public EarlierEntry? FindEntry(string gitPath)
    {
        if (_foundEntries.TryGetValue(gitPath, out EarlierEntry? known))
            return known;

        // Down from the root, one name at a time, as an address is resolved
        EarlierEntry? current = new("", IsDirectory: true, _commit.Tree);
        foreach (string name in gitPath.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            // Only a directory has anything in it: a name below a file finds nothing
            if (current.Target is not Tree directory || FindChild(directory, name, isRoot: current.GitPath == "") is not { } child)
            {
                current = null;
                break;
            }

            // The path is made of the names as the history spells them, which may differ in case from what was asked for
            string childPath = current.GitPath == "" ? child.Name : current.GitPath + "/" + child.Name;
            current = new EarlierEntry(childPath, child.TargetType == TreeEntryTargetType.Tree, child.Target);
        }

        return _foundEntries[gitPath] = current;
    }

    /// <summary>What was in the directory, without what is no entry (see <see cref="IsEntry"/>).</summary>
    public IEnumerable<EarlierEntry> ListDirectory(EarlierEntry directory)
    {
        if (directory.Target is not Tree tree)
            yield break;

        foreach (TreeEntry child in tree.Where(child => IsEntry(child, isRoot: directory.GitPath == "")))
        {
            string childPath = directory.GitPath == "" ? child.Name : directory.GitPath + "/" + child.Name;
            yield return new EarlierEntry(childPath, child.TargetType == TreeEntryTargetType.Tree, child.Target);
        }
    }

    /// <summary>The text of a file of a state, as the editor reads text (UTF-8, a byte order mark is looked past).</summary>
    public static string ReadText(Blob blob)
    {
        using StreamReader reader = new(blob.GetContentStream(), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    public FolderConfigState FolderConfigOf(string physicalDirectory)
    {
        if (FindEntry(_paths.ToGitPath(physicalDirectory)) is not { Target: Tree directory })
            return FolderConfigState.Missing;

        return _readSettings(FileIn(directory, OwnFile.Configuration.Name), FileIn(directory, OwnFile.Permissions.Name));
    }

    public bool IsDirectory(string physicalPath)
        => FindEntry(_paths.ToGitPath(physicalPath)) is { IsDirectory: true };

    /// <summary>
    /// A text that is the same for two states exactly when the permissions of the path are decided alike in both: it lists, for the root and
    /// each directory down to the path, whether it was there (and whether as a directory), and which configuration and permissions it had.
    /// </summary>
    public string WhatPermissionsOfPathDependOn(string gitPath)
    {
        StringBuilder key = new();
        string[] names = gitPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int depth = 0; depth <= names.Length; depth++)
        {
            // Nothing below a path that wasn't there can make a difference
            if (FindEntry(string.Join('/', names[..depth])) is not { } entry)
                return key.Append('-').ToString();

            _ = key.Append(entry.IsDirectory ? 'd' : 'f');
            // The files with the settings are told apart by their contents (the ids of their blobs)
            if (entry.Target is Tree directory)
                _ = key.Append(FileIn(directory, OwnFile.Configuration.Name)?.Sha).Append('+')
                    .Append(FileIn(directory, OwnFile.Permissions.Name)?.Sha);
            _ = key.Append('/');
        }

        return key.ToString();
    }

    public void Dispose()
    {
        if (_ownsRepository)
            _repository.Dispose();
    }

    private static Blob? FileIn(Tree directory, string name)
        => directory.FirstOrDefault(child => child.TargetType == TreeEntryTargetType.Blob
                                             && string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase))?.Target as Blob;

    /// <summary>
    /// What is an entry: files and directories, but not a directory's own files (its settings, which are no content) or the app's own data, and nothing git
    /// keeps that the entries have no such thing as (links, submodules).
    /// </summary>
    private static bool IsEntry(TreeEntry child, bool isRoot)
        => child.TargetType switch
        {
            TreeEntryTargetType.Tree => !(isRoot && child.Name == PathService.ReservedName),
            TreeEntryTargetType.Blob => child.Mode != Mode.SymbolicLink && !OwnFile.IsOwnFile(child.Name),
            _ => false
        };

    /// <summary>The entry of that name: spelled exactly so if there is one, otherwise spelled in any case (as on a disk that ignores case).</summary>
    private static TreeEntry? FindChild(Tree directory, string name, bool isRoot)
        => directory.FirstOrDefault(child => child.Name == name && IsEntry(child, isRoot))
           ?? directory.FirstOrDefault(child => string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase) && IsEntry(child, isRoot));
}
