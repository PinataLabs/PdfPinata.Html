using System.Globalization;
using System.Text;

namespace PdfPinata.Html.BrowserComparison;

internal static class Report
{
    public static string Write(string browser, IReadOnlyList<Comparison> comparisons)
    {
        var text = new StringBuilder($"Browser: {browser}\n\n");
        text.Append("| | pages: browser / package / PeachPDF | package differs from browser, each page | PeachPDF differs from browser, each page | words of only one |\n|---|---|---|---|---|\n");
        foreach (var comparison in comparisons)
        {
            var pages = comparison.Pages();
            text.Append(CultureInfo.InvariantCulture,
                $"| {comparison.Name} | {comparison.Browser.Pages.Count} / {comparison.Package.Pages.Count} / {comparison.Peach.Pages.Count} "
                + $"| {string.Join(", ", pages.Select(page => Percent(page.PackagePercent)))} | {string.Join(", ", pages.Select(page => Percent(page.PeachPercent)))} "
                + $"| {pages.Sum(page => page.OnlyInBrowser.Length)} / {pages.Sum(page => page.OnlyInPackage.Length)} |\n");
        }

        text.Append("\nFonts of each PDF, the browser's and then the package's:\n\n");
        foreach (var comparison in comparisons)
            text.Append($"- {comparison.Name}: {string.Join(", ", comparison.Browser.Fonts)} / {string.Join(", ", comparison.Package.Fonts)}\n");

        text.Append("\nWords that one page has and the other does not:\n\n");
        foreach (var comparison in comparisons)
            foreach (var (index, page) in comparison.Pages().Index().Where(page => page.Item.OnlyInBrowser.Length + page.Item.OnlyInPackage.Length > 0))
                text.Append($"- {comparison.Name}, page {index + 1}. Browser: {Some(page.OnlyInBrowser)}. Package: {Some(page.OnlyInPackage)}.\n");
        return text.ToString();
    }

    private static string Percent(double? value) => value?.ToString("0.00'%'", CultureInfo.InvariantCulture) ?? "no page";

    private static string Some(string[] words) => words.Length switch
    {
        0 => "none",
        <= 12 => string.Join(' ', words),
        _ => string.Join(' ', words.Take(12)) + $" and {words.Length - 12} more",
    };
}
