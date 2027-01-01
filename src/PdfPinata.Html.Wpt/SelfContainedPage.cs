using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace PdfPinata.Html.Wpt;

/// <summary>
/// A test as one piece of HTML, with the style sheets, images, fonts and frames it names put into
/// <c>data:</c> URIs, because those are all the renderer loads.
/// </summary>
/// <remarks>
/// Issue #3 gives the renderer a loader of the caller's. This class then goes, and the loader
/// answers from <see cref="Checkout.Read"/> with <see cref="ContentType"/>. Until then a srcset, and
/// an address with an escape or without an end, is not found.
/// </remarks>
internal sealed partial class SelfContainedPage(Checkout checkout)
{
    private const int DeepestFile = 5;

    // The tests count on the 16 pixels of every browser, and the engine sets print in 11 points. A
    // layer before the rules of the test gives way to all of them.
    private const string BrowserTextSize = "<style>@layer browser { html { font-size: 16px } }</style>";

    public string Read(string path)
    {
        var html = Read(path, 0);
        var start = Start().Match(html);
        return html.Insert(start.Index + start.Length, BrowserTextSize);
    }

    public static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".css" => "text/css",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".bmp" => "image/bmp",
        ".ttf" => "font/ttf",
        ".otf" => "font/otf",
        ".woff" => "font/woff",
        ".woff2" => "font/woff2",
        ".html" or ".htm" or ".xht" or ".xhtml" => "text/html",
        _ => "application/octet-stream",
    };

    private string Read(string path, int depth)
    {
        var html = checkout.ReadText(path) ?? throw new FileNotFoundException($"{path} is not in the checkout.");
        if (Path.GetExtension(path) is ".xht" or ".xhtml")
            html = XhtmlAsHtml.Convert(html);
        var folder = Base().Match(html) is { Success: true } given ? Checkout.Resolve(Checkout.FolderOf(path), given.Groups["address"].Value) : Checkout.FolderOf(path);
        html = WithStyleResources(html, folder, depth);
        return Loading().Replace(html, tag => tag.Value.StartsWith("<link", StringComparison.OrdinalIgnoreCase) && !StyleSheet().IsMatch(tag.Value)
            ? tag.Value
            : Address().Replace(tag.Value, address => $"{address.Groups["name"].Value}=\"{WebUtility.HtmlEncode(DataUri(folder, WebUtility.HtmlDecode(address.Groups["address"].Value), depth))}\""));
    }

    private string WithStyleResources(string css, string folder, int depth) =>
        StyleAddress().Replace(css, found => found.Groups["before"].Value + DataUri(folder, found.Groups["address"].Value, depth) + found.Groups["after"].Value);

    private string DataUri(string folder, string reference, int depth)
    {
        if (depth == DeepestFile || reference.StartsWith('#') || !Uri.TryCreate(new Uri($"http://wpt.test/{folder}/"), reference.Trim(), out var address) || address.Host != "wpt.test")
            return reference;
        var path = Checkout.Resolve(folder, reference);
        if (checkout.Read(path) is not { } content)
            return reference;
        var type = ContentType(path);
        if (type == "text/css")
            content = Encoding.UTF8.GetBytes(WithStyleResources(checkout.ReadText(path)!, Checkout.FolderOf(path), depth + 1));
        else if (type == "text/html")
            content = Encoding.UTF8.GetBytes(Read(path, depth + 1));
        var charset = type.StartsWith("text/", StringComparison.Ordinal) ? ";charset=utf-8" : "";
        return $"data:{type}{charset};base64,{Convert.ToBase64String(content)}{address.Fragment}";
    }

    [GeneratedRegex(@"\A(?:\s|<!--.*?-->|<!DOCTYPE[^>]*>|<html\b[^>]*>|<head\b[^>]*>)*", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Start();

    [GeneratedRegex("""<base\b[^>]*\bhref\s*=\s*["']?(?<address>[^"'\s>]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex Base();

    [GeneratedRegex(@"<(?:img|link|image|use|feImage|iframe|object|embed|input|source|video)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Loading();

    [GeneratedRegex("""\brel\s*=\s*["']?[^"'>]*\bstylesheet\b""", RegexOptions.IgnoreCase)]
    private static partial Regex StyleSheet();

    [GeneratedRegex("""(?<=\s)(?<name>src|href|xlink:href|data|poster)\s*=\s*(?:"(?<address>[^"]*)"|'(?<address>[^']*)'|(?<address>[^\s"'>]+))""", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    [GeneratedRegex("""(?<before>@import\s+(?<quote>["']))(?<address>[^"']+)(?<after>\k<quote>)|(?<before>\burl\(\s*(?<quote>["']?))(?<address>[^"'()]+?)(?<after>\k<quote>\s*\))""", RegexOptions.IgnoreCase)]
    private static partial Regex StyleAddress();
}
