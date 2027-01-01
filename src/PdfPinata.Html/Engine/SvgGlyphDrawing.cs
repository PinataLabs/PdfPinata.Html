using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PdfPinata.Html.Engine;

/// <summary>A document of the SVG table of a font, which can hold the drawings of many glyphs.</summary>
/// <remarks>
/// The engine refuses a drawing with too many elements or too many levels of them. It does not look at how
/// long their paths are, at what a mask or a pattern shows again, nor at how deep their styles nest.
/// </remarks>
internal sealed partial class SvgGlyphDrawing
{
    // So that a unit of cost is about one line or curve, as in a COLR glyph.
    private const int CharactersForAUnit = 8;

    private readonly XElement _root;
    private readonly Dictionary<string, XElement> _named = new(StringComparer.Ordinal);
    private readonly Dictionary<XElement, long> _costs = [];

    private SvgGlyphDrawing(XElement root)
    {
        _root = root;
        foreach (var element in root.DescendantsAndSelf())
        {
            if (element.Attribute("id") is { } id)
                _named.TryAdd(id.Value, element);
        }
    }

    /// <returns>
    /// Null for a document that no glyph is drawn from. It cannot be read, its styles nest too deeply, or it
    /// has text or another SVG drawing in it. OpenType allows neither, and both could name the font they are in.
    /// Nor does it allow a colour profile, and the engine takes as much memory as one says it needs.
    /// Nor is one with a marker drawn: a marker is drawn again at every point of a path, and an emoji has none.
    /// </returns>
    public static SvgGlyphDrawing? Read(string document)
    {
        try
        {
            // A guard of its own, because the engine reads the styles of each drawing by themselves.
            if (!new NestingGuard().CheckSvg(Encoding.UTF8.GetBytes(document)))
                return null;
            var root = XDocument.Parse(document).Root!;
            return root.DescendantsAndSelf().Any(IsRefused) ? null : new SvgGlyphDrawing(root);
        }
        catch (Exception e) when (e is XmlException or InvalidOperationException)
        {
            return null;
        }
    }

    private static bool IsRefused(XElement element) => element.Name.LocalName switch
    {
        "text" or "marker" or "color-profile" => true,
        var name => SvgImage.Loads(name) && element.Attributes()
            .Any(attribute => attribute.Value.Split(',', 2)[0].Contains("svg", StringComparison.OrdinalIgnoreCase)),
    };

    /// <summary>The work that the drawing of one glyph takes, with what it shows more than once counted each time.</summary>
    public long CostOf(string glyph)
    {
        _costs.Clear();
        return Cost(_root, _named.ContainsKey(glyph) ? glyph : null);
    }

    private long Cost(XElement element, string? only)
    {
        const long tooMuch = ColourFontCost.MostForAGlyph + 1;
        if (_costs.TryGetValue(element, out var known))
            return known;
        // What shows itself has no end.
        _costs[element] = tooMuch;
        var cost = 1L;
        foreach (var attribute in element.Attributes())
        {
            if (attribute.Value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                continue;
            cost += attribute.Value.Length / CharactersForAUnit;
            foreach (Match reference in Reference().Matches(attribute.Value))
            {
                if (_named.TryGetValue(reference.Groups["id"].Value, out var shown))
                    cost += Cost(shown, only);
                if (cost >= tooMuch)
                    return tooMuch;
            }
        }
        foreach (var child in element.Elements())
        {
            // The engine takes the other glyphs of the document out.
            if (only is null || child.Attribute("id")?.Value is not { } id || id == only || !GlyphName().IsMatch(id))
                cost += Cost(child, only);
            if (cost >= tooMuch)
                return tooMuch;
        }
        return _costs[element] = cost;
    }

    // The whole of an href, or a url() in a value.
    [GeneratedRegex("""^\s*#(?<id>.+?)\s*$|url\(\s*["']?#(?<id>[^"')]+)""")]
    private static partial Regex Reference();

    [GeneratedRegex(@"^glyph\d+$")]
    private static partial Regex GlyphName();
}
