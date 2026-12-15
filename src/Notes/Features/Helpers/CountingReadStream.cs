namespace Notes.Features.Helpers;

/// <summary>
/// The contents of a file on their way into (or out of) an archive: what is read is counted (<see cref="WorkProgress.Add"/>), and the file
/// itself once this is closed. Reading stops in the middle of it once the work is cancelled.
/// </summary>
internal sealed class CountingReadStream(Stream inner, WorkProgress work) : Stream
{
    private bool _isClosed;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        work.ThrowIfCancelled();
        int read = inner.Read(buffer);
        work.Add(bytes: read);
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        work.ThrowIfCancelled();
        int read = await inner.ReadAsync(buffer, cancellationToken);
        work.Add(bytes: read);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_isClosed)
        {
            _isClosed = true;
            work.Add(files: 1);
            inner.Dispose();
        }
        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        if (!_isClosed)
        {
            _isClosed = true;
            work.Add(files: 1);
            await inner.DisposeAsync();
        }
        await base.DisposeAsync();
    }
}
