using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class EngineFaultTests
{
    private const int Dpi = 72;
    private const int BottomOfTheLineAbove = 34;
    private const string TheFaultIsGone = "this engine no longer has the fault, so take the advice out of README.md and docs/browser-comparison.md, and the fault out of this test";
    private const string TheAdviceFails = "README.md and docs/browser-comparison.md give this as the way round the fault";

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

    private static async Task<int> TopOfTheBoxAsync(string name) =>
        Pdfium.Render(await RenderAsync(name), Dpi)[0].BoundsOf((0x35, 0xa0, 0xb8))!.Value.Top;

    private static async Task<string[]> WordsOfTheFirstPageAsync(string name) => Renderers.Words(await RenderAsync(name))[0];

    private static Task<byte[]> RenderAsync(string name) =>
        Renderers.RenderAsync(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cases", name + ".html")));
}
