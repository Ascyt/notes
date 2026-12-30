using System.IO.Compression;
using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;

namespace Notes.Features.Components.Download;

/// <summary>
/// Something that goes into a zip: a file, or a folder with what is in it. Where it comes from (disk, an earlier state) is up to whoever makes
/// it.
/// </summary>
public abstract record ZipEntry(string Name);

/// <param name="OpenRead">Opens the contents, when the zip gets to the file.</param>
public sealed record ZipFileEntry(string Name, DateTimeOffset LastWriteTime, Func<Stream> OpenRead) : ZipEntry(Name);

/// <param name="ListContents">What is in the folder, asked for when the zip gets to it (so a check made there is made for each entry as late as
/// possible).</param>
public sealed record ZipFolderEntry(string Name, Func<IEnumerable<ZipEntry>> ListContents) : ZipEntry(Name);

public interface IZipService
{
    /// <summary>
    /// Writes what is in the folder as a zip (smallest size) to <paramref name="output"/>. Asynchronous all the way, so a slow client holds no
    /// thread while the zip waits for it.
    /// </summary>
    Task WriteZipAsync(ZipFolderEntry folder, Stream output, CancellationToken cancellationToken);
}

public sealed class ZipService : IZipService
{
    /// <summary>
    /// As the listing has it: hidden and system entries are entries like any other, and a directory that can't be read must not look empty.
    /// </summary>
    private static readonly EnumerationOptions ListOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    public async Task WriteZipAsync(ZipFolderEntry folder, Stream output, CancellationToken cancellationToken)
    {
        DeferredWriteStream target = new(output);
        await using (ZipArchive zip = await ZipArchive.CreateAsync(target, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null,
            cancellationToken))
            await AddFolderAsync(zip, folder, "", cancellationToken);

        // The zip's last bytes (closing the final entry, the central directory) may have been written synchronously
        await target.FlushDeferredAsync(cancellationToken);
    }

    /// <summary>
    /// A directory of the entries on disk, for <see cref="WriteZipAsync"/>, with the bridges mounted in it (<see
    /// cref="EntryLocations.ListDirectory"/>).
    /// Only entries that <paramref name="include"/> agrees to go into the zip (and only directories it agrees to are looked into), each asked for
    /// when the zip gets to it. Links and the folder of the app's own data never do. <paramref name="replace"/> may give a directory (and its
    /// name in the zip) something else to go in as, in place of what is in it: an archived folder downloaded as it is kept.
    /// <paramref name="ownFilesOf"/> gives the app's own files of a directory, which then aren't taken from the disk.
    /// </summary>
    public static ZipFolderEntry FolderOnDisk(EntryLocations locations, string physicalDirectory, Func<FileSystemInfo, bool> include,
        Func<DirectoryInfo, string, ZipFolderEntry?>? replace = null, Func<string, IEnumerable<ZipEntry>>? ownFilesOf = null)
        => FolderOnDisk(locations, physicalDirectory, locations.NameOf(physicalDirectory), include, replace, ownFilesOf);

    private static ZipFolderEntry FolderOnDisk(EntryLocations locations, string physicalDirectory, string name, Func<FileSystemInfo, bool> include,
        Func<DirectoryInfo, string, ZipFolderEntry?>? replace, Func<string, IEnumerable<ZipEntry>>? ownFilesOf)
        => new(name, () => locations.ListDirectory(new DirectoryInfo(physicalDirectory), ListOptions)
            // Same rules as the listing and the path service: nothing that is a link (it could point out of the root), no reserved folder
            .Where(child => !PathService.IsLink(child.Entry) && !(child.Entry is DirectoryInfo && child.Name == PathService.ReservedName)
                && !(ownFilesOf is not null && child.Entry is FileInfo && OwnFile.IsOwnFile(child.Name)) && include(child.Entry))
            .Select(child => child.Entry is DirectoryInfo directory
                ? replace?.Invoke(directory, child.Name) ?? FolderOnDisk(locations, directory.FullName, child.Name, include, replace, ownFilesOf)
                : (ZipEntry)FileOnDisk(child.Name, (FileInfo)child.Entry))
            .Concat(ownFilesOf is null ? OwnFilesNextToArchive(locations, physicalDirectory) : ownFilesOf(physicalDirectory)));

    /// <summary>
    /// The app's own files of an archived folder that is unzipped now, such as the definition of a list: they stay next to the archive, so they
    /// aren't among what is unzipped. Not its settings, which only admins may read (<see cref="OwnFile.IsSettings"/>).
    /// </summary>
    private static IEnumerable<ZipEntry> OwnFilesNextToArchive(EntryLocations locations, string physicalDirectory)
    {
        string nextToArchive = locations.ConfigDirectoryOf(physicalDirectory);
        return nextToArchive == physicalDirectory ? []
            : OwnFile.All.Where(file => !file.IsSettings)
                .Select(file => new FileInfo(Path.Combine(nextToArchive, file.Name)))
                .Where(file => file.Exists)
                .Select(file => FileOnDisk(file.Name, file));
    }

    // (A file being edited at the moment is still read)
    private static ZipFileEntry FileOnDisk(string name, FileInfo file)
        => new(name, file.LastWriteTime, () => new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            81920, useAsync: true));

    /// <param name="prefix">Zip path of the folder: "" for the top level, otherwise ending in "/".</param>
    private static async Task AddFolderAsync(ZipArchive zip, ZipFolderEntry folder, string prefix, CancellationToken cancellationToken)
    {
        ZipEntry[] entries = [.. folder.ListContents()];

        // Keeps empty folders, which only exist in a zip as an entry of their own
        if (entries.Length == 0 && prefix != "")
            _ = zip.CreateEntry(prefix);

        foreach (ZipEntry entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (entry is ZipFolderEntry subfolder)
                await AddFolderAsync(zip, subfolder, prefix + subfolder.Name + "/", cancellationToken);
            else
                await AddFileAsync(zip, (ZipFileEntry)entry, prefix + entry.Name, cancellationToken);
        }
    }

    private static async Task AddFileAsync(ZipArchive zip, ZipFileEntry file, string entryName, CancellationToken cancellationToken)
    {
        await using Stream source = file.OpenRead();

        ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.SmallestSize);
        // Zip can only store times from 1980 to 2107
        entry.LastWriteTime = file.LastWriteTime.Year is < 1980 or > 2107
            ? new DateTimeOffset(1980, 1, 1, 0, 0, 0, file.LastWriteTime.Offset)
            : file.LastWriteTime;

        await using Stream target = await entry.OpenAsync(cancellationToken);
        await source.CopyToAsync(target, cancellationToken);
    }
}
