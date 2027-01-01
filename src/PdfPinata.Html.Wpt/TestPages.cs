using System.Text;
using System.Text.RegularExpressions;

namespace PdfPinata.Html.Wpt;

/// <summary>
/// What a renderer is given of the checkout: a test as HTML, and the files the test refers to. An
/// address that is not of the checkout is refused, so a test reaches no other file and no network.
/// </summary>
internal sealed partial class TestPages(Checkout checkout)
{
    // The tests count on the 16 pixels of every browser, and the engine sets print in 11 points. A
    // layer before the rules of the test gives way to all of them.
    private const string BrowserTextSize = "<style>@layer browser { html { font-size: 16px } }</style>";

    /// <summary>A test, a reference or the page of a frame. XHTML is written as HTML.</summary>
    public string Html(string path)
    {
        var html = checkout.ReadText(path) ?? throw new FileNotFoundException($"{path} is not in the checkout.");
        if (Path.GetExtension(path) is ".xht" or ".xhtml")
            html = XhtmlAsHtml.Convert(html);
        var start = Start().Match(html);
        return html.Insert(start.Index + start.Length, BrowserTextSize);
    }

    public ValueTask<HtmlResource> LoadAsync(Uri address, CancellationToken cancellationToken) => new(
        Checkout.PathOf(address) is not { } path || !checkout.Holds(path) ? HtmlResource.Refused
        : File(path, pagesAsHtml: true) is var (content, type) ? new HtmlResource(content, type)
        : HtmlResource.Missing);

    /// <summary>A file of the checkout and its media type, or null where there is none.</summary>
    /// <param name="pagesAsHtml">Whether a page is given as <see cref="Html"/> writes it.</param>
    public (byte[] Content, string Type)? File(string path, bool pagesAsHtml)
    {
        if (checkout.Read(path) is not { } content)
            return null;
        var type = ContentType(path);
        return (pagesAsHtml && type == "text/html" ? Encoding.UTF8.GetBytes(Html(path)) : content, type);
    }

    private static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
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

    [GeneratedRegex(@"\A(?:\s|<!--.*?-->|<!DOCTYPE[^>]*>|<html\b[^>]*>|<head\b[^>]*>)*", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Start();
}
