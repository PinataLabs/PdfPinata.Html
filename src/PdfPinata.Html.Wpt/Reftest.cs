using System.Net;
using System.Text.RegularExpressions;

namespace PdfPinata.Html.Wpt;

internal sealed record Link(string Path, bool Match);

/// <summary>How far two pictures may differ, each range inclusive.</summary>
internal readonly record struct Fuzzy(int LeastDifference, int MostDifference, int LeastPixels, int MostPixels)
{
    public bool Allows(int difference, int pixels) =>
        pixels == 0 && (LeastPixels == 0 || LeastDifference == 0)
        || difference >= LeastDifference && difference <= MostDifference && pixels >= LeastPixels && pixels <= MostPixels;
}

/// <summary>What a test or a reference says about itself.</summary>
internal sealed partial record Reftest(string Path, IReadOnlyList<Link> Links, bool Print, string? NotRun,
    IReadOnlyDictionary<string, Fuzzy> Fuzzies, IReadOnlyDictionary<string, IReadOnlyList<(int First, int Last)>> Pages)
{
    private const string AnyReference = "";

    public static Reftest Parse(string path, string source)
    {
        source = Comment().Replace(source, "");
        var folder = Checkout.FolderOf(path);
        var links = Tags().Matches(source).Select(tag => Attributes(tag.Value))
            .Where(tag => tag.ContainsKey("href") && tag.GetValueOrDefault("rel")?.Trim().ToLowerInvariant() is "match" or "mismatch")
            .Select(tag => new Link(Checkout.Resolve(folder, tag["href"]), tag["rel"].Trim().Equals("match", StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        var fuzzies = new Dictionary<string, Fuzzy>();
        var pages = new Dictionary<string, IReadOnlyList<(int, int)>>();
        var print = PrintName().IsMatch(path);
        foreach (var meta in Tags().Matches(source).Select(tag => Attributes(tag.Value)))
        {
            if (!meta.TryGetValue("name", out var name) || !meta.TryGetValue("content", out var content))
                continue;
            switch (name.ToLowerInvariant())
            {
                case "fuzzy":
                    var (reference, allowed) = Keyed(folder, content, AnyReference);
                    fuzzies[reference] = ParseFuzzy(allowed);
                    break;
                case "reftest-pages":
                    var (file, ranges) = Keyed(folder, content, path);
                    pages[file] = ranges.Split(',').Select(ParseRange).ToArray();
                    break;
                case "flags":
                    print |= content.Split(' ').Contains("paged");
                    break;
            }
        }

        var notRun = source.Contains("testharness.js", StringComparison.Ordinal) ? "checks itself with script"
            : Script().IsMatch(source) ? "needs script"
            : null;
        return new Reftest(path, links, print, notRun, fuzzies, pages);
    }

    public Fuzzy FuzzyFor(string reference) =>
        Fuzzies.TryGetValue(reference, out var own) ? own : Fuzzies.GetValueOrDefault(AnyReference);

    public bool Wants(string file, int page) =>
        !Pages.TryGetValue(file, out var ranges) || ranges.Any(range => range.First <= page && page <= range.Last);

    private static (string Key, string Value) Keyed(string folder, string content, string otherwise)
    {
        var colon = content.LastIndexOf(':');
        return colon < 0 ? (otherwise, content) : (Checkout.Resolve(folder, content[..colon]), content[(colon + 1)..]);
    }

    private static Fuzzy ParseFuzzy(string value)
    {
        (int Least, int Most) difference = default, pixels = default;
        foreach (var (part, index) in value.Split(';').Select((part, index) => (part, index)))
        {
            var equals = part.IndexOf('=');
            var (least, most) = ParseRange(part[(equals + 1)..]);
            if (equals < 0 ? index == 0 : part[..equals].Trim() == "maxDifference")
                difference = (least, most);
            else
                pixels = (least, most);
        }
        return new Fuzzy(difference.Least, difference.Most, pixels.Least, pixels.Most);
    }

    private static (int First, int Last) ParseRange(string range)
    {
        var ends = range.Split('-', StringSplitOptions.TrimEntries);
        var first = ends[0].Length == 0 ? 0 : int.Parse(ends[0]);
        return (first, ends.Length == 1 ? first : ends[1].Length == 0 ? int.MaxValue : int.Parse(ends[1]));
    }

    private static Dictionary<string, string> Attributes(string tag)
    {
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match attribute in Attribute().Matches(tag))
            attributes.TryAdd(attribute.Groups["name"].Value, WebUtility.HtmlDecode(attribute.Groups["value"].Value));
        return attributes;
    }

    [GeneratedRegex(@"<(?:\w+:)?(?:link|meta)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Tags();

    [GeneratedRegex("""(?<name>[a-zA-Z-]+)\s*=\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)'|(?<value>[^\s"'>]+))""")]
    private static partial Regex Attribute();

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"<(?:\w+:)?script\b|\breftest-wait\b", RegexOptions.IgnoreCase)]
    private static partial Regex Script();

    // The names the web-platform-tests' own manifest takes for print tests.
    [GeneratedRegex(@"-print(?:\.[^/]*)?\.\w+$|/print/")]
    private static partial Regex PrintName();
}
