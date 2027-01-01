namespace PdfPinata.Html;

/// <summary>What <see cref="HtmlDocumentRenderer.RenderAsync"/> did.</summary>
public sealed class HtmlRenderResult
{
    internal HtmlRenderResult(int pageCount) => PageCount = pageCount;

    /// <summary>The number of pages added to the end of the document.</summary>
    public int PageCount { get; }
}
