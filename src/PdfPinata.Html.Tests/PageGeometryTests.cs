using AwesomeAssertions;
using PdfPinata.Drawing;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// Where the page's content may go, read off a red block taller than a page: on the first page it
/// fills the space between the margins. The pages are drawn at 72 dpi, so a pixel is a point.
/// </summary>
public class PageGeometryTests
{
    private static readonly XSize OptionsSize = new(300, 400);
    private static readonly HtmlPageMargins OptionsMargins = new(Top: 10, Right: 20, Bottom: 30, Left: 40);

    [Test]
    public async Task The_options_give_the_page_where_the_HTML_says_nothing()
    {
        var page = await FirstPageAsync("", Options(OptionsSize, OptionsMargins));

        page.Size.Should().Be((300, 400));
        page.Content.Should().Be((40, 10, 280, 370));
    }

    [Test]
    public async Task A_page_rule_gives_the_size_and_the_margins_over_the_options()
    {
        var page = await FirstPageAsync("@page { size: 200pt 250pt; margin: 5pt 15pt 25pt 35pt }", Options(OptionsSize, OptionsMargins));

        page.Size.Should().Be((200, 250));
        page.Content.Should().Be((35, 5, 185, 225));
    }

    [Test]
    public async Task A_page_rule_with_a_size_alone_keeps_the_margins_of_the_options()
    {
        var page = await FirstPageAsync("@page { size: 200pt 250pt }", Options(OptionsSize, OptionsMargins));

        page.Size.Should().Be((200, 250));
        page.Content.Should().Be((40, 10, 180, 220));
    }

    [Test]
    public async Task A_page_rule_with_margins_alone_keeps_the_size_of_the_options()
    {
        var page = await FirstPageAsync("@page { margin: 5pt 15pt 25pt 35pt }", Options(OptionsSize, OptionsMargins));

        page.Size.Should().Be((300, 400));
        page.Content.Should().Be((35, 5, 285, 375));
    }

    [Test]
    public async Task A_page_is_A4_with_margins_of_twenty_points_unless_the_options_say_otherwise()
    {
        var page = await FirstPageAsync("", new HtmlRenderOptions());

        // A4 is 595.28 points by 841.89, so the right and bottom edges of the content fall inside a pixel.
        page.Size.Should().Be((595, 842));
        var (left, top, right, bottom) = page.Content!.Value;
        (left, top).Should().Be((20, 20));
        right.Should().BeInRange(575, 576);
        bottom.Should().BeInRange(821, 822);
    }

    private static HtmlRenderOptions Options(XSize pageSize, HtmlPageMargins margins) => new() { PageSize = pageSize, Margins = margins };

    private static async Task<((int Width, int Height) Size, (int Left, int Top, int Right, int Bottom)? Content)> FirstPageAsync(string pageRule, HtmlRenderOptions options)
    {
        var html = $"<style>{pageRule} body {{ margin: 0 }}</style><div style='background: #f00; height: 3000pt'></div>";
        var document = new PdfDocument();
        await new HtmlDocumentRenderer(options).RenderAsync(html, document);

        var first = document.Pages[0];
        var size = ((int)Math.Round(first.Width.Point), (int)Math.Round(first.Height.Point));
        return (size, Pdfium.Render(Renderers.Save(document), dpi: 72)[0].BoundsOf((255, 0, 0)));
    }
}
