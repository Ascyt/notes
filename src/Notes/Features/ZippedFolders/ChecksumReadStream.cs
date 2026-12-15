using ICSharpCode.SharpZipLib.Checksum;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Reads a stream and works out the checksum (CRC-32, as archives have it) of what was read. Doesn't close it, so that the checksum can still be
/// asked for once a reader closed this one: that is for who opened it.
/// </summary>
internal sealed class ChecksumReadStream(Stream inner) : Stream
{
    private readonly Crc32 _checksum = new();

    /// <summary>The checksum of all of it: what wasn't read yet is read first.</summary>
    public long ReadToChecksum()
    {
        byte[] rest = new byte[81920];
        while (Read(rest, 0, rest.Length) > 0) { }
        return _checksum.Value;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = inner.Read(buffer, offset, count);
        _checksum.Update(new ArraySegment<byte>(buffer, offset, read));
        return read;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => throw new NotSupportedException();
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
