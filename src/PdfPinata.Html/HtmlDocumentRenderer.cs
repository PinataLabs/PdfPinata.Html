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
/// network, except through the <see cref="HtmlRenderOptions.ResourceLoader"/> you give. The fonts of the machine are used only where
/// <see cref="HtmlRenderOptions.UseSystemFonts"/> asks for them.
/// </para>
/// </remarks>
public sealed class HtmlDocumentRenderer
{
    private readonly FontLibrary _fonts;
    private readonly XSize _pageSize;
    private readonly HtmlPageMargins _margins;
    private readonly double _effectResolution;
    private readonly ResourceRules _resourceRules;
    private readonly TimeSpan _timeLimit;
    private readonly int _pageLimit;
    private readonly int _leftBehindLimit;

    /// <summary>Makes a renderer.</summary>
    /// <param name="options">The page and fonts to render with, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentException">
    /// The page size, the effect resolution or a limit is not positive, a margin is negative, the
    /// fallback family is blank, the base address is not absolute, or a font is not a font file that
    /// can be read. The message says which.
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
        if (options.BaseAddress is { IsAbsoluteUri: false })
            throw new ArgumentException("The base address has to be absolute.", nameof(options));
        _resourceRules = new ResourceRules(options.ResourceLoader, options.BaseAddress, options.ImagePixelLimit, options.TotalImagePixelLimit);
        _timeLimit = options.TimeLimit;
        _pageLimit = options.PageLimit;
        _leftBehindLimit = options.LeftBehindLimit;
        // A timer takes no more than this, which is 49 days.
        if (_timeLimit != Timeout.InfiniteTimeSpan && (_timeLimit <= TimeSpan.Zero || _timeLimit.TotalMilliseconds >= uint.MaxValue - 1))
            throw new ArgumentException("The time limit has to be positive and less than 49 days, or Timeout.InfiniteTimeSpan.", nameof(options));
        if (_pageLimit <= 0 || _leftBehindLimit <= 0 || options.ImagePixelLimit <= 0 || options.TotalImagePixelLimit <= 0)
            throw new ArgumentException("A limit has to be positive.", nameof(options));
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
    /// Cancels the call, which ends as it does when it passes its time limit.
    /// </param>
    /// <remarks>
    /// <para>
    /// A call that fails or is cancelled takes out the pages it added, so the document has the pages
    /// it had before.
    /// </para>
    /// <para>
    /// A call that succeeds also copies what the HTML says about itself: <c>&lt;title&gt;</c> to the
    /// title, <c>&lt;html lang&gt;</c> to <see cref="PdfDocument.Language"/>, and the <c>author</c>,
    /// <c>subject</c> (or else <c>description</c>) and <c>keywords</c> meta elements to the author,
    /// subject and keywords. It fills in only what is empty in the document, so what you set stays,
    /// and of several HTML documents the first that has a value gives it. Where it gives the title,
    /// it also sets <see cref="PdfViewerPreferences.DisplayDocTitle"/>.
    /// </para>
    /// <para>
    /// The work is done on a thread of its own. A call that is cancelled or passes
    /// <see cref="HtmlRenderOptions.TimeLimit"/> ends at once, but the layout engine cannot be
    /// interrupted: the thread can work on in the background, without the document, until the engine
    /// next asks for something, as it does all through its layout. So that this is safe, the pages are first drawn
    /// where your document cannot be reached. Then they are drawn on your document, and a call that
    /// is stopped meanwhile ends when the engine next asks for something. With
    /// <see cref="Timeout.InfiniteTimeSpan"/> and no token, the pages are drawn once.
    /// </para>
    /// <para>
    /// In a browser there is one thread. The call works on it, draws the pages once, and ends at a
    /// limit only when the engine next asks for something, which can be seconds late. The stack is the
    /// browser's own, and deeply nested HTML can overflow it.
    /// </para>
    /// </remarks>
    /// <returns>How many pages were added, and which fonts and resources the HTML did not get.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> or <paramref name="document"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The call was cancelled.</exception>
    /// <exception cref="HtmlRenderLimitException">
    /// The HTML passed a limit of the options. The exception names it. For <see cref="HtmlRenderOptions.LeftBehindLimit"/>
    /// it was the HTML of earlier calls, and this HTML was not looked at.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The HTML cannot be rendered. The message says why: for example, there is no font at all, which
    /// fails even where the HTML has no text, some text needs a font of the machine that cannot be embedded, the elements are nested
    /// too deeply, or the layout engine fails on the HTML. The inner exception is then that of the engine.
    /// </exception>
    public async Task<HtmlRenderResult> RenderAsync(string html, PdfDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();

        RenderRun.CheckLeftBehind(_leftBehindLimit);
        var run = new RenderRun(_timeLimit, cancellationToken);
        return await run.StartAsync(() => AddPagesAsync(html, document, run)).ConfigureAwait(false);
    }

