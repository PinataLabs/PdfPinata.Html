using System.Globalization;
using PdfPinata.Drawing;
using PdfPinata.Pdf;
using PeachPDF;

namespace PdfPinata.Html.Tests.Support;

internal static class Renderers
{
    private const double A4Width = 595.28, A4Height = 841.89;
    private const int Margin = 40;

    public static string PageRule { get; } = string.Create(CultureInfo.InvariantCulture, $"@page{{size:{A4Width}pt {A4Height}pt;margin:{Margin}pt}}");

    public static IReadOnlyList<byte[]> Fonts { get; } = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fonts"))
        .Where(file => !Path.GetFileName(file).StartsWith("Vertical", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal).Select(File.ReadAllBytes).ToArray();

    public static HtmlRenderOptions Options(Func<Uri, HtmlResource>? loader = null)
    {
        var options = new HtmlRenderOptions
        {
            PageSize = new XSize(A4Width, A4Height), Margins = new HtmlPageMargins(Margin),
            // Every test runs at once, so on a small machine a call can wait long for its turn.
            TimeLimit = TimeSpan.FromMinutes(10),
            ResourceLoader = loader is null ? null : (address, _) => ValueTask.FromResult(loader(address)),
        };
        foreach (var font in Fonts)
            options.Fonts.Add(font);
        return options;
    }

    public static HtmlDocumentRenderer Renderer { get; } = new(Options());

    public static IReadOnlyList<string[]> Words(byte[] pdf) => Pdfium.Text(pdf).Select(Words).ToArray();

    public static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    public static string Document(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Documents", name + ".html"));

    public static async Task<byte[]> RenderAsync(string html, HtmlDocumentRenderer? renderer = null)
    {
        var document = new PdfDocument();
        await (renderer ?? Renderer).RenderAsync(html, document);
        return Save(document);
    }

    public static byte[] Save(PdfDocument document)
    {
        using var file = new MemoryStream();
        document.Save(file);
        return file.ToArray();
    }

    public static async Task<byte[]> RenderWithPeachPdfAsync(string html)
    {
        var generator = new PdfGenerator();
        foreach (var font in Fonts)
            await generator.AddFontFromStream(new MemoryStream(font));
        var config = new PdfGenerateConfig
        {
            ManualPageWidth = A4Width, ManualPageHeight = A4Height,
            MarginTop = Margin, MarginRight = Margin, MarginBottom = Margin, MarginLeft = Margin,
        };
        var pdf = await generator.GeneratePdf(html, config);
        using var file = new MemoryStream();
        await pdf.SaveAsync(file);
        return file.ToArray();
    }
}
