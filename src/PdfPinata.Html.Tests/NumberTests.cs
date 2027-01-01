using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>CSS and SVG can work out to what is infinite, no number, or nothing at all, and a PDF can hold none of them.</summary>
public class NumberTests
{
    [Test]
    [Arguments("<style>@page { @top-left { content: 'x'; font-size: 0 } }</style>")]
    [Arguments("<div style='clip-path: circle(1e300px)'>x</div>")]
    [Arguments("<div style='height: 9px; box-shadow: 1px 1px 1px 1e309px red'></div>")]
    [Arguments("<svg><text y='20' font-size='0'>x</text></svg>")]
    [Arguments("<svg><text y='20' letter-spacing='1e309'>x</text></svg>")]
    [Arguments("<svg><text y='20' font-size='1e309'>x</text></svg>")]
    [Arguments("<svg><path d='M0 0L1e309 5L5 1e309' stroke='red' stroke-width='1e309' stroke-dasharray='3 1e309'/></svg>")]
    [Arguments("<svg><g transform='scale(0)'><text y='9'>x</text><rect width='9' height='9'/></g></svg>")]
    [Arguments("<svg viewBox='0 0 1e9 5'><rect width='9' height='9'/></svg>")]
    public async Task A_number_that_a_PDF_cannot_hold_does_not_end_the_call(string html)
    {
        var words = Renderers.Words(await Renderers.RenderAsync(html + "<p>after</p>"));

        words[0].Should().Contain("after");
    }

    [Test]
    public async Task Transforms_that_together_pass_all_numbers_draw_nothing_and_what_follows_is_drawn()
    {
        var html = "<svg width='50' height='50'>" + string.Concat(Enumerable.Repeat("<g transform='scale(1e9)'>", 50))
            + "<rect width='9' height='9' fill='red'/>" + string.Concat(Enumerable.Repeat("</g>", 50)) + "<rect width='9' height='9' fill='blue'/></svg>";

        var page = Pdfium.Render(await Renderers.RenderAsync(html), dpi: 72)[0];

        page.BoundsOf((255, 0, 0)).Should().BeNull();
        page.BoundsOf((0, 0, 255)).Should().NotBeNull();
    }

    [Test]
    [Arguments("@top-left { content: 'Header'; font-size: var(--size) }", "@top-left { content: 'Header'; font-size: 11pt }")]
    [Arguments("font-size: calc(var(--size) * 2); @top-left { content: 'Header' }", "font-size: 11pt; @top-left { content: 'Header' }")]
    [Arguments("@top-left { content: 'Header'; font-size: 0 }", "")]
    public async Task A_page_header_whose_size_is_a_variable_has_the_default_size(string page, string same)
    {
        async Task<byte[]> PictureAsync(string declarations) => Pdfium.Render(await Renderers.RenderAsync(
            $"<style>:root {{ --size: 20pt }} @page {{ {declarations} }}</style><p>text</p>"), dpi: 72)[0].Rgb;

        (await PictureAsync(page)).Should().Equal(await PictureAsync(same));
    }

    /// <summary>The engine makes an array of as many columns as the rule asks for, before it looks at how many it takes.</summary>
    [Test]
    public async Task HTML_that_the_engine_fails_on_gives_the_exception_that_the_documentation_names()
    {
        var call = () => Renderers.RenderAsync("<div style='display: grid; grid-template-columns: repeat(99999999999999, 1fr)'>x</div>");

        (await call.Should().ThrowExactlyAsync<InvalidOperationException>()).WithMessage("The HTML cannot be rendered.*").And.InnerException.Should().NotBeNull();
    }
}
