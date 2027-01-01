using PdfPinata.Drawing;
using PdfPinata.Html.Engine;
using PdfPinata.Pdf;
using PeachBrackets;

namespace PdfPinata.Html;

/// <summary>
/// Renders HTML, laid out for print, as pages of a <see cref="PdfDocument"/>.
/// </summary>
/// <remarks>
/// <para>
/// Make one renderer and keep it. Its fonts are read once, when it is made, and it can render any
/// number of documents, from several threads at once.
/// </para>
/// <para>
/// The HTML can use what it carries in <c>data:</c> URIs. Nothing is read from a file or from the
/// network.
/// </para>
/// </remarks>
public sealed class HtmlDocumentRenderer
{
    private readonly FontLibrary _fonts;
    private readonly XSize _pageSize;
    private readonly HtmlPageMargins _margins;

    /// <summary>Makes a renderer.</summary>
    /// <param name="options">The page and fonts to render with, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentException">
    /// The page size is not positive, a margin is negative, or a font is not a font file that can be
    /// read. The message says which.
    /// </exception>
    public HtmlDocumentRenderer(HtmlRenderOptions? options = null)
    {
        options ??= new HtmlRenderOptions();
        _pageSize = options.PageSize;
        _margins = options.Margins;
        if (!(_pageSize.Width > 0 && _pageSize.Height > 0 && double.IsFinite(_pageSize.Width) && double.IsFinite(_pageSize.Height)))
            throw new ArgumentException("The page size has to be positive.", nameof(options));
        if (new[] { _margins.Top, _margins.Right, _margins.Bottom, _margins.Left }.Any(margin => !(margin.Point >= 0 && double.IsFinite(margin.Point))))
            throw new ArgumentException("A page margin cannot be negative.", nameof(options));
        _fonts = FontLibrary.Read(options.Fonts);
    }

    /// <summary>
    /// Lays the HTML out as pages and adds them to the end of a document.
    /// </summary>
    /// <param name="html">The HTML document.</param>
    /// <param name="document">
    /// The document to add the pages to. It may already have pages, and is not saved. Do not use it
    /// from another thread until the call completes.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the call before it adds a page. Once the first page is added the call runs to its
    /// end, so a cancelled call leaves the document as it was.
    /// </param>
    /// <returns>How many pages were added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> or <paramref name="document"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The call was cancelled.</exception>
    /// <exception cref="InvalidOperationException">
    /// Some text needs a font of the machine whose program cannot be read, so it cannot be embedded.
    /// The pages added before the text was reached stay in the document.
    /// </exception>
    public async Task<HtmlRenderResult> RenderAsync(string html, PdfDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();

        var context = await PdfRenderContext.CreateAsync(_fonts).ConfigureAwait(false);
        using var layout = await HtmlDocument.LoadAsync(html, context, new HtmlDocumentOptions
        {
            PageWidthPoints = _pageSize.Width,
            PageHeightPoints = _pageSize.Height,
            MarginTopPoints = _margins.Top.Point,
            MarginRightPoints = _margins.Right.Point,
            MarginBottomPoints = _margins.Bottom.Point,
            MarginLeftPoints = _margins.Left.Point,
        }).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        using (var measuring = PdfCanvas.ForMeasuring(context))
            await layout.LayoutAsync(measuring).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        foreach (var laidOut in layout.Pages)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromPoint(laidOut.WidthPoints);
            page.Height = XUnit.FromPoint(laidOut.HeightPoints);
            using var canvas = new PdfCanvas(context, XGraphics.FromPdfPage(page), laidOut.WidthPoints, laidOut.HeightPoints);
            await layout.PaintPageAsync(laidOut.Index, canvas).ConfigureAwait(false);
        }
        return new HtmlRenderResult(layout.Pages.Count);
    }
}
