using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// The filters that change red, green and blue each by itself are drawn without a picture, so their
/// text stays text. Each test draws a box 100 points by 50 at the top left of the page's content,
/// which is 40 points in from the page's edges. Its colour is #804020: 128, 64 and 32 of 255.
/// </summary>
public class ColourFilterTests
{
    [Test]
    [Arguments(Readers.Pdfium, "invert(1)", 127, 191, 223)]
    [Arguments(Readers.Ghostscript, "invert(1)", 127, 191, 223)]
    [Arguments(Readers.Pdfium, "invert(.75)", 127, 159, 175)]
    [Arguments(Readers.Ghostscript, "invert(.75)", 127, 159, 175)]
    [Arguments(Readers.Pdfium, "brightness(.5)", 64, 32, 16)]
    [Arguments(Readers.Ghostscript, "brightness(.5)", 64, 32, 16)]
    [Arguments(Readers.Pdfium, "brightness(3)", 255, 192, 96)]
    [Arguments(Readers.Ghostscript, "brightness(3)", 255, 192, 96)]
    [Arguments(Readers.Pdfium, "contrast(.5)", 128, 96, 80)]
    [Arguments(Readers.Ghostscript, "contrast(.5)", 128, 96, 80)]
    [Arguments(Readers.Pdfium, "contrast(2)", 128, 0, 0)]
    [Arguments(Readers.Ghostscript, "contrast(2)", 128, 0, 0)]
    [Arguments(Readers.Pdfium, "invert(1) brightness(.5)", 64, 96, 112)]
    [Arguments(Readers.Ghostscript, "invert(1) brightness(.5)", 64, 96, 112)]
    public async Task A_filter_of_each_colour_by_itself_changes_the_colour_as_CSS_says(string reader, string filter, int red, int green, int blue)
    {
        var pdf = await Renderers.RenderAsync(Box($"background: #804020; filter: {filter}"));

        var page = Readers.Render(reader, pdf, dpi: 72).Should().ContainSingle().Subject;

        SavedPdf.Images(pdf).Should().BeEmpty("a PDF draws this as shapes");
        page.At(90, 65).ShouldBeNear((red, green, blue), $"the box is #804020 under {filter}");
        page.At(150, 65).Should().Be((255, 255, 255), "the filter changes nothing outside the box");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task The_filter_changes_the_colour_of_a_half_clear_box_and_not_how_clear_it_is(string reader)
    {
        var pdf = await Renderers.RenderAsync(Box("background: rgba(128, 64, 32, .5); filter: invert(1)"));

        var page = Readers.Render(reader, pdf, dpi: 72).Should().ContainSingle().Subject;

        page.At(90, 65).ShouldBeNear((191, 223, 239), "the box is the inverse of #804020, half clear over the white page");
    }

    [Test]
    public async Task The_text_under_the_filter_is_still_text_and_is_found_once()
    {
        var pdf = await Renderers.RenderAsync(Box("font: 12pt 'Liberation Sans'; background: #804020; color: #fff; filter: invert(1)", "Inverted words"));

        SavedPdf.Images(pdf).Should().BeEmpty();
        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal("Inverted", "words");
    }

    private static string Box(string style, string content = "") =>
        $"""<style>body {"{ margin: 0 }"}</style><div style="width: 100pt; height: 50pt; {style}">{content}</div>""";
}
