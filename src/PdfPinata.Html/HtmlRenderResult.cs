namespace PdfPinata.Html;

/// <summary>What <see cref="HtmlDocumentRenderer.RenderAsync"/> did.</summary>
public sealed class HtmlRenderResult
{
    internal HtmlRenderResult(int pageCount, IReadOnlyList<string> missingFontFamilies, IReadOnlyList<string> refusedResources,
        IReadOnlyList<string> missingResources)
    {
        RefusedResources = refusedResources;
        MissingResources = missingResources;
        PageCount = pageCount;
        MissingFontFamilies = missingFontFamilies;
    }

    /// <summary>The number of pages added to the end of the document.</summary>
    public int PageCount { get; }

    /// <summary>
    /// The font families the HTML named for its text and that were not there, each once. The text
    /// took the next family of its list, or <see cref="HtmlRenderOptions.FallbackFamily"/>. A
    /// generic family such as <c>sans-serif</c> is not listed, and a family that only an SVG drawing names
    /// may not be.
    /// </summary>
    /// <remarks>
    /// For page headers and footers, the list is made from the <c>style</c> elements of the HTML. It
    /// leaves out a family that only an imported or linked style sheet, or a <c>var()</c>, gives them,
    /// and can hold one of an <c>@page</c> rule that no page uses.
    /// </remarks>
    public IReadOnlyList<string> MissingFontFamilies { get; }

    /// <summary>
    /// The addresses the HTML refers to and may not have, each once: those the loader refused, or,
    /// with no <see cref="HtmlRenderOptions.ResourceLoader"/>, all that are not <c>data:</c> URIs.
    /// A relative address with nothing to resolve it against is listed by its path. An address
    /// longer than 200 characters is cut off there. What an SVG drawing names is not listed where the
    /// drawing is used as an image, because it is never loaded.
    /// </summary>
    public IReadOnlyList<string> RefusedResources { get; }

    /// <summary>
    /// The addresses, as in <see cref="RefusedResources"/>, of what was not there: those the loader
    /// did not have, a relative address where there is a loader and no
    /// <see cref="HtmlRenderOptions.BaseAddress"/>, an image that cannot be decoded, and what a frame
    /// names that is neither a page nor an image. An image in a <c>data:</c> URI of an SVG drawing has
    /// no address, and is listed as such. A font that cannot be read is seen in
    /// <see cref="MissingFontFamilies"/>.
    /// </summary>
    public IReadOnlyList<string> MissingResources { get; }
}
