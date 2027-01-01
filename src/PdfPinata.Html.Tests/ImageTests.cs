using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class ImageTests
{
    /// <summary>A PNG of four pixels by four: the left half red, the right half transparent.</summary>
    private const string HalfRedPng = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAFklEQVR4nGP4z8DwH4QZoIAJxiBeAAD+EgQDRDdU0AAAAABJRU5ErkJggg==";

    private const string RedPng = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4z8AAAAMBAQDJ/pLvAAAAAElFTkSuQmCC";
    private const string GreenPng = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR42mNg+M8AAAICAQBF9FLUAAAAAElFTkSuQmCC";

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

    /// <summary>A PNG of 40 by 20 pixels, red on the left, whose EXIF data says to turn it by a quarter to the right.</summary>
    private const string TurnedPng = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAACgAAAAUCAIAAABwJOjsAAAAGmVYSWZNTQAqAAAACAABARIAAwAAAAEABgAAAAAAANZnS2kAAAA4SURBVHic7c2hEQAwDMNAx/vvnOIUBqigfq5TtfZK+9p6xBlTjJ0uGWPMraaMMeZWU8YYcyt9Pj5mMAInss+gywAAAABJRU5ErkJggg==";

    [Test]
    [Arguments("<img src='{0}'>", true)]
    [Arguments("<div style=\"width: 20px; height: 40px; background: url('{0}')\"></div>", true)]
    [Arguments("<img src='{0}' style='image-orientation: none'>", false)]
    public async Task A_photograph_is_turned_as_its_EXIF_data_says(string html, bool isTurned)
    {
        var page = Pdfium.Render(await Renderers.RenderAsync("<style>body { margin: 0 } img { display: block }</style>" + string.Format(html, TurnedPng)), dpi: 72)[0];

        // It is 30 by 15 points as it is stored, and its corner is at 40.
        var (blue, white) = (((byte)0, (byte)0, (byte)255), ((byte)255, (byte)255, (byte)255));
        page.At(44, 44).Should().Be((255, 0, 0));
        page.At(50, 65).Should().Be(isTurned ? blue : white);
        page.At(65, 50).Should().Be(isTurned ? white : blue);
    }

    private const int Fine = 720;
    private const string RedSvg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 20 20'><rect width='20' height='20' fill='#f00'/></svg>";

    /// <summary>
    /// The layout engine rounds the place of an image down to a whole point, and its box is not rounded.
    /// The page has margins of 40 points. Drawn at 720 dpi, ten pixels are a point.
    /// </summary>
    [Test]
    [Arguments("<img src='{red}'>")]
    [Arguments("<img src='{red}' style='object-fit: cover'>")]
    [Arguments("<img src='{red}' style='border-radius: 0.1pt'>")]
    [Arguments("<img src='{red}' style='opacity: 0.999'>")]
    [Arguments("<img src='{red}' style='transform: translate(0, 0) rotate(360deg)'>")]
    [Arguments("<img src=\"data:image/svg+xml,{svg}\">")]
    [Arguments("<object data='{red}'></object>")]
    [Arguments("{svg}")]
    [Arguments("<iframe srcdoc='<body style=&quot;margin: 0; background: red&quot;>'></iframe>")]
    public async Task An_image_fills_its_box_at_a_position_that_is_not_whole(string image)
    {
        var page = await RenderFineAsync($$"""
            <style>.box { position: absolute; left: 10.7pt; top: 11.6pt } .box > * { display: block; width: 20.5pt; height: 20.5pt; border: 0 }</style>
            <div class="box">{{Filled(image)}}</div>
            """);

        ShouldBeNear(page.BoundsOf((255, 0, 0)), (507, 516, 712, 721));
    }

    [Test]
    [Arguments("border: 0.5pt solid #00f", 0.5)]
    [Arguments("border: 0.5pt solid #00f; padding: 1.4pt; background-color: #ff0", 1.9)]
    [Arguments("border: 2.3pt solid #00f; padding: 1.4pt", 3.7)]
    public async Task An_image_stays_inside_its_own_border_and_padding(string style, double edge)
    {
        var page = await RenderFineAsync(Filled($$"""
            <div style="position: absolute; left: 10.7pt; top: 11.6pt">
              <img src="{red}" style="display: block; width: 20.5pt; height: 20.5pt; {{style}}">
            </div>
            """));

        var (left, top) = ((int)Math.Round(507 + edge * 10), (int)Math.Round(516 + edge * 10));
        ShouldBeNear(page.BoundsOf((255, 0, 0)), (left, top, left + 205, top + 205));
        ShouldBeNear(page.BoundsOf((0, 0, 255)), (507, 516, left + 205 + (int)Math.Round(edge * 10), top + 205 + (int)Math.Round(edge * 10)));
    }

    [Test]
    [Arguments("""<img src="data:image/png;base64,AAAA" alt="" style="left: 10.7pt; top: 11.6pt"><i style="left: 50.7pt; top: 11.6pt; overflow: hidden; background: #f00"></i>""", 907, 516)]
    [Arguments("""<img src="data:image/png;base64,AAAA" style="left: 10.7pt; top: 11.6pt; width: 40pt; height: 40pt"><i style="left: 20pt; top: 20pt; background: url({red}) 0 0 / 20pt 20pt"></i>""", 600, 600)]
    [Arguments("""<object data="data:image/png;base64,AAAA" style="left: 10.7pt; top: 11.6pt; width: 40pt; height: 40pt"><i style="position: static; display: block; background: url({red}) 0 0 / 20pt 20pt"></i></object>""", 507, 516)]
    public async Task What_is_drawn_after_content_that_is_missing_is_not_moved(string html, int left, int top)
    {
        var page = await RenderFineAsync("<style>* { margin: 0 } img, object, i { position: absolute; width: 20pt; height: 20pt }</style>" + Filled(html));

        ShouldBeNear(page.BoundsOf((255, 0, 0)), (left, top, left + 200, top + 200));
    }

    [Test]
    public async Task A_background_image_of_the_document_on_an_image_is_repeated_from_its_padding_box()
    {
        var page = await RenderFineAsync(Filled("""
            <div style="position: absolute; left: 10.7pt; top: 11.6pt">
              <img src="{red}" style="display: block; width: 20pt; height: 20pt; padding: 5pt; background-image: url({green})">
            </div>
            """));

        ShouldBeNear(page.BoundsOf((0, 255, 0)), (507, 516, 807, 816));
    }

    [Test]
    [Arguments("width: 15pt; height: 30pt")]
    [Arguments("width: 15pt; height: 30pt; image-orientation: 270deg")]
    [Arguments("width: 15pt; height: 30pt; image-orientation: 90deg flip")]
    [Arguments("width: 30pt; height: 15pt; image-orientation: 180deg")]
    [Arguments("width: 15pt; height: 40pt; object-fit: contain; object-position: 0 0")]
    [Arguments("width: 10pt; height: 20pt; border: 0.5pt solid #ff0; padding: 1.3pt")]
    public async Task An_image_that_is_turned_is_in_its_own_box(string style)
    {
        var html = $"<div style='position: absolute; left: 10.7pt; top: 11.6pt'><img src='{{0}}' style='display: block; {style}'></div>";

        var turned = await RenderFineAsync(string.Format(html, TurnedPng));

        var (red, blue) = (turned.BoundsOf((255, 0, 0))!.Value, turned.BoundsOf((0, 0, 255))!.Value);
        var edge = style.Contains("border") ? 18 : 0;
        var (width, height) = style.Contains("width: 30pt") ? (300, 150) : style.Contains("width: 10pt") ? (100, 200) : (150, 300);
        ShouldBeNear((Math.Min(red.Left, blue.Left), Math.Min(red.Top, blue.Top), Math.Max(red.Right, blue.Right), Math.Max(red.Bottom, blue.Bottom)),
            (507 + edge, 516 + edge, 507 + edge + width, 516 + edge + height));
    }

    private static string Filled(string html) => html.Replace("{red}", RedPng).Replace("{green}", GreenPng).Replace("{svg}", RedSvg.Replace("#", html.Contains("svg+xml") ? "%23" : "#"));

    private static async Task<PageImage> RenderFineAsync(string html) =>
        Pdfium.Render(await Renderers.RenderAsync("<style>body { margin: 0 }</style>" + html), Fine).Should().ContainSingle().Subject;

    private static void ShouldBeNear((int Left, int Top, int Right, int Bottom)? found, (int Left, int Top, int Right, int Bottom) expected)
    {
        found.Should().NotBeNull();
        var (left, top, right, bottom) = found!.Value;
        new[] { left - expected.Left, top - expected.Top, right - expected.Right, bottom - expected.Bottom }
            .Should().AllSatisfy(off => Math.Abs(off).Should().BeLessThanOrEqualTo(1), $"{found} should be {expected}, in tenths of a point");
    }
}
