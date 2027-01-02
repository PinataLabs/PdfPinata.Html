using System.Net;
using System.Text;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// The engine makes room for each column that one element says it is, and HTML allows 1000. No other
/// test may run, because what is allocated is counted for the whole process.
/// </summary>
[NotInParallel]
public class TableSpanTests
{
    // Without the limit each of these takes over 200 MB, and a thousand times as many columns a thousand times that.
    private const int Many = 2_000_000;
    private const long Little = 100_000_000;

    private static readonly string Table = $"<table><col span={Many}><tr><td>inside</table>";

    /// <summary>What follows is the text of a style. Once the page is written anew it is HTML, because the form is then in a form and is left out.</summary>
    private const string HiddenInAStyle = "<p span=1001><form><math><mtext></form><form><mglyph><style></math>";

    public static IEnumerable<string> Pages() =>
    [
        Table,
        $"<table><CoLgRoUp SPAN=' +{Many}'><tr><td>inside</table>",
        "<table><col span='2,000,000.00'><tr><td>inside</table>",
        "<table><col span='200000000%'><tr><td>inside</table>",
        $"<table><col><tr><td colspan={Many}>inside</table>",
        $"<table><tr><td colspan={Many}>inside<td colspan={Many}>too</table>",
        $"<div style='display: table'><p style='display: table-column' span={Many}></p>inside</div>",
        $"<div><template shadowrootmode=open>{Table}</template></div>",
        $"<svg width=200 height=200><foreignObject width=200 height=200>{Table}</foreignObject></svg>",
        $"<iframe srcdoc=\"{Table}\"></iframe>",
        $"<iframe srcdoc=\"<iframe srcdoc='{Table}'></iframe>\"></iframe>",
        $"<iframe src='data:text/html,{Table}'></iframe>",
        $"<iframe src='data:text/html;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(Table))}'></iframe>",
        // These have the table only once the page is written anew, for the element with the other number.
        $"<p span=1001><noscript>{WebUtility.HtmlEncode(Table)}</noscript>",
        HiddenInAStyle + Table,
    ];

    [Test]
    [MethodDataSource(nameof(Pages))]
    public async Task A_table_takes_no_memory_for_columns_that_HTML_does_not_allow(string html)
    {
        var (allocated, pdf) = await RenderAsync(html);

        allocated.Should().BeLessThan(Little);
        Pdfium.Text(pdf)[0].Should().Contain("inside");
    }

    [Test]
    public async Task HTML_that_hides_a_table_too_many_times_is_refused()
    {
        var hidden = string.Concat(Enumerable.Repeat(HiddenInAStyle, 10));

        var render = () => Renderers.RenderAsync(hidden + Table);

        await render.Should().ThrowAsync<InvalidOperationException>().WithMessage("*malformed*");
    }

    [Test]
    [Arguments("text/html")]
    [Arguments("text/css")]
    [Arguments(null)]
    public async Task Nor_does_a_table_in_a_frame_from_the_loader(string? type)
    {
        var (allocated, pdf) = await RenderAsync("<iframe src='https://example.com/frame'></iframe>", _ => new HtmlResource(Encoding.UTF8.GetBytes(Table), type));

        allocated.Should().BeLessThan(Little);
        Pdfium.Text(pdf)[0].Should().Contain("inside");
    }

    /// <summary>The expected numbers follow the rules for parsing non-negative integers of the HTML Standard.</summary>
    [Test]
    [Arguments("1001", "1000")]
    [Arguments("0002000", "1000")]
    [Arguments("99999999999", "1000")]
    [Arguments("\t\n\f +2000", "1000")]
    [Arguments("2000abc", "1000")]
    [Arguments("2,000", "2")]
    [Arguments("2.0000", "2")]
    [Arguments("0,002,000", "1")]
    [Arguments("-2000", "1")]
    [Arguments("-99999999999", "1")]
    [Arguments("\v2000", "1")]
    [Arguments("+ 2000", "1")]
    public async Task A_number_of_columns_past_the_limit_is_read_as_HTML_reads_it(string span, string same)
    {
        (await PictureAsync(span)).Should().Equal(await PictureAsync(same));
    }

    [Test]
    public async Task The_numbers_that_these_are_compared_with_do_not_look_the_same()
    {
        var (one, two, most) = (await PictureAsync("1"), await PictureAsync("2"), await PictureAsync("1000"));

        two.Should().NotEqual(one);
        most.Should().NotEqual(one).And.NotEqual(two);
    }

