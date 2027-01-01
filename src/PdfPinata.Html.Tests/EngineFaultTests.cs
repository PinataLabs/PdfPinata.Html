using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// The README's ways round two faults of the engine, on the small documents that the browser comparison
/// also prints. Each test shows the fault too, so one fails when a new engine has put its fault right.
/// The advice can then go.
/// </summary>
public class EngineFaultTests
{
    private const int Dpi = 72;
    private const int BottomOfTheLineAbove = 34;

    [Test]
    public async Task A_box_in_a_flex_row_stays_below_the_line_above_it_and_one_with_vertical_align_middle_does_not()
    {
        (await TopOfTheBoxAsync("vertical-align-middle")).Should().BeLessThan(BottomOfTheLineAbove);
        (await TopOfTheBoxAsync("vertical-align-middle-avoided")).Should().BeGreaterThanOrEqualTo(BottomOfTheLineAbove);
    }

    [Test]
    public async Task A_footnote_keeps_its_number_when_the_page_break_after_it_is_forced_and_not_when_the_engine_finds_it()
    {
        (await WordsOfTheFirstPageAsync("footnote-number-missing")).Should().Contain("One").And.NotContain("One1");
        (await WordsOfTheFirstPageAsync("footnote-number-missing-avoided")).Should().Contain("One1");
    }

    private static async Task<int> TopOfTheBoxAsync(string name) =>
        Pdfium.Render(await RenderAsync(name), Dpi)[0].BoundsOf((0x35, 0xa0, 0xb8))!.Value.Top;

    private static async Task<string[]> WordsOfTheFirstPageAsync(string name) => Renderers.Words(await RenderAsync(name))[0];

    private static Task<byte[]> RenderAsync(string name) =>
        Renderers.RenderAsync(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cases", name + ".html")));
}
