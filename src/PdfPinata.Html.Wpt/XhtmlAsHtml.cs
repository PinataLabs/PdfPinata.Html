using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Resolvers;

namespace PdfPinata.Html.Wpt;

/// <summary>Writes an XHTML test as HTML, which is all <see cref="HtmlDocumentRenderer"/> reads.</summary>
internal static partial class XhtmlAsHtml
{
    private const string Xhtml = "http://www.w3.org/1999/xhtml";

    private static readonly string[] Void =
        ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr"];

    public static string Convert(string xhtml)
    {
        // The DTD gives the named characters, such as &nbsp;. The resolver holds that of XHTML 1.0 and the tests name others too.
        xhtml = Doctype().Replace(xhtml.TrimStart(), """<!DOCTYPE html PUBLIC "-//W3C//DTD XHTML 1.0 Transitional//EN" "http://www.w3.org/TR/xhtml1/DTD/xhtml1-transitional.dtd">""", 1);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = new XmlPreloadedResolver(XmlKnownDtds.Xhtml10) };
        using var reader = XmlReader.Create(new StringReader(xhtml), settings);

        // XML has no quirks mode, so neither may the HTML.
        var html = new StringBuilder("<!DOCTYPE html>");
        var raw = false;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    var name = reader.LocalName;
                    var (empty, inHtml) = (reader.IsEmptyElement, reader.NamespaceURI == Xhtml);
                    html.Append('<').Append(name);
                    while (reader.MoveToNextAttribute())
                        if (!reader.IsDefault && !reader.Name.StartsWith("xmlns:", StringComparison.Ordinal))
                            html.Append($" {(reader.Name == "xml:lang" ? "lang" : reader.Name)}=\"{WebUtility.HtmlEncode(reader.Value)}\"");
                    html.Append('>');
                    if (empty && !(inHtml && Void.Contains(name)))
                        html.Append($"</{name}>");
                    raw = !empty && inHtml && name is "style" or "script";
                    break;
                case XmlNodeType.EndElement:
                    raw = false;
                    if (!(reader.NamespaceURI == Xhtml && Void.Contains(reader.LocalName)))
                        html.Append($"</{reader.LocalName}>");
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                    html.Append(raw ? reader.Value : reader.Value.Replace("&", "&amp;").Replace("<", "&lt;"));
                    break;
            }
        }
        return html.ToString();
    }

    [GeneratedRegex(@"<!DOCTYPE[^>\[]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Doctype();
}
