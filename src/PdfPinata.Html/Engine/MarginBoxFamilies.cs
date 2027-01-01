using System.Text.RegularExpressions;

namespace PdfPinata.Html.Engine;

/// <summary>
/// The font families the <c>@page</c> rules of a document name, for its page margin boxes. The engine
/// asks nothing of its host for a family of a margin box that is not there, and its CSS parser is not
/// public, so this reads the <c>style</c> elements itself.
/// </summary>
internal static partial class MarginBoxFamilies
{
    public static IEnumerable<string> NamedIn(string html) =>
        from sheet in StyleElement().Matches(html)
        from rule in PageOrMarginRule().Matches(Comment().Replace(sheet.Groups["css"].Value, " "))
        from declaration in FontDeclaration().Matches(rule.Groups["declarations"].Value)
        from family in FamiliesOf(declaration.Groups["shorthand"].Success, declaration.Groups["value"].Value)
        select family;

    private static IEnumerable<string> FamiliesOf(bool shorthand, string value)
    {
        value = value.Replace("!important", "", StringComparison.OrdinalIgnoreCase);
        if (value.Contains("var(", StringComparison.OrdinalIgnoreCase))
            return [];
        if (shorthand)
        {
            // The families of the font shorthand follow its size, which it has to give.
            var size = FontSize().Match(value);
            if (!size.Success)
                return [];
            value = value[(size.Index + size.Length)..];
        }
        return value.Split(',').Select(family => family.Trim().Trim('"', '\'').Trim()).Where(family => family.Length > 0);
    }

    // Both are run over the whole document, so they may not backtrack: a document of unclosed openings would take quadratic time.
    [GeneratedRegex("<style\\b[^>]*>(?<css>.*?)</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.NonBacktracking)]
    private static partial Regex StyleElement();

    [GeneratedRegex("/\\*.*?\\*/", RegexOptions.Singleline | RegexOptions.NonBacktracking)]
    private static partial Regex Comment();

    [GeneratedRegex("(?<=@(?:page\\b[^{};]*|(?:top|right|bottom|left)(?:-[a-z]+){1,2}\\s*))\\{(?<declarations>[^{}]*)", RegexOptions.IgnoreCase)]
    private static partial Regex PageOrMarginRule();

    [GeneratedRegex("(?:^|;)\\s*font(?:-family|(?<shorthand>))\\s*:(?<value>(?:\"[^\"]*\"|'[^']*'|[^;\"'])+)", RegexOptions.IgnoreCase)]
    private static partial Regex FontDeclaration();

    [GeneratedRegex("(?:(?<![\\w.-])(?:\\d*\\.)?\\d+(?:pt|px|pc|mm|cm|in|q|em|ex|ch|rem|%)|\\b(?:xx-small|x-small|small|medium|large|x-large|xx-large|smaller|larger)\\b)(?:\\s*/\\s*[^\\s,]+)?\\s", RegexOptions.IgnoreCase)]
    private static partial Regex FontSize();
}
