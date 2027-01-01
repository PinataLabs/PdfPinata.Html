using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using PdfPinata.Drawing;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using PeachBrackets;
using PeachDrawing;
using PeachDrawing.Core;
using PdfDictionary = PdfPinata.Pdf.PdfDictionary;

namespace PdfPinata.Html.Wpt;

/// <summary>Pictures of the pages of a file, and whether a box stands on them for a character no font has.</summary>
internal sealed record Drawing(IReadOnlyList<PageImage> Pages, bool MissesGlyph = false);

/// <summary>Draws a file of the checkout, one pixel for each CSS pixel.</summary>
internal interface IPageRenderer
{
    Task<Drawing> RenderAsync(string path, bool print);
}

/// <summary>The two sizes the web-platform-tests give a page, in points.</summary>
internal static class PageSizes
{
    public const double CssPixel = 0.75;
    public static readonly XSize Window = new(800 * CssPixel, 600 * CssPixel);
    public static readonly XSize Print = new(5 * 72, 3 * 72);
    public const double PrintMargin = 36;
}

internal static class RunFonts
{
    public static IReadOnlyList<byte[]> Liberation { get; } = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fonts"))
        .Order(StringComparer.Ordinal).Select(File.ReadAllBytes).ToArray();

    public static byte[] Ahem(Checkout checkout) =>
        checkout.Read("fonts/Ahem.ttf") ?? throw new StoppedException("The checkout has no fonts/Ahem.ttf, which the tests measure with.");
}

/// <summary>Takes one pixel for each CSS pixel out of a picture drawn finer.</summary>
internal static class CssPixels
{
    public const int Finer = 3;

    public static PageImage Sample(PageImage page)
    {
        var (width, height) = (Math.Max(1, page.Width / Finer), Math.Max(1, page.Height / Finer));
        var rgb = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                page.Rgb.AsSpan(((y * Finer + Finer / 2) * page.Width + x * Finer + Finer / 2) * 3, 3).CopyTo(rgb.AsSpan((y * width + x) * 3));
        return new PageImage(width, height, rgb);
    }
}

/// <summary>The PDF that the package writes, drawn by PDFium.</summary>
internal sealed partial class PinataRenderer(Checkout checkout) : IPageRenderer
{
    private readonly TestPages _pages = new(checkout);
    private readonly byte[] _ahem = RunFonts.Ahem(checkout);

    // A renderer reads its fonts when it is made, and the tests of a folder come one after another.
    private readonly Dictionary<(string Folder, bool Print), HtmlDocumentRenderer> _renderers = [];

    public async Task<Drawing> RenderAsync(string path, bool print)
    {
        var folder = Checkout.FolderOf(path);
        if (!_renderers.TryGetValue((folder, print), out var renderer))
            _renderers[(folder, print)] = renderer = Renderer(folder, print);
        var document = new PdfDocument();
        await renderer.RenderAsync(_pages.Html(path), document);
        using var file = new MemoryStream();
        document.Save(file);
        var pages = Pdfium.Render(file.ToArray(), dpi: 96 * CssPixels.Finer, print ? int.MaxValue : 1).Select(CssPixels.Sample).ToArray();
        return new Drawing(pages, MissesGlyph(document));
    }

    // Glyph 0 stands for a character the font does not have, and a font lists the glyphs that were drawn with it.
    private static bool MissesGlyph(PdfDocument document) => document.Internals.GetAllObjects().OfType<PdfDictionary>()
        .Where(font => font.Elements.GetName("/Subtype") == "/Type0")
        .Any(font => GlyphZero().IsMatch(Encoding.Latin1.GetString(font.Elements.GetDictionary("/ToUnicode")?.Stream.UnfilteredValue ?? [])));

    [GeneratedRegex(@"<(?:[0-9A-F]{4})*?0000(?:[0-9A-F]{4})*>")]
    private static partial Regex GlyphZero();

    private HtmlDocumentRenderer Renderer(string folder, bool print)
    {
        var options = new HtmlRenderOptions
        {
            PageSize = print ? PageSizes.Print : PageSizes.Window,
            Margins = new HtmlPageMargins(XUnit.FromPoint(print ? PageSizes.PrintMargin : 0)),
            EffectResolution = 96,
            ResourceLoader = _pages.LoadAsync,
            BaseAddress = Checkout.AddressOf(folder + "/"),
            // The pool ends a test that takes too long. With a limit here, every page would be drawn twice.
            TimeLimit = Timeout.InfiniteTimeSpan,
        };
        foreach (var font in RunFonts.Liberation)
            options.Fonts.Add(font);
        options.Fonts.Add(_ahem);
        return new HtmlDocumentRenderer(options);
    }
}

