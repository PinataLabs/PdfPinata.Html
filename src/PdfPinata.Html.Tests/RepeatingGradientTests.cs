using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// Each test draws a box 100 points by 50 at the top left of the page's content, which is 40 points
/// in from the page's edges, so the box is at 40 to 140 across and 40 to 90 down. Drawn at 72 dpi, a
/// pixel is a point.
/// </summary>
public class RepeatingGradientTests
{
    private const string TheFaultIsGone = "the engine now tells these two apart, so draw each as CSS or SVG says, and take the fault out of docs/layout-faults.md and out of this test";

    [Test]
    [Arguments(Readers.Pdfium, "circle 20pt at left, #f00 0, #f00 6pt, #00f 6pt, #00f 12pt", 0, 12)]
    [Arguments(Readers.Ghostscript, "circle 20pt at left, #f00 0, #f00 6pt, #00f 6pt, #00f 12pt", 0, 12)]
    [Arguments(Readers.Pdfium, "circle 20pt at left, #f00 0, #f00 8pt, #00f 8pt, #00f 16pt", 0, 16)]
    [Arguments(Readers.Ghostscript, "circle 20pt at left, #f00 0, #f00 8pt, #00f 8pt, #00f 16pt", 0, 16)]
    [Arguments(Readers.Pdfium, "circle 20pt at left, #f00 -10pt, #f00 -2.5pt, #00f -2.5pt, #00f 5pt", -10, 15)]
    [Arguments(Readers.Ghostscript, "circle 20pt at left, #f00 -10pt, #f00 -2.5pt, #00f -2.5pt, #00f 5pt", -10, 15)]
    [Arguments(Readers.Pdfium, "circle 26pt at left, #f00 5pt, #f00 10pt, #00f 10pt, #00f 15pt", 5, 10)]
    [Arguments(Readers.Ghostscript, "circle 26pt at left, #f00 5pt, #f00 10pt, #00f 10pt, #00f 15pt", 5, 10)]
    [Arguments(Readers.Pdfium, "30pt 15pt at left, #f00 0, #f00 20%, #00f 20%, #00f 40%", 0, 12)]
    [Arguments(Readers.Ghostscript, "30pt 15pt at left, #f00 0, #f00 20%, #00f 20%, #00f 40%", 0, 12)]
    public async Task A_radial_gradient_whose_stops_end_inside_its_radius_repeats_at_the_length_of_its_stops(string reader, string gradient, int start, int length)
    {
        var page = await PageAsync(reader, Box($"background: repeating-radial-gradient({gradient})"));

        for (var distance = 1; distance < 99; distance++)
        {
            // The middle of a pixel, and no pixel that an edge between two colours may cross.
            var into = (distance + 0.5 - start + length) % length;
            if (Math.Min(Math.Abs(into - length / 2.0), Math.Min(into, length - into)) < 1.5)
                continue;
            page.At(40 + distance, 65).ShouldBeNear(into < length / 2.0 ? (255, 0, 0) : (0, 0, 255), $"this is {into} points into a repeat of {length}, {distance} points from the middle");
        }
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_conic_gradient_goes_on_where_the_end_of_the_turn_cuts_a_repeat_off(string reader)
    {
        var page = await PageAsync(reader, Box("background: repeating-conic-gradient(#f00 0, #00f 200deg)"));

        page.At(90, 85).ShouldBeNear((26, 0, 230), "straight down is 180 of the 200 degrees from red to blue");
        page.At(60, 65).ShouldBeNear((166, 0, 89), "straight left is 70 degrees into the second repeat");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_conic_gradient_that_starts_late_has_the_end_of_a_repeat_before_it(string reader)
    {
        var page = await PageAsync(reader, Box("background: repeating-conic-gradient(#f00 100deg, #00f 300deg)"));

        page.At(130, 65).ShouldBeNear((13, 0, 242), "straight right, at 90 degrees, is 190 of the 200 degrees of the repeat before");
        page.At(90, 85).ShouldBeNear((153, 0, 102), "straight down is 80 degrees into the repeat that starts at 100");
    }

    /// <summary>Two stops of one colour are not a repeat, and only a gradient that repeats says where one ends.</summary>
    [Test]
    [Arguments("red, blue 90deg, red 180deg")]
    [Arguments("red 90deg, blue 135deg, red 180deg")]
    [Arguments("red 0deg 40deg, blue 40deg 80deg, red 80deg 120deg")]
    [Arguments("red 40%, blue 0 70%, red 0")]
    public async Task A_conic_gradient_that_ends_in_the_colour_it_starts_with_does_not_repeat(string stops)
    {
        var page = await PageAsync(Readers.Pdfium, Box($"background: conic-gradient({stops})"));

        page.At(60, 45).ShouldBeNear((255, 0, 0), "the last colour goes on from the last stop to the top");
        page.At(86, 45).ShouldBeNear((255, 0, 0), "the last colour goes on from the last stop to the top");
    }

    [Test]
    [Arguments("red 40%, blue 0")]
    [Arguments("red 40%, blue 40% 70%, blue 0")]
    [Arguments("from 0deg, red 0 40%, blue 0")]
    public async Task The_first_colour_of_a_pie_chart_starts_at_the_top(string stops)
    {
        var page = await PageAsync(Readers.Pdfium, Box($"background: conic-gradient({stops})"));

        page.At(110, 50).ShouldBeNear((255, 0, 0), "the first colour goes from the top to 144 degrees");
        page.At(70, 50).ShouldBeNear((0, 0, 255), "the last colour goes on to the top");
    }

    [Test]
    public async Task A_pie_chart_that_starts_elsewhere_keeps_its_last_colour_up_to_there()
    {
        var page = await PageAsync(Readers.Pdfium, Box("background: conic-gradient(from 90deg, red 0 25%, blue 0)"));

        page.At(110, 50).ShouldBeNear((0, 0, 255), "the first colour starts at the right");
        page.At(110, 80).ShouldBeNear((255, 0, 0), "the first colour goes from the right to the bottom");
    }

    [Test]
    public async Task A_conic_gradient_that_starts_elsewhere_ends_there_and_not_at_the_top()
    {
        var hard = await PageAsync(Readers.Pdfium, Box("background: repeating-conic-gradient(from 45deg, #f00 0 20deg, #00f 20deg 50deg)"));
        var smooth = await PageAsync(Readers.Pdfium, Box("background: repeating-conic-gradient(from 90deg, #f00 0, #00f 200deg)"));

        hard.At(110, 45).ShouldBeNear((255, 0, 0), "46 degrees past the top is 1 from the start");
        hard.At(104, 47).ShouldBeNear((255, 0, 0), "39 degrees past the top is 354 from the start, and 4 into a repeat");
        smooth.At(110, 45).ShouldBeNear((109, 0, 146), "45 degrees past the top is 315 from the start, and 115 into a repeat");
    }

    /// <summary>The gradient is as long as the element, and a page shows a part of it. The engine puts the end of each repeat 1.2 points early here, which is before the line starts.</summary>
    [Test]
    [Arguments(0)]
    [Arguments(40)]
    public async Task Stripes_down_a_long_document_are_drawn_on_each_page(int number)
    {
        var pdf = await Renderers.RenderAsync("""<style>@page { size: 300pt 200pt; margin: 0 } body { margin: 0 }</style><div style="height: 12000pt; background: repeating-linear-gradient(#fff 0 14.9pt, #00f 14.9pt 16pt)"></div>""");

        foreach (var reader in new[] { Readers.Pdfium, Readers.Ghostscript })
        {
            var page = Readers.Render(reader, pdf, dpi: 288)[number];
            for (var down = 16; down <= 192; down += 16)
            {
                page.At(600, down * 4 - 32).ShouldBeNear((255, 255, 255), $"{reader} shows the middle between two lines at {down}");
                Enumerable.Range(-6, 8).Min(near => page.At(600, down * 4 + near).R).Should().BeLessThan(128, $"{reader} shows the line that ends at {down}");
            }
        }
    }

    /// <summary>A reader has no pixel small enough for these, so each of the page's is the average.</summary>
    [Test]
    [Arguments("repeating-radial-gradient(circle 20pt at left, #f00 0, #00f .0001pt)")]
    [Arguments("repeating-radial-gradient(circle 20pt at left, #f00 0, #00f .01pt)")]
    [Arguments("repeating-linear-gradient(90deg, #f00 0, #00f .0002pt)")]
    [Arguments("repeating-linear-gradient(90deg, #f00 0, #00f .01pt)")]
    public async Task A_gradient_with_repeats_far_shorter_than_a_pixel_is_their_average_in_a_small_file(string gradient)
    {
        var pdf = await Renderers.RenderAsync(Box("background: " + gradient));

        pdf.Length.Should().BeLessThan(5_000);
        foreach (var reader in new[] { Readers.Pdfium, Readers.Ghostscript })
        {
            var page = Readers.Render(reader, pdf, dpi: 72)[0];
            foreach (var across in new[] { 42, 90, 138 })
                page.At(across, 50).ShouldBeNear((128, 0, 128), $"{reader} shows half red and half blue");
        }
    }

    [Test]
    public async Task The_average_of_a_gradient_counts_each_colour_for_the_length_it_has()
    {
        var page = await PageAsync(Readers.Pdfium, Box("background: repeating-linear-gradient(90deg, #f00 0 .15pt, #00f .15pt .2pt)"));

        page.At(90, 65).ShouldBeNear((191, 0, 64), "three quarters of each repeat is red");
    }

    /// <summary>A clear colour makes the engine write 16 stops for each pair, and the PDF has a second list for it. The engine takes gigabytes for shorter ones than these.</summary>
    [Test]
    [NotInParallel(nameof(No_length_of_a_repeat_makes_a_large_file))]
    [Arguments("repeating-radial-gradient(circle 20pt at left, #f00 0, rgba(0, 0, 255, 0) {0}pt)")]
    [Arguments("repeating-radial-gradient(circle 20pt at left, #f00 {0}pt, #0f0 {0}pt, rgba(0, 0, 255, 0) calc(2 * {0}pt))")]
    [Arguments("repeating-radial-gradient(circle 20pt at left, #f00 0, #0f0 {0}pt, rgba(0, 0, 255, 0) calc(1.01 * {0}pt))")]
    [Arguments("repeating-linear-gradient(90deg, #f00 0, #0f0 {0}pt, rgba(0, 0, 255, 0) calc(1.01 * {0}pt))")]
    [Arguments("repeating-linear-gradient(90deg, #f00 0, rgba(0, 0, 255, 0) {0}pt)")]
    public async Task No_length_of_a_repeat_makes_a_large_file(string gradient)
    {
        foreach (var length in new[] { "10", "1", ".3", ".2", ".14", ".13", ".1", ".05", ".01", ".005", ".003", ".002", ".001" })
            (await Renderers.RenderAsync(Box("background: " + string.Format(gradient, length)))).Length.Should().BeLessThan(100_000, $"the length is {length}pt");
    }

    /// <summary>The engine looked through all the repeats for each pixel, and took over 30 seconds.</summary>
    [Test]
    [Arguments(".1deg")]
    [Arguments(".07deg")]
    [Arguments(".001deg")]
    public async Task A_conic_gradient_with_short_repeats_is_painted_soon(string length)
    {
        var render = Renderers.RenderAsync($"""<div style="width: 500pt; height: 700pt; background: repeating-conic-gradient(#f00 0, #00f {length})"></div>""");

        // Far more than it takes, for a busy machine.
        await render.WaitAsync(TimeSpan.FromSeconds(30));
    }

    /// <summary>Ghostscript stops at about a thousand pieces of a linear gradient, and left the rest of the box white.</summary>
    [Test]
    [Arguments("repeating-linear-gradient(90deg, #f00 0, #00f .5pt)")]
    [Arguments("url(\"data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 300 50'%3E%3ClinearGradient id='g' gradientUnits='userSpaceOnUse' spreadMethod='repeat' x1='0' y1='0' x2='.01' y2='0'%3E%3Cstop offset='0' stop-color='red'/%3E%3Cstop offset='1' stop-color='blue'/%3E%3C/linearGradient%3E%3Crect width='300' height='50' fill='url(%23g)'/%3E%3C/svg%3E\")")]
    public async Task A_linear_gradient_with_many_repeats_reaches_the_end_of_its_box_in_Ghostscript(string background)
    {
        var page = await PageAsync(Readers.Ghostscript, Box("width: 300pt; background: " + background.Replace("\"", "&quot;")));

        for (var across = 40; across < 340; across++)
            page.At(across, 65).G.Should().BeLessThan(32, $"{across - 40} points into the box is red, blue or a mixture, and not white");
    }

    /// <summary>
    /// The engine copies the stops of both until they fill a circle, and gives the circle and the copies.
    /// It gives the same for these two, and a browser draws them differently.
    /// </summary>
    [Test]
    public async Task Two_SVG_gradients_with_a_focus_of_their_own_come_out_the_same_and_should_not()
    {
        var oneCircleOfTwoRings = Svg("""spreadMethod="repeat" cx="50" cy="25" r="60" fx="30" """, (0, "#f00"), (.5, "#00f"), (.5, "#f00"), (1, "#00f"));
        var aCircleThatRepeats = Svg("""spreadMethod="repeat" cx="50" cy="25" r="30" fx="30" """, (0, "#f00"), (1, "#00f"));
        // The second circle of the one that repeats is as far on from the first as the first is from the focus.
        var itsTwoCirclesInOne = Svg("""cx="70" cy="25" r="60" fx="30" """, (0, "#f00"), (.5, "#00f"), (.5, "#f00"), (1, "#00f"));

        var one = await PageAsync(Readers.Pdfium, oneCircleOfTwoRings);
        var other = await PageAsync(Readers.Pdfium, aCircleThatRepeats);
        var avoided = await PageAsync(Readers.Pdfium, itsTwoCirclesInOne);

        other.Rgb.Should().Equal(one.Rgb, TheFaultIsGone);
        avoided.At(40 + 78, 65).ShouldBeNear((8, 0, 247), "docs/layout-faults.md gives this as the way round the fault: the first circle ends 80 points across, and this is beside it");
    }

    /// <summary>A repeat of 16 points and one of 17, in a circle of 20, where the start of only one copy shows.</summary>
    [Test]
    public async Task Two_radial_gradients_that_start_late_come_out_the_same_and_should_not()
    {
        var one = await PageAsync(Readers.Pdfium, Box("background: repeating-radial-gradient(circle 20pt at left, #f00 6pt 14pt, #00f 14pt 22pt)"));
        var other = await PageAsync(Readers.Pdfium, Box("background: repeating-radial-gradient(circle 20pt at left, #f00 6pt 14pt, #00f 14pt 23pt)"));

        other.Rgb.Should().Equal(one.Rgb, TheFaultIsGone);
    }

    private static string Box(string style, string content = "") =>
        $"""<style>body {"{ margin: 0 }"}</style><div style="width: 100pt; height: 50pt; {style}">{content}</div>""";

    private static string Svg(string geometry, params (double Offset, string Colour)[] stops) => Box("", $"""
        <svg width="100pt" height="50pt" viewBox="0 0 100 50" style="display: block"><radialGradient id="g" gradientUnits="userSpaceOnUse" {geometry}>
        {string.Concat(stops.Select(stop => FormattableString.Invariant($"<stop offset='{stop.Offset}' stop-color='{stop.Colour}'/>")))}</radialGradient>
        <rect width="100" height="50" fill="url(#g)"/></svg>
        """);

    private static async Task<PageImage> PageAsync(string reader, string html) =>
        Readers.Render(reader, await Renderers.RenderAsync(html), dpi: 72).Should().ContainSingle().Subject;
}
