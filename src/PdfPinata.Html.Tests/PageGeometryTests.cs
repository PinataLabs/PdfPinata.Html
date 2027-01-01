using AwesomeAssertions;
using PdfPinata.Drawing;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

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
        var page = await FirstPageAsync("", WithAFont(new HtmlRenderOptions()));

        page.Size.Should().Be((595, 842));
        var (left, top, right, bottom) = page.Content!.Value;
        (left, top).Should().Be((20, 20));
        right.Should().BeInRange(575, 576);
        bottom.Should().BeInRange(821, 822);
    }

    private static HtmlRenderOptions Options(XSize pageSize, HtmlPageMargins margins) => WithAFont(new() { PageSize = pageSize, Margins = margins });

    // A page of boxes alone still needs a font to measure an em with.
    private static HtmlRenderOptions WithAFont(HtmlRenderOptions options)
    {
        options.Fonts.Add(Renderers.Fonts[0]);
        return options;
    }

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
