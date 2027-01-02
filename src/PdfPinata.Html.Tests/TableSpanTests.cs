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
    ];

    [Test]
    [MethodDataSource(nameof(Pages))]
    public async Task A_table_takes_no_memory_for_columns_that_HTML_does_not_allow(string html)
    {
        var (allocated, pdf) = await RenderAsync(html);

        allocated.Should().BeLessThan(Little);
        Renderers.Words(pdf)[0].Should().Contain("inside");
    }

    [Test]
    [Arguments("text/html")]
    [Arguments("text/css")]
    [Arguments(null)]
    public async Task Nor_does_a_table_in_a_frame_from_the_loader(string? type)
    {
        var (allocated, pdf) = await RenderAsync("<iframe src='https://example.com/frame'></iframe>", _ => new HtmlResource(Encoding.UTF8.GetBytes(Table), type));

        allocated.Should().BeLessThan(Little);
        Renderers.Words(pdf)[0].Should().Contain("inside");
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
    [Arguments("<!DOCTYPE html>")]
    [Arguments("")]
    public async Task A_page_with_too_many_columns_keeps_its_document_type(string type)
    {
        (await PictureAsync("9999", type)).Should().Equal(await PictureAsync("1000", type));
    }

    private static async Task<byte[]> PictureAsync(string span, string type = "")
    {
        var html = $"{type}<body style='font-size: 20pt'><table border><col span='{WebUtility.HtmlEncode(span)}' style='width: 60pt'><col style='width: 20pt'><tr><td>a<td>b<td>c</table>";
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
