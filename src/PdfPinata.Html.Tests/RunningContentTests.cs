using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class RunningContentTests
{
    /// <summary>Three chapters, each on a page of its own, 300 points square with a band of 50 points above and below the text.</summary>
    private const string Chapters = """
        <style>
          @page {
            size: 300pt 300pt; margin: 50pt 30pt;
            @top-left { content: string(chapter); font: 8pt 'Liberation Sans' }
            @bottom-right { content: "Page " counter(page) " of " counter(pages); font: 8pt 'Liberation Sans' }
          }
          body { font: 10pt 'Liberation Sans'; margin: 0 }
          h1 { string-set: chapter content(); break-before: page; font-size: 14pt; margin: 0 }
          p { margin: 0 }
        </style>
        <h1>Alpha</h1><p>one</p><h1>Beta</h1><p>two</p><h1>Gamma</h1><p>three</p>
        """;

    [Test]
    public async Task Each_page_carries_its_header_and_its_page_number()
    {
        var pdf = await Renderers.RenderAsync(Chapters);

        Renderers.Words(pdf).Select(words => words.Order(StringComparer.Ordinal)).Should().BeEquivalentTo(
            new[]
            {
                new[] { "1", "3", "Alpha", "Alpha", "Page", "of", "one" },
                ["2", "3", "Beta", "Beta", "Page", "of", "two"],
                ["3", "3", "Gamma", "Gamma", "Page", "of", "three"],
            }, options => options.WithStrictOrdering());
    }

    [Test]
    public async Task The_header_and_the_footer_are_drawn_in_the_page_margins()
    {
        var pdf = await Renderers.RenderAsync(Chapters);

        foreach (var page in Pdfium.Render(pdf, dpi: 72))
        {
            page.HasInkIn(30, 0, 150, 50).Should().BeTrue("the header is at the left of the top margin");
            page.HasInkIn(150, 0, 300, 50).Should().BeFalse("the top margin has nothing at the right");
            page.HasInkIn(150, 250, 270, 300).Should().BeTrue("the footer is at the right of the bottom margin");
            page.HasInkIn(0, 250, 150, 300).Should().BeFalse("the bottom margin has nothing at the left");
        }
    }
}