/// <summary>
/// The engine's own pictures. Its own runner of these tests rounds boxes and borders to whole CSS
/// pixels, and so does this. The fonts are those the package is given, so that a font does not
/// make the difference: its runner has Liberation Serif and Mono too, and gives a print page no margin.
/// </summary>
internal sealed class EngineRenderer(Checkout checkout, bool asPrint) : IPageRenderer
{
    private readonly TestPages _pages = new(checkout);

    public async Task<Drawing> RenderAsync(string path, bool print)
    {
        var context = new RasterRenderContext { PixelsPerPoint = asPrint ? 1 : 96.0 / 72, DocumentAddress = Checkout.AddressOf(path), ResourceLoader = LoadAsync };
        foreach (var family in (string[])["Liberation Sans", "Liberation Serif", "Liberation Mono", "Arial", "Helvetica", "Times New Roman", "Times", "Courier New", "Courier"])
            foreach (var font in RunFonts.Liberation)
                await context.AddFont(new MemoryStream(font), family);
        await context.AddFont(new MemoryStream(RunFonts.Ahem(checkout)), "Ahem");
        foreach (var generic in (string[])["serif", "sans-serif", "monospace", "ui-serif", "ui-sans-serif", "ui-monospace"])
            context.AddFontFamilyMapping(generic, "Liberation Sans");

        var paged = print || asPrint;
        var size = print ? PageSizes.Print : PageSizes.Window;
        var options = new HtmlDocumentOptions
        {
            MediaType = paged ? MediaType.Print : MediaType.Screen,
            PageWidthPoints = size.Width,
            ViewportHeightPoints = paged ? null : size.Height,
            SnapBoxDecorationsToCssPixels = !asPrint,
            SnapBorderWidthsToCssPixels = !asPrint,
            Syntax = !asPrint && Path.GetExtension(path) is ".xht" or ".xhtml" ? DocumentSyntax.Xml : DocumentSyntax.Html,
        };
        options.SetMargins(print ? PageSizes.PrintMargin : 0);
        if (paged)
            options.PageHeightPoints = size.Height;

        var source = asPrint ? _pages.Html(path) : checkout.ReadText(path)!;
        using var document = await HtmlDocument.LoadAsync(source, context, options);
        using (var measuring = context.CreateCanvas(1, 1))
            await document.LayoutAsync(measuring);
        if (!paged)
            document.SetViewport(document.Viewport);

        var pages = new List<PageImage>();
        foreach (var page in document.Pages)
        {
            var (width, height) = paged
                ? (Math.Max(1, (int)Math.Round(page.WidthPoints / PageSizes.CssPixel)), Math.Max(1, (int)Math.Round(page.HeightPoints / PageSizes.CssPixel)))
                : (800, 600);
            var finer = asPrint ? CssPixels.Finer : 1;
            (width, height) = (width * finer, height * finer);
            using var canvas = context.CreateCanvas(width, height);
            canvas.DrawRectangle(canvas.GetSolidBrush(PaintColor.FromArgb(255, 255, 255, 255)), 0, 0, width, height);
            if (asPrint)
                canvas.PushTransform(Matrix3x2.CreateScale(4));
            await document.PaintPageAsync(page.Index, canvas);
            var pixels = canvas.ToPixelBuffer().PremultipliedRgba.Span;
            var rgb = new byte[width * height * 3];
            for (var i = 0; i < width * height; i++)
                pixels.Slice(i * 4, 3).CopyTo(rgb.AsSpan(i * 3));
            pages.Add(asPrint ? CssPixels.Sample(new PageImage(width, height, rgb)) : new PageImage(width, height, rgb));
            if (!print)
                break;
        }
        return new Drawing(pages);
    }

    private async ValueTask<RNetworkResponse?> LoadAsync(Uri address)
    {
        if (address.Scheme == "data")
            return await HostResourceLoader.LoadAsync(address, allowNetwork: false, allowLocalFiles: false);
        if (Checkout.PathOf(address) is not { } path || _pages.File(path, pagesAsHtml: asPrint) is not var (content, type))
            return null;
        return new RNetworkResponse(new MemoryStream(content), new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase) { ["Content-Type"] = [type] });
    }
}
