using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>A heading whose letters are cut out of a gradient, which runs from red at 40 points across to blue at 340.</summary>
public class ClippedTextTests
{
    [Test]
    [Arguments(Readers.Pdfium, "Gradient heading")]
    [Arguments(Readers.Ghostscript, "Gradient heading")]
    [Arguments(Readers.Pdfium, "Gradient &nbsp; heading")]
    [Arguments(Readers.Ghostscript, "Gradient &nbsp; heading")]
    public async Task A_background_clipped_to_the_text_shows_only_in_the_letters(string reader, string text)
    {
        var pdf = await Renderers.RenderAsync(Heading("background: linear-gradient(to right, #f00, #00f); background-clip: text; color: transparent", text));

        var page = Readers.Render(reader, pdf, dpi: 72).Should().ContainSingle().Subject;

        SavedPdf.Images(pdf).Should().BeEmpty("a PDF draws this as shapes");
        page.BoundsOf((240, 0, 15)).Should().NotBeNull("the first letter is red");
        page.HasInkIn(40, 40, 320, 75).Should().BeTrue();
        page.HasInkIn(320, 40, 340, 75).Should().BeFalse("the box is not painted beyond the last letter");
        page.At(41, 42).Should().Be((255, 255, 255), "the box is not painted above the first letter");
        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal("Gradient", "heading");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task The_stroke_of_the_text_is_drawn(string reader)
    {
        var pdf = await Renderers.RenderAsync(Heading("color: #ff0; -webkit-text-stroke: 2pt #00f", "Stroked"));

        var page = Readers.Render(reader, pdf, dpi: 72).Should().ContainSingle().Subject;

        page.BoundsOf((0, 0, 255)).Should().NotBeNull("the letters have a blue edge");
        page.BoundsOf((255, 255, 0)).Should().NotBeNull("the letters are yellow inside it");
        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal("Stroked");
    }

    private static string Heading(string style, string text) =>
        $"""<style>body {"{ margin: 0 }"}</style><div style="width: 300pt; font: bold 30pt 'Liberation Sans'; {style}">{text}</div>""";
}
