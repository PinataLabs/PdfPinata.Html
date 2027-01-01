namespace PdfPinata.Html;

/// <summary>What <see cref="HtmlDocumentRenderer.RenderAsync"/> did.</summary>
public sealed class HtmlRenderResult
{
    internal HtmlRenderResult(int pageCount, IReadOnlyList<string> missingFontFamilies)
    {
        PageCount = pageCount;
        MissingFontFamilies = missingFontFamilies;
    }

    /// <summary>The number of pages added to the end of the document.</summary>
    public int PageCount { get; }

    /// <summary>
    /// The font families the HTML named for its text and that were not there, each once. The text
    /// took the next family of its list, or <see cref="HtmlRenderOptions.FallbackFamily"/>. A
    /// generic family such as <c>sans-serif</c> is not listed, and neither is a family that only an SVG
    /// drawing names.
    /// </summary>
    /// <remarks>
    /// For page headers and footers, the list is made from the <c>style</c> elements of the HTML. It
    /// leaves out a family that only an imported or linked style sheet, or a <c>var()</c>, gives them,
    /// and can hold one of an <c>@page</c> rule that no page uses.
    /// </remarks>
    public IReadOnlyList<string> MissingFontFamilies { get; }
}
