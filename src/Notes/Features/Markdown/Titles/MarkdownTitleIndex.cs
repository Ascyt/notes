using System.Collections.Concurrent;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Editor;
using Notes.Features.Helpers;

namespace Notes.Features.Markdown.Titles;

/// <summary>
/// The titles of the markdown files (<see cref="MarkdownTitles"/>), kept in memory so that showing or matching an entry by its title needs no
/// look at the disk (principles.md, 23). Each location is walked when the app starts (<see cref="WalkAll"/>), what the app changes is told to it
/// (the operations through <see cref="FolderConfigStore"/>, saves through <see cref="FileContentsWriter"/>), and what was changed on the server
/// by hand counts once <see cref="RescanMarkdownTitlesJob"/> found it. A file it doesn't know of is shown by its file name.
/// </summary>
public sealed class MarkdownTitleIndex
{
    /// <summary>
    /// A markdown file that was read: its title (null if it has none), and how it was on disk then. Files without a title are kept too, so that a
    /// rescan only reads again what changed, not every file without a title.
    /// </summary>
    private sealed record KnownFile(string? Title, DateTime LastWriteUtc, long Length);

    /// <summary>Every markdown file that was read, by its physical path (normalized).</summary>
    private readonly ConcurrentDictionary<string, KnownFile> _files = new(StringComparer.OrdinalIgnoreCase);

    private readonly EntryLocations _locations;
    private readonly ILogger<MarkdownTitleIndex> _logger;

    /// <summary>How often the app told the index of a change, so that a walk knows whether what it didn't find may have come meanwhile.</summary>
    private long _changes;

    public MarkdownTitleIndex(EntryLocations locations, FolderConfigStore configs, FileContentsWriter writer, ILogger<MarkdownTitleIndex> logger)
    {
        _locations = locations;
        _logger = logger;
        configs.EntriesChanged += Changed;
        configs.EntriesMoved += Moved;
        writer.Written += Written;
    }

    /// <summary>The title of the markdown file (physical path), or null if it has none or isn't known (it is then shown by its file name).</summary>
    public string? TitleOf(string physicalPath)
        => _files.TryGetValue(Normalize(physicalPath), out KnownFile? known) ? known.Title : null;

    /// <summary>Reads the titles of all locations: when the app starts, and as the background job that finds what was changed by hand.</summary>
    public void WalkAll()
    {
        foreach (EntryLocation location in _locations.All)
            Refresh(Normalize(location.PhysicalPath), isLocationRoot: true);
    }

    /// <summary>What is at and below the path came, went or was replaced: it is read again (only what changed on disk).</summary>
    private void Changed(string physicalPath)
    {
        string path = Normalize(physicalPath);
        Interlocked.Increment(ref _changes);
        if (!IsReachable(path))
        {
            Forget(path);
            return;
        }

        bool isLocationRoot = _locations.LocationOf(path) is { } location
                              && string.Equals(Normalize(location.PhysicalPath), path, StringComparison.OrdinalIgnoreCase);
        Refresh(path, isLocationRoot);
    }

    /// <summary>A file or directory was renamed or moved: what is known below it is now of the new path, as nothing in it changed.</summary>
    private void Moved(string fromPhysicalPath, string toPhysicalPath)
    {
        string from = Normalize(fromPhysicalPath);
        string to = Normalize(toPhysicalPath);
        Interlocked.Increment(ref _changes);
        foreach (string known in _files.Keys)
            if (IsSameOrInside(known, from) && _files.TryRemove(known, out KnownFile? file))
                _files[to + known[from.Length..]] = file;
        // A file that only becomes markdown by its new name (or stops being one) is read (or forgotten) once it is moved
        if (MarkdownTitles.IsMarkdown(from) != MarkdownTitles.IsMarkdown(to))
            Changed(to);
    }

