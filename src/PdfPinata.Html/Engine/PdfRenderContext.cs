using System.Collections.Frozen;
using System.Text;
using PdfPinata.Drawing;
using PeachBrackets;
using PeachDrawing.Core;
using PeachDrawing.Svg;
using PeachDrawing.Text;
using PeachDrawing.Text.Unicode;

namespace PdfPinata.Html.Engine;

/// <summary>
/// What the engine asks of its host while it renders one document: fonts, images and resources. The
/// engine's font set is not safe to share, so each call makes its own context.
/// </summary>
/// <remarks>
/// <para>
/// This context decides which family names there are. The fonts themselves are built by a second,
/// private one, because the engine's contexts take every installed family as given.
/// </para>
/// <para>
/// A font set of the engine always sees the machine. So, with system fonts off, each font is added
/// to it under a name no installed font has, and only such names are asked for.
/// </para>
/// </remarks>
internal sealed class PdfRenderContext : RenderContext
{
    // What a document that names no font is set in. A name of our own, so that the default family of
    // the platform, which the HTML may also name, is an ordinary family while the styles are resolved.
    private const string UnnamedFamily = "pdfpinata-html-unnamed";

    // Where the engine asks for the default family of the platform and it is not there. No family has
    // this name, so the default family stays a missing one while the styles are resolved, and a list
    // that names it goes on to its next family.
    private const string PlatformDefaultStandIn = "pdfpinata-html-platform-default";

    // Stands before the name of each other family that the HTML may name. The engine asks its host for
    // no missing family of SVG text or of a page margin box. Mapped to such a name, which is no family
    // either, a missing family is asked for, and with no font for an answer the engine goes on to the next.
    private const string NamedStandIn = "pdfpinata-html-named ";

    // The engine gives a user style sheet the same origin as the document's own rules. A layer that
    // comes before theirs gives way to all of them, but not to an attribute. SVG text takes no font
    // from the HTML around it, but the default family of the platform, so the svg element has a rule too.
    public const string UserStyleSheet = $"@layer pdfpinata-html {{ html, svg:not([font-family]):not(svg *) {{ font-family: '{UnnamedFamily}' }} {PdfCanvas.ContentBoxRule} }} @page {{ font-family: '{UnnamedFamily}' }}";

    private static readonly Lazy<FrozenSet<string>> InstalledFamilies =
        new(() => FontSet.InstalledFamilyNames.ToFrozenSet(StringComparer.OrdinalIgnoreCase));

    private static readonly FrozenSet<string> GenericFamilies = FontDefaults.GenericFamilies.Select(generic => generic.Keyword)
        .Concat(FontDefaults.SystemUiAliases)
        .Concat(["system-ui", "emoji", "fangsong", "inherit", "initial", "unset", "revert", "revert-layer"])
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private readonly FontLibrary _fonts;
    private readonly Typefaces _typefaces = new();
    private readonly Dictionary<string, FontFaces> _facesOfThisCall = [];
    // In the order they came: the caller's families, then those of the @font-face rules.
    private readonly List<string> _families = [];
    private readonly List<string> _missing = [];
    private readonly List<WebFace> _unreadable = [];
    private readonly NamedFamilies _named = new();
    private (string[] Families, string? Variable)[]? _marginBoxLists;
    private (string? Family, bool MayBeThere)? _nextOfThePlatformDefault;
    private int _questionsOfThePlatformDefault;
    private bool _svgTextNamesThePlatformDefault;
    private bool _marginBoxHasStandIn;

    private readonly DocumentResources _resources;
    private int _patternTiles;

    public GlyphInk Ink { get; } = new();

    private PdfRenderContext(FontLibrary fonts, string html, DocumentResources resources)
    {
        _resources = resources;
        ColourGlyphs = new ColourGlyphs(resources);
        _fonts = fonts;
        AddFontFamily(new Family(UnnamedFamily));
        // Used only while the default family of the platform is not a family that is there.
        AddFontFamilyMapping(FontDefaults.DefaultFamily, PlatformDefaultStandIn);
        if (fonts.UseSystemFonts)
        {
            foreach (var family in InstalledFamilies.Value)
                AddFontFamily(new Family(family));
        }
        ReadText(html, isStyleSheet: false);
        resources.TextLoaded = ReadText;
    }

