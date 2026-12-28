namespace MusselDiagram.Internal;

using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

internal sealed class ExternalFile(string name, long size, string contentType, DateTimeOffset lastModified, Func<CancellationToken, Task<IJSStreamReference>> read) : IBrowserFile
{
    public string Name => name;

    public DateTimeOffset LastModified => lastModified;

    public long Size => size;

    public string ContentType => contentType;

    public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) =>
        size <= maxAllowedSize
            ? new ExternalFileStream(size, read, cancellationToken)
            : throw new IOException($"The file '{name}' of {size} bytes is larger than the maximum of {maxAllowedSize} bytes.");
}
