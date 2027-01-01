namespace PdfPinata.Html;

/// <summary>
/// Gives an <see cref="HtmlDocumentRenderer"/> what the HTML refers to: an image, a style sheet, a font, or the HTML of a frame.
/// </summary>
/// <remarks>
/// The address comes from the HTML. Where the HTML comes from people you do not trust, allow the
/// addresses you know and refuse every other one: an address can name a file, or a machine only your
/// network can reach. Calls that run at the same time call the loader at the same time. A call asks
/// for each address once. An exception from the loader stops the call, and reaches its caller.
/// </remarks>
/// <param name="address">
/// The absolute address. A relative one in the HTML is resolved against its <c>base</c> element and
/// <see cref="HtmlRenderOptions.BaseAddress"/>.
/// </param>
/// <param name="cancellationToken">Cancelled when the call is cancelled or passes its time limit.</param>
/// <returns>The resource, <see cref="HtmlResource.Refused"/> or <see cref="HtmlResource.Missing"/>.</returns>
public delegate ValueTask<HtmlResource> HtmlResourceLoader(Uri address, CancellationToken cancellationToken);

/// <summary>What an <see cref="HtmlResourceLoader"/> answers.</summary>
public sealed class HtmlResource
{
    private HtmlResource()
    {
    }

    /// <summary>Makes the answer that the resource is there.</summary>
    /// <param name="content">The bytes of the whole file. They are copied.</param>
    /// <param name="contentType">
    /// The media type, as a web server gives it. The HTML can use a style sheet only as
    /// <c>text/css</c>, and an SVG image only as <c>image/svg+xml</c>. Where this is
    /// <see langword="null"/>, an address that ends in <c>.css</c> or <c>.svg</c> is taken as one of those.
    /// </param>
    public HtmlResource(ReadOnlyMemory<byte> content, string? contentType = null)
    {
        Content = content.ToArray();
        ContentType = contentType;
    }

    /// <summary>The answer that the HTML may not have the resource.</summary>
    public static HtmlResource Refused { get; } = new();

    /// <summary>The answer that there is no such resource.</summary>
    public static HtmlResource Missing { get; } = new();

    internal byte[]? Content { get; }

    internal string? ContentType { get; }
}
