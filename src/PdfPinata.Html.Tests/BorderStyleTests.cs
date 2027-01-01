using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// A box 200 points wide with a border of 4 points, 10 points in from the top left of the page's
/// content, which is 40 points in from the page's edges. So the middle of its top border runs from
/// 52 to 256 points across, 52 points down. Drawn at 288 dpi, a point is four pixels.
/// </summary>
public class BorderStyleTests
{
    private const int Dpi = 288, PixelsPerPoint = Dpi / 72;
    private const int Row = 52 * PixelsPerPoint, FirstCorner = 52 * PixelsPerPoint, LastCorner = 256 * PixelsPerPoint, Width = 4 * PixelsPerPoint;
    private static readonly (byte, byte, byte) Red = (204, 0, 0);

    /// <summary>
    /// A dot is a dash of no length with round ends. PDFium draws such a dash a tenth of a point
    /// long, so each dot lies that much further along than the one before, and the last of this
    /// side would be 2.5 points past its corner.
    /// </summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task The_dots_of_a_dotted_border_are_round_evenly_spaced_and_reach_both_corners(string reader)
    {
        var dots = await TopBorderAsync(reader, "dotted");

        var middles = dots.Select(dot => (dot.Start + dot.End) / 2.0).ToArray();
        var apart = middles.Zip(middles.Skip(1), (one, next) => next - one).ToArray();
        dots.Should().HaveCountGreaterThan(10);
        dots.Should().AllSatisfy(dot => (dot.End - dot.Start).Should().BeCloseTo(Width, 2, "a dot is as wide as the border"));
        middles[0].Should().BeApproximately(FirstCorner, 1, "the first dot is in the corner");
        middles[^1].Should().BeApproximately(LastCorner, 1, "the last dot is in the other corner");
        apart.Should().AllSatisfy(gap => gap.Should().BeApproximately((LastCorner - FirstCorner) / (double)(dots.Count - 1), 1, "the dots are evenly spaced"));
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task The_dashes_of_a_dashed_border_are_alike_and_the_same_from_both_corners(string reader)
    {
        var dashes = await TopBorderAsync(reader, "dashed");

        // The dash at each corner is joined to the one that runs down the side, so it is judged with its mirror image and not with the rest.
        var between = dashes.Skip(1).SkipLast(1).ToArray();
        between.Should().HaveCountGreaterThan(5);
        between.Should().AllSatisfy(dash => (dash.End - dash.Start).Should().BeCloseTo(between[0].End - between[0].Start, 1, "the dashes are of one length"));
        between.Zip(between.Skip(1), (one, next) => next.Start - one.End).Should()
            .AllSatisfy(gap => gap.Should().BeCloseTo(between[1].Start - between[0].End, 1, "the gaps are of one length"));
        dashes.Zip(dashes.Reverse()).Should().AllSatisfy(pair =>
            (pair.First.Start + pair.Second.End).Should().BeCloseTo(FirstCorner + LastCorner, 2, "the side is the same from either end"));
    }

    [Test]
    [Arguments("dotted")]
    [Arguments("dashed")]
    public async Task Both_readers_put_the_dots_and_dashes_in_the_same_places(string style)
    {
        var inPdfium = await TopBorderAsync(Readers.Pdfium, style);
        var inGhostscript = await TopBorderAsync(Readers.Ghostscript, style);

        inGhostscript.Should().HaveSameCount(inPdfium);
        inGhostscript.Zip(inPdfium).Should().AllSatisfy(pair =>
        {
            pair.First.Start.Should().BeCloseTo(pair.Second.Start, 2);
            pair.First.End.Should().BeCloseTo(pair.Second.End, 2);
        });
    }

    private static async Task<IReadOnlyList<(int Start, int End)>> TopBorderAsync(string reader, string style)
    {
        var html = $"""<style>body {"{ margin: 0 }"}</style><div style="margin: 10pt; width: 200pt; height: 40pt; border: 4pt {style} #c00"></div>""";
        var page = Readers.Render(reader, await Renderers.RenderAsync(html), Dpi).Should().ContainSingle().Subject;
        return page.StretchesOf(Red, Row, left: 0, right: page.Width);
    }
}
