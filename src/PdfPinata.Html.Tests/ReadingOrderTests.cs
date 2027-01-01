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
    public async Task Text_written_from_the_right_reads_in_the_order_of_the_HTML(string family, string text)
    {
        var html = $"<style>body {{ font: 14pt '{family}'; margin: 0 }}</style><p dir='rtl'>{text}</p>";

        var pdf = await Renderers.RenderAsync(html);

        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal(Renderers.Words(text));
    }

    /// <summary>
    /// The vowel sign i is drawn before the letter it follows. Ghostscript's text device does not
    /// read the text of a cluster, so PDFium is the only reader of the tests that can check this.
    /// </summary>
    [Test]
    public async Task Devanagari_reads_as_it_is_written()
    {
        const string text = "किताब हिन्दी क्षत्रिय";

        var pdf = await Renderers.RenderAsync($"<p style=\"font: 14pt 'Noto Sans Devanagari'\">{text}</p>");

        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal(Renderers.Words(text));
    }

    /// <summary>
    /// The engine draws a table before the text of the blocks around it, so the invoice's text is not
    /// in the order of its HTML from end to end. It is every word of the HTML, each as often as the
    /// HTML has it, and in the order PeachPDF writes them.
    /// </summary>
    [Test]
    public async Task The_invoice_has_the_words_of_its_HTML_in_the_order_PeachPdf_writes_them()
    {
        var html = Renderers.Document("01-invoice");

        var words = Renderers.Words(await Renderers.RenderAsync(html)).Should().ContainSingle().Subject;

        words.Order(StringComparer.Ordinal).Should().Equal(WordsOf(html[html.IndexOf("<body", StringComparison.Ordinal)..]).Order(StringComparer.Ordinal));
        words.Should().Equal(Renderers.Words(await Renderers.RenderWithPeachPdfAsync(html)).Should().ContainSingle().Subject);
    }

    private static string[] WordsOf(string html) => Renderers.Words(WebUtility.HtmlDecode(Markup().Replace(html, " ")));

    [GeneratedRegex("<style>.*?</style>|<[^>]*>", RegexOptions.Singleline)]
    private static partial Regex Markup();
}
