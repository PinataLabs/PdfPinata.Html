using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class ConcurrencyTests
{
    private const string Effects = """
        <div style="font: bold 30pt 'Liberation Sans'; background: linear-gradient(#f00, #00f); background-clip: text; color: transparent">Heading</div>
        <div style="height: 50pt; background: #fc0; box-shadow: 0 0 6pt #000; filter: grayscale(.5)"></div>
        <div style="opacity: .5"><div style="height: 50pt; background: conic-gradient(#f00, #0f0, #00f); mask-image: radial-gradient(#000, transparent)"></div></div>
        """;

    [Test]
    public async Task Calls_that_run_at_the_same_time_give_what_they_give_alone()
    {
        string[] documents = [Renderers.Document("01-invoice"), Renderers.Document("02-invoice-long"), Renderers.Document("08-sustainability-report"), Effects];
        var renderer = new HtmlDocumentRenderer(Renderers.Options());
        var alone = new List<IReadOnlyList<PageImage>>();
        foreach (var html in documents)
            alone.Add(Pdfium.Render(await Renderers.RenderAsync(html, renderer), dpi: 72));

        var together = await Task.WhenAll(Enumerable.Range(0, 16).Select(call =>
            Task.Run(() => Renderers.RenderAsync(documents[call % documents.Length], renderer))));

        for (var call = 0; call < together.Length; call++)
        {
            var pages = Pdfium.Render(together[call], dpi: 72);
            var expected = alone[call % documents.Length];
            pages.Should().HaveSameCount(expected);
            pages.Zip(expected).Should().AllSatisfy(pair => pair.First.Rgb.AsSpan().SequenceEqual(pair.Second.Rgb).Should().BeTrue());
        }
    }
}
