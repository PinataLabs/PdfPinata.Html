using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using PeachBrackets;
using PeachBrackets.Dom;

namespace PdfPinata.Html.Engine;

/// <summary>
/// Refuses what would overflow the stack inside the engine, which ends the process. The engine limits
/// the depth of HTML elements and checks the stack in some of its walks, but not in its reading of
/// brackets, nested rules and long sums in CSS, its chains of sibling elements, or its walks over an SVG image.
/// It reads all HTML and SVG on the way to the engine, so it also finds which SVG drawings are images and which are documents,
/// and holds the columns of a table to the number that HTML allows.
/// </summary>
/// <remarks>
/// It does not work out how deep the engine will go, only how deep it could: each bracket is taken as
/// one level more. The bytes for a level are at least one and a half times what the worst case took
/// when measured with the engine at 0.10.2, before the JIT had optimised it.
/// </remarks>
internal sealed partial class NestingGuard
{
    public const int StackSize = 256 << 20;

    // What is left is for the elements themselves: 400 levels of HTML or SVG, and what they call.
    private const long Budget = StackSize - (64 << 20);
    private const int BytesForABracket = 5000, BytesForAnOperator = 1500, BytesForASibling = 400;

    // The depth at which the engine refuses HTML elements, and at which it stops loading frames in frames and images in SVG images.
    private const int DeepestElement = 400, DeepestFrame = 6, DeepestImage = 8,
        DeepestUse = 8, DeepestFilterInput = 4;

    private long _styleSheets;
    private long _longestValue;
    private long _mostSiblings;
    private readonly HashSet<string> _documents = [];
    private int _deepestHtml, _deepestSvg, _uses, _references, _primitives, _embedded;

    /// <summary>The pages of frames and the SVG images found inside what was checked. The engine reads most of them without asking its host.</summary>
    public List<string> EmbeddedTexts { get; } = [];

    public bool HasFrames { get; private set; }

    /// <summary>
    /// The title of the checked page as HTML defines it. The engine takes the title of an SVG drawing
    /// or a template where the page has none of its own.
    /// </summary>
    public string Title { get; private set; } = "";

    /// <summary>The engine has no subject where a blank <c>subject</c> stands before the description.</summary>
    public string? Description { get; private set; }

    /// <summary>
    /// How many pictures of effects, each in the one before, the engine could hold at once. Each
    /// element could be one, and an SVG can nest its elements again through what they refer to.
    /// </summary>
    public long LevelsOfPictures =>
        (Math.Max(HasFrames ? DeepestFrame : 0, _embedded) + 1L)
        * (_deepestHtml + (1L + Math.Min(_uses, DeepestUse) + _references) * _deepestSvg + _primitives * (DeepestFilterInput + 1L) + 1);

    /// <summary>
    /// Whether an <c>object</c> or an <c>embed</c> shows what is at an address. An SVG drawing is then
    /// a document, and has the images it names. The engine asks once for an address, so it is then
    /// one wherever else the HTML uses it too.
    /// </summary>
    public bool IsDocument(Uri address) => _documents.Contains(WithoutFragment(address));

    /// <summary>Checks a page, whose references the engine resolves against <paramref name="address"/>.</summary>
    /// <returns>
    /// The page for the engine: the same string, unless it has something that the engine may not see.
    /// That is more columns than HTML allows, a colour profile for SVG, or an inline SVG drawing with an
    /// SVG image in a <c>data:</c> URI that names other images, which the engine would load.
    /// </returns>
    /// <exception cref="InvalidOperationException">The engine could run out of stack, or the page is another one each time it is written.</exception>
    public string CheckHtml(string html, Uri address)
    {
        const int mostPasses = 5;
        var (styleSheets, uses, references, primitives, texts) = (_styleSheets, _uses, _references, _primitives, EmbeddedTexts.Count);
        for (var pass = 0; pass < mostPasses; pass++)
        {
            var page = Walk(html, [address], 0);
            if (ReferenceEquals(page, html))
                return html;

            // Written and read again, malformed HTML can nest in another way than it did, and show an
            // element that was text before. What was taken out counts no more.
            html = page;
            (_styleSheets, _uses, _references, _primitives) = (styleSheets, uses, references, primitives);
            EmbeddedTexts.RemoveRange(texts, EmbeddedTexts.Count - texts);
        }
        throw new InvalidOperationException("The HTML cannot be rendered. It is malformed in a way that gives it other elements each time it is read.");
    }

