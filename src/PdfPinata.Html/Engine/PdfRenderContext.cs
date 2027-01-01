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

    public XFontFace FaceOf(Typeface typeface)
    {
        if (_fonts.TryGetFace(typeface, out var face) || _facesOfThisCall.TryGetValue(typeface.ContentHash, out face))
            return face;

        // A font the document carries, or one of the machine's. The engine finds its program by name.
        if (!FontSet.TryGetFontData(typeface.FullName, out var program))
            throw new InvalidOperationException(
                $"The font '{typeface.FullName}' was chosen for some text, but its program could not be read to embed it. Add the font to the Fonts of the options.");
        return _facesOfThisCall[typeface.ContentHash] = XFontFace.FromBytes(program.ToArray());
    }
}
