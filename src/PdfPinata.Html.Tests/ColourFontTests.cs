using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// Glyphs of colour fonts, from the fonts that ColourFonts/make_fonts.py writes. The pages are read at 72
/// points to the inch with no margin, and text of 100 points has its baseline 80 points down, so a glyph of
/// a test font covers 10 to 90 across its place of 100, and 0 to 80 down.
/// </summary>
public class ColourFontTests
{
    private const string Smile = "\U0001F600", Halves = "\U0001F601", Moved = "\U0001F602", Multiplied = "\U0001F603";

    private static readonly (byte, byte, byte) Red = (255, 0, 0), Green = (0, 255, 0), Blue = (0, 0, 255), Grey = (128, 128, 128),
        White = (255, 255, 255), Yellow = (255, 255, 0), Cyan = (0, 255, 255);

    private static readonly HtmlDocumentRenderer Renderer = Create();

    private static HtmlDocumentRenderer Create()
    {
        var options = Renderers.Options();
        foreach (var font in new[] { "ColourV0", "ColourV1", "Sbix", "Cbdt", "Svg", "Hostile", "Broken" })
            options.Fonts.Add(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ColourFonts", $"Pinata{font}.ttf")));
        return new HtmlDocumentRenderer(options);
    }

    private static string Page(string family, string body, string style = "") => $$"""
        <meta charset=utf-8>
        <style>@page { margin: 0 } body { margin: 0; font: 100pt/100pt '{{family}}'; color: #808080 } p { margin: 0; {{style}} }</style>
        {{body}}
        """;

    private static Task<byte[]> RenderAsync(string family, string body, string style = "") => Renderers.RenderAsync(Page(family, body, style), Renderer);

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Layers_are_painted_in_the_colours_of_the_palette_and_of_the_text(string reader)
    {
        var pdf = await RenderAsync("Pinata Colour V0", $"<p>{Smile}{Halves}</p>");

        var page = Readers.Render(reader, pdf, dpi: 72)[0];

        page.At(20, 40).Should().Be(Red);
        page.At(50, 40).Should().Be(Grey, "the entry 0xFFFF is the colour of the text");
        page.At(130, 40).Should().Be(Green);
        page.At(170, 40).Should().Be(Blue);
        page.At(5, 40).Should().Be(White);
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_palette_of_the_document_takes_the_place_of_the_first(string reader)
    {
        var pdf = await RenderAsync("Pinata Colour V0", $"""
            <style>@font-palette-values --own {"{"} font-family: 'Pinata Colour V0'; base-palette: 1; override-colors: 2 #f00 {"}"}</style>
            <p style="font-palette: --own">{Smile}{Halves}</p>
            """);

        var page = Readers.Render(reader, pdf, dpi: 72)[0];

        page.At(20, 40).Should().Be(Yellow);
        page.At(130, 40).Should().Be((255, 0, 255));
        page.At(170, 40).Should().Be(Red);
    }

    [Test]
    public async Task The_last_of_two_colours_for_one_entry_of_a_palette_counts()
    {
        var pdf = await RenderAsync("Pinata Colour V0", $"""
            <style>@font-palette-values --own {"{"} font-family: 'Pinata Colour V0'; override-colors: 0 #0f0, 0 #00f {"}"}</style>
            <p style="font-palette: --own">{Smile}</p>
            """);

        Readers.Render(Readers.Pdfium, pdf, dpi: 72)[0].At(20, 40).Should().Be(Blue);
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task The_paints_of_version_1_are_drawn(string reader)
    {
        var pdf = await RenderAsync("Pinata Colour V1", $"<p>{Smile}{Halves}{Moved}{Multiplied}</p>");

        var page = Readers.Render(reader, pdf, dpi: 72)[0];

        page.At(12, 40).R.Should().BeGreaterThan(230, "the linear gradient starts red");
        page.At(88, 40).B.Should().BeGreaterThan(230, "and ends blue");
        page.At(150, 40).R.Should().BeGreaterThan(230, "the radial gradient is red at its middle");
        page.At(112, 5).B.Should().BeGreaterThan(230, "and its last colour fills the rest");
        page.At(260, 70).Should().Be(Green, "the transform shrinks the square to the right half");
        page.At(215, 40).Should().Be(White);
        var multiplied = page.At(350, 40);
        ((int)multiplied.R).Should().BeInRange(120, 136, "half blue multiplies red by a half");
        ((int)(multiplied.G + multiplied.B)).Should().BeLessThan(10);
    }

    [Test]
    [Arguments("Pinata Sbix", Readers.Pdfium, 255, 0, 0)]
    [Arguments("Pinata Sbix", Readers.Ghostscript, 255, 0, 0)]
    [Arguments("Pinata Cbdt", Readers.Pdfium, 255, 0, 0)]
    [Arguments("Pinata Cbdt", Readers.Ghostscript, 255, 0, 0)]
    [Arguments("Pinata Svg", Readers.Pdfium, 0, 0, 255)]
    [Arguments("Pinata Svg", Readers.Ghostscript, 0, 0, 255)]
    public async Task A_picture_or_a_drawing_of_a_font_is_drawn(string family, string reader, int red, int green, int blue)
    {
        var pdf = await RenderAsync(family, $"<p>{Smile}</p>");

        var page = Readers.Render(reader, pdf, dpi: 72)[0];

        page.BoundsOf(((byte)red, (byte)green, (byte)blue)).Should().NotBeNull();
        page.BoundsOf(Grey).Should().BeNull("the outline of the glyph is not drawn with it");
    }

    [Test]
    [Arguments("Pinata Colour V0", Smile + Halves + "a")]
    [Arguments("Pinata Colour V1", Smile + Halves + Moved + Multiplied)]
    [Arguments("Pinata Sbix", Smile)]
    [Arguments("Pinata Cbdt", Smile)]
    [Arguments("Pinata Svg", Smile)]
    [Arguments("Pinata Broken", Smile)]
    public async Task The_characters_are_read_once_and_in_order(string family, string text)
    {
        var pdf = await RenderAsync(family, $"<p>{text}</p>");

        Pdfium.Text(pdf).Should().Equal(text);
        Ghostscript.Text(pdf).Should().Be(text);
    }

    [Test]
    public async Task Colour_glyphs_among_other_text_keep_its_order()
    {
        const string text = "one " + Smile + " two " + Halves + "a";

        var pdf = await RenderAsync("Liberation Sans", $"""<p style="font-size: 20pt">one <span style="font-family: 'Pinata Colour V0'">{Smile}</span> two <span style="font-family: 'Pinata Colour V0'">{Halves}a</span></p>""");

        // Ghostscript puts text in order by its baseline, which differs between the two fonts.
        Renderers.Words(pdf)[0].Should().Equal(Renderers.Words(text));
    }

    [Test]
    public async Task Right_to_left_text_is_read_in_its_order()
    {
        var pdf = await Renderers.RenderAsync(Page("Noto Sans Hebrew", $"""<p dir=rtl style="font-size: 20pt">שלום <span style="font-family: 'Pinata Colour V0'">{Smile}</span> עולם</p>"""), Renderer);

        var words = Renderers.Words(pdf)[0];
        words.Should().HaveCount(3);
        words.Should().HaveElementAt(0, "שלום").And.HaveElementAt(2, "עולם");
        // PDFium turns the two halves of any character outside the basic plane round in right-to-left text, colour font or not.
        words[1].Order().Should().Equal(Smile.Order());
        Readers.Render(Readers.Pdfium, pdf, dpi: 72)[0].BoundsOf(Red).Should().NotBeNull();
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Opacity_transforms_and_letter_spacing_apply(string reader)
    {
        var pdf = await RenderAsync("Pinata Colour V0", $"""
            <p style="opacity: 0.5">{Smile}</p>
            <p style="transform: translateX(200pt)">{Smile}</p>
            <p style="letter-spacing: 50pt">{Smile}{Smile}</p>
            <p style="color: rgb(0 255 255)">{Smile}</p>
            """);

        var page = Readers.Render(reader, pdf, dpi: 72)[0];

        ((int)page.At(20, 40).G).Should().BeInRange(120, 136);
        page.At(20, 140).Should().Be(White);
        page.At(220, 140).Should().Be(Red);
        page.At(120, 240).Should().Be(White);
        page.At(170, 240).Should().Be(Red);
        page.At(50, 340).Should().Be(Cyan, "the same glyph in another colour of text is drawn in it");
    }

    [Test]
    public async Task Bold_and_italic_that_the_font_lacks_leave_the_text_readable()
    {
        var pdf = await RenderAsync("Pinata Colour V0", $"<p style=\"font-weight: bold; font-style: italic\">{Smile}a</p>");

        Pdfium.Text(pdf).Should().Equal(Smile + "a");
        Readers.Render(Readers.Pdfium, pdf, dpi: 72)[0].At(20, 40).Should().Be(Red);
    }

    [Test]
    public async Task Text_over_two_pages_is_drawn_and_read_on_both()
    {
        var pdf = await RenderAsync("Pinata Colour V0", $"<p>{Smile}</p><p style=\"break-before: page\">{Smile}</p>");

        Pdfium.Text(pdf).Should().Equal(Smile, Smile);
        Readers.Render(Readers.Pdfium, pdf, dpi: 72).Should().HaveCount(2).And.OnlyContain(page => page.At(20, 40).Equals(Red));
    }

    [Test]
    public async Task A_blurred_shadow_of_a_colour_glyph_adds_no_text()
    {
        var pdf = await RenderAsync("Pinata Colour V0", $"<p style=\"text-shadow: 0 100pt 2pt #000\">{Smile}</p>");

        Pdfium.Text(pdf).Should().Equal(Smile);
        Ghostscript.Text(pdf).Should().Be(Smile);
        Readers.Render(Readers.Pdfium, pdf, dpi: 72)[0].HasInkIn(10, 100, 90, 180).Should().BeTrue();
    }

    [Test]
    public async Task A_glyph_with_nothing_to_draw_is_reported()
    {
        var result = await Renderer.RenderAsync(Page("Pinata Broken", $"<p>{Smile} </p>"), new PdfDocument());

        result.FontsWithUndrawnGlyphs.Should().Equal("Pinata Broken");
        result.MissingResources.Should().BeEmpty();
    }

    [Test]
    public async Task A_space_and_a_glyph_that_is_drawn_are_not_reported()
    {
        var result = await Renderer.RenderAsync(Page("Pinata Colour V0", $"<p>{Smile} a\u200B</p>"), new PdfDocument());

        result.FontsWithUndrawnGlyphs.Should().BeEmpty();
    }

    [Test]
    public async Task A_glyph_that_is_drawn_again_adds_little_to_the_file()
    {
        var once = await RenderAsync("Pinata Colour V1", $"<p>{Smile}</p>");
        var often = await RenderAsync("Pinata Colour V1", $"<p style=\"font-size: 100pt\">{string.Concat(Enumerable.Repeat(Smile, 40))}</p>");
        var picture = await RenderAsync("Pinata Cbdt", $"<p>{string.Concat(Enumerable.Repeat(Smile, 40))}</p>");

        (often.Length - once.Length).Should().BeLessThan(40 * 200);
        SavedPdf.Images(picture).Should().ContainSingle();
    }

    [Test]
    [Arguments("\uE000")]
    [Arguments("\uE001")]
    [Arguments("\uE002")]
    public async Task A_glyph_that_asks_for_too_much_ends_the_call(string glyph)
    {
        var document = new PdfDocument();

        foreach (var style in new[] { "", "text-shadow: 2pt 2pt 3pt red" })
        {
            var render = () => Renderer.RenderAsync(Page("Pinata Hostile", $"<p style=\"{style}\">{glyph}</p>"), document);

            await render.Should().ThrowAsync<InvalidOperationException>().WithMessage("*'Pinata Hostile' has a colour glyph that is too much to draw*");
            document.PageCount.Should().Be(0);
        }
    }
}
