using PdfPinata.Drawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <content>
/// Content the engine composes as one piece: an element with an opacity, a blend mode, a mask or a
/// colour filter. The engine draws the element on a tile and hands the tile back to be placed.
/// The tile is a PDF form, so the element stays text and shapes.
/// </content>
internal sealed partial class PdfCanvas
{
    public override (Canvas Graphics, Image Image)? CreateTile(double width, double height)
    {
        if (document is null || !(width > 0 && height > 0 && double.IsFinite(width) && double.IsFinite(height)))
            return null;
        var form = new XForm(document, new XSize(Math.Max(Number(width), 1), Math.Max(Number(height), 1)));
        // The engine reads the transform of a tile's canvas to place what it draws there against the page.
        var canvas = new PdfCanvas(context, document, XGraphics.FromForm(form), width, height, order) { _transform = _transform, _reads = _reads, _toPage = _toPage, _inGlyph = _inGlyph };
        return (canvas, new PdfTile(width, height, form, canvas));
    }

    public override void DrawImageWithOpacity(Image image, Rect destRect, double opacity, PaintBlendMode blendMode = PaintBlendMode.Normal) =>
        Show(destRect, page => PlaceWithOpacity(page, image, destRect, opacity, blendMode), image);

    private void PlaceWithOpacity(XGraphics page, Image image, Rect destRect, double opacity, PaintBlendMode blendMode)
    {
        page.Save();
        page.BlendMode = ToXBlendMode(blendMode);
        using (page.BeginTransparencyGroup(ToXRect(destRect), Math.Clamp(Number(opacity), 0, 1)))
            Place(page, image, destRect);
        page.Restore();
    }

    public override void DrawImageMasked(Image image, Image maskImage, Rect destRect) =>
        Show(destRect, page => PlaceThrough(page, RecordMask(page, maskImage, destRect, XSoftMaskKind.Luminosity), image, destRect), image, maskImage);

    public override void DrawImageAlphaMasked(Image image, Image maskImage, Rect destRect, bool invert = false) => Show(destRect, page =>
    {
        var shape = RecordMask(page, maskImage, destRect, XSoftMaskKind.Alpha);
        if (!invert)
        {
            PlaceThrough(page, shape, image, destRect);
            return;
        }

        // PdfPinata has no way to invert a mask.
        var bounds = ToXRect(destRect);
        XSoftMask inverse;
        using (page.BeginSoftMask(bounds, XSoftMaskKind.Luminosity, out inverse))
            PaintClearness(page, shape, bounds);
        PlaceThrough(page, inverse, image, destRect);
    }, image, maskImage);

    public override void DrawImageBlendedOver(Image top, Image bottom, Rect destRect, PaintBlendMode blendMode) => Show(destRect, page =>
    {
        using (page.BeginTransparencyGroup(ToXRect(destRect)))
        {
            Place(page, bottom, destRect);
            PlaceWithOpacity(page, top, destRect, 1, blendMode);
        }
    }, top, bottom);

    /// <summary>
    /// Draws a tile with its colours changed. PdfPinata has no function to run colours through, so
    /// layers of plain colour, each in a blend mode, are painted over the tile, and shown only where
    /// the tile is.
    /// <para>
    /// A blend mode changes a colour fully only where what is beneath is opaque. So the tile is first
    /// made opaque with its colours kept. Over black, each colour of the tile is multiplied by how
    /// opaque the tile is there. Colour dodge with how clear it is divides by the same again.
    /// </para>
    /// <para>
    /// An SVG filter can also scale how opaque the tile is, which the group does. One that adds to it,
    /// or takes it from the colours, is followed in its colours only.
    /// </para>
    /// </summary>
    public override void DrawImageWithColorMatrix(Image image, Rect destRect, ColorMatrix matrix) => Show(destRect, page =>
    {
        var bounds = ToXRect(destRect);
        var shape = RecordMask(page, image, destRect, XSoftMaskKind.Alpha);
        using (page.BeginTransparencyGroup(bounds, Math.Clamp(Number(matrix.Linear.M44), 0, 1)))
        using (page.ApplySoftMask(shape))
        {
            page.DrawRectangle(XBrushes.Black, bounds);
            Place(page, image, destRect);
            page.BlendMode = XBlendMode.ColorDodge;
            using (page.BeginTransparencyGroup(bounds))
                PaintClearness(page, shape, bounds);

            foreach (var layer in ToneLayers.For(matrix))
            {
                page.BlendMode = layer.Mode;
                page.DrawRectangle(new XSolidBrush(layer.Colour), bounds);
            }
        }
    }, image);

    /// <summary>Paints white where the shape is clear, black where it is opaque and the grey between where it is between.</summary>
    private static void PaintClearness(XGraphics page, XSoftMask shape, XRect bounds)
    {
        page.DrawRectangle(XBrushes.White, bounds);
        using (page.ApplySoftMask(shape))
            page.DrawRectangle(XBrushes.Black, bounds);
    }

    public override void PushBlendMode(PaintBlendMode mode)
    {
        var blend = ToXBlendMode(mode);
        Content.Push(page => page.BlendMode = blend);
    }

    public override void PopBlendMode() => Content.Pop();

    private XSoftMask RecordMask(XGraphics page, Image maskImage, Rect destRect, XSoftMaskKind kind)
    {
        using (page.BeginSoftMask(ToXRect(destRect), kind, out var mask))
        {
            Place(page, maskImage, destRect);
            return mask;
        }
    }

    private void PlaceThrough(XGraphics page, XSoftMask mask, Image image, Rect destRect)
    {
        using (page.ApplySoftMask(mask))
            Place(page, image, destRect);
    }

    /// <summary>
    /// The engine's other modes add colours or cut one shape by another, which a PDF cannot do, so
    /// they paint as normal.
    /// </summary>
    private static XBlendMode ToXBlendMode(PaintBlendMode mode) => mode switch
    {
        PaintBlendMode.Multiply => XBlendMode.Multiply,
        PaintBlendMode.Screen => XBlendMode.Screen,
        PaintBlendMode.Overlay => XBlendMode.Overlay,
        PaintBlendMode.Darken => XBlendMode.Darken,
        PaintBlendMode.Lighten => XBlendMode.Lighten,
        PaintBlendMode.ColorDodge => XBlendMode.ColorDodge,
        PaintBlendMode.ColorBurn => XBlendMode.ColorBurn,
        PaintBlendMode.HardLight => XBlendMode.HardLight,
        PaintBlendMode.SoftLight => XBlendMode.SoftLight,
        PaintBlendMode.Difference => XBlendMode.Difference,
        PaintBlendMode.Exclusion => XBlendMode.Exclusion,
        PaintBlendMode.Hue => XBlendMode.Hue,
        PaintBlendMode.Saturation => XBlendMode.Saturation,
        PaintBlendMode.Color => XBlendMode.Color,
        PaintBlendMode.Luminosity => XBlendMode.Luminosity,
        _ => XBlendMode.Normal,
    };
}
