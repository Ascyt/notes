using Notes.Features.Components.Archive;
using Notes.Features.OwnFiles;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Components.Upload;

/// <summary>What the index of an archive says, or what more of the file it takes to read it.</summary>
/// <param name="From">All of the file from here on is needed; null if it was read.</param>
/// <param name="OwnFiles">The kinds of the app's own files that are in it.</param>
public sealed record ArchiveLook(long? From, IReadOnlyList<OwnFile> OwnFiles);

/// <summary>
/// Reads the index of an archive that is about to be uploaded from a few parts of it, for the dialog to know what is in it: an archive has its
/// index at its end, and a 7z says where in its first bytes.
/// </summary>
public static class ArchiveIndexes
{
    /// <summary>How many of the first bytes are always needed.</summary>
    public const int HeadBytes = 32;

    /// <summary>The most that is taken: far more than the index of an archive that may be unzipped.</summary>
    public const int MaxBytes = 16 * 1024 * 1024;

    /// <param name="head">The first bytes (all, if there are fewer than <see cref="HeadBytes"/>).</param>
    /// <param name="from">Where <paramref name="tail"/> begins, which goes to the end.</param>
    /// <param name="size">How large the file is.</param>
    public static ArchiveLook Read(ArchiveFormat format, ReadOnlyMemory<byte> head, ReadOnlyMemory<byte> tail, long from, long size)
    {
        using KnownParts file = new(head, tail, from, size);
        try
        {
            List<ArchiveEntry> entries = ArchiveReading.EntriesOf(file, format);
            return new ArchiveLook(null, [.. OwnFile.All.Where(ownFile => entries.Any(entry => !entry.IsDirectory
                && entry.Path.Split('/') is var parts && ownFile.Is(parts[^1]) && !UploadedArchives.IsLeftOut(parts[..^1], isFile: false)))]);
        }
        catch (Exception) when (file.Missing is not null)
        {
            // (Whatever the library made of it: it only got that far)
            return new ArchiveLook(file.Missing, []);
        }
        catch (ArchiveUnreadableException)
        {
            // Encrypted, damaged or no archive: nothing of it will come in
            return new ArchiveLook(null, []);
        }
    }

    /// <summary>A file of which only the start and the end are there. Reading anything else fails, and says from where on it is needed.</summary>
    private sealed class KnownParts(ReadOnlyMemory<byte> head, ReadOnlyMemory<byte> tail, long from, long size) : Stream
    {
        /// <summary>The first position that was read and isn't there.</summary>
        public long? Missing { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => size;
        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (Position >= size || buffer.Length == 0)
                return 0;
            ReadOnlyMemory<byte> rest = Position >= from ? tail[(int)(Position - from)..]
                : Position < head.Length ? head[(int)Position..]
                : throw Fail();
            int read = Math.Min(buffer.Length, rest.Length);
            rest.Span[..read].CopyTo(buffer);
            Position += read;
            return read;
        }

        private EndOfStreamException Fail()
        {
            Missing ??= Position;
            return new EndOfStreamException();
        }

        public override long Seek(long offset, SeekOrigin origin)
            => Position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => Position + offset, _ => size + offset };

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
