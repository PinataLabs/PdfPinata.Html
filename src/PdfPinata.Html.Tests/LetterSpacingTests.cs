using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class LetterSpacingTests
{
    private static readonly HtmlDocumentRenderer Renderer = CreateRenderer();

    private static HtmlDocumentRenderer CreateRenderer()
    {
        var options = Renderers.Options();
        options.Fonts.Add(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ColourFonts", "PinataColourV0.ttf")));
        return new HtmlDocumentRenderer(options);
    }

    private static Task<byte[]> RenderAsync(string body, string style = "") =>
        Renderers.RenderAsync($"<style>body {{ font: 14pt 'Liberation Sans', 'Pinata Colour V0'; margin: 0; {style} }} p {{ margin: 0 }}</style>{body}", Renderer);

    [Test]
    [Arguments("<p>spaced office affair</p>", "")]
    [Arguments("<p>spaced office affair</p>", "font-family: 'Source Code Pro'; font-weight: bold")]
    [Arguments("<p>one 😀 two</p>", "")]
    [Arguments("<p dir=rtl>שלום (עולם) טוב</p>", "")]
    public async Task Letter_spaced_text_reads_without_spaces_in_its_words(string body, string style)
    {
        var spaced = await RenderAsync(body, style + "; letter-spacing: 3pt");

        Renderers.Words(spaced).Should().BeEquivalentTo(Renderers.Words(await RenderAsync(body, style)), options => options.WithStrictOrdering());
    }

    /// <summary>PDFium still reads a space beside such a character, so this asks Ghostscript alone.</summary>
    [Test]
    [Arguments("www.&#x200B;example")]
    [Arguments("&#x200E;spaced&#x200E;")]
    [Arguments("spaced&#x2060;word")]
    public async Task A_character_that_shows_nothing_does_not_put_spaces_in_a_letter_spaced_word(string word)
    {
        var spaced = await RenderAsync($"<p>{word}</p>", "letter-spacing: 3pt");

        Readers.Words(Readers.Ghostscript, spaced).Should().BeEquivalentTo(Readers.Words(Readers.Ghostscript, await RenderAsync($"<p>{word}</p>")), options => options.WithStrictOrdering());
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task The_space_comes_after_each_letter(string reader)
    {
        var spaced = await RenderAsync("<p style='letter-spacing: 3pt'>spaced</p>");
        var apart = await RenderAsync($"<p>{string.Concat("spaced".Select(letter => $"<span style='padding-right: 3pt'>{letter}</span>"))}</p>");

        Differs(reader, spaced, apart).Should().Be(0);
    }

    /// <summary>A form takes over the state it is drawn in, and the space between letters is part of it.</summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Faded_text_after_letter_spaced_text_is_not_spaced(string reader)
    {
        const string faded = "<p style='opacity: 0.5'>faded</p>";

        var afterSpaced = await RenderAsync("<p style='letter-spacing: 3pt; color: white'>spaced</p>" + faded);
        var afterPlain = await RenderAsync("<p style='color: white'>spaced</p>" + faded);

        Differs(reader, afterSpaced, afterPlain).Should().Be(0);
    }

    private static double Differs(string reader, byte[] one, byte[] other) =>
        Readers.Render(reader, one, 144).Should().ContainSingle().Subject.PercentDifferentFrom(Readers.Render(reader, other, 144).Should().ContainSingle().Subject);
}
