using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using PeachBrackets.Dom;

namespace PdfPinata.Html.Engine;

/// <summary>
/// The font families that the text of a document names: its HTML, its style sheets and its SVG images.
/// </summary>
/// <remarks>
/// The engine is the one that knows which families text asks for. For SVG text and page margin boxes
/// it tells its host of a missing one only if the host named that family to it before. So what
/// <see cref="Read"/> finds may hold too much, such as a name in a rule that nothing uses, but not
/// too little.
/// </remarks>
internal sealed partial class NamedFamilies
{
    private const int LongestValue = 1000, MostWords = 8;

    private readonly List<string[][]> _lists = [];
    private readonly List<string> _marginBoxDeclarations = [];
    private readonly Dictionary<string, string> _customProperties = [];

    /// <summary>Whether there is SVG text, as far as the text shows.</summary>
    public bool HasSvgText { get; private set; }

    /// <summary>Takes in the HTML, a style sheet or an SVG image.</summary>
    /// <returns>Each name that may be a font family.</returns>
    public IEnumerable<string> Read(string text, bool isStyleSheet)
    {
        foreach (var css in isStyleSheet ? [text] : StyleElement().Matches(text).Select(element => element.Groups["css"].Value))
            ReadPageRules(Comment().Replace(css, " "));
        if (isStyleSheet)
            return Names(text);

        HasSvgText |= text.Contains("<text", StringComparison.OrdinalIgnoreCase);
        // An attribute can hold its quotes, and a srcdoc its elements, as character references.
        return Names(text).Concat(text.Contains('&') ? Names(WebUtility.HtmlDecode(text)) : []);
    }

    public bool Name(string family) => _lists.Any(list => list.Any(entry => entry.Contains(family, StringComparer.OrdinalIgnoreCase)));

    /// <summary>What may be the families that follow one, for each list that names it.</summary>
    public IEnumerable<IEnumerable<string>> ListsAfter(string family) =>
        _lists.Select(list => list.SkipWhile(entry => !entry.Contains(family, StringComparer.OrdinalIgnoreCase)).Skip(1).SelectMany(entry => entry));

    /// <summary>
    /// The lists that the <c>@page</c> rules name for page margin boxes. The public object model of
    /// the engine's CSS has no margin boxes, so the rules are found here, and the engine reads the declarations in them.
    /// </summary>
    public IEnumerable<(string[] Families, string? Variable)> MarginBoxLists() =>
        from declarations in _marginBoxDeclarations
        let variable = Variable().Match(declarations)
        let families = FamiliesOf(Substitute(declarations))
        where families.Length > 0
        select (families, variable.Success ? $"var({variable.Groups["name"].Value})" : null);

    private IEnumerable<string> Names(string text)
    {
        for (var declaration = FontDeclaration().Match(text); declaration.Success;)
        {
            var next = declaration.NextMatch();
            var value = text.AsSpan(declaration.Index + declaration.Length);
            value = value[..Math.Min(next.Success ? next.Index - declaration.Index - declaration.Length : value.Length, LongestValue)];
            declaration = next;
            var end = value.IndexOfAny(";{}<>");
            var list = EntriesOf((end < 0 ? value : value[..end]).ToString()).ToArray();
            _lists.Add(list);
            foreach (var name in list.SelectMany(entry => entry))
                yield return name;
        }
    }

    /// <summary>The families of a value, each with the names it may go by: the last words of <c>bold 9pt My Font</c> are one.</summary>
    private static IEnumerable<string[]> EntriesOf(string value)
    {
        foreach (Match entry in Entry().Matches(value))
        {
            if (entry.Groups["quoted"] is { Success: true } quoted)
            {
                var name = Unescape(quoted.Value);
                yield return [name, Spaces().Replace(name, " ").Trim()];
                if (quoted.Value.AsSpan().ContainsAny("\"',"))
                {
                    foreach (var inner in EntriesOf(quoted.Value))
                        yield return inner;
                }
            }
            else if (!entry.Groups["call"].Success)
            {
                var words = Unescape(Spaces().Replace(entry.Groups["words"].Value, " ").Trim()).Split(' ');
                yield return Enumerable.Range(Math.Max(0, words.Length - MostWords), Math.Min(words.Length, MostWords))
                    .Select(first => string.Join(' ', words[first..])).Where(name => name.Length > 0).ToArray();
            }
        }
    }

