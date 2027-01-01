using System.Text;
using AwesomeAssertions;
using PdfPinata.Drawing;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class ExistingDocumentTests
{
    private const string TwoPages = """
        <style>body { font: 12pt 'Liberation Sans'; margin: 0 } p { margin: 0 }</style>
        <p>first added</p><p style="break-before: page">second added</p>
        """;

    [Test]
    public async Task Pages_are_added_after_the_pages_a_document_already_has()
    {
        var document = new PdfDocument();
        var cover = document.AddPage();
        cover.Width = XUnit.FromPoint(200);
        cover.Height = XUnit.FromPoint(300);
        using (var graphics = XGraphics.FromPdfPage(cover))
            graphics.DrawString("cover", new XFont(XFontFace.FromBytes(Renderers.Fonts[0]), 12), XBrushes.Black, new XPoint(20, 40));

        var result = await Renderers.Renderer.RenderAsync(TwoPages, document);

        result.PageCount.Should().Be(2);
        document.PageCount.Should().Be(3);
        document.Pages[0].Should().BeSameAs(cover);
        (cover.Width.Point, cover.Height.Point).Should().Be((200, 300));
        Renderers.Words(Renderers.Save(document)).Should().BeEquivalentTo(
            new[] { new[] { "cover" }, ["first", "added"], ["second", "added"] }, options => options.WithStrictOrdering());
    }

    /// <summary>A document that is rendered into twice holds each font once, not once for each call.</summary>
    [Test]
    public async Task Two_calls_into_one_document_embed_a_font_once()
    {
        var once = new PdfDocument();
        await Renderers.Renderer.RenderAsync(TwoPages, once);
        var twice = new PdfDocument();
        await Renderers.Renderer.RenderAsync(TwoPages, twice);
        await Renderers.Renderer.RenderAsync(TwoPages, twice);

        twice.PageCount.Should().Be(4);
        FontPrograms(twice).Should().Be(FontPrograms(once)).And.BePositive();
    }

    private static int FontPrograms(PdfDocument document)
    {
        var file = Encoding.Latin1.GetString(Renderers.Save(document));
        var count = 0;
        for (var at = file.IndexOf("/FontFile", StringComparison.Ordinal); at >= 0; at = file.IndexOf("/FontFile", at + 1, StringComparison.Ordinal))
            count++;
        return count;
    }
}
