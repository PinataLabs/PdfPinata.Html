using PdfPinata.Drawing;
using PeachBrackets;
using PeachDrawing.Core;
using PeachDrawing.Svg;
using PeachDrawing.Text;

namespace PdfPinata.Html.Engine;

/// <summary>
/// What the engine asks of its host while it renders one document: fonts, images and resources. The
/// engine's font set is not safe to share, so each call makes its own context.
/// </summary>
internal sealed class PdfRenderContext : SvgRenderContext
{
    private readonly FontLibrary _fonts;
    private readonly Dictionary<string, XFontFace> _facesOfThisCall = [];

    private PdfRenderContext(FontLibrary fonts) => _fonts = fonts;

    public static async ValueTask<PdfRenderContext> CreateAsync(FontLibrary fonts)
    {
        var context = new PdfRenderContext(fonts);
        foreach (var file in fonts.Files)
            await context.AddFont(new MemoryStream(file), null).ConfigureAwait(false);
        return context;
    }

    public override string GetCssMediaType(IEnumerable<string> mediaTypesAvailable) =>
        mediaTypesAvailable.Contains("print") ? "print" : "all";

    /// <summary>Serves what the document carries in a <c>data:</c> URI. Nothing is read from a file or the network.</summary>
    public override ValueTask<RNetworkResponse?> GetResourceStream(Uri uri) =>
        uri is { IsAbsoluteUri: true, Scheme: "data" }
            ? HostResourceLoader.LoadAsync(uri, allowNetwork: false, allowLocalFiles: false)
            : default;

    protected override Image ImageFromStreamInt(Stream memoryStream) => PdfImage.Decode(memoryStream);

    /// <summary>
    /// Adds a font of an <c>@font-face</c> rule. Its face is made here, from its own bytes, because
    /// another font of the document or the machine can have the same name. A font that cannot be
    /// embedded is refused, so that the next source of the rule is tried.
    /// </summary>
    protected override async ValueTask<bool> AddFontFromStream(string fontFamilyName, Stream stream, string? format,
        FontFaceDescriptors descriptors = default, IReadOnlyList<RuneInterval>? unicodeRanges = null)
    {
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy).ConfigureAwait(false);
        var file = copy.ToArray();
        try
        {
            var (contentHash, face) = FontLibrary.ReadFace(file);
            _facesOfThisCall.TryAdd(contentHash, face);
        }
        catch (ArgumentException)
        {
            return false;
        }
        return await base.AddFontFromStream(fontFamilyName, new MemoryStream(file), format, descriptors, unicodeRanges).ConfigureAwait(false);
    }

    /// <exception cref="InvalidOperationException">The font cannot be embedded.</exception>
    public XFontFace FaceOf(Typeface typeface)
    {
        if (_fonts.TryGetFace(typeface, out var face) || _facesOfThisCall.TryGetValue(typeface.ContentHash, out face))
            return face;

        return _facesOfThisCall[typeface.ContentHash] = FaceOfTheMachine(typeface);
    }

    /// <summary>The engine finds the program of an installed font by name only, so the hash says whether it found the right one.</summary>
    private XFontFace FaceOfTheMachine(Typeface typeface)
    {
        ArgumentException? refusal = null;
        if (FontSet.TryGetFontData(typeface.FullName, out var program))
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
}
