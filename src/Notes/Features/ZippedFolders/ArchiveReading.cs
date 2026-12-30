using System.Security.Cryptography;
using Notes.Features.Components.Archive;
using Notes.Features.Helpers;
using SharpCompress.Archives;
using SharpCompress.Archives.SevenZip;
using SharpCompress.Archives.Zip;
using SharpCompress.Readers;

namespace Notes.Features.ZippedFolders;

/// <summary>An archive that can't be read: damaged, not what its name says, or (with a password) the password is wrong.</summary>
public sealed class ArchiveUnreadableException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>An entry of an archive, as it is read one after the other.</summary>
/// <param name="Path">Its path in the archive, with "/" between its parts and none at the end.</param>
/// <param name="LastWriteTimeUtc">When the file was last changed, where the archive says so.</param>
/// <param name="Size">How large the file says it is unpacked (which needn't be true: only for telling how far reading it got).</param>
public sealed record ArchiveEntry(string Path, bool IsDirectory, DateTime? LastWriteTimeUtc, long Size = 0);

/// <summary>Reads 7z and zip archives (with SharpCompress) from the first entry to the last, as a 7z can only be read quickly that way.</summary>
public static class ArchiveReading
{
    /// <summary>
    /// Whether the archive needs a password: one of its entries is encrypted, or (a 7z whose names are encrypted too) its index can't even be
    /// read without one. A damaged archive may count as encrypted too: unzipping it then says so.
    /// </summary>
    public static bool IsEncrypted(string archivePath, ArchiveFormat format)
    {
        try
        {
            return Read(archivePath, format, password: null, archive => archive.Entries.Any(entry => entry.IsEncrypted));
        }
        catch (ArchiveUnreadableException)
        {
            return true;
        }
    }

