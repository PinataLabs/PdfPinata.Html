using System.Net;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public partial class ReadingOrderTests
{
    [Test]
    public async Task Text_reads_in_the_order_of_the_HTML()
    {
        const string html = """
            <style>body { font: 11pt 'Liberation Sans'; margin: 0 }</style>
            <h1>An office affair</h1>
            <p>The <b>first</b> paragraph has <i>styled</i> words, a <a href="https://example.com">link</a>
               and enough plain ones after them that the line has to break before the paragraph ends, twice over.</p>
            <p style="font-family: 'Source Code Pro'">fixed = pitch;</p>
            <p>The last paragraph.</p>
            """;

        var pdf = await Renderers.RenderAsync(html);

        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal(WordsOf(html));
    }

    [Test]
    [Arguments("Liberation Sans", "שלום (עולם) טוב")]
    [Arguments("Noto Sans Arabic", "السلام عالم")]
    // The dots of ب and ي are glyphs of their own here.
    [Arguments("Noto Sans Arabic", "مرحبا عليكم")]
    // س is drawn with the glyph that ش has under its dots.
    [Arguments("Noto Sans Arabic", "شمس سلام")]
    public async Task Text_written_from_the_right_reads_in_the_order_of_the_HTML(string family, string text)
    {
        var html = $"<style>body {{ font: 14pt '{family}'; margin: 0 }}</style><p dir='rtl'>{text}</p>";

        var pdf = await Renderers.RenderAsync(html);

        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal(Renderers.Words(text));
    }

    /// <summary>
    /// The vowel sign i is drawn before the letter it follows, and an r that starts a syllable is
    /// drawn after the rest of it.
    /// </summary>
    [Test]
    [Arguments("किताब हिन्दी क्षत्रिय")]
    [Arguments("स्थिति विद्यार्थी सर्वोच्च")]
    // The sign of ो holds the glyph of ा, which the second word has under another mark.
    [Arguments("को अधिकारों")]
    public async Task Devanagari_reads_as_it_is_written(string text)
    {
        var pdf = await Renderers.RenderAsync($"<p style=\"font: 14pt 'Noto Sans Devanagari'\">{text}</p>");

        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal(Renderers.Words(text));
    }

    /// <summary>
    /// The engine draws a table before the text of the blocks around it, and a reader takes text in
    /// the order the page writes it. The short invoice has a table between its paragraphs.
    /// </summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task The_invoice_reads_in_the_order_of_its_HTML(string reader)
    {
        var html = Renderers.Document("01-invoice");

        var pdf = await Renderers.RenderAsync(html);

        Readers.Words(reader, pdf).Should().ContainSingle().Which.Should().Equal(WordsOfBody(html));
    }

    /// <summary>
    /// The long invoice has a heading above a table of several pages. Each page repeats the head of
    /// the table and has a footer, so the pages have more words than the HTML.
    /// </summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task The_long_invoice_reads_in_the_order_of_its_HTML(string reader)
    {
        var html = Renderers.Document("02-invoice-long");

        var pdf = await Renderers.RenderAsync(html);

        Readers.Words(reader, pdf).SelectMany(page => page).Should().ContainInOrder(WordsOfBody(html));
    }

    /// <summary>The engine draws a faded box as a picture, after the text round it.</summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Text_in_a_faded_table_reads_between_the_text_round_it(string reader)
    {
        const string html = """
            <style>body { font: 11pt 'Liberation Sans'; margin: 0 } td { border: 1pt solid black; padding: 3pt }</style>
            <p>Above the table.</p>
            <table style="opacity: 0.5"><tr><td>First cell</td><td>Second cell</td></tr></table>
            <p>Below the table.</p>
            """;

        var pdf = await Renderers.RenderAsync(html);

        Readers.Words(reader, pdf).Should().ContainSingle().Which.Should().Equal(WordsOf(html));
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_page_reads_its_body_then_its_footnotes_then_its_margin_boxes(string reader)
    {
        const string html = """
            <style>
              @page {
                @top-left { content: "Head"; font: 9pt 'Liberation Sans' }
                @bottom-center { content: "Foot " counter(page); font: 9pt 'Liberation Sans' }
              }
              body { font: 11pt 'Liberation Sans'; margin: 0 }
              td { border: 1pt solid black; padding: 3pt }
              .note { float: footnote }
            </style>
            <p>Above<span class="note">First note.</span> the table.</p>
            <table><tr><td>Cell<span class="note">Second note.</span></td></tr></table>
            <p>Below it.</p>
            """;

        var pdf = await Renderers.RenderAsync(html);

        Readers.Words(reader, pdf).Should().ContainSingle().Which.Should().Equal(
            "Above1", "the", "table.", "Cell2", "Below", "it.", "1.", "First", "note.", "2.", "Second", "note.", "Head", "Foot", "1");
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Text_under_a_box_that_is_drawn_later_stays_under_it(string reader)
    {
        const string html = """
            <style>body { font: 20pt 'Liberation Sans'; margin: 0 } p { margin: 0 }</style>
            <p>Covered words</p>
            <div style="position: absolute; top: 0; left: 0; width: 300pt; height: 20pt; background: #0000ff"></div>
            <p>Words below the box</p>
            """;

        var pdf = await Renderers.RenderAsync(html);

        var page = Readers.Render(reader, pdf, 72).Should().ContainSingle().Subject;
        page.At(190, 50).Should().Be(((byte)0, (byte)0, (byte)255));
        (page.BoundsOf((0, 0, 0))?.Top).Should().BeGreaterThanOrEqualTo(60, "the only black is the text below the box");
    }

    /// <summary>
    /// From the first transparent text of a text object on, Ghostscript lets text take the place of
    /// the text beneath it in that text object. The engine draws a border between the text of one
    /// box and the next, so a page in the order the engine draws it has each of these three boxes
    /// in a text object of its own, and the positioned word in the last.
    /// </summary>
    [Test]
    public async Task Transparent_text_over_a_word_does_not_hide_the_word_in_Ghostscript()
    {
        const string style = """
            <style>
              body { font: 20pt 'Liberation Sans'; margin: 0 }
              div { border: 2pt solid orange }
              span { position: absolute; color: transparent }
            </style>
            <div style="color: transparent">unseen</div>
            """;

        var covered = await Renderers.RenderAsync(style + "<div>high<span>abspos</span>way</div><div>last</div>");
        var bare = await Renderers.RenderAsync(style + "<div>highway</div><div>last</div>");

        var page = Ghostscript.Render(covered, 72).Should().ContainSingle().Subject;
        page.PercentDifferentFrom(Ghostscript.Render(bare, 72).Should().ContainSingle().Subject).Should().Be(0);
    }

    /// <summary>The labels of a drawing are placed from its own corner, and the page has a line with the same word there.</summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Words_of_a_drawing_do_not_go_into_a_line_of_the_page(string reader)
    {
        const string html = """
            <style>body { font: 11pt/15pt 'Liberation Sans'; margin: 0 } p { margin: 0 }</style>
            <p>Cost 100 more</p>
            <p>Next line</p>
            <svg width="300" height="200"><text x="60" y="52" font-size="11">100</text><text x="60" y="150" font-size="11">label</text></svg>
            """;

        var pdf = await Renderers.RenderAsync(html);

        Readers.Words(reader, pdf).Should().ContainSingle().Which.Should().Equal(WordsOf(html));
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    [Arguments(Readers.Pdfium, "; opacity: 0.5")]
    [Arguments(Readers.Ghostscript, "; opacity: 0.5")]
    public async Task Words_round_a_colour_glyph_read_in_the_order_of_the_HTML(string reader, string style = "")
    {
        var html = $$"""
            <style>body { font: 11pt 'Liberation Sans', 'Pinata Colour V0'; margin: 0 } td { border: 1pt solid black; padding: 3pt }</style>
            <p>Above 😀😁 the table.</p>
            <table style="border-spacing: 2pt{{style}}"><tr><td>First 😀😀 cell</td><td>Second 😁 cell</td></tr></table>
            <p>Below 😁 it.</p>
            """;
        var options = Renderers.Options();
        options.Fonts.Add(await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "ColourFonts", "PinataColourV0.ttf")));

        var pdf = await Renderers.RenderAsync(html, new HtmlDocumentRenderer(options));

        Readers.Words(reader, pdf).Should().ContainSingle().Which.Should().Equal(WordsOf(html));
        Readers.Render(reader, pdf, 72).Should().ContainSingle().Which.BoundsOf((0, 255, 0)).Should().NotBeNull();
    }

    /// <summary>A reader colours the whole of a pixel that the edge of the page's content cuts, so text that ends just before the edge can show.</summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Text_cut_by_the_edge_of_the_page_stays_under_what_is_painted_later(string reader)
    {
        const string html = """
            <style>@page { margin: 10pt } body { margin: 0; font: 11pt 'Liberation Sans' } p { margin: 0 0 0 -6pt }</style>
            <p>■</p>
            <div style="position: absolute; top: -5pt; left: -5pt; width: 100pt; height: 50pt; background: white"></div>
            """;

        var pdf = await Renderers.RenderAsync(html);

        Readers.Render(reader, pdf, 100).Should().ContainSingle().Which.Rgb.Should().OnlyContain(level => level == 255);
    }

    /// <summary>PdfPinata makes a font with no bold face bold with a line round each glyph, and a form takes over the state it is drawn in.</summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Faded_text_after_text_that_is_made_bold_is_not_bold(string reader)
    {
        const string style = "<style>body { font: 20pt 'Liberation Sans'; margin: 0 } div { opacity: 0.5 } b { font-family: 'Source Code Pro' }</style>";

        var afterBold = await Renderers.RenderAsync(style + "<b>MMM</b><div>faded</div>");
        var alone = await Renderers.RenderAsync(style + "<b style='color: white; font-weight: normal'>MMM</b><div>faded</div>");

        var page = Readers.Render(reader, afterBold, 72).Should().ContainSingle().Subject;
        page.Without(0, 0, page.Width, 65).PercentDifferentFrom(Readers.Render(reader, alone, 72).Should().ContainSingle().Subject).Should().Be(0);
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task A_background_cut_to_text_is_not_painted_where_there_is_no_text(string reader)
    {
        var pdf = await Renderers.RenderAsync("""
            office<span style="border: 1pt solid white; color: white; background: linear-gradient(red, red); background-clip: text"><svg width="120" height="40"></svg></span>
            """);

        Readers.Render(reader, pdf, 72).Should().ContainSingle().Which.BoundsOf((255, 0, 0)).Should().BeNull();
    }

    /// <summary>In a PDF a glyph takes the place of a glyph beneath it in the same text object, also where the upper one is clear.</summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Clear_text_does_not_erase_its_shadow(string reader)
    {
        var shadow = await Renderers.RenderAsync("<p style='color: transparent; text-shadow: 0 0 red'>one two three</p>");
        var text = await Renderers.RenderAsync("<p style='color: red'>one two three</p>");

        var page = Readers.Render(reader, shadow, 72).Should().ContainSingle().Subject;
        page.PercentDifferentFrom(Readers.Render(reader, text, 72).Should().ContainSingle().Subject).Should().Be(0);
    }

    /// <summary>A faded part is a form, and its text is written as it is drawn. Ghostscript lets a text object erase only where clear text came before.</summary>
    [Test]
    [Arguments(Readers.Pdfium, "")]
    [Arguments(Readers.Ghostscript, "")]
    [Arguments(Readers.Pdfium, "letter-spacing: 2pt")]
    [Arguments(Readers.Ghostscript, "letter-spacing: 2pt")]
    public async Task Clear_text_in_a_faded_part_does_not_erase_its_shadow(string reader, string style)
    {
        const string line = "<p>one two three</p><div style='height: 2pt; background: blue'></div>";
        var faded = $"<div style='opacity: 0.5; {style}'>{line}{line}</div>";

        var shadow = await Renderers.RenderAsync("<style>p { color: transparent; text-shadow: 0 0 red }</style>" + faded);
        var text = await Renderers.RenderAsync("<style>p { color: red }</style>" + faded);

        var page = Readers.Render(reader, shadow, 72).Should().ContainSingle().Subject;
        page.PercentDifferentFrom(Readers.Render(reader, text, 72).Should().ContainSingle().Subject).Should().Be(0);
    }

    private static string[] WordsOfBody(string html) => WordsOf(html[html.IndexOf("<body", StringComparison.Ordinal)..]);

    private static string[] WordsOf(string html) => Renderers.Words(WebUtility.HtmlDecode(Markup().Replace(html, " ")));

    [GeneratedRegex("<style>.*?</style>|<[^>]*>", RegexOptions.Singleline)]
    private static partial Regex Markup();
}
