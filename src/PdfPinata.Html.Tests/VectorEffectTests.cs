using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// What a PDF can draw as shapes is written as shapes, so the file holds no image. Each test draws a
/// box 100 points by 50 at the top left of the page's content, which is 40 points in from the page's
/// edges, so the box is at 40 to 140 across and 40 to 90 down. Drawn at 72 dpi, a pixel is a point.
/// </summary>
public class VectorEffectTests
{
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_linear_gradient_runs_from_its_first_colour_to_its_last(string reader)
    {
        var page = await PageOfShapesAsync(reader, Box("background: linear-gradient(to right, #f00, #00f)"));

        page.At(40, 65).ShouldBeNear((254, 0, 1), "the gradient starts red");
        page.At(90, 65).ShouldBeNear((126, 0, 129), "halfway the gradient is half red and half blue");
        page.At(139, 65).ShouldBeNear((1, 0, 254), "the gradient ends blue");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_gradient_whose_stops_lie_outside_the_box_shows_the_part_of_it_inside(string reader)
    {
        var page = await PageOfShapesAsync(reader, Box("background: linear-gradient(to right, #f00 -50%, #00f 150%)"));

        page.At(40, 65).ShouldBeNear((191, 0, 64), "the box starts a quarter of the way from red to blue");
        page.At(139, 65).ShouldBeNear((64, 0, 191), "the box ends three quarters of the way from red to blue");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_gradient_to_a_clear_colour_shows_the_page_through(string reader)
    {
        var page = await PageOfShapesAsync(reader, Box("background: linear-gradient(to right, rgba(255, 0, 0, 1), rgba(255, 0, 0, 0))"));

        page.At(40, 65).ShouldBeNear((255, 1, 1), "the gradient starts opaque");
        page.At(90, 65).ShouldBeNear((255, 129, 129), "halfway the red is half clear over the white page");
        page.At(139, 65).ShouldBeNear((255, 254, 254), "the gradient ends clear");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_radial_gradient_is_a_circle_round_the_middle_of_the_box(string reader)
    {
        var page = await PageOfShapesAsync(reader, Box("background: radial-gradient(circle closest-side, #fff, #000)"));

        page.At(90, 65).ShouldBeNear((250, 250, 250), "the middle is white");
        page.At(102, 65).ShouldBeNear((128, 128, 128), "the circle reaches the nearest side, 25 points away, so half of that to the right is half grey");
        page.At(90, 77).ShouldBeNear((128, 128, 128), "a circle is as wide as it is high");
        page.At(120, 65).ShouldBeNear((0, 0, 0), "the gradient has ended beyond the circle");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_radial_gradient_can_be_an_ellipse(string reader)
    {
        var page = await PageOfShapesAsync(reader, Box("background: radial-gradient(ellipse closest-side, #ff0, #00f)"));

        page.At(90, 65).ShouldBeNear((250, 250, 5), "the middle is yellow");
        page.At(115, 65).ShouldBeNear((128, 128, 128), "the ellipse reaches the sides, so halfway to the right side is halfway from yellow to blue");
        page.At(90, 77).ShouldBeNear((128, 128, 128), "and so is halfway to the bottom side");
        page.At(138, 65).ShouldBeNear((6, 6, 249), "the gradient ends blue at the side");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_repeating_radial_gradient_with_a_stop_before_its_middle_repeats_at_the_length_of_its_stops(string reader)
    {
        var page = await PageOfShapesAsync(reader,
            Box("background: repeating-radial-gradient(circle 20pt at left, #f00 -10pt, #f00 5pt, #00f 5pt, #00f 20pt)"));

        foreach (var red in new[] { 2, 27, 57 })
            page.At(40 + red, 65).ShouldBeNear((255, 0, 0), $"{red} points from the middle is in the first half of a repeat");
        foreach (var blue in new[] { 12, 42, 72 })
            page.At(40 + blue, 65).ShouldBeNear((0, 0, 255), $"{blue} points from the middle is in the second half of a repeat");
    }

    /// <summary>Stops all at one place leave no length to repeat, and CSS paints their average, before the middle as after it.</summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_repeating_radial_gradient_of_no_length_before_its_middle_is_the_average_of_its_colours(string reader)
    {
        var page = await PageOfShapesAsync(reader, Box("background: repeating-radial-gradient(circle 20pt at left, #f00 -5pt, #00f -5pt)"));

        foreach (var distance in new[] { 2, 50, 99 })
            page.At(40 + distance, 65).ShouldBeNear((128, 0, 128), $"{distance} points from the middle is half red and half blue");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task An_element_with_an_opacity_fades_as_one_piece(string reader)
    {
        var html = Box("opacity: .5; position: relative", """
            <div style="position: absolute; left: 0; width: 60pt; height: 50pt; background: #f00"></div>
            <div style="position: absolute; left: 40pt; width: 60pt; height: 50pt; background: #00f"></div>
            """);

        var page = await PageOfShapesAsync(reader, html);

        page.At(60, 65).ShouldBeNear((255, 128, 128), "the red child is half clear over the white page");
        page.At(90, 65).ShouldBeNear((128, 128, 255), "the blue child covers the red one before the two fade, so no red shows through it");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_blend_mode_mixes_an_element_with_what_is_beneath_it(string reader)
    {
        var html = Box("background: #0ff", """<div style="height: 25pt; background: #ff0; mix-blend-mode: multiply"></div>""");

        var page = await PageOfShapesAsync(reader, html);

        page.At(90, 50).ShouldBeNear((0, 255, 0), "yellow multiplied with cyan is green");
        page.At(90, 80).ShouldBeNear((0, 255, 255), "the box is cyan below the yellow child");
    }

    [Test]
    [Arguments(Readers.Pdfium, "mask-image: linear-gradient(to right, #000, transparent)")]
    [Arguments(Readers.Ghostscript, "mask-image: linear-gradient(to right, #000, transparent)")]
    [Arguments(Readers.Pdfium, "mask-image: linear-gradient(to right, #fff, #000); mask-mode: luminance")]
    [Arguments(Readers.Ghostscript, "mask-image: linear-gradient(to right, #fff, #000); mask-mode: luminance")]
    public async Task A_mask_shows_an_element_where_the_mask_is_opaque_or_light(string reader, string mask)
    {
        var page = await PageOfShapesAsync(reader, Box("background: #f00; " + mask));

        page.At(40, 65).ShouldBeNear((255, 1, 1), "the mask shows the start of the box");
        page.At(90, 65).ShouldBeNear((255, 129, 129), "the mask half shows the middle of the box");
        page.At(139, 65).ShouldBeNear((255, 254, 254), "the mask hides the end of the box");
    }

    [Test]
    public async Task The_text_of_an_element_with_an_opacity_is_still_text()
    {
        var pdf = await Renderers.RenderAsync(Box("opacity: .5; font: 12pt 'Liberation Sans'", "faded words"));

        SavedPdf.Images(pdf).Should().BeEmpty();
        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal("faded", "words");
    }

    /// <summary>
    /// The colours are what the formulas of CSS Compositing make of #c06030 over #4080c0. A PDF has no
    /// plus-lighter, so that one is painted over what is beneath it.
    /// </summary>
    [Test]
    [Arguments(Readers.Pdfium, "multiply", 48, 48, 36)]
    [Arguments(Readers.Ghostscript, "multiply", 48, 48, 36)]
    [Arguments(Readers.Pdfium, "screen", 208, 176, 204)]
    [Arguments(Readers.Ghostscript, "screen", 208, 176, 204)]
    [Arguments(Readers.Pdfium, "overlay", 96, 97, 153)]
    [Arguments(Readers.Ghostscript, "overlay", 96, 97, 153)]
    [Arguments(Readers.Pdfium, "darken", 64, 96, 48)]
    [Arguments(Readers.Ghostscript, "darken", 64, 96, 48)]
    [Arguments(Readers.Pdfium, "lighten", 192, 128, 192)]
    [Arguments(Readers.Ghostscript, "lighten", 192, 128, 192)]
    [Arguments(Readers.Pdfium, "color-dodge", 255, 205, 237)]
    [Arguments(Readers.Ghostscript, "color-dodge", 255, 205, 237)]
    [Arguments(Readers.Pdfium, "color-burn", 1, 0, 0)]
    [Arguments(Readers.Ghostscript, "color-burn", 1, 0, 0)]
    [Arguments(Readers.Pdfium, "hard-light", 161, 96, 72)]
    [Arguments(Readers.Ghostscript, "hard-light", 161, 96, 72)]
    [Arguments(Readers.Pdfium, "soft-light", 96, 112, 162)]
    [Arguments(Readers.Ghostscript, "soft-light", 96, 112, 162)]
    [Arguments(Readers.Pdfium, "difference", 128, 32, 144)]
    [Arguments(Readers.Ghostscript, "difference", 128, 32, 144)]
    [Arguments(Readers.Pdfium, "exclusion", 160, 128, 168)]
    [Arguments(Readers.Ghostscript, "exclusion", 160, 128, 168)]
    [Arguments(Readers.Pdfium, "hue", 180, 95, 52)]
    [Arguments(Readers.Ghostscript, "hue", 180, 95, 52)]
    [Arguments(Readers.Pdfium, "saturation", 58, 130, 202)]
    [Arguments(Readers.Ghostscript, "saturation", 58, 130, 202)]
    [Arguments(Readers.Pdfium, "color", 188, 92, 44)]
    [Arguments(Readers.Ghostscript, "color", 188, 92, 44)]
    [Arguments(Readers.Pdfium, "luminosity", 68, 132, 196)]
    [Arguments(Readers.Ghostscript, "luminosity", 68, 132, 196)]
    [Arguments(Readers.Pdfium, "plus-lighter", 192, 96, 48)]
    [Arguments(Readers.Ghostscript, "plus-lighter", 192, 96, 48)]
    public async Task A_blend_mode_mixes_two_colours_as_CSS_says(string reader, string mode, int red, int green, int blue)
    {
        var html = Box("background: #4080c0", $"""<div style="height: 25pt; background: #c06030; mix-blend-mode: {mode}"></div>""");

        var page = await PageOfShapesAsync(reader, html);

        page.At(90, 50).ShouldBeNear((red, green, blue), $"the child is #c06030 over #4080c0 in {mode}");
        page.At(90, 80).ShouldBeNear((64, 128, 192), "the mode ends with the child");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_radial_gradient_of_no_size_is_its_last_colour(string reader)
    {
        var page = await PageOfShapesAsync(reader, Box("background: radial-gradient(circle closest-side at left, #f00, #00f)"));

        page.At(90, 65).ShouldBeNear((0, 0, 255), "the nearest side is no distance from the middle, so all of the box is beyond the circle");
    }

    /// <summary>PDFium reads a gradient at 256 places, so colours that change fast near the end had not ended where it read them last.</summary>
    [Test]
    [Arguments(Readers.Pdfium, "#f00 99%, #00f 100%")]
    [Arguments(Readers.Ghostscript, "#f00 99%, #00f 100%")]
    [Arguments(Readers.Pdfium, "#f00 99%, #00f 101%")]
    [Arguments(Readers.Ghostscript, "#f00 99%, #00f 101%")]
    [Arguments(Readers.Pdfium, "#f00, #f00 250%, #00f 250%")]
    [Arguments(Readers.Ghostscript, "#f00, #f00 250%, #00f 250%")]
    [Arguments(Readers.Pdfium, "#f00 99.8%, #00f 99.9%")]
    [Arguments(Readers.Ghostscript, "#f00 99.8%, #00f 99.9%")]
    public async Task A_radial_gradient_is_its_last_colour_beyond_its_last_stop(string reader, string stops)
    {
        var page = await PageOfShapesAsync(reader, Box($"background: radial-gradient(circle 10pt, {stops})"));

        page.At(90, 65).Should().Be((255, 0, 0), "the first colour goes on almost to the last stop");
        page.At(120, 65).Should().Be((0, 0, 255), "this is beyond the last stop");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_linear_gradient_of_an_SVG_that_ends_where_it_starts_is_its_last_colour(string reader)
    {
        var page = await PageOfShapesAsync(reader, Box("", """
            <svg width="100pt" height="50pt" viewBox="0 0 100 50" style="display: block">
            <linearGradient id="g" gradientUnits="userSpaceOnUse" x1="20" y1="20" x2="20" y2="20"><stop offset="0" stop-color="#f00"/><stop offset="1" stop-color="#00f"/></linearGradient>
            <rect width="40" height="50" fill="url(#g)"/><path d="M60 25 H100" stroke="url(#g)" stroke-width="20"/></svg>
            """));

        page.At(60, 65).Should().Be((0, 0, 255), "SVG paints the last colour");
        page.At(120, 65).Should().Be((0, 0, 255), "and does so for a line too");
    }

    [Test]
    [Arguments(Readers.Pdfium, """<feFlood flood-color="#0ff" result="b"/><feBlend in="SourceGraphic" in2="b" mode="multiply"/>""", "0,255,0", "0,255,0", "0,255,255")]
    [Arguments(Readers.Ghostscript, """<feFlood flood-color="#0ff" result="b"/><feBlend in="SourceGraphic" in2="b" mode="multiply"/>""", "0,255,0", "0,255,0", "0,255,255")]
    [Arguments(Readers.Pdfium, """<feOffset dx="30" result="b"/><feComposite in="SourceGraphic" in2="b" operator="out"/>""", "255,255,0", "255,255,255", "255,255,255")]
    [Arguments(Readers.Ghostscript, """<feOffset dx="30" result="b"/><feComposite in="SourceGraphic" in2="b" operator="out"/>""", "255,255,0", "255,255,255", "255,255,255")]
    [Arguments(Readers.Pdfium, """<feOffset dx="30" result="b"/><feComposite in="SourceGraphic" in2="b" operator="xor"/>""", "255,255,0", "255,255,255", "255,255,0")]
    [Arguments(Readers.Ghostscript, """<feOffset dx="30" result="b"/><feComposite in="SourceGraphic" in2="b" operator="xor"/>""", "255,255,0", "255,255,255", "255,255,0")]
    [Arguments(Readers.Pdfium, """<feColorMatrix values="0 0 0 0 1  0 0 0 0 0  0 0 0 0 0  0 0 0 .5 0"/>""", "255,128,128", "255,128,128", "255,255,255")]
    [Arguments(Readers.Ghostscript, """<feColorMatrix values="0 0 0 0 1  0 0 0 0 0  0 0 0 0 0  0 0 0 .5 0"/>""", "255,128,128", "255,128,128", "255,255,255")]
    public async Task A_filter_of_an_SVG_is_drawn_as_shapes(string reader, string filter, string left, string middle, string right)
    {
        var html = Box("", $"""
            <svg width="100pt" height="50pt" viewBox="0 0 150 75" style="display: block">
            <filter id="f" x="0" y="0" width="1.3" height="1">{filter}</filter><rect width="100" height="40" fill="#ff0" filter="url(#f)"/></svg>
            """);

        var page = await PageOfShapesAsync(reader, html);

        page.At(50, 53).ShouldBeNear(Colour(left), "this is the part only the box covers");
        page.At(80, 53).ShouldBeNear(Colour(middle), "this is the part both cover");
        page.At(116, 53).ShouldBeNear(Colour(right), "this is the part beyond the box");

        static (int, int, int) Colour(string text) => text.Split(',').Select(int.Parse).ToArray() is [var red, var green, var blue] ? (red, green, blue) : default;
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Effects_inside_each_other_each_apply_once_and_end_with_their_element(string reader)
    {
        const string Html = """
            <style>body { margin: 0; font: 12pt 'Liberation Sans' } .box { width: 100pt; height: 50pt }</style>
            <div style="transform: translate(20pt, 10pt)"><div style="mask-image: linear-gradient(#000, #000)"><div style="filter: invert(1)">
            <div class="box" style="opacity: .5; background: #f00">Nested</div></div></div></div>
            <div class="box" style="background: #804020">After</div>
            """;

        var page = await PageOfShapesAsync(reader, Html);

        page.At(145, 85).ShouldBeNear((128, 255, 255), "the moved box is the inverse of red, half clear over the white page");
        page.At(50, 75).Should().Be((255, 255, 255), "the box has moved away from here");
        page.At(50, 130).ShouldBeNear((128, 64, 32), "the next element is neither moved, masked, inverted nor faded");
        Renderers.Words(await Renderers.RenderAsync(Html)).Should().ContainSingle().Which.Should().BeEquivalentTo("Nested", "After");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task An_effect_across_a_page_break_applies_once_on_each_page(string reader)
    {
        const string Html = """
            <style>@page { size: 200pt 100pt; margin: 20pt } body { margin: 0; font: 12pt 'Liberation Sans' } p { margin: 0; height: 60pt }</style>
            <div style="opacity: .5; background: #f00"><p>one</p><p>two</p></div>
            """;

        var pdf = await Renderers.RenderAsync(Html);

        var pages = Readers.Render(reader, pdf, dpi: 72);
        pages.Should().HaveCount(2).And.AllSatisfy(page => page.At(150, 60).ShouldBeNear((255, 128, 128), "the box is half clear on both pages"));
        Renderers.Words(pdf).SelectMany(words => words).Should().Equal("one", "two");
    }

    private static string Box(string style, string content = "") =>
        $"""<style>body {"{ margin: 0 }"}</style><div style="width: 100pt; height: 50pt; {style}">{content}</div>""";

    private static async Task<PageImage> PageOfShapesAsync(string reader, string html)
    {
        var pdf = await Renderers.RenderAsync(html);

        SavedPdf.Images(pdf).Should().BeEmpty("a PDF draws this as shapes");
        return Readers.Render(reader, pdf, dpi: 72).Should().ContainSingle().Subject;
    }
}
