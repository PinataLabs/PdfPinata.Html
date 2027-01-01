using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class ConcurrencyTests
{
    /// <summary>One renderer, many calls at once: each gives the pages it gives when it runs alone.</summary>
    [Test]
    public async Task Calls_that_run_at_the_same_time_give_what_they_give_alone()
    {
        string[] documents = [Renderers.Document("01-invoice"), Renderers.Document("02-invoice-long")];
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
