using System.Text.RegularExpressions;
using PeachBrackets.Dom;

namespace PdfPinata.Html.Engine;

/// <summary>
/// The font families the <c>@page</c> rules of a document name, for its page margin boxes. The engine
/// asks nothing of its host for a family of a margin box that is not there, and the public object
/// model of its CSS leaves margin boxes out. So this finds the rules in the <c>style</c> elements
/// itself, and the engine reads the declarations in them.
/// </summary>
internal static partial class MarginBoxFamilies
{
    /// <summary>The families of each rule that names any, in the order of its list.</summary>
    public static IEnumerable<string[]> ListsIn(string html) =>
        from sheet in StyleElement().Matches(html)
        from rule in PageOrMarginRule().Matches(Comment().Replace(sheet.Groups["css"].Value, " "))
        let families = FamiliesOf(rule.Groups["declarations"].Value)
        where families.Length > 0
        select families;

    private static string[] FamiliesOf(string declarations)
    {
        if (!declarations.Contains("font", StringComparison.OrdinalIgnoreCase))
            return [];
        var sheet = new CssStyleSheet();
        sheet.ReplaceSync($"p {{ {declarations} }}");
        var value = sheet.CssRules.OfType<CssStyleRule>().FirstOrDefault()?.Style.GetPropertyValue("font-family") ?? "";
        if (value.Contains("var(", StringComparison.OrdinalIgnoreCase))
            return [];
        return FamilyName().Matches(value).Select(name => name.Value.Trim().Trim('"')).Where(name => name.Length > 0).ToArray();
    }

    // Each is run over the whole document, so it may not backtrack: a document of unclosed openings would take quadratic time.
    // The first alternative takes an HTML comment whole, with any style element in it.
    [GeneratedRegex("<!--.*?-->|<style\\b[^>]*>(?<css>.*?)</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.NonBacktracking)]
    private static partial Regex StyleElement();

    [GeneratedRegex("/\\*.*?\\*/", RegexOptions.Singleline | RegexOptions.NonBacktracking)]
    private static partial Regex Comment();

    [GeneratedRegex("(?<=@(?:page\\b[^{};]*|(?:top|right|bottom|left)(?:-[a-z]+){1,2}\\s*))\\{(?<declarations>(?:\"[^\"]*\"|'[^']*'|[^{}@\"'])*)", RegexOptions.IgnoreCase)]
    private static partial Regex PageOrMarginRule();

    [GeneratedRegex("\"[^\"]*\"|[^,\"]+")]
    private static partial Regex FamilyName();
}
