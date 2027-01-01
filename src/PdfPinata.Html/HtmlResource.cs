namespace PdfPinata.Html;

/// <summary>
/// Gives an <see cref="HtmlDocumentRenderer"/> what the HTML refers to: an image, a style sheet, a font, or the HTML of a frame.
/// </summary>
/// <remarks>
/// The address comes from the HTML. Where the HTML comes from people you do not trust, allow the
/// addresses you know and refuse every other one: an address can name a file, or a machine only your
/// network can reach. Calls that run at the same time call the loader at the same time. A call asks
/// for each address once. An exception from the loader stops the call, and reaches its caller.
/// It is not asked for what an SVG drawing names where the drawing is used as an image, as in an
/// <c>img</c> or a background, because a browser does not load that.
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
    /// The media type, as a web server gives it. The content is a style sheet where this is
    /// <c>text/css</c>, or where this is <see langword="null"/> and the address ends in <c>.css</c>.
    /// It is an SVG image where this is <c>image/svg+xml</c>, or where the address ends in <c>.svg</c>.
    /// Any other type matters only to a frame, which stays empty where the type names a font, a film or another file that is not text.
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