    /// <summary>A file was saved: its title is read again, whatever its time on disk says (two saves can fall within the same tick).</summary>
    private void Written(string physicalPath)
    {
        string path = Normalize(physicalPath);
        Interlocked.Increment(ref _changes);
        if (MarkdownTitles.IsMarkdown(path) && IsReachable(path))
            Read(new FileInfo(path));
    }

    /// <summary>
    /// Brings what is known at and below the path in line with the disk: files that are new or changed are read, those that are gone forgotten.
    /// </summary>
    private void Refresh(string path, bool isLocationRoot)
    {
        long changesBefore = Interlocked.Read(ref _changes);
        List<FileInfo> found;
        try
        {
            found = File.Exists(path)
                ? MarkdownTitles.IsMarkdown(path) ? [new FileInfo(path)] : []
                : Directory.Exists(path) ? Walk(path, isLocationRoot) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // What was known stays: a name shown by its title for a while longer does no harm
            _logger.LogWarning(e, "Could not look through {path} for the titles of its markdown files", path);
            return;
        }

        HashSet<string> foundPaths = new(StringComparer.OrdinalIgnoreCase);
        foreach (FileInfo file in found)
        {
            _ = foundPaths.Add(file.FullName);
            if (!_files.TryGetValue(file.FullName, out KnownFile? known) || known.LastWriteUtc != file.LastWriteTimeUtc || known.Length != file.Length)
                Read(file);
        }

        // Gone. Not if the app changed something while this walked: what it didn't see may have come meanwhile, and the app told the index of it
        if (Interlocked.Read(ref _changes) != changesBefore && isLocationRoot)
            return;
        foreach (string known in _files.Keys)
            if (IsSameOrInside(known, path) && !foundPaths.Contains(known) && _locations.LocationOf(known) == _locations.LocationOf(path))
                _ = _files.TryRemove(known, out _);
    }

    private void Read(FileInfo file)
    {
        try
        {
            file.Refresh();
            if (!file.Exists)
            {
                _ = _files.TryRemove(file.FullName, out _);
                return;
            }
            _files[file.FullName] = new KnownFile(MarkdownTitles.OfFile(file.FullName), file.LastWriteTimeUtc, file.Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Could not read the title of {path}", file.FullName);
        }
    }

    private void Forget(string path)
    {
        foreach (string known in _files.Keys)
            if (IsSameOrInside(known, path))
                _ = _files.TryRemove(known, out _);
    }

    /// <summary>
    /// Whether the path is one a listing can reach: in a location, and not in its own data (<c>_</c> in its root), where the unzipped copy of an
    /// archived folder stays once it is unmounted.
    /// </summary>
    private bool IsReachable(string path)
        => _locations.LocationOf(path) is { } location && !IsSameOrInside(path, Normalize(location.DataDirectory));

    /// <summary>
    /// The markdown files at and below the directory; links aren't followed, and a location's own data is left out. Throws if a directory can't
    /// be read.
    /// </summary>
    private static List<FileInfo> Walk(string directory, bool isLocationRoot)
    {
        List<FileInfo> found = [];
        EnumerationOptions options = new() { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        Stack<(DirectoryInfo Directory, bool IsLocationRoot)> pending = new([(new DirectoryInfo(directory), isLocationRoot)]);
        while (pending.TryPop(out (DirectoryInfo Directory, bool IsLocationRoot) next))
            foreach (FileSystemInfo entry in next.Directory.EnumerateFileSystemInfos("*", options))
            {
                if (entry is DirectoryInfo inner)
                {
                    if (!(next.IsLocationRoot && entry.Name == PathService.ReservedName))
                        pending.Push((inner, false));
                }
                else if (MarkdownTitles.IsMarkdown(entry.Name))
                    found.Add((FileInfo)entry);
            }
        return found;
    }

    private static string Normalize(string physicalPath)
        => Path.TrimEndingDirectorySeparator(Path.GetFullPath(physicalPath));

    private static bool IsSameOrInside(string path, string folder)
        => string.Equals(path, folder, StringComparison.OrdinalIgnoreCase)
           || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