    /// <summary>The name of the standard says how the page is laid out, and a page with such a number is written anew for the engine.</summary>
    [Test]
    [Arguments("<!DOCTYPE HTML PUBLIC '-//W3C//DTD HTML 4.01 Transitional//EN'>")]
    [Arguments("<!DOCTYPE HTML PUBLIC '-//W3C//DTD HTML 4.01 Transitional//EN' 'http://www.w3.org/TR/html4/loose.dtd'>")]
    [Arguments("<!DOCTYPE HTML PUBLIC '-//W3C//DTD HTML 4.01 Transitional//EN' ''>")]
    [Arguments("<!DOCTYPE HTML PUBLIC '-//W3C//DTD HTML 4.01//EN' 'http://www.w3.org/TR/html4/strict.dtd'>")]
    [Arguments("<!DOCTYPE html PUBLIC '-//W3C//DTD XHTML 1.0 Transitional//EN' 'http://www.w3.org/TR/xhtml1/DTD/xhtml1-transitional.dtd'>")]
    [Arguments("<!DOCTYPE html SYSTEM 'about:legacy-compat'>")]
    [Arguments("<!DOCTYPE html SYSTEM 'http://www.ibm.com/data/dtd/v11/ibmxhtml1-transitional.dtd'>")]
    [Arguments("<!DOCTYPE html PUBLIC>")]
    [Arguments("<!DOCTYPE html>")]
    [Arguments("")]
    public async Task A_page_with_too_many_columns_is_laid_out_in_the_mode_of_its_document_type(string type)
    {
        (await PictureAsync("9999", type)).Should().Equal(await PictureAsync("1000", type));
    }

    [Test]
    public async Task The_document_types_do_not_all_look_the_same()
    {
        var quirks = await PictureAsync("1");
        var limited = await PictureAsync("1", "<!DOCTYPE HTML PUBLIC '-//W3C//DTD HTML 4.01 Transitional//EN' ''>");
        var none = await PictureAsync("1", "<!DOCTYPE html>");

        limited.Should().NotEqual(quirks).And.NotEqual(none);
        none.Should().NotEqual(quirks);
    }

    [Test]
    public async Task A_page_with_too_many_columns_keeps_what_is_for_readers_without_scripts()
    {
        var pdf = await Renderers.RenderAsync("<p span=9999>a<noscript>1 &lt;b&gt; 2 &amp;amp; 3</noscript>");

        Renderers.Words(pdf)[0].Should().Equal("a1", "<b>", "2", "&amp;", "3");
    }

    /// <summary>The engine does not say whether it asks for a style sheet or for the page of a frame.</summary>
    [Test]
    public async Task A_style_sheet_with_the_text_of_a_table_is_used_as_it_is()
    {
        const string sheet = "/* <table><col span=9999> */ div > p { color: red; font-size: 40pt }";
        const string text = "<link rel=stylesheet href='https://example.com/a.css'><div><p>text</p></div>";
        var loader = (Uri address) => new HtmlResource(Encoding.UTF8.GetBytes(address.AbsolutePath == "/a.css" ? sheet : "<p>framed"));

        // The same address can also be the page of a frame.
        foreach (var frame in new[] { "frame", "a.css" })
        {
            var pdf = (await RenderAsync($"{text}<iframe src='https://example.com/{frame}'></iframe>", loader)).Pdf;

            Pdfium.Render(pdf, 72)[0].Rgb.Chunk(3).Should().Contain(pixel => pixel[0] == 255 && pixel[1] == 0 && pixel[2] == 0);
        }
    }

    // A picture of one red point. How far it is from the bottom of its cell depends on the mode of the page.
    private const string Dot = "data:image/gif;base64,R0lGODlhAQABAIAAAP8AAP8AACwAAAAAAQABAAACAkQBADs=";

    private static async Task<byte[]> PictureAsync(string span, string type = "")
    {
        var html = $"{type}<body style='font-size: 20pt'><p style='border: 1pt solid'>x<table border><col span='{WebUtility.HtmlEncode(span)}' style='width: 60pt'><col style='width: 20pt'><tr><td>a<td>b<td>c<tr><td><img src='{Dot}' style='width: 9pt'></table>";
        return Pdfium.Render(await Renderers.RenderAsync(html), dpi: 72)[0].Rgb;
    }

    private static async Task<(long Allocated, byte[] Pdf)> RenderAsync(string html, Func<Uri, HtmlResource>? loader = null)
    {
        var renderer = new HtmlDocumentRenderer(Renderers.Options(loader));
        // The first call of a process takes much more than another.
        await renderer.RenderAsync("<p>x", new PdfDocument());
        var document = new PdfDocument();
        var before = GC.GetTotalAllocatedBytes();
        await renderer.RenderAsync(html, document);
        return (GC.GetTotalAllocatedBytes() - before, Renderers.Save(document));
    }
}