    public static async ValueTask<PdfRenderContext> CreateAsync(FontLibrary fonts, string html, DocumentResources resources)
    {
        var context = new PdfRenderContext(fonts, html, resources);
        foreach (var (family, file) in fonts.Files)
        {
            await context._typefaces.AddFont(new MemoryStream(file), context.NameInFontSet(family)).ConfigureAwait(false);
            context.Add(family);
        }
        return context;
    }

    public ColourGlyphs ColourGlyphs { get; }

    public IReadOnlyList<string> MissingFamilies => _missing.Where(family => !IsPlatformDefault(family) || TextNamesThePlatformDefault).ToArray();

    // The engine's root box names the default family of the platform in every document, and is asked about once.
    private bool TextNamesThePlatformDefault => _named.Name(FontDefaults.DefaultFamily)
        && (_questionsOfThePlatformDefault > 1 || _svgTextNamesThePlatformDefault
            || MarginBoxLists.Any(list => (_marginBoxHasStandIn || list.Variable is not null) && list.Families.Any(IsPlatformDefault)));

    public IReadOnlyList<string> UnreadableFamilies => _unreadable.Select(face => face.Family).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>Looks, once the fonts of the HTML are loaded, that there is a font to set text without one of its own in.</summary>
    /// <exception cref="InvalidOperationException">There is no such font.</exception>
    public void CheckFallback()
    {
        if (_fonts.FallbackFamily is { } chosen && !Has(chosen))
            throw new InvalidOperationException(
                $"The HTML cannot be rendered. The fallback family '{chosen}' is not there. Add its font to the Fonts of the options, or name a family that is among them.");
        _ = Fallback;
    }

    public bool MarginBoxSizeHasVariable => _named.MarginBoxSizeHasVariable;

    /// <summary>Notes that the text of a page margin box is drawn in the font for a missing default family of the platform.</summary>
    public void NoteMarginBoxWithStandIn() => _marginBoxHasStandIn = true;

    /// <summary>
    /// Notes, once the style sheets are loaded, what <c>var()</c> stands for in the <c>@page</c> rules.
    /// The engine reads it there as the name of a family, and so never asks for the families it stands for.
    /// </summary>
    public void NoteVariablesOfMarginBoxes()
    {
        foreach (var (families, variable) in MarginBoxLists)
        {
            if (variable is null)
                continue;
            foreach (var family in families)
                Note(family);
            var passedOver = families.FirstOrDefault(Has);
            if ((families.Length == 0 || passedOver is not null && !passedOver.Equals(Fallback, StringComparison.OrdinalIgnoreCase)) && !_missing.Contains(variable))
                _missing.Add(variable);
        }
    }

    public override string GetCssMediaType(IEnumerable<string> mediaTypesAvailable) =>
        mediaTypesAvailable.Contains("print") ? "print" : "all";

    public override Uri BaseUri => _resources.BaseAddress;

    /// <summary>The engine asks for this all through its layout, even where there is no text, so a call can end there.</summary>
    public override double LayoutUnitsPerPoint
    {
        get
        {
            ThrowIfStopped();
            return base.LayoutUnitsPerPoint;
        }
    }

    public override ValueTask<RNetworkResponse?> GetResourceStream(Uri uri) => _resources.LoadAsync(uri);

    protected override PaintColor GetColorInt(string colorName)
    {
        ThrowIfStopped();
        return _typefaces.GetColor(colorName);
    }

    protected override Image ImageFromStreamInt(Stream memoryStream) => _resources.DecodeImage(memoryStream);

    /// <returns>The picture of a glyph, or null where it is no image that can be decoded.</returns>
    public PdfImage? DecodeGlyph(byte[] file) => _resources.TryDecodeImage(file);

    // For the pictures the engine paints itself, such as a blurred shadow.
    public override ISvgGlyphPainter CreateSvgGlyphPainter(Canvas host) => ColourGlyphs.PainterFor(host, this);

