namespace MusselDiagram.Internal;

using Microsoft.JSInterop;

internal sealed class ExternalFileStream(long length, Func<CancellationToken, Task<IJSStreamReference>> read, CancellationToken lifetime) : Stream
{
    private IJSStreamReference? reference;

    private Stream? stream;

    private long position;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => length;

    public override long Position
    {
        get => position;
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The file can be read only asynchronously.");

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (position >= length)
        {
            return 0;
        }

        stream ??= await OpenAsync().ConfigureAwait(false);
        var count = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        position += count;
        return count;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stream?.Dispose();
            _ = ScriptCalls.ReleaseStreamAsync(reference);
            reference = null;
        }

        base.Dispose(disposing);
    }

    private async Task<Stream> OpenAsync()
    {
        reference = await read(lifetime).ConfigureAwait(false);
        return await reference.OpenReadStreamAsync(length, lifetime).ConfigureAwait(false);
    }
}
