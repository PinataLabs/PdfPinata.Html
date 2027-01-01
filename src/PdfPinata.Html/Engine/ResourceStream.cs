namespace PdfPinata.Html.Engine;

/// <summary>
/// A resource as the engine reads it. The engine does not say what it asks for a resource for, but
/// only what it takes as text does it read piece by piece and asynchronously: a style sheet, and the
/// page of a frame. It copies an image or a font as a whole, and reads an SVG image synchronously.
/// </summary>
/// <param name="content">The bytes of the resource.</param>
/// <param name="page">Makes the HTML, in UTF-8, that a frame shows for the resource.</param>
internal sealed class ResourceStream(byte[] content, Func<byte[]> page) : MemoryStream(content, 0, content.Length, writable: false, publiclyVisible: true)
{
    private readonly byte[] _content = content;
    private MemoryStream? _page;

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        (_page ??= new MemoryStream(page())).ReadAsync(buffer, cancellationToken);

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    // That of the base class would read this stream asynchronously.
    public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) =>
        destination.WriteAsync(_content, cancellationToken).AsTask();
}