    /// <exception cref="InvalidOperationException">The engine could run out of stack.</exception>
    public void CheckStyleSheet(string css)
    {
        _styleSheets += BytesFor(css);
        ThrowIfOverBudget();
    }

    /// <returns>False where it is not XML that can be read.</returns>
    /// <exception cref="InvalidOperationException">The engine could run out of stack.</exception>
    public bool CheckSvg(byte[] svg) => CheckSvg(() => XmlReader.Create(new MemoryStream(svg), AsXDocumentReads), depth: 0);

    // What XDocument.Load allows, which is how the engine reads an SVG image that it asks its host for.
    private static XmlReaderSettings AsXDocumentReads => new() { DtdProcessing = DtdProcessing.Parse, MaxCharactersFromEntities = 10_000_000, XmlResolver = null };

    private bool CheckSvg(Func<XmlReader> open, int depth)
    {
        try
        {
            using var reader = open();
            while (reader.Read())
            {
                if (reader.Depth > DeepestElement)
                    throw TooDeep();
                if (reader.NodeType == XmlNodeType.Element)
                    NoteSvg(reader.LocalName, reader.Depth + 1, embeddedImage: DeepestImage);
                if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
                    CheckStyleSheet(reader.Value);
                while (reader.MoveToNextAttribute())
                {
                    if (!DataUri.TryDecode(reader.Value, out var type, out var content))
                        CheckValue(reader.Value);
                    else if (type.Contains("svg", StringComparison.OrdinalIgnoreCase) && depth < DeepestImage)
                        CheckEmbeddedSvg(content, depth + 1);
                }
            }
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    // Not with the queries of the DOM, which may nest as deeply as the page before the engine has refused it.
    private void NoteDescribing(Element element)
    {
        if (element.NamespaceURI != "http://www.w3.org/1999/xhtml")
            return;
        if (element.LocalName == "title")
            Title = string.Join(' ', (element.TextContent ?? "").Split([' ', '\t', '\n', '\f', '\r'], StringSplitOptions.RemoveEmptyEntries));
        else if (element.LocalName == "meta" && string.Equals(element.GetAttribute("name"), "description", StringComparison.OrdinalIgnoreCase))
            Description = element.GetAttribute("content");
    }

    /// <summary>
    /// Checks one page. The engine could resolve its references against any of <paramref name="bases"/>
    /// and against any <c>base</c> element in it: which one it takes is not worked out. Then checks the
    /// frames that it carries.
    /// </summary>
    private string Walk(string html, Uri[] bases, int frameDepth)
    {
        const string noShadow = "data-pdfpinata-";
        var (pages, addresses, documents, baseAddresses) = (new List<Attr>(), new List<Attr>(), new List<string>(), new List<string>());
        var replacements = new List<(Attr Attribute, string Value)>();
        var unescaped = new List<CharacterData>();
        var deepest = 0;
        // A closed shadow tree cannot be reached once it is made, so its template is kept as one.
        // The parser keeps a carriage return, and the first line of a pre element would then not survive being written.
        var document = Document.ParseHtmlUnsafe(ShadowRootMode().Replace(html.Replace("\r\n", "\n").Replace('\r', '\n'), noShadow));
        if (frameDepth == 0)
            (Title, Description) = ("", null);
        var toWalk = new Stack<(Node Node, long Siblings, int Depth, int SvgDepth, bool InTemplate)>([(document, 0, 0, 0, false)]);
        while (toWalk.TryPop(out var at))
        {
            _mostSiblings = Math.Max(_mostSiblings, at.Siblings * BytesForASibling);
            var (depth, svgDepth) = (at.Depth, at.SvgDepth);
            if (at.Node is Element element)
            {
                // The children are visited from the last, so the first of the page is the one that stays.
                if (frameDepth == 0 && !at.InTemplate)
                    NoteDescribing(element);
                if (svgDepth > 0 || element.LocalName == "svg")
                    NoteSvg(element.LocalName, ++svgDepth, embeddedImage: 1);
                else
                    _deepestHtml = Math.Max(_deepestHtml, ++depth);
                var isFrame = element.LocalName is "iframe" or "frame";
                HasFrames |= isFrame;
                deepest = Math.Max(deepest, depth + svgDepth);
                foreach (var attribute in element.Attributes)
                {
                    if (isFrame && attribute.Name == "srcdoc")
                    {
                        pages.Add(attribute);
                        continue;
                    }
                    if (isFrame && attribute.Name == "src")
                        addresses.Add(attribute);
                    else if ((element.LocalName, attribute.Name) is ("object", "data") or ("embed", "src"))
                        documents.Add(attribute.Value);
                    else if (element.LocalName == "base" && attribute.Name == "href")
                        baseAddresses.Add(attribute.Value);

                    // See SvgImage, which does the same for a drawing of its own.
                    if (element.LocalName == "color-profile" && attribute.Value.Length > 0 && attribute.Name.EndsWith("href", StringComparison.Ordinal))
                        replacements.Add((attribute, ""));
                    // CSS can make a column or a cell of any element.
                    else if (attribute.Name is "span" or "colspan" && ColumnsIn(attribute.Value) is var columns && columns != attribute.Value)
                        replacements.Add((attribute, columns));
                    else if (!attribute.Value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                        CheckValue(attribute.Value);
                    else if (element.LocalName != "img" && DataUri.TryDecode(attribute.Value, out var type, out var image) && type.Contains("svg", StringComparison.OrdinalIgnoreCase))
                    {
                        CheckEmbeddedSvg(image, depth: 0);
                        if (svgDepth > 0 && SvgImage.Loads(element.LocalName) && SvgImage.WithoutReferences(attribute.Value) is var stripped && stripped != attribute.Value)
                            replacements.Add((attribute, stripped));
                    }
                }
                if (element.Content is { } template)
                    toWalk.Push((template, at.Siblings + 1, depth, svgDepth, true));
            }
            else if (at.Node is CharacterData { ParentElement.LocalName: "style" } css)
            {
                CheckStyleSheet(css.Data);
            }
            else if (at.Node is PeachBrackets.Dom.Text { ParentElement.LocalName: "noscript" } text)
            {
                unescaped.Add(text);
            }

            var siblings = at.Siblings;
            foreach (var child in at.Node.ChildNodes)
                toWalk.Push((child, ++siblings, depth, svgDepth, at.InTemplate));
        }
        ThrowIfOverBudget();

        bases = [.. bases, .. from start in bases from relative in baseAddresses where Uri.TryCreate(start, relative, out var own) && own.IsAbsoluteUri select new Uri(start, relative)];
        _documents.UnionWith(from start in bases from name in documents let address = Resolve(start, name) where address is not null select WithoutFragment(address));
        foreach (var page in pages)
        {
            if (WalkFrame(page.Value, bases) is { } changed)
                replacements.Add((page, changed));
        }
        foreach (var attribute in addresses)
        {
            var address = attribute.Value.Trim();
            // The engine makes no frame of these.
            if (address.StartsWith("about:", StringComparison.OrdinalIgnoreCase) || address.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
                continue;
            foreach (var resolved in bases.Select(start => Resolve(start, address)).OfType<Uri>())
            {
                // It reads the page out of a data: URI itself, and asks its host for every other address.
                // An address that is not a data: URI can still become one, against a base that is.
                if (resolved.Scheme == "data" && DataUri.TryDecode(resolved.OriginalString, out var type, out var page) && WalkFrame(Encoding.UTF8.GetString(page), [resolved]) is { } changed)
                    replacements.Add((attribute, $"data:{type};base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(changed))}"));
            }
        }
        if (replacements.Count == 0)
            return html;

        // Writing the page nests as deeply as its elements.
        if (deepest > 2 * DeepestElement)
            throw TooDeep();
        foreach (var (attribute, value) in replacements)
            attribute.Value = value;
        // The writer takes this for the text of a page with scripts, where it is not read as HTML.
        foreach (var text in unescaped)
            text.Data = WebUtility.HtmlEncode(text.Data);
        // All that the engine takes from a document type is the mode that the page is laid out in.
        var documentType = document.Mode switch
        {
            DocumentMode.Quirks => "",
            DocumentMode.LimitedQuirks => "<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.0 Transitional//EN\">",
            _ => "<!DOCTYPE html>",
        };
        return documentType + document.DocumentElement!.OuterHtml.Replace(noShadow, "", StringComparison.Ordinal);

        // Null where the engine makes no frame of it, or nothing in it was replaced.
        string? WalkFrame(string page, Uri[] own)
        {
            if (frameDepth == DeepestFrame)
                return null;
            EmbeddedTexts.Add(page);
            var changed = Walk(page, own, frameDepth + 1);
            return ReferenceEquals(changed, page) ? null : changed;
        }
    }

    /// <summary>
    /// What HTML reads a number of columns as, which is never more than 1000. The engine makes room for
    /// each column, and reads more as a number than HTML does, such as 2,000,000 or 200000000%.
    /// </summary>
    /// <returns>The same string, unless the engine could take it for more than 1000.</returns>
    private static string ColumnsIn(string value)
    {
        if (string.Concat(value.Where(char.IsAsciiDigit)).TrimStart('0') is { Length: <= 3 } or "1000")
            return value;
        return LeadingNumber().Match(value).Groups[1].Value switch
        {
            "" => "1",
            { Length: > 3 } => "1000",
            var few => few,
        };
    }

    // The engine reads a data: URI with all that follows a number sign in it, as a colour can.
    private static string WithoutFragment(Uri address) => address.Scheme == "data" ? address.AbsoluteUri : address.AbsoluteUri.Split('#')[0];

    /// <summary>Checks an SVG image in a <c>data:</c> URI of another drawing, which the engine reads as UTF-8 whatever its declaration says.</summary>
    private void CheckEmbeddedSvg(byte[] svg, int depth)
    {
        var text = Encoding.UTF8.GetString(svg);
        EmbeddedTexts.Add(text);
        CheckSvg(() => XmlReader.Create(new StringReader(text), AsXDocumentReads), depth);
    }

    private static Uri? Resolve(Uri start, string address)
    {
        try
        {
            return new Uri(start, address);
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    private void NoteSvg(string element, int depth, int embeddedImage)
    {
        _deepestSvg = Math.Max(_deepestSvg, depth);
        switch (element)
        {
            case "use":
                _uses++;
                break;
            case "mask" or "pattern" or "marker":
                _references++;
                break;
            case "image":
                _embedded = Math.Max(_embedded, embeddedImage);
                break;
            case ['f', 'e', >= 'A' and <= 'Z', ..]:
                _primitives++;
                break;
        }
    }

    private void CheckValue(string value)
    {
        // A custom property can be put into another with var(), so their depths add up. Other values are read one at a time.
        // An escape can spell the name of a custom property without its two hyphens.
        if (value.Contains("--", StringComparison.Ordinal) || value.Contains('\\'))
            _styleSheets += BytesFor(value);
        else
            _longestValue = Math.Max(_longestValue, BytesFor(value));
        ThrowIfOverBudget();
    }

    private static long BytesFor(string css)
    {
        long brackets = 0, operators = 0;
        var text = EmbeddedFile().Replace(css, "").AsSpan();
        for (int next; (next = text.IndexOfAny("([{+*/-")) >= 0; text = text[(next + 1)..])
        {
            if (text[next] is '(' or '[' or '{')
                brackets++;
            // A minus sign has a space after it. Every other hyphen is in a name or a number.
            else if (text[next] != '-' || next + 1 == text.Length || !char.IsAsciiLetterOrDigit(text[next + 1]))
                operators++;
        }
        return brackets * BytesForABracket + operators * BytesForAnOperator;
    }

    private void ThrowIfOverBudget()
    {
        if (_styleSheets + _longestValue + _mostSiblings > Budget)
            throw TooDeep();
    }

    private static InvalidOperationException TooDeep() => new(
        "The HTML cannot be rendered. Its elements, or the brackets of its styles, are nested too deeply, or there are too many of them in one place to rule that out.");

    [GeneratedRegex("(?=shadowrootmode)", RegexOptions.IgnoreCase)]
    private static partial Regex ShadowRootMode();

    // The rules for parsing integers of the HTML Standard. What they refuse, and zero, match nothing.
    [GeneratedRegex(@"^[ \t\n\f\r]*\+?0*([1-9][0-9]*)")]
    private static partial Regex LeadingNumber();

    // The plus signs and slashes of a font or an image are not sums. Before the data comes a media
    // type and its parameters, and nothing that could hold a bracket.
    [GeneratedRegex("data:[a-z0-9.+/;=_-]{0,100};base64,[A-Za-z0-9+/=]*", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex EmbeddedFile();
}
