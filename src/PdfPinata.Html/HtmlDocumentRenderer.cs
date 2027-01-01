using PdfPinata.Drawing;
using PdfPinata.Html.Engine;
using PdfPinata.Pdf;
using PeachBrackets;
using PeachPDF;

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
/// network. The fonts of the machine are used only where
/// <see cref="HtmlRenderOptions.UseSystemFonts"/> asks for them.
/// </para>
/// </remarks>
public sealed class HtmlDocumentRenderer
{
    private readonly FontLibrary _fonts;
    private readonly XSize _pageSize;
    private readonly HtmlPageMargins _margins;
    private readonly double _effectResolution;

    /// <summary>Makes a renderer.</summary>
    /// <param name="options">The page and fonts to render with, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentException">
    /// The page size or the effect resolution is not positive, a margin is negative, the fallback
    /// family is blank, or a font is not a font file that can be read. The message says which.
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
        _effectResolution = options.EffectResolution;
        if (!(_effectResolution > 0 && double.IsFinite(_effectResolution)))
            throw new ArgumentException("The effect resolution has to be positive.", nameof(options));
        if (options.FallbackFamily is { } fallback && string.IsNullOrWhiteSpace(fallback))
            throw new ArgumentException("The fallback family cannot be blank.", nameof(options));
        _fonts = FontLibrary.Read(options.Fonts, options.UseSystemFonts, options.FallbackFamily);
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
    /// Cancels the call. It is looked at between the steps of the work and before each page is drawn,
    /// so a step that has begun runs to its end.
    /// </param>
    /// <remarks>
    /// A call that fails or is cancelled takes out the pages it added, so the document has the pages
    /// it had before.
    /// </remarks>
    /// <returns>How many pages were added, and which font families were missing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> or <paramref name="document"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The call was cancelled.</exception>
    /// <exception cref="InvalidOperationException">
    /// The HTML cannot be rendered. The message says why: for example, there is no font at all, which
    /// fails even where the HTML has no text, some text needs a font of the machine that cannot be embedded, or the elements are nested
    /// too deeply.
    /// </exception>
    public async Task<HtmlRenderResult> RenderAsync(string html, PdfDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            return await AddPagesAsync(html, document, cancellationToken).ConfigureAwait(false);
        }
        catch (HtmlRenderException e)
        {
            // The engine wraps what went wrong once for each box around it, in a type no caller should see.
            Exception cause = e;
            while (cause is HtmlRenderException { InnerException: { } inner })
                cause = inner;
            throw new InvalidOperationException($"The HTML cannot be rendered. {cause.Message}", cause);
        }
    }

    private async Task<HtmlRenderResult> AddPagesAsync(string html, PdfDocument document, CancellationToken cancellationToken)
    {
        var context = await PdfRenderContext.CreateAsync(_fonts, html).ConfigureAwait(false);
        context.RasterizationDpi = _effectResolution;
        using var layout = await HtmlDocument.LoadAsync(html, context, new HtmlDocumentOptions
        {
            PageWidthPoints = _pageSize.Width,
            PageHeightPoints = _pageSize.Height,
            MarginTopPoints = _margins.Top.Point,
            MarginRightPoints = _margins.Right.Point,
            MarginBottomPoints = _margins.Bottom.Point,
            MarginLeftPoints = _margins.Left.Point,
            UserStyleSheet = PdfRenderContext.UserStyleSheet,
        }).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        context.CheckFallback();
        context.NoteMarginBoxFamilies();

        using (var measuring = PdfCanvas.ForMeasuring(context))
            await layout.LayoutAsync(measuring).ConfigureAwait(false);

        var added = new List<PdfPage>();
        try
        {
            foreach (var laidOut in layout.Pages)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = document.AddPage();
                added.Add(page);
                page.Width = XUnit.FromPoint(laidOut.WidthPoints);
                page.Height = XUnit.FromPoint(laidOut.HeightPoints);
                using var canvas = new PdfCanvas(context, document, XGraphics.FromPdfPage(page), laidOut.WidthPoints, laidOut.HeightPoints);
                await layout.PaintPageAsync(laidOut.Index, canvas).ConfigureAwait(false);
            }
        }
        catch
        {
            foreach (var page in added)
                document.Pages.Remove(page);
            throw;
        }
        return new HtmlRenderResult(added.Count, context.MissingFamilies);
    }
}
