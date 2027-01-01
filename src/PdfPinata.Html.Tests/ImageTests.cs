using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class ImageTests
{
    /// <summary>A PNG of four pixels by four: the left half red, the right half transparent.</summary>
    private const string HalfRedPng = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAFklEQVR4nGP4z8DwH4QZoIAJxiBeAAD+EgQDRDdU0AAAAABJRU5ErkJggg==";

    /// <summary>
    /// The page has margins of 40 points, so the blue box is at 40 to 160 across and 40 to 120 down,
    /// and the image at 50 to 90 both ways. Drawn at 72 dpi, a pixel is a point.
    /// </summary>
    [Test]
    public async Task An_image_is_drawn_where_the_HTML_puts_it_and_shows_what_is_behind_its_transparent_part()
    {
        var html = $$"""
            <style>body { margin: 0 }</style>
            <div style="background: #00f; width: 100pt; height: 60pt; padding: 10pt">
              <img src="{{HalfRedPng}}" style="display: block; width: 40pt; height: 40pt">
            </div>
            """;

        var page = Pdfium.Render(await Renderers.RenderAsync(html), dpi: 72).Should().ContainSingle().Subject;

        page.At(55, 70).Should().Be((255, 0, 0), "the left half of the image is red");
        page.At(85, 70).Should().Be((0, 0, 255), "the right half of the image is transparent");
        page.At(130, 70).Should().Be((0, 0, 255), "the box is blue beside the image");
        page.At(200, 70).Should().Be((255, 255, 255), "the page is white beside the box");
    }
}
