using PdfPinata.Html.Tests.Support;

namespace PdfPinata.Html.BrowserComparison;

/// <summary>
/// The pages of one document from the browser, from the package and from PeachPDF. PeachPDF has the
/// same layout engine as the package and another writer, so a difference from the browser that both
/// have comes from the engine, and one that only the package has comes from the package.
/// </summary>
internal sealed record Comparison(string Name, Rendering Browser, Rendering Package, Rendering Peach)
{
    private const int Gap = 12;
    private static readonly (byte, byte, byte) Missing = (150, 150, 150);

    public static async Task<Comparison> RunAsync(Browser browser, string name, string html) => new(name,
        Rendering.Read(await browser.PrintAsync(html)),
        Rendering.Read(await Renderers.RenderAsync(html)),
        Rendering.Read(await Renderers.RenderWithPeachPdfAsync(html)));

    public IReadOnlyList<PageDifference> Pages() => Enumerable.Range(0, Math.Min(Browser.Pages.Count, Package.Pages.Count))
        .Select(index => new PageDifference(
            Percent(Browser.Pages[index], Package.Pages[index]),
            index < Peach.Pages.Count ? Percent(Browser.Pages[index], Peach.Pages[index]) : null,
            Without(Browser.Words[index], Package.Words[index]),
            Without(Package.Words[index], Browser.Words[index])))
        .ToArray();

    /// <summary>One picture for each page: the browser, the package, PeachPDF, and in red where the first two differ.</summary>
    public void WriteImages(string folder)
    {
        var count = Math.Max(Browser.Pages.Count, Package.Pages.Count);
        for (var index = 0; index < count; index++)
        {
            var (browser, package) = (Browser.Pages.ElementAtOrDefault(index), Package.Pages.ElementAtOrDefault(index));
            var panels = new List<PageImage?> { browser, package, Peach.Pages.ElementAtOrDefault(index) };
            if (browser is not null && package is not null)
                panels.Add(Marked(browser, package));
            Png.Write(ImagePath(index + 1), SideBySide(panels));
        }

        // An earlier run can have left images of pages that are no longer there.
        for (var page = count + 1; File.Exists(ImagePath(page)); page++)
            File.Delete(ImagePath(page));

        string ImagePath(int page) => Path.Combine(folder, $"{Name}-{page}.png");
    }

    private static double Percent(PageImage one, PageImage other)
    {
        var (width, height) = (Math.Max(one.Width, other.Width), Math.Max(one.Height, other.Height));
        return Canvas(one, width, height).PercentDifferentFrom(Canvas(other, width, height));
    }

    private static string[] Without(string[] words, string[] others)
    {
        var left = others.ToList();
        return words.Where(word => !left.Remove(word)).ToArray();
    }

    /// <summary>The browser rounds a page size to a whole CSS pixel, so its page can be a pixel smaller than the package's.</summary>
    private static PageImage Canvas(PageImage image, int width, int height)
    {
        var canvas = Blank(width, height, (255, 255, 255));
        Draw(image, canvas, 0);
        return canvas;
    }

    private static PageImage Marked(PageImage one, PageImage other)
    {
        var (width, height) = (Math.Max(one.Width, other.Width), Math.Max(one.Height, other.Height));
        var (first, second) = (Canvas(one, width, height), Canvas(other, width, height));
        for (var i = 0; i < first.Rgb.Length; i += 3)
        {
            var differs = PageImage.Differs(first.Rgb.AsSpan(i, 3), second.Rgb.AsSpan(i, 3));
            var faint = (byte)(200 + second.Rgb[i + 1] * 55 / 255);
            (first.Rgb[i], first.Rgb[i + 1], first.Rgb[i + 2]) = differs ? ((byte)220, (byte)0, (byte)0) : (faint, faint, faint);
        }
        return first;
    }

    private static PageImage SideBySide(IReadOnlyList<PageImage?> panels)
    {
        var (width, height) = (panels.Max(panel => panel?.Width ?? 0), panels.Max(panel => panel?.Height ?? 0));
        var sheet = Blank(panels.Count * (width + Gap) - Gap, height, Missing);
        for (var index = 0; index < panels.Count; index++)
            if (panels[index] is { } panel)
                Draw(panel, sheet, index * (width + Gap));
        return sheet;
    }

    private static PageImage Blank(int width, int height, (byte R, byte G, byte B) colour)
    {
        var rgb = new byte[width * height * 3];
        for (var i = 0; i < rgb.Length; i += 3)
            (rgb[i], rgb[i + 1], rgb[i + 2]) = colour;
        return new PageImage(width, height, rgb);
    }

    private static void Draw(PageImage image, PageImage target, int left)
    {
        for (var y = 0; y < image.Height; y++)
            image.Rgb.AsSpan(y * image.Width * 3, image.Width * 3).CopyTo(target.Rgb.AsSpan((y * target.Width + left) * 3));
    }
}

/// <summary>A page of both. The words are those that one has and the other does not.</summary>
internal sealed record PageDifference(double Percent, double? PeachPercent, string[] OnlyInBrowser, string[] OnlyInPackage);

internal sealed record Rendering(byte[] Pdf, IReadOnlyList<PageImage> Pages, IReadOnlyList<string[]> Words, IReadOnlyList<string> Fonts)
{
    private const int Dpi = 108;

    public static Rendering Read(byte[] pdf) => new(pdf, Pdfium.Render(pdf, Dpi), Renderers.Words(pdf), SavedPdf.Fonts(pdf));
}
