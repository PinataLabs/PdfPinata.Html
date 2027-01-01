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
        var form = new XForm(document, new XSize(Math.Max(width, 1), Math.Max(height, 1)));
        // The engine reads the transform of a tile's canvas to place what it draws there against the page.
        var canvas = new PdfCanvas(context, document, XGraphics.FromForm(form), width, height) { _transform = _transform };
        return (canvas, new PdfTile(width, height, form));
    }

    public override void DrawImageWithOpacity(Image image, Rect destRect, double opacity, PaintBlendMode blendMode = PaintBlendMode.Normal)
    {
        graphics.Save();
        graphics.BlendMode = ToXBlendMode(blendMode);
        using (graphics.BeginTransparencyGroup(ToXRect(destRect), Math.Clamp(opacity, 0, 1)))
            Place(image, destRect);
        graphics.Restore();
    }

    public override void DrawImageMasked(Image image, Image maskImage, Rect destRect) =>
        PlaceThrough(RecordMask(maskImage, destRect, XSoftMaskKind.Luminosity), image, destRect);

    public override void DrawImageAlphaMasked(Image image, Image maskImage, Rect destRect, bool invert = false)
    {
        var shape = RecordMask(maskImage, destRect, XSoftMaskKind.Alpha);
        if (!invert)
        {
            PlaceThrough(shape, image, destRect);
            return;
        }

        // A mask cannot be turned round. So a second mask is light where the first is clear and dark where it is opaque.
        var bounds = ToXRect(destRect);
        XSoftMask inverse;
        using (graphics.BeginSoftMask(bounds, XSoftMaskKind.Luminosity, out inverse))
            PaintClearness(shape, bounds);
        PlaceThrough(inverse, image, destRect);
    }

    public override void DrawImageBlendedOver(Image top, Image bottom, Rect destRect, PaintBlendMode blendMode)
    {
        using (graphics.BeginTransparencyGroup(ToXRect(destRect)))
        {
            Place(bottom, destRect);
            DrawImageWithOpacity(top, destRect, 1, blendMode);
        }
    }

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
    public override void DrawImageWithColorMatrix(Image image, Rect destRect, ColorMatrix matrix)
    {
        var bounds = ToXRect(destRect);
        var shape = RecordMask(image, destRect, XSoftMaskKind.Alpha);
        using (graphics.BeginTransparencyGroup(bounds, Math.Clamp(matrix.Linear.M44, 0, 1)))
        using (graphics.ApplySoftMask(shape))
        {
            graphics.DrawRectangle(XBrushes.Black, bounds);
            Place(image, destRect);
            graphics.BlendMode = XBlendMode.ColorDodge;
            using (graphics.BeginTransparencyGroup(bounds))
                PaintClearness(shape, bounds);

            foreach (var layer in ToneLayers.For(matrix))
            {
                graphics.BlendMode = layer.Mode;
                graphics.DrawRectangle(new XSolidBrush(layer.Colour), bounds);
            }
        }
    }

    /// <summary>Paints white where the shape is clear, black where it is opaque and the grey between where it is between.</summary>
    private void PaintClearness(XSoftMask shape, XRect bounds)
    {
        graphics.DrawRectangle(XBrushes.White, bounds);
        using (graphics.ApplySoftMask(shape))
            graphics.DrawRectangle(XBrushes.Black, bounds);
    }

    public override void PushBlendMode(PaintBlendMode mode)
    {
        graphics.Save();
        graphics.BlendMode = ToXBlendMode(mode);
    }

    public override void PopBlendMode() => graphics.Restore();

    private XSoftMask RecordMask(Image maskImage, Rect destRect, XSoftMaskKind kind)
    {
        using (graphics.BeginSoftMask(ToXRect(destRect), kind, out var mask))
        {
            Place(maskImage, destRect);
            return mask;
        }
    }

    private void PlaceThrough(XSoftMask mask, Image image, Rect destRect)
    {
        using (graphics.ApplySoftMask(mask))
            Place(image, destRect);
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
