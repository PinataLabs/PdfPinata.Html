using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class EngineFaultTests
{
    private const int Dpi = 72;
    private const int BottomOfTheLineAbove = 34;
    private const int PixelsInAPointOfAFinePage = 4;
    private const string TheFaultIsGone = "this engine no longer has the fault, so take the fault and its advice out of docs/browser-comparison.md, out of docs/layout-faults.md if it is there, and out of this test";
    private const string TheAdviceFails = "docs/layout-faults.md or docs/browser-comparison.md gives this as the way round the fault";

    [Test]
    public async Task A_box_in_a_flex_row_stays_below_the_line_above_it_and_one_with_vertical_align_middle_does_not()
    {
        (await TopOfTheBoxAsync("vertical-align-middle")).Should().BeLessThan(BottomOfTheLineAbove, TheFaultIsGone);
        (await TopOfTheBoxAsync("vertical-align-middle-avoided")).Should().BeGreaterThanOrEqualTo(BottomOfTheLineAbove, TheAdviceFails);
    }

    [Test]
    public async Task A_footnote_keeps_its_number_when_the_page_break_after_it_is_forced_and_not_when_the_engine_finds_it()
    {
        (await WordsOfTheFirstPageAsync("footnote-number-missing")).Should().NotContain("One1", TheFaultIsGone).And.Contain("One");
        (await WordsOfTheFirstPageAsync("footnote-number-missing-avoided")).Should().Contain("One1", TheAdviceFails);
    }

    [Test]
    public async Task A_footnote_number_is_raised_when_its_style_moves_it_and_not_by_default()
    {
        (await HeightOfTheNumberAboveTheLineAsync("")).Should().BeLessThan(PixelsInAPointOfAFinePage, TheFaultIsGone);
        (await HeightOfTheNumberAboveTheLineAsync("vertical-align: super")).Should().BeLessThan(PixelsInAPointOfAFinePage, TheFaultIsGone);
        (await HeightOfTheNumberAboveTheLineAsync("font-variant-position: normal; font-size: 65%; position: relative; top: -4pt"))
            .Should().BeGreaterThanOrEqualTo(3 * PixelsInAPointOfAFinePage, TheAdviceFails);
    }

    private static async Task<int> HeightOfTheNumberAboveTheLineAsync(string style)
    {
        var page = Pdfium.Render(await Renderers.RenderAsync($$"""
            <!DOCTYPE html><html lang="en"><head><style>
            @page { size: 300pt 220pt; margin: 20pt }
            body { font: 10pt/1.4 'Liberation Sans', sans-serif; margin: 0 }
            .letter { color: #c0392b }
            .note { float: footnote }
            .note::footnote-call { color: #35a0b8; {{style}} }
            </style></head><body><p><span class="letter">H</span><span class="note">Note.</span></p></body></html>
            """), Dpi * PixelsInAPointOfAFinePage)[0];
        return page.BoundsOf((0xc0, 0x39, 0x2b))!.Value.Bottom - page.BoundsOf((0x35, 0xa0, 0xb8))!.Value.Bottom;
    }

    private static async Task<int> TopOfTheBoxAsync(string name) =>
        Pdfium.Render(await RenderAsync(name), Dpi)[0].BoundsOf((0x35, 0xa0, 0xb8))!.Value.Top;

    private static async Task<string[]> WordsOfTheFirstPageAsync(string name) => Renderers.Words(await RenderAsync(name))[0];

    private static Task<byte[]> RenderAsync(string name) =>
        Renderers.RenderAsync(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cases", name + ".html")));
}
