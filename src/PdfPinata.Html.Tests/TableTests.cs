using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class TableTests
{
    [Test]
    public async Task A_table_longer_than_a_page_continues_on_the_next_with_its_header_and_no_row_lost_or_repeated()
    {
        var rows = Enumerable.Range(1, 100).Select(row => $"row{row:000}").ToArray();
        var html = $$"""
            <style>
              @page { size: 300pt 300pt; margin: 30pt }
              body { font: 10pt 'Liberation Sans'; margin: 0 }
              td, th { padding: 2pt; border-bottom: 1pt solid #888 }
            </style>
            <table><thead><tr><th>Heading</th></tr></thead><tbody>{{string.Concat(rows.Select(row => $"<tr><td>{row}</td></tr>"))}}</tbody></table>
            """;

        var pages = Renderers.Words(await Renderers.RenderAsync(html));

        pages.Count.Should().BeGreaterThan(3);
        pages.Should().AllSatisfy(words => words[0].Should().Be("Heading"));
        pages.SelectMany(words => words.Skip(1)).Should().Equal(rows);
    }
}
