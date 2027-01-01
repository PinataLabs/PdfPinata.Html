using AwesomeAssertions;
using AwesomeAssertions.Execution;
using PdfPinata.Html.SmokeTests;
using PdfPinata.Html.Tests.Support;

// Check <pdf>            checks the sample document that a program wrote.
// Check <pdf> <wwwroot>  first has the published Blazor app in that folder write it, in a headless browser.
var file = args[0];
if (args.Length > 1)
    await BlazorApp.DownloadAsync(args[1], file);

const int Dpi = 108;
var pdf = File.ReadAllBytes(file);
var text = Pdfium.Text(pdf);
var fonts = PdfFonts.In(pdf);
var images = SavedPdf.Images(pdf);
var pages = Pdfium.Render(pdf, Dpi);
// This program is an ordinary build, so its own pages show what trimming or compiling took away.
var ordinaryPages = Pdfium.Render(await SampleDocument.RenderAsync(), Dpi);

Console.WriteLine($"{file}: {pdf.Length:N0} bytes, {pages.Count} pages, fonts {string.Join(" and ", fonts)}, images {string.Join(" and ", images)}");

using (new AssertionScope())
{
    text.Should().HaveCount(2);
    text[0].Should().ContainAll("Page 1 of 2", "Smoke test", "Set in the web font.", "Pinata", "12.50", "Sweets", "3.75");
    text[^1].Should().ContainAll("Page 2 of 2", "The second page.");

    fonts.Should().Equal("Liberation Sans", "Source Code Pro");
    images.Should().HaveCount(2).And.Contain((128, 128), "the second page has a PNG of this size, and the blur is the other image");

    foreach (var (part, page, colour) in new (string, int, (byte, byte, byte))[]
    {
        ("the start of the gradient", 0, (0xcc, 0, 0)), ("the end of the gradient", 0, (0, 0, 0xcc)),
        ("the blurred box", 0, (0, 0x80, 0)), ("the SVG circle", 1, (0xff, 0xaa, 0)),
    })
        pages[page].BoundsOf(colour).Should().NotBeNull($"page {page + 1} shows {part}");

    pages.Should().HaveSameCount(ordinaryPages);
    foreach (var (page, ordinary) in pages.Zip(ordinaryPages))
        page.PercentDifferentFrom(ordinary).Should().BeLessThan(0.01, "an ordinary build draws the same page");
}

Console.WriteLine("The document is as expected.");
