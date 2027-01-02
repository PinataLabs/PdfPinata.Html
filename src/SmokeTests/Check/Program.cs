using AwesomeAssertions;
using AwesomeAssertions.Execution;
using PdfPinata.Html.SmokeTests;
using PdfPinata.Html.Tests.Support;

var (file, blazorApp) = args switch
{
    [var checkedFile] => (checkedFile, (string?)null),
    [var downloadedFile, var wwwroot] => (downloadedFile, wwwroot),
    _ => throw new ArgumentException("Usage: Check <pdf> [<wwwroot of the published Blazor app>]"),
};
if (blazorApp is not null)
    await BlazorApp.DownloadAsync(blazorApp, file);

const int Dpi = 108;
var pdf = File.ReadAllBytes(file);
var text = Pdfium.Text(pdf);
var fonts = PdfFonts.In(pdf);
var images = SavedPdf.Images(pdf);
var pages = Pdfium.Render(pdf, Dpi);
var ordinaryPages = Pdfium.Render(await SampleDocument.RenderAsync(), Dpi);

Console.WriteLine($"{file}: {pdf.Length:N0} bytes, {pages.Count} pages, fonts {string.Join(" and ", fonts)}, images {string.Join(" and ", images)}");

using (new AssertionScope())
{
    text.Should().HaveCount(2);
    Pdfium.Meta(pdf, "Title").Should().Be("Smoke test document", "the HTML has this title");
    text[0].Should().ContainAll("Page 1 of 2", "Smoke test", "Set in the web font.", "Pinata", "12.50", "Sweets", "3.75");
    text[^1].Should().ContainAll("Page 2 of 2", "The second page.");

    fonts.Should().Equal("Liberation Sans", "Pinata Colour V1", "Pinata Svg", "Source Code Pro");
    images.Should().HaveCount(5, "they are a PNG, a JPEG, a GIF, a WebP and the blur, whose size the engine chooses");
    images.Should().Contain([(128, 128), (478, 441)], "the PNG and the JPEG have these sizes");
    images.Where(size => size == (8, 8)).Should().HaveCount(2, "the GIF and the WebP have this size");

    foreach (var (part, page, colour) in new (string, int, (byte, byte, byte))[]
    {
        ("the start of the gradient", 0, (0xcc, 0, 0)), ("the end of the gradient", 0, (0, 0, 0xcc)),
        ("the blurred box", 0, (0, 0x80, 0)), ("the SVG circle", 1, (0xff, 0xaa, 0)),
        ("a glyph of the colour font with paints", 1, (0, 0xff, 0)), ("a glyph of the colour font with SVG drawings", 1, (0, 0, 0xff)),
    })
        pages[page].BoundsOf(colour).Should().NotBeNull($"page {page + 1} shows {part}");

    pages.Should().HaveSameCount(ordinaryPages);
    foreach (var (page, ordinary) in pages.Zip(ordinaryPages))
        page.PercentDifferentFrom(ordinary).Should().BeLessThan(0.01, "an ordinary build draws the same page");
}

Console.WriteLine("The document is as expected.");
