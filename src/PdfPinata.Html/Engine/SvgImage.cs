using System.Text;
using System.Xml;
using System.Xml.Linq;
using PeachBrackets;

namespace PdfPinata.Html.Engine;

/// <summary>
/// Takes out of an SVG drawing what a browser would not load for it. A browser loads nothing for a
/// drawing that is used as an image, beyond what the drawing carries in <c>data:</c> URIs. One that
/// is a document of its own, in a frame, an <c>object</c> or an <c>embed</c>, has its images.
/// </summary>
internal static class SvgImage
{
    // Deeper than this the engine loads nothing either.
    private const int Deepest = 8;

    /// <summary>Whether the engine loads what an element of a drawing names.</summary>
    public static bool Loads(string element) => element is "image" or "feImage" or "color-profile";

    /// <returns>The same array where there is nothing to take out.</returns>
    public static byte[] WithoutReferences(byte[] svg, bool isDocument) => Strip(XDocument.Load(new MemoryStream(svg), LoadOptions.PreserveWhitespace), isDocument, 0) ?? svg;

    /// <summary>Does the same for an image that an SVG drawing carries in a <c>data:</c> URI.</summary>
    /// <returns>The same string where there is nothing to take out, and an empty one where the image cannot be read.</returns>
    public static string WithoutReferences(string dataUri) => Strip(dataUri, 0);

    private static string Strip(string dataUri, int depth)
    {
        if (!DataUri.TryDecode(dataUri, out var type, out var svg) || !type.Contains("svg", StringComparison.OrdinalIgnoreCase))
            return dataUri;
        try
        {
            // The engine reads it as UTF-8 too, whatever its declaration says.
            return depth > Deepest ? ""
                : Strip(XDocument.Parse(Encoding.UTF8.GetString(svg), LoadOptions.PreserveWhitespace), isDocument: false, depth) is { } stripped
                    ? "data:image/svg+xml;base64," + Convert.ToBase64String(stripped) : dataUri;
        }
        catch (XmlException)
        {
            return "";
        }
    }

    /// <returns>Null where there was nothing to take out.</returns>
    private static byte[]? Strip(XDocument svg, bool isDocument, int depth)
    {
        var changed = false;
        var references = from element in svg.Descendants()
                         where Loads(element.Name.LocalName)
                         from attribute in element.Attributes()
                         where attribute.Name.LocalName == "href"
                         select attribute;
        foreach (var reference in references.ToList())
        {
            var isCarried = reference.Value.StartsWith("data:", StringComparison.OrdinalIgnoreCase);
            // No browser reads a colour profile for SVG, and the engine takes as much memory as the profile says it needs.
            if (reference.Parent!.Name.LocalName == "color-profile")
            {
                reference.Remove();
                changed = true;
                continue;
            }
            // A feImage can show an element of its own drawing.
            if (!isCarried && (isDocument || (reference.Value.StartsWith('#') && reference.Parent.Name.LocalName == "feImage")))
                continue;
            var stripped = isCarried ? Strip(reference.Value, depth + 1) : "";
            if (stripped == reference.Value)
                continue;
            changed = true;
            if (stripped.Length > 0)
                reference.Value = stripped;
            else
                reference.Remove();
        }
        if (!changed)
            return null;
        // Its entities are in the text by now, and a default it gives an attribute would come back.
        svg.DocumentType?.Remove();
        return Encoding.UTF8.GetBytes(svg.ToString(SaveOptions.DisableFormatting));
    }
}
