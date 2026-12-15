using Notes.Features.Components.Archive;
using Notes.Features.Helpers;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>A file or directory next to the archive of an archived folder.</summary>
/// <param name="Files">How many files it holds (1 for a file).</param>
/// <param name="Bytes">How large they are together.</param>
/// <param name="ModifiedUtc">When the latest of them was last changed.</param>
public sealed record EntryNextToArchive(string Name, bool IsDirectory, int Files, long Bytes, DateTime ModifiedUtc);

/// <summary>Everything next to the archive of an archived folder (physical), as it is on the disk now.</summary>
/// <param name="Links">Those that are links, or hold one (as paths from the folder on): an archive has none, so they can't go into it.</param>
/// <param name="Fingerprint">Another one as soon as any of it is another file, or has another size or time.</param>
public sealed record NextToArchive(IReadOnlyList<EntryNextToArchive> Entries, IReadOnlyList<string> Links, string Fingerprint)
{
    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <exception cref="IOException">If something of it can't be looked at.</exception>
    public static NextToArchive Read(string folder)
    {
        List<EntryNextToArchive> entries = [];
        List<string> links = [];
        List<string> lines = [];
        foreach (FileSystemInfo entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", Everything)
                     .Where(entry => !IsItsOwn(entry.Name)).OrderBy(entry => entry.Name, StringComparer.Ordinal))
        {
            (int files, long bytes, DateTime latest) = (0, 0, DateTime.MinValue);
            Stack<FileSystemInfo> pending = new([entry]);
            while (pending.TryPop(out FileSystemInfo? found))
            {
                string path = Path.GetRelativePath(folder, found.FullName).Replace('\\', '/');
                if (PathService.IsLink(found))
                    links.Add(path);
                else if (found is DirectoryInfo directory)
                {
                    foreach (FileSystemInfo inner in directory.EnumerateFileSystemInfos("*", Everything))
                        pending.Push(inner);
                }
                else if (found is FileInfo file)
                {
                    (files, bytes) = (files + 1, bytes + file.Length);
                    latest = file.LastWriteTimeUtc > latest ? file.LastWriteTimeUtc : latest;
                    lines.Add($"{path}|{file.Length}|{file.LastWriteTimeUtc.Ticks}");
                    continue;
                }
                lines.Add(path + "/");
            }
            entries.Add(new EntryNextToArchive(entry.Name, entry is DirectoryInfo, files, bytes,
                latest == DateTime.MinValue ? entry.LastWriteTimeUtc : latest));
        }
        // (The order of a directory is the file system's)
        lines.Sort(StringComparer.Ordinal);
        links.Sort(StringComparer.Ordinal);
        return new NextToArchive(entries, links, KnownArchives.Fingerprint(lines));
    }

    /// <summary>Whether the name is the folder's own configuration or archive, which belong where they are.</summary>
    public static bool IsItsOwn(string name)
        => string.Equals(name, PathService.ConfigFileName, StringComparison.OrdinalIgnoreCase) || ArchivedFolder.IsArchiveFileName(name);

    /// <summary>
    /// Whether the directory <paramref name="copy"/> has the entry of the folder with exactly the same contents (a directory: each of its
    /// files). Sizes are compared first; only files of the same size are read.
    /// </summary>
    public static bool HasSameContents(string folder, string copy, EntryNextToArchive entry, CancellationToken cancellationToken)
    {
        string source = Path.Combine(folder, entry.Name);
        string other = Path.Combine(copy, entry.Name);
        if (!entry.IsDirectory)
            return IsSameFile(new FileInfo(source), new FileInfo(other), cancellationToken);
        if (!Directory.Exists(other))
            return false;

        List<FileInfo> files = [];
        foreach (FileSystemInfo found in new DirectoryInfo(source).EnumerateFileSystemInfos("*",
                     new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false }))
        {
            // (What a link leads to isn't compared: it is something else)
            if (PathService.IsLink(found))
                return false;
            string counterpart = Path.Combine(other, Path.GetRelativePath(source, found.FullName));
            if (found is not FileInfo file)
            {
                if (!Directory.Exists(counterpart))
                    return false;
                continue;
            }
            if (new FileInfo(counterpart) is not { Exists: true } same || same.Length != file.Length)
                return false;
            files.Add(file);
        }
        return files.All(file => IsSameFile(file, new FileInfo(Path.Combine(other, Path.GetRelativePath(source, file.FullName))), cancellationToken));
    }

    private static bool IsSameFile(FileInfo file, FileInfo other, CancellationToken cancellationToken)
    {
        if (!other.Exists || PathService.IsLink(file) || PathService.IsLink(other) || file.Length != other.Length)
            return false;
        using FileStream first = Open(file);
        using FileStream second = Open(other);
        byte[] ofFirst = new byte[1 << 20];
        byte[] ofSecond = new byte[1 << 20];
        for (;;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = first.ReadAtLeast(ofFirst, ofFirst.Length, throwOnEndOfStream: false);
            if (read != second.ReadAtLeast(ofSecond, ofSecond.Length, throwOnEndOfStream: false)
                || !ofFirst.AsSpan(0, read).SequenceEqual(ofSecond.AsSpan(0, read)))
                return false;
            if (read < ofFirst.Length)
                return true;
        }

        static FileStream Open(FileInfo file)
            => new(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0, FileOptions.SequentialScan);
    }
}
