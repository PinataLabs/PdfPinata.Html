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
    private int _deepestHtml, _deepestSvg, _uses, _references, _primitives, _embedded;

    /// <summary>The pages of frames and the SVG images found inside what was checked. The engine reads most of them without asking its host.</summary>
    public Queue<string> EmbeddedTexts { get; } = [];

    public bool HasFrames { get; private set; }

    /// <summary>
    /// Whether a frame takes its page from an address. The engine does not say what it asks for a
    /// resource for, so any resource can then be the page of a frame.
    /// </summary>
    public bool LoadsFrames { get; private set; }

    /// <summary>
    /// How many pictures of effects, each in the one before, the engine could hold at once. Each
    /// element could be one, and an SVG can nest its elements again through what they refer to.
    /// </summary>
    public long LevelsOfPictures =>
        (Math.Max(HasFrames ? DeepestFrame : 0, _embedded) + 1L)
        * (_deepestHtml + (1L + Math.Min(_uses, DeepestUse) + _references) * _deepestSvg + _primitives * (DeepestFilterInput + 1L) + 1);

    /// <summary>Checks a page, whose references the engine resolves against <paramref name="address"/>.</summary>
    /// <exception cref="InvalidOperationException">The engine could run out of stack.</exception>
    public void CheckHtml(string html, Uri address)
    {
        var frames = new Queue<(string Html, Uri[] Bases, int Depth)>([(html, [address], 0)]);
        while (frames.TryDequeue(out var frame))
        {
            foreach (var (inner, bases) in Walk(frame.Html, frame.Bases))
            {
                if (frame.Depth == DeepestFrame)
                    continue;
                frames.Enqueue((inner, bases, frame.Depth + 1));
                EmbeddedTexts.Enqueue(inner);
            }
        }
    }

    /// <exception cref="InvalidOperationException">The engine could run out of stack.</exception>
    public void CheckStyleSheet(string css)
    {
        _styleSheets += BytesFor(css);
        ThrowIfOverBudget();
    }

    /// <returns>False where it is not XML that can be read.</returns>
    /// <exception cref="InvalidOperationException">The engine could run out of stack.</exception>
    public bool CheckSvg(byte[] svg, int depth = 0)
    {
        // What XDocument.Load allows, which is how the engine reads it.
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, MaxCharactersFromEntities = 10_000_000, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(svg), settings);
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

    /// <summary>
    /// Checks one page. The engine could resolve its references against any of <paramref name="bases"/>
    /// and against any <c>base</c> element in it: which one it takes is not worked out.
    /// </summary>
    /// <returns>The HTML of the frames in it, each with what its own references could be resolved against.</returns>
    private List<(string Html, Uri[] Bases)> Walk(string html, Uri[] bases)
    {
        var (pages, addresses, baseAddresses) = (new List<string>(), new List<string>(), new List<string>());
        // A closed shadow tree cannot be reached once it is made, so its template is kept as one.
        var document = Document.ParseHtmlUnsafe(html.Replace("shadowrootmode", "data-mode", StringComparison.OrdinalIgnoreCase));
        var toWalk = new Stack<(Node Node, long Siblings, int Depth, int SvgDepth)>([(document, 0, 0, 0)]);
        while (toWalk.TryPop(out var at))
        {
            _mostSiblings = Math.Max(_mostSiblings, at.Siblings * BytesForASibling);
            var (depth, svgDepth) = (at.Depth, at.SvgDepth);
            if (at.Node is Element element)
            {
                if (svgDepth > 0 || element.LocalName == "svg")
                    NoteSvg(element.LocalName, ++svgDepth, embeddedImage: 1);
                else
                    _deepestHtml = Math.Max(_deepestHtml, ++depth);
                var isFrame = element.LocalName is "iframe" or "frame";
                HasFrames |= isFrame;
                foreach (var attribute in element.Attributes)
                {
                    if (isFrame && attribute.Name == "srcdoc")
                    {
                        pages.Add(attribute.Value);
                        continue;
                    }
                    if (isFrame && attribute.Name == "src")
                        addresses.Add(attribute.Value.Trim());
                    else if (element.LocalName == "base" && attribute.Name == "href")
                        baseAddresses.Add(attribute.Value);

                    if (!attribute.Value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                        CheckValue(attribute.Value);
                    else if (element.LocalName != "img" && DataUri.TryDecode(attribute.Value, out var type, out var image) && type.Contains("svg", StringComparison.OrdinalIgnoreCase))
                        CheckEmbeddedSvg(image, depth: 0);
                }
                if (element.Content is { } template)
                    toWalk.Push((template, at.Siblings + 1, depth, svgDepth));
            }
            else if (at.Node is CharacterData { ParentElement.LocalName: "style" } css)
            {
                CheckStyleSheet(css.Data);
            }

            var siblings = at.Siblings;
            foreach (var child in at.Node.ChildNodes)
                toWalk.Push((child, ++siblings, depth, svgDepth));
        }
        ThrowIfOverBudget();

        bases = [.. bases, .. from start in bases from relative in baseAddresses where Uri.TryCreate(start, relative, out var own) && own.IsAbsoluteUri select new Uri(start, relative)];
        var frames = pages.Select(page => (page, bases)).ToList();
        foreach (var address in addresses)
        {
            // The engine makes no frame of these.
            if (address.StartsWith("about:", StringComparison.OrdinalIgnoreCase) || address.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
                continue;
            foreach (var resolved in bases.Select(start => Resolve(start, address)).OfType<Uri>())
            {
                // It reads the page out of a data: URI itself, and asks its host for every other address.
                // An address that is not a data: URI can still become one, against a base that is.
                if (resolved.Scheme != "data")
                    LoadsFrames = true;
                else if (DataUri.TryDecode(resolved.OriginalString, out _, out var page))
                    frames.Add((Encoding.UTF8.GetString(page), [resolved]));
            }
        }
        return frames;
    }

    private void CheckEmbeddedSvg(byte[] svg, int depth)
    {
        EmbeddedTexts.Enqueue(Encoding.UTF8.GetString(svg));
        CheckSvg(svg, depth);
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

    // The plus signs and slashes of a font or an image are not sums. Before the data comes a media
    // type and its parameters, and nothing that could hold a bracket.
    [GeneratedRegex("data:[a-z0-9.+/;=_-]{0,100};base64,[A-Za-z0-9+/=]*", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex EmbeddedFile();
}
