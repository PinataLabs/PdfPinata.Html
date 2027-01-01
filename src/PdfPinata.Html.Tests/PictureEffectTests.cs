using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// What a PDF has no shape for is drawn as a picture: a blur, a filter that mixes colours, a conic
/// gradient. Each test draws a box 100 points by 50 at the top left of the page's content, which is
/// 40 points in from the page's edges, so the box is at 40 to 140 across and 40 to 90 down.
/// </summary>
public class PictureEffectTests
{
    private const string Quarters = "background: conic-gradient(#f00 0 25%, #0f0 25% 50%, #00f 50% 75%, #ff0 75%)";

    [Test]
    [Arguments("background: #fff; box-shadow: 0 0 6pt #000")]
    [Arguments("font: 20pt 'Liberation Sans'; text-shadow: 2pt 2pt 2pt #f00")]
    [Arguments("background: #f00; filter: blur(4pt)")]
    [Arguments("background: #f00; filter: grayscale(1)")]
    [Arguments("background: #f00; filter: sepia(1)")]
    [Arguments("background: #f00; filter: saturate(.2)")]
    [Arguments("background: #f00; filter: hue-rotate(120deg)")]
    [Arguments("background: #f00; filter: drop-shadow(3pt 3pt 2pt #000)")]
    [Arguments(Quarters)]
    public async Task An_effect_a_PDF_has_no_shape_for_is_a_picture_at_the_resolution_asked_for(string style)
    {
        var html = Box(style, "Words");

        var at72 = SavedPdf.Images(await RenderAsync(html, effectResolution: 72));
        var at144 = SavedPdf.Images(await RenderAsync(html, effectResolution: 144));
        var atNoneGiven = SavedPdf.Images(await Renderers.RenderAsync(html));

        at72.Should().NotBeEmpty();
        at144.Should().HaveSameCount(at72);
        at144.Zip(at72).Should().AllSatisfy(pair => ShouldBeLarger(pair.First, pair.Second, times: 2));
        atNoneGiven.Should().HaveSameCount(at72);
        atNoneGiven.Zip(at72).Should().AllSatisfy(pair => ShouldBeLarger(pair.First, pair.Second, times: 150 / 72.0));
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_conic_gradient_turns_through_all_of_its_colours(string reader)
    {
        var pdf = await RenderAsync(Box(Quarters), effectResolution: 72);

        var page = Readers.Render(reader, pdf, dpi: 72).Should().ContainSingle().Subject;

        SavedPdf.Images(pdf).Should().Equal([(100, 50)], "the box is 100 points by 50, and at 72 dpi a pixel is a point");
        page.At(115, 52).ShouldBeNear((255, 0, 0), "the first quarter, from the top round to the right, is red");
        page.At(115, 78).ShouldBeNear((0, 255, 0), "the second quarter is green");
        page.At(65, 78).ShouldBeNear((0, 0, 255), "the third quarter is blue");
        page.At(65, 52).ShouldBeNear((255, 255, 0), "the last quarter is yellow");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_blurred_shadow_fades_away_from_its_box(string reader)
    {
        var page = await PageAsync(reader, Box("margin: 20pt; background: #fff; box-shadow: 0 0 6pt #000"));

        var (beside, further, far) = (page.At(58, 85).R, page.At(55, 85).R, page.At(45, 85).R);
        page.At(110, 85).Should().Be((255, 255, 255), "the box is white over its shadow");
        beside.Should().BeInRange(100, 215, "the shadow is grey a point outside the box, which starts 60 points across");
        further.Should().BeGreaterThan(beside, "the shadow is lighter further from the box");
        far.Should().BeGreaterThan(250, "the shadow has gone 15 points from the box");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_filter_that_mixes_colours_changes_the_colours_of_its_element(string reader)
    {
        var page = await PageAsync(reader, Box("background: #f00; filter: grayscale(1)"));

        page.At(90, 65).ShouldBeNear((54, 54, 54), "red is 21% as light as white");
    }

    /// <summary>
    /// The words are in the picture of the filtered element, and are written over it as text that
    /// cannot be seen, which is what a reader finds and selects. Text painted a second time would
    /// show in its own colour, red, which the filter has taken out of the picture.
    /// </summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Text_under_a_filter_is_found_once_and_painted_once(string reader)
    {
        var pdf = await RenderAsync(Box("font: 20pt 'Liberation Sans'; color: #f00; filter: grayscale(1)", "Filtered words"), effectResolution: 144);

        var page = Readers.Render(reader, pdf, dpi: 144).Should().ContainSingle().Subject;

        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal("Filtered", "words");
        page.BoundsOf((54, 54, 54)).Should().NotBeNull("the words are painted in the grey the filter makes of red");
        page.BoundsOf((255, 0, 0)).Should().BeNull("the words are not painted again in their own colour");
    }

    /// <summary>
    /// A reader that enlarges a picture smooths it, which mixes each pixel's colour with those beside
    /// it. The clear pixels round a shape were black, and showed as a dark line round it: 150 of 255
    /// in Ghostscript and 187 in PDFium, against the 237 of this box.
    /// </summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_shape_in_an_enlarged_picture_has_no_dark_line_round_it(string reader)
    {
        var html = Box("padding: 10pt; filter: grayscale(1)", """<div style="width: 60pt; height: 30pt; background: #ff0"></div>""");

        var page = Readers.Render(reader, await RenderAsync(html, effectResolution: 72), dpi: 288).Should().ContainSingle().Subject;

        var darkest = Enumerable.Range(0, page.Width * page.Height).Min(pixel => page.Rgb[pixel * 3]);
        page.At(300, 280).ShouldBeNear((237, 237, 237), "yellow is 93% as light as white");
        ((int)darkest).Should().BeGreaterThanOrEqualTo(237 - 8, "nothing on the page is darker than the box");
    }

    private static string Box(string style, string content = "") =>
        $"""<style>body {"{ margin: 0; font-family: 'Liberation Sans' }"}</style><div style="width: 100pt; height: 50pt; {style}">{content}</div>""";

    private static void ShouldBeLarger((int Width, int Height) image, (int Width, int Height) than, double times)
    {
        // A picture covers whole pixels, so its edge is up to a pixel beyond the edge of what it shows, on each side.
        ((double)image.Width).Should().BeApproximately(than.Width * times, 2 + times);
        ((double)image.Height).Should().BeApproximately(than.Height * times, 2 + times);
    }

    private static async Task<PageImage> PageAsync(string reader, string html) =>
        Readers.Render(reader, await RenderAsync(html, effectResolution: 72), dpi: 72).Should().ContainSingle().Subject;

    private static Task<byte[]> RenderAsync(string html, double effectResolution)
    {
        var options = Renderers.Options();
        var withResolution = new HtmlRenderOptions { PageSize = options.PageSize, Margins = options.Margins, EffectResolution = effectResolution };
        foreach (var font in options.Fonts)
            withResolution.Fonts.Add(font);
        return Renderers.RenderAsync(html, new HtmlDocumentRenderer(withResolution));
    }
}