    /// <summary>
    /// As <see cref="IsEncrypted"/>, but null where it can't be read at all without a password. For a zip, whose index is never encrypted, that
    /// means it is damaged; a 7z may have its index encrypted too.
    /// </summary>
    public static bool? IsEncryptedIfReadable(string archivePath, ArchiveFormat format)
    {
        try
        {
            return Read(archivePath, format, password: null, archive => archive.Entries.Any(entry => entry.IsEncrypted));
        }
        catch (ArchiveUnreadableException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the password opens the archive, unpacking as little as that takes: its index where that is encrypted (the app's own 7z),
    /// otherwise its smallest file. One without encryption opens with any.
    /// </summary>
    /// <exception cref="IOException">If the file itself can't be read (in use, gone).</exception>
    public static bool OpensWith(string archivePath, ArchiveFormat format, string password)
    {
        bool? encryptedByIndex = IsEncryptedIfReadable(archivePath, format);
        if (encryptedByIndex == false)
            return true;
        try
        {
            return Read(archivePath, format, password, archive =>
            {
                List<IArchiveEntry> files = [.. archive.Entries.Where(entry => !entry.IsDirectory)];
                return encryptedByIndex is null
                    || files.Where(entry => entry is { IsEncrypted: true, Size: > 0 }).MinBy(entry => entry.Size) is not { } smallest
                    || HasItsChecksum(smallest);
            });
        }
        catch (ArchiveUnreadableException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether the file unpacks to what its checksum says: a wrong password may only show that way. (One without a checksum, as in some
    /// encrypted zips, only has to unpack: those check the password themselves.)
    /// </summary>
    private static bool HasItsChecksum(IArchiveEntry entry)
    {
        ICSharpCode.SharpZipLib.Checksum.Crc32 checksum = new();
        using Stream contents = entry.OpenEntryStream();
        byte[] buffer = new byte[81920];
        for (int read; (read = contents.Read(buffer)) > 0;)
            checksum.Update(new ArraySegment<byte>(buffer, 0, read));
        return entry.Crc == 0 || checksum.Value == entry.Crc;
    }

    /// <summary>
    /// Whether the list of what is in the archive is damaged, which can be told without a password also where that list is encrypted: a 7z says
    /// what the checksum of it is (as it is stored). Then no password opens it.
    /// </summary>
    /// <exception cref="IOException">If the file itself can't be read (in use, gone).</exception>
    public static bool HasDamagedIndex(string archivePath, ArchiveFormat format)
    {
        if (IsEncryptedIfReadable(archivePath, format) is not null)
            return false;
        // (That of a zip is never encrypted)
        if (format == ArchiveFormat.Zip)
            return true;

        // The header: signature (6), version (2), checksum of the 20 bytes after it (4), then where the index is (8), its size (8), its checksum (4)
        using FileStream file = new(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> header = stackalloc byte[32];
        if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length
            || !header[..6].SequenceEqual(SevenZipSignature)
            || ChecksumOf(header[12..].ToArray()) != BitConverter.ToUInt32(header[8..12]))
            return true;
        (ulong offset, ulong size, uint checksum) = (BitConverter.ToUInt64(header[12..20]), BitConverter.ToUInt64(header[20..28]),
            BitConverter.ToUInt32(header[28..32]));
        if (size is 0 or > MaxIndexBytes || offset > (ulong)file.Length || 32 + offset + size > (ulong)file.Length)
            return true;
        byte[] index = new byte[size];
        file.Position = (long)(32 + offset);
        file.ReadExactly(index);
        return ChecksumOf(index) != checksum;
    }

    private static readonly byte[] SevenZipSignature = [(byte)'7', (byte)'z', 0xBC, 0xAF, 0x27, 0x1C];

    /// <summary>Far more than the index of any archive that is kept here.</summary>
    private const ulong MaxIndexBytes = 1 << 30;

    private static uint ChecksumOf(byte[] bytes)
    {
        ICSharpCode.SharpZipLib.Checksum.Crc32 checksum = new();
        checksum.Update(bytes);
        return (uint)checksum.Value;
    }

    /// <summary>
    /// Why the archive, which couldn't be unzipped with the password (null: without one), can't be: true if it needs another password, false if
    /// it is damaged.
    /// </summary>
    /// <exception cref="IOException">If the file itself can't be read (in use, gone).</exception>
    public static bool NeedsAnotherPassword(string archivePath, ArchiveFormat format, string? password)
        => !HasDamagedIndex(archivePath, format) && IsEncryptedIfReadable(archivePath, format) != false
           && (password is null || !OpensWith(archivePath, format, password));

    /// <summary>
    /// What the index of the archive says is in it, read from a stream that needn't have more than that. Throws an
    /// <see cref="ArchiveUnreadableException"/> if it can't be read, also as it is encrypted (anything in it).
    /// </summary>
    internal static List<ArchiveEntry> EntriesOf(Stream file, ArchiveFormat format)
        => Read(file, "The archive", format, password: null, archive =>
        {
            List<IArchiveEntry> entries = [.. archive.Entries];
            return entries.Exists(entry => entry.IsEncrypted) ? throw new ArchiveUnreadableException("The archive is encrypted.")
                : entries.ConvertAll(entry => EntryOf(entry, format));
        });

    /// <summary>The names at the top of the archive (from its index): the files and directories it puts into its directory.</summary>
    public static HashSet<string> TopLevelNames(string archivePath, ArchiveFormat format, string? password)
        => Read(archivePath, format, password, archive => archive.Entries
            .Select(entry => (entry.Key ?? "").Replace('\\', '/').Trim('/').Split('/')[0])
            .Where(name => name.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// How many entries the archive has, and how large its files say they are unpacked, together: from its index, without unpacking anything
    /// (only for telling how far unzipping it got).
    /// </summary>
    public static (int Entries, long Bytes) DeclaredSize(string archivePath, ArchiveFormat format, string? password)
        => Read(archivePath, format, password, archive =>
        {
            List<IArchiveEntry> entries = [.. archive.Entries];
            return (entries.Count, entries.Where(entry => !entry.IsDirectory).Sum(entry => Math.Max(0, entry.Size)));
        });

    /// <summary>
    /// Calls <paramref name="each"/> with every entry, and the stream of its contents for a file (null for a directory), which is only good
    /// until the call returns.
    /// </summary>
    public static void ForEachEntry(string archivePath, ArchiveFormat format, string? password, Action<ArchiveEntry, Stream?> each,
        CancellationToken cancellationToken)
        => Read(archivePath, format, password, archive =>
        {
            // A 7z is read in one go (its files are packed together: reading each on its own would unpack from the start every time); a zip
            // one entry after the other, by its index
            if (format == ArchiveFormat.SevenZip)
            {
                using IReader reader = archive.ExtractAllEntries();
                while (reader.MoveToNextEntry())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        Hand(reader.Entry, reader.OpenEntryStream);
                    }
                    catch
                    {
                        // (Otherwise what is left of the file is unpacked all the same, only to skip it)
                        reader.Cancel();
                        throw;
                    }
                }
            }
            else
                foreach (IArchiveEntry entry in archive.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Hand(entry, entry.OpenEntryStream);
                }
            return 0;

            void Hand(SharpCompress.Common.IEntry entry, Func<Stream> open)
            {
                ArchiveEntry read = EntryOf(entry, format);
                if (entry.IsDirectory)
                {
                    each(read, null);
                    return;
                }
                using Stream contents = open();
                each(read, contents);
            }
        });

    private static ArchiveEntry EntryOf(SharpCompress.Common.IEntry entry, ArchiveFormat format)
    {
        // Archives use "/" between the parts of a path; some made on Windows use "\", which can't be in a name there, but can on Linux
        string key = entry.Key ?? "";
        string path = (OperatingSystem.IsWindows() ? key.Replace('\\', '/') : key).Trim('/');
        // (A 7z keeps times as UTC, a zip as the local time of whoever wrote it)
        DateTime? time = entry.LastModifiedTime is { } modified
            ? modified.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(modified, format == ArchiveFormat.SevenZip ? DateTimeKind.Utc : DateTimeKind.Local).ToUniversalTime()
                : modified.ToUniversalTime()
            : null;
        return new ArchiveEntry(path, entry.IsDirectory, time, Math.Max(0, entry.Size));
    }

    /// <summary>
    /// All entries of the archive, from its index, after handing the contents of the files that are <paramref name="wanted"/> to
    /// <paramref name="read"/>, each checked against its checksum. Only those are unpacked, but in a 7z that packs its files together (solid,
    /// which the app itself doesn't write): there, everything up to the last of them.
    /// </summary>
    public static IReadOnlyList<ArchiveEntry> ReadSome(string archivePath, ArchiveFormat format, string? password, Func<ArchiveEntry, bool> wanted,
        Action<ArchiveEntry, Stream> read, CancellationToken cancellationToken)
        => Read(archivePath, format, password, archive =>
        {
            List<(IArchiveEntry File, ArchiveEntry Entry)> entries = [.. archive.Entries.Select(file => (file, EntryOf(file, format)))];
            List<(IArchiveEntry File, ArchiveEntry Entry)> toRead = [.. entries.Where(pair => wanted(pair.Entry))];
            if (toRead.Count > 0 && format == ArchiveFormat.SevenZip && archive.IsSolid)
            {
                HashSet<string> left = [.. toRead.Select(pair => pair.Entry.Path)];
                using IReader reader = archive.ExtractAllEntries();
                try
                {
                    while (left.Count > 0 && reader.MoveToNextEntry())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!reader.Entry.IsDirectory && left.Remove(EntryOf(reader.Entry, format).Path))
                            Hand(reader.Entry, reader.OpenEntryStream);
                    }
                }
                finally
                {
                    // (Otherwise what is left of the archive is unpacked all the same, only to skip it)
                    reader.Cancel();
                }
            }
            else
                foreach ((IArchiveEntry file, _) in toRead)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Hand(file, file.OpenEntryStream);
                }
            return entries.ConvertAll(pair => pair.Entry);

            void Hand(SharpCompress.Common.IEntry file, Func<Stream> open)
            {
                using Stream unpacked = open();
                using ChecksumReadStream contents = new(unpacked);
                read(EntryOf(file, format), contents);
                // (Some encrypted zips have none)
                if (file.Crc != 0 && contents.ReadToChecksum() != file.Crc)
                    throw new ArchiveUnreadableException($"{file.Key} in {archivePath} is damaged: its checksum is another one.");
            }
        });

    /// <summary>What the archive holds, with the hash of every file.</summary>
    /// <param name="work">Told what is read (in the step it is at), and what stops it, also in the middle of a file.</param>
    internal static FolderManifest ManifestOf(string archivePath, ArchiveFormat format, string? password, WorkProgress work)
    {
        FolderManifest manifest = new();
        ForEachEntry(archivePath, format, password, (entry, contents) =>
        {
            if (contents is null)
            {
                manifest.AddDirectory(entry.Path);
                return;
            }
            using CountingReadStream counted = new(contents, work);
            if (!manifest.AddFile(entry.Path, SHA256.HashData(counted)))
                throw new ArchiveUnreadableException($"{archivePath} has {entry.Path} twice.");
        }, work.Token);
        return manifest;
    }

    /// <summary>
    /// Opens the archive for <paramref name="use"/>. What goes wrong in reading it, but for the file itself (which is an
    /// <see cref="IOException"/> already) and cancelling, is an <see cref="ArchiveUnreadableException"/>: the library throws its own kinds,
    /// and a wrong password is only noticed as data that makes no sense.
    /// </summary>
    private static T Read<T>(string archivePath, ArchiveFormat format, string? password, Func<IArchive, T> use)
    {
        using FileStream file = new(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920);
        return Read(file, archivePath, format, password, use);
    }

    /// <param name="name">What the archive is called in messages.</param>
    private static T Read<T>(Stream file, string name, ArchiveFormat format, string? password, Func<IArchive, T> use)
    {
        try
        {
            ReaderOptions options = new() { Password = password, LeaveStreamOpen = true };
            using IArchive archive = format == ArchiveFormat.SevenZip
                ? SevenZipArchive.OpenArchive(file, options)
                : ZipArchive.OpenArchive(file, options);
            return use(archive);
        }
        catch (Exception e) when (e is not (IOException or UnauthorizedAccessException or OperationCanceledException))
        {
            throw new ArchiveUnreadableException($"{name} can't be read: {e.Message}", e);
        }
        catch (IOException e) when (e is not (ArchiveUnreadableException or FileNotFoundException or DirectoryNotFoundException)
                                    && IsAboutTheData(e))
        {
            throw new ArchiveUnreadableException($"{name} can't be read: {e.Message}", e);
        }
    }

    /// <summary>
    /// Whether an <see cref="IOException"/> is about what was read rather than about reading it (SharpCompress throws some about the data:
    /// an <see cref="EndOfStreamException"/> where an archive is cut off, among others of its own).
    /// </summary>
    private static bool IsAboutTheData(IOException e)
        => e is EndOfStreamException || e.GetType().Namespace?.StartsWith("SharpCompress", StringComparison.Ordinal) == true;
}
