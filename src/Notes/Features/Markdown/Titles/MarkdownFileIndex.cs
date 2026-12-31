using System.Collections.Concurrent;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Editor;
using Notes.Features.Helpers;
using Notes.Features.Lists;
using Notes.Features.Markdown.Fields;

namespace Notes.Features.Markdown.Titles;

/// <summary>
/// What listings show of the markdown files: their titles (<see cref="MarkdownTitles"/>), and the fields of those that are items of a list. Kept
/// in memory, so that showing or matching an entry by its title needs no look at the disk (principles.md, 23). Each location is walked when the app starts (<see cref="WalkAll"/>), what the app changes is told to it
/// (the operations through <see cref="FolderConfigStore"/>, saves through <see cref="FileContentsWriter"/>), and what was changed on the server
/// by hand counts once <see cref="RescanMarkdownTitlesJob"/> found it. A file it doesn't know of is shown by its file name.
/// </summary>
public sealed class MarkdownFileIndex
{
    /// <summary>
    /// A markdown file that was read: its title (null if it has none), and how it was on disk then. Files without a title are kept too, so that a
    /// rescan only reads again what changed, not every file without a title.
    /// </summary>
    /// <param name="Fields">Null where they weren't read, as the file was no item of a list then.</param>
    private sealed record KnownFile(MarkdownTitle? Title, IReadOnlyList<FieldValue>? Fields, DateTime LastWriteUtc, long Length);

    /// <summary>Every markdown file that was read, by its physical path (normalized).</summary>
    private readonly ConcurrentDictionary<string, KnownFile> _files = new(StringComparer.OrdinalIgnoreCase);

    private readonly EntryLocations _locations;
    private readonly ListDefinitionStore _lists;
    private readonly LimitsConfig _limits;
    private readonly ILogger<MarkdownFileIndex> _logger;

    /// <summary>How often the app told the index of a change, so that a walk knows whether what it didn't find may have come meanwhile.</summary>
    private long _changes;

    public MarkdownFileIndex(EntryLocations locations, FolderConfigStore configs, FileContentsWriter writer, ListDefinitionStore lists,
        LimitsConfig limits, ILogger<MarkdownFileIndex> logger)
    {
        _locations = locations;
        _lists = lists;
        _limits = limits;
        _logger = logger;
        configs.EntriesChanged += Changed;
        configs.EntriesMoved += Moved;
        writer.Written += Written;
    }

    /// <summary>The title of the markdown file (physical path), or null if it has none or isn't known (it is then shown by its file name).</summary>
    public string? TitleOf(string physicalPath) => WrittenTitleOf(physicalPath)?.Text;

    /// <summary>The same with how it is written in the file.</summary>
    public MarkdownTitle? WrittenTitleOf(string physicalPath)
        => _files.TryGetValue(Normalize(physicalPath), out KnownFile? known) ? known.Title : null;

    /// <summary>
    /// The fields of the item of a list (physical path), or null for a file that isn't known. Of one that wasn't an item when it was read (its
    /// directory became a list since) they are read now, once.
    /// </summary>
    public IReadOnlyList<FieldValue>? FieldsOf(string physicalPath)
    {
        string path = Normalize(physicalPath);
        if (!_files.TryGetValue(path, out KnownFile? known) || known.Fields is not null)
            return known?.Fields;
        IReadOnlyList<FieldValue> fields = FieldValue.AllIn(ReadText(path) ?? "");
        // (Not over what a save put there meanwhile)
        _ = _files.TryUpdate(path, known with { Fields = fields }, known);
        return fields;
    }

    /// <summary>Reads the files of all locations: when the app starts, and as the background job that finds what was changed by hand.</summary>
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

    /// <summary>A file was saved: it is read again, whatever its time on disk says (two saves can fall within the same tick).</summary>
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
            _logger.LogWarning(e, "Could not look through {path} for its markdown files", path);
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
            // (Only of an item all of the file is read)
            string? text = _lists.ForItem(file.FullName) is null ? null : ReadText(file.FullName);
            _files[file.FullName] = text is null
                ? new KnownFile(MarkdownTitles.OfFile(file.FullName), null, file.LastWriteTimeUtc, file.Length)
                : new KnownFile(MarkdownTitles.Read(text), FieldValue.AllIn(text), file.LastWriteTimeUtc, file.Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Could not read {path} for its title and fields", file.FullName);
        }
    }

    /// <summary>The text of the file, or null if it is none, is larger than what the app shows as text, or can't be read.</summary>
    private string? ReadText(string path)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > _limits.MaxTextBytes)
                return null;
            using StreamReader reader = new(stream, detectEncodingFromByteOrderMarks: true);
            string text = reader.ReadToEnd();
            return text.Contains('\0') ? null : text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Could not read the fields of {path}", path);
            return null;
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