    /// <summary>
    /// Adds a font of an <c>@font-face</c> rule. Its face is made here, from its own bytes, because
    /// another font of the document or the machine can have the same name. A font that cannot be
    /// embedded, or whose colour glyphs ask for too much, is refused, so that the next source of the rule is tried.
    /// </summary>
    protected override async ValueTask<bool> AddFontFromStream(string fontFamilyName, Stream stream, string? format,
        FontFaceDescriptors descriptors = default, IReadOnlyList<RuneInterval>? unicodeRanges = null)
    {
        var face = new WebFace(fontFamilyName, descriptors, unicodeRanges);
        var read = await TryAddFontAsync(face, stream, format).ConfigureAwait(false);
        // A rule has one or more sources, and the engine tries the next one only after a source that cannot be read.
        if (read)
            _unreadable.RemoveAll(face.IsSameAs);
        else
            _unreadable.Add(face);
        return read;
    }

    private async ValueTask<bool> TryAddFontAsync(WebFace webFace, Stream stream, string? format)
    {
        if (format is not (null or "opentype" or "truetype" or "woff" or "woff2"))
            return false;
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy).ConfigureAwait(false);
        var file = copy.ToArray();
        try
        {
            var (contentHash, face) = FontLibrary.ReadFace(file, typeface => ColourFontCost.Check(typeface, ThrowIfStopped));
            _facesOfThisCall.TryAdd(contentHash, face);
        }
        catch (ArgumentException)
        {
            return false;
        }
        await _typefaces.AddFont(new MemoryStream(file), NameInFontSet(webFace.Family), webFace.Descriptors, webFace.UnicodeRanges).ConfigureAwait(false);
        Add(webFace.Family);
        return true;
    }

    protected override async ValueTask<bool> AddLocalFont(string fontFamilyName, string localFontFaceName,
        FontFaceDescriptors descriptors = default, IReadOnlyList<RuneInterval>? unicodeRanges = null)
    {
        if (!_fonts.UseSystemFonts
            || !await _typefaces.AddLocalFontFamily(fontFamilyName, localFontFaceName, descriptors, unicodeRanges).ConfigureAwait(false))
            return false;
        Add(fontFamilyName);
        _unreadable.RemoveAll(new WebFace(fontFamilyName, descriptors, unicodeRanges).IsSameAs);
        return true;
    }

    protected override Font CreateFontInt(string family, double size, PaintFontStyle style, double weight = 400, double stretch = 100,
        double? obliqueSkewSinus = null, string? variations = null)
    {
        if (IsNamedAndMissing(family))
            return null!;
        var font = _typefaces.GetFont(NameInFontSet(Standing(family)), size, style, weight, stretch, obliqueSkewSinus, variations)!;
        return family == PlatformDefaultStandIn ? new StandInFont(font, () => NextOfThePlatformDefault.MayBeThere) : font;
    }

    protected override Font CreateFontInt(FontFamily family, double size, PaintFontStyle style, double weight = 400, double stretch = 100,
        double? obliqueSkewSinus = null, string? variations = null) =>
        CreateFontInt(family.Name, size, style, weight, stretch, obliqueSkewSinus, variations);

    protected override Font? CreateFontForCodepointInt(string family, double size, PaintFontStyle style, double weight, double stretch,
        double? obliqueSkewSinus, Rune codepoint, string? variations)
    {
        // Asked only for a family of the list of the text, and not for the one that is used where a whole list is missing.
        if (family == PlatformDefaultStandIn)
            _svgTextNamesThePlatformDefault = true;
        return family != PlatformDefaultStandIn && !IsNamedAndMissing(family) && Note(family)
            ? _typefaces.GetFontForCodepoint(NameInFontSet(Standing(family)), size, style, codepoint, weight, stretch, obliqueSkewSinus, variations)
            : null;
    }

    protected override Font? CreateSystemFallbackFontForCodepointInt(double size, PaintFontStyle style, double weight, double stretch,
        double? obliqueSkewSinus, Rune codepoint, EmojiPresentation presentation, string? variations) =>
        // A machine that has fonts has the default family. Without them, the engine would take any font of this document.
        _fonts.UseSystemFonts && Has(FontDefaults.DefaultFamily)
            ? _typefaces.GetSystemFallbackFontForCodepoint(size, style, codepoint, weight, stretch, obliqueSkewSinus, presentation, variations)
            : _families.Prepend(Fallback)
                .Select(family => _typefaces.GetFontForCodepoint(NameInFontSet(family), size, style, codepoint, weight, stretch, obliqueSkewSinus, variations))
                .FirstOrDefault(font => font?.HasGlyph(codepoint) == true
                    && (presentation == EmojiPresentation.NoPreference || font.MatchesEmojiPresentation(codepoint, presentation)));

    // The engine asks this of the families a piece of HTML text names, there or not, which is how a missing one is seen.
    protected override bool FamilyHasExplicitUnicodeRangesInt(string family)
    {
        ThrowIfStopped();
        if (IsPlatformDefault(family))
            _questionsOfThePlatformDefault++;
        return Note(family) && _typefaces.FamilyHasExplicitUnicodeRanges(NameInFontSet(Standing(family)));
    }

    /// <summary>Ends a call that is over. The engine has no way to be stopped, so what it asks for often calls this.</summary>
    public void ThrowIfStopped() => _resources.ThrowIfFailed();

    /// <inheritdoc cref="DocumentResources.Failed"/>
    public Exception Failed(Exception e) => _resources.Failed(e);

    public void CountPicture(RasterSurface picture) => _resources.CountPicture((long)picture.Width * picture.Height);

    public void CountPlacing() => _resources.CountPicture(DocumentResources.PixelsForAPlacing);

    /// <param name="area">What the pattern covers, in square points.</param>
    public void CountPattern(double area) =>
        _resources.CountPicture(DocumentResources.PixelsForAPattern + (long)Math.Min(area / DocumentResources.PatternPointsForAPixel, int.MaxValue));

    public void CountPatternTile()
    {
        if (++_patternTiles % DocumentResources.PatternTilesForAPixel == 0)
            _resources.CountPicture(1);
    }

    public FontFaces FacesOf(Typeface typeface)
    {
        ThrowIfStopped();
        if (_fonts.TryGetFace(typeface, out var face) || _facesOfThisCall.TryGetValue(typeface.ContentHash, out face))
            return face;
        if (!_fonts.UseSystemFonts)
            throw new InvalidOperationException($"The font '{typeface.FullName}' is not one that was given, and system fonts are off.");

        return _facesOfThisCall[typeface.ContentHash] = FacesOfTheMachine(typeface);
    }

    // The engine first asks for a font while it loads the document, so these cannot wait until all is loaded.
    private (string[] Families, string? Variable)[] MarginBoxLists => _marginBoxLists ??= _named.MarginBoxLists().ToArray();

    private static bool IsPlatformDefault(string family) => family.Equals(FontDefaults.DefaultFamily, StringComparison.OrdinalIgnoreCase);

    private void ReadText(string text, bool isStyleSheet)
    {
        (_marginBoxLists, _nextOfThePlatformDefault) = (null, null);
        MapNames(_named.Read(text, isStyleSheet));
        foreach (var embedded in _resources.EmbeddedTexts)
            MapNames(_named.Read(embedded, isStyleSheet: false));
        _resources.EmbeddedTexts.Clear();
    }

    private void MapNames(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            if (name.Length > 0 && !IsPlatformDefault(name) && !GenericFamilies.Contains(name))
                AddFontFamilyMapping(name, NamedStandIn + name);
        }
    }

    private bool IsNamedAndMissing(string family)
    {
        if (!family.StartsWith(NamedStandIn, StringComparison.Ordinal))
            return false;
        Note(family[NamedStandIn.Length..]);
        return true;
    }

    private bool IsAdded(string family) => _families.Contains(family, StringComparer.OrdinalIgnoreCase);

    private bool Has(string family) => IsAdded(family) || (_fonts.UseSystemFonts && InstalledFamilies.Value.Contains(family));

    private void Add(string family)
    {
        if (IsAdded(family))
            return;
        _families.Add(family);
        _nextOfThePlatformDefault = null;
        AddFontFamily(new Family(family));
    }

    private bool Note(string family)
    {
        if (family == UnnamedFamily || Has(family))
            return true;
        if (!GenericFamilies.Contains(family) && !_missing.Contains(family, StringComparer.OrdinalIgnoreCase))
            _missing.Add(family);
        return false;
    }

    private string Fallback =>
        (_fonts.FallbackFamily is { } chosen && Has(chosen) ? chosen : null)
        ?? (_fonts.UseSystemFonts && Has(FontDefaults.DefaultFamily) ? FontDefaults.DefaultFamily : null)
        ?? _families.FirstOrDefault()
        ?? throw new InvalidOperationException(
            "The HTML cannot be rendered. There is no font to set its text in. Add the bytes of a font file to the Fonts of the options, carry a font in an @font-face rule as a data: URI, or set UseSystemFonts where the machine has fonts.");

    /// <summary>
    /// The family that follows the default family of the platform in a list of a page margin box or of
    /// SVG text. The mapping of the default family, which the engine needs where a whole list is
    /// missing, also stops it at that family in such a list, and the font would depend on the platform.
    /// The engine does not say for which list it asks, so where two go on to different families, the
    /// first counts. For SVG text that matters only to the spaces: see <see cref="StandInFont"/>.
    /// </summary>
    private (string? Family, bool MayBeThere) NextOfThePlatformDefault => _nextOfThePlatformDefault ??= FindNextOfThePlatformDefault();

    private (string? Family, bool MayBeThere) FindNextOfThePlatformDefault()
    {
        var ofMarginBoxes = MarginBoxLists.Select(list => list.Families.SkipWhile(family => !IsPlatformDefault(family))).Where(families => families.Any()).ToArray();
        var lists = ofMarginBoxes.Length > 0 ? ofMarginBoxes : _named.HasSvgText ? _named.ListsAfter(FontDefaults.DefaultFamily) : [];
        var next = lists.Select(families => families.FirstOrDefault(Has)).FirstOrDefault(family => family is not null);
        return (next, next is not null || (_named.HasSvgText && _named.Name(FontDefaults.DefaultFamily)));
    }

    /// <summary>The family whose fonts are used when one of this name is asked for.</summary>
    private string Standing(string family)
    {
        var chosenTakesThePlaceOfThePlatformDefault = _fonts.FallbackFamily is not null && !IsAdded(family)
            && IsPlatformDefault(family);
        if (family == PlatformDefaultStandIn)
            return NextOfThePlatformDefault.Family ?? Fallback;
        return family == UnnamedFamily || chosenTakesThePlaceOfThePlatformDefault ? Fallback : family;
    }

    private string NameInFontSet(string family) => _fonts.UseSystemFonts ? family : "pdfpinata-html " + family;

    /// <summary>The engine finds the program of an installed font by name only, so the hash says whether it found the right one.</summary>
    private FontFaces FacesOfTheMachine(Typeface typeface)
    {
        ArgumentException? refusal = null;
        if (_typefaces.Set.TryGetFontData(typeface.FullName, out var program))
        {
            try
            {
                var (contentHash, face) = FontLibrary.ReadFace(program.ToArray());
                if (contentHash == typeface.ContentHash)
                    return face;
            }
            catch (ArgumentException e)
            {
                refusal = e;
            }
        }
        throw new InvalidOperationException(
            $"The font '{typeface.FullName}' was chosen for some text, but its program could not be read to embed it. Add the font to the Fonts of the options.",
            refusal);
    }

    /// <summary>What an <c>@font-face</c> rule declares. Two rules that declare the same give text the same font, the last one that can be read.</summary>
    private sealed record WebFace(string Family, FontFaceDescriptors Descriptors, IReadOnlyList<RuneInterval>? UnicodeRanges)
    {
        public bool IsSameAs(WebFace other) => Family.Equals(other.Family, StringComparison.OrdinalIgnoreCase)
            && Descriptors.Equals(other.Descriptors) && (UnicodeRanges ?? []).SequenceEqual(other.UnicodeRanges ?? []);
    }

    private sealed class Typefaces : SvgRenderContext
    {
        public FontSet Set => FontSet;
    }

    private sealed class Family(string name) : FontFamily
    {
        public override string Name => name;
    }
}