    private async Task<HtmlRenderResult> AddPagesAsync(string html, PdfDocument document, RenderRun run)
    {
        var nesting = new NestingGuard();
        var resources = new DocumentResources(_resourceRules, nesting, run);
        const string notRendered = "The HTML cannot be rendered.";
        try
        {
            html = nesting.CheckHtml(html, resources.BaseAddress);
            // Now, because the page of a frame is checked by the same guard when it is loaded.
            var page = (nesting.Title, nesting.Description);
            return await AddPagesAsync(html, document, run, resources, page).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // What the engine made of it is not what went wrong.
            resources.ThrowIfFailed();
            if (e is HtmlRenderLimitException || (e is InvalidOperationException && e.Message.StartsWith(notRendered, StringComparison.Ordinal)))
                throw;
            // HTML can make the engine fail with any exception. It wraps some once for each box around, in a type no caller should see.
            var cause = e;
            while (cause is HtmlRenderException { InnerException: { } inner })
                cause = inner;
            throw new InvalidOperationException($"{notRendered} {cause.Message}", cause);
        }
    }

    private async Task<HtmlRenderResult> AddPagesAsync(string html, PdfDocument document, RenderRun run, DocumentResources resources, (string Title, string? Description) page)
    {
        resources.ThrowIfFailed();
        var context = await PdfRenderContext.CreateAsync(_fonts, html, resources).ConfigureAwait(false);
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
            RecordTextRuns = true,
            // On a thread of its own the work may not go on where the nesting was not checked against the stack.
            SynchronousOnly = RenderRun.HasThreads,
        }).ConfigureAwait(false);
        resources.ThrowIfFailed();
        context.CheckFallback();
        context.NoteVariablesOfMarginBoxes();

        using (var measuring = PdfCanvas.ForMeasuring(context))
            await layout.LayoutAsync(measuring).ConfigureAwait(false);
        resources.ThrowIfFailed();
        if (layout.Pages.Count > _pageLimit)
            throw new HtmlRenderLimitException(nameof(HtmlRenderOptions.PageLimit),
                $"The HTML cannot be rendered. Its {layout.Pages.Count} pages pass the PageLimit of {_pageLimit}.");

        context.MaxRasterPixels = Math.Min(context.MaxRasterPixels, resources.LargestPicture);
        var rehearsed = TimeSpan.Zero;
        if (run.CanBeLeftBehind)
        {
            var started = TimeProvider.System.GetTimestamp();
            await DrawPagesAsync(layout, context, resources, new PdfDocument()).ConfigureAwait(false);
            rehearsed = TimeProvider.System.GetElapsedTime(started);
        }
        run.TakeDocument(rehearsed);
        await DrawPagesAsync(layout, context, resources, document).ConfigureAwait(false);
        var result = new HtmlRenderResult(layout.Pages.Count, context.MissingFamilies, context.UnreadableFamilies, context.ColourGlyphs.Undrawn, resources.Refused, resources.Missing);
        // Last, because nothing takes it back: the call can no longer fail or be stopped.
        Describe(document, layout, page);
        return result;
    }

    /// <summary>Gives the document what the HTML says about itself, where the document does not say it yet.</summary>
    private static void Describe(PdfDocument document, HtmlDocument layout, (string Title, string? Description) page)
    {
        var info = document.Info;
        var catalog = document.Internals.Catalog;
        var metadata = layout.Metadata;
        // An opened file can have something else in the place of the preferences, which PdfPinata throws on.
        if (Fill(info, "/Title", page.Title)
            && (!catalog.Elements.ContainsKey("/ViewerPreferences") || catalog.Elements.GetDictionary("/ViewerPreferences") is not null))
            document.ViewerPreferences.DisplayDocTitle = true;
        Fill(info, "/Author", metadata?.Author);
        Fill(info, "/Subject", string.IsNullOrWhiteSpace(metadata?.Subject) ? page.Description : metadata.Subject);
        Fill(info, "/Keywords", metadata?.Keywords);
        Fill(catalog, "/Lang", layout.Language);

        // Not through PdfPinata's own properties, which throw on an entry of an opened file that is no string.
        static bool Fill(PdfDictionary dictionary, string key, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)
                || dictionary.Elements.ContainsKey(key) && !(dictionary.Elements.TryGetString(key, out var old) && old.Length == 0))
                return false;
            dictionary.Elements.SetString(key, value.Trim());
            return true;
        }
    }

    private static async Task DrawPagesAsync(HtmlDocument layout, PdfRenderContext context, DocumentResources resources, PdfDocument document)
    {
        resources.StartDrawing();
        var orders = ReadingOrder.OfPages(layout.TextRuns, layout.Pages.Count);
        context.ColourGlyphs.StartDrawing();
        var added = new List<PdfPage>();
        try
        {
            foreach (var laidOut in layout.Pages)
            {
                resources.ThrowIfFailed();
                // The caller's document tells its caller of a new page, who can then throw anything.
                var surface = resources.NoteFailure(() =>
                {
                    var page = document.AddPage();
                    added.Add(page);
                    page.Width = XUnit.FromPoint(laidOut.WidthPoints);
                    page.Height = XUnit.FromPoint(laidOut.HeightPoints);
                    return XGraphics.FromPdfPage(page);
                });
                using var canvas = new PdfCanvas(context, document, surface, laidOut.WidthPoints, laidOut.HeightPoints, orders[laidOut.Index], ofPage: true);
                await layout.PaintPageAsync(laidOut.Index, canvas).ConfigureAwait(false);
                canvas.Finish();
            }
            resources.ThrowIfFailed();
        }
        catch
        {
            foreach (var page in added)
                document.Pages.Remove(page);
            throw;
        }
    }
}
