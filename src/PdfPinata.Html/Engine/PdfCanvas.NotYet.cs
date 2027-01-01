using PeachDrawing.Core;
using PeachDrawing.Text.Shaping;

namespace PdfPinata.Html.Engine;

/// <content>
/// What this canvas does not do yet. Each member gives the answer the engine defines for a canvas
/// that cannot, so the engine paints the content plainly: a group without its opacity, a shape
/// without its blend mode.
/// </content>
internal sealed partial class PdfCanvas
{
    public override (Canvas Graphics, Image Image)? CreateTile(double width, double height) => null;

    public override void DrawImageMasked(Image image, Image maskImage, Rect destRect)
    {
    }

    public override void DrawImageWithOpacity(Image image, Rect destRect, double opacity, PaintBlendMode blendMode = PaintBlendMode.Normal)
    {
    }

    public override void DrawImageWithColorMatrix(Image image, Rect destRect, ColorMatrix matrix)
    {
    }

    public override void DrawImageAlphaMasked(Image image, Image maskImage, Rect destRect, bool invert = false)
    {
    }

    public override void DrawImageBlendedOver(Image top, Image bottom, Rect destRect, PaintBlendMode blendMode)
    {
    }

    public override void PushBlendMode(PaintBlendMode mode)
    {
    }

    public override void PopBlendMode()
    {
    }

    public override GraphicsPath? GetTextOutline(string str, Font font, PaintPoint baselineOrigin, double letterSpacing = 0,
        ShapeSettings? features = null) => null;

    public override void BeginMarkedContent(string structureType, int mcid)
    {
    }

    public override void EndMarkedContent()
    {
    }

    public override void BeginArtifact()
    {
    }

    public override void BeginVariableText()
    {
    }

    public override void EndVariableText()
    {
    }
}