    private static string Unescape(string name) => !name.Contains('\\') ? name : Escape().Replace(name, escape =>
        escape.Groups["code"] is { Success: true } code
            ? char.ConvertFromUtf32(int.Parse(code.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) is var rune && System.Text.Rune.IsValid(rune) ? rune : 0xfffd)
            : escape.Groups["character"].Value);

    private void ReadPageRules(string css)
    {
        _marginBoxDeclarations.AddRange(PageOrMarginRule().Matches(css).Select(rule => rule.Groups["declarations"].Value)
            .Where(declarations => declarations.Contains("font", StringComparison.OrdinalIgnoreCase)));
        foreach (Match rule in RootRule().Matches(css))
        {
            foreach (Match property in CustomProperty().Matches(rule.Groups["declarations"].Value))
                _customProperties[property.Groups["name"].Value] = property.Groups["value"].Value.Trim();
        }
    }

    private string Substitute(string declarations)
    {
        // A few properties that each name another one many times would make a text of any length.
        const int deepest = 10, longest = 10_000;
        for (var depth = 0; depth < deepest && declarations.Length < longest && Variable().IsMatch(declarations); depth++)
            declarations = Variable().Replace(declarations, variable => _customProperties.GetValueOrDefault(variable.Groups["name"].Value)
                ?? (variable.Groups["fallback"] is { Success: true } fallback ? fallback.Value : "var()"));
        return declarations;
    }

    private static string[] FamiliesOf(string declarations)
    {
        var sheet = new CssStyleSheet();
        sheet.ReplaceSync($"p {{ {declarations} }}");
        var value = sheet.CssRules.OfType<CssStyleRule>().FirstOrDefault()?.Style.GetPropertyValue("font-family") ?? "";
        if (value.Contains("var(", StringComparison.OrdinalIgnoreCase))
            return [];
        return FamilyName().Matches(value).Select(name => name.Value.Trim().Trim('"')).Where(name => name.Length > 0).ToArray();
    }

    // These may not backtrack: a document of unclosed openings would take quadratic time.
    // The first alternative takes an HTML comment whole, with any style element in it.
    [GeneratedRegex("<!--.*?-->|<style\\b[^>]*>(?<css>.*?)</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.NonBacktracking)]
    private static partial Regex StyleElement();

    [GeneratedRegex("/\\*.*?\\*/", RegexOptions.Singleline | RegexOptions.NonBacktracking)]
    private static partial Regex Comment();

    [GeneratedRegex("(?:\\bfont|\\bfont-family|--[\\w-]+)\\s*[:=]", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex FontDeclaration();

    [GeneratedRegex("(?<=@(?:page\\b[^{};]*|(?:top|right|bottom|left)(?:-[a-z]+){1,2}\\s*))\\{(?<declarations>(?:\"[^\"]*\"|'[^']*'|[^{}@\"'])*)", RegexOptions.IgnoreCase)]
    private static partial Regex PageOrMarginRule();

    // Of the custom properties, a page takes those of the root element.
    [GeneratedRegex("(?::root|\\bhtml)\\b[^{}]*\\{(?<declarations>[^{}]*)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex RootRule();

    [GeneratedRegex("(?<name>--[\\w-]+)\\s*:(?<value>[^;]*)", RegexOptions.NonBacktracking)]
    private static partial Regex CustomProperty();

    [GeneratedRegex("var\\(\\s*(?<name>--[\\w-]+)\\s*(?:,(?<fallback>[^()]*))?\\)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex Variable();

    [GeneratedRegex("\"[^\"]*\"|[^,\"]+")]
    private static partial Regex FamilyName();

    [GeneratedRegex("\"(?<quoted>[^\"]*)\"|'(?<quoted>[^']*)'|(?<words>[^\"',:=/!()]+)(?<call>\\()?")]
    private static partial Regex Entry();

    [GeneratedRegex("\\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex("\\\\(?:(?<code>[0-9a-f]{1,6})\\s?|(?<character>.))", RegexOptions.IgnoreCase)]
    private static partial Regex Escape();
}
