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

    private static string Box(string style, string content = "") =>
        $"""<style>body {"{ margin: 0 }"}</style><div style="width: 100pt; height: 50pt; {style}">{content}</div>""";

    private static async Task<PageImage> PageOfShapesAsync(string reader, string html)
    {
        var pdf = await Renderers.RenderAsync(html);

        SavedPdf.Images(pdf).Should().BeEmpty("a PDF draws this as shapes");
        return Readers.Render(reader, pdf, dpi: 72).Should().ContainSingle().Subject;
    }
}
