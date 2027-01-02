using System.Net;
using System.Xml.Linq;

namespace PdfPinata.Html.Engine;

/// <summary>What a frame shows for a resource. The engine reads whatever it is given for a frame as HTML.</summary>
internal static class FramePage
{
    public const string Empty = "<!DOCTYPE html><body>";

    // As many as a browser looks at, to tell text from anything else.
    private const int SniffedLength = 1445;

    public static bool IsImage(byte[] content)
    {
        try
        {
            _ = PeachImage.Image.Identify(new MemoryStream(content));
            return true;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>The page that a browser makes for the address of an image, which the page asks for.</summary>
    public static string ForImage(Uri address) =>
        $"<!DOCTYPE html><body style='margin: 0'><img style='display: block' src='{WebUtility.HtmlEncode(address.AbsoluteUri)}'>";

    /// <summary>The same for an SVG drawing. It fills the frame in each direction in which it has no size of its own.</summary>
    public static string ForSvg(Uri address, byte[] svg)
    {
        var root = XDocument.Load(new MemoryStream(svg)).Root!;
        return "<!DOCTYPE html><style>html, body { margin: 0; height: 100% } embed { display: block }</style>"
            + $"<embed style='width: {Size("width")}; height: {Size("height")}' src='{WebUtility.HtmlEncode(address.AbsoluteUri)}'>";

        string Size(string side) => root.Attribute(side)?.Value.Trim() is not { Length: > 0 } size || size == "auto" ? "100%"
            : WebUtility.HtmlEncode(char.IsAsciiDigit(size[^1]) ? size + "px" : size);
    }

    /// <summary>Whether it is text that could be HTML: neither its type nor what is in it says that it is something else.</summary>
    /// <param name="type">A media type, or the extension of the address.</param>
    /// <param name="text">The content, as the engine would read it.</param>
    public static bool IsText(string? type, string text)
    {
        if (type is not null && (Starts("image/") || Starts("audio/") || Starts("video/") || Starts("font/")
            || (Starts("application/") && !new[] { "html", "xml", "json", "javascript", "octet-stream" }.Any(part => type.Contains(part, StringComparison.OrdinalIgnoreCase)))))
            return false;
        return !IsBinary(text);

        bool Starts(string with) => type.StartsWith(with, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBinary(string text) => text.StartsWith("%PDF-", StringComparison.Ordinal)
        || text.AsSpan(0, Math.Min(text.Length, SniffedLength)).ContainsAny(Binary)
        || text.Count(Binary.Contains) > text.Length / 100;

    // The bytes that no text has, as the MIME Sniffing Standard lists them.
    private static readonly System.Buffers.SearchValues<char> Binary = System.Buffers.SearchValues.Create(
        [.. Enumerable.Range(0, 0x20).Where(c => c is not ('\t' or '\n' or '\f' or '\r' or 0x1B)).Select(c => (char)c)]);
}
