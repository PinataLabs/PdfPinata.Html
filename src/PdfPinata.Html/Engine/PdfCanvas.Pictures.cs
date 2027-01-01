using PdfPinata.Drawing;
using PeachDrawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <content>
/// What a PDF has no operator for: a blur, a filter that mixes colours, a conic gradient. The engine
/// paints these as pixels, at the resolution the options give, and the canvas places the picture.
/// </content>
internal sealed partial class PdfCanvas
{
    protected override bool SupportsLayerEffects => true;

    public override RasterRegion? BeginRasterSurface(Rect layoutBounds, double? dpiOverride = null)
    {
        if (document is null)
            return null;
        var picture = RasterSurfaceFactory.Create(context, PixelsPerPoint, layoutBounds, dpiOverride ?? context.RasterizationDpi, context.MaxRasterPixels,
            TransformScale, _transform);
        if (picture is not null)
            context.CountPicture(picture.Surface);
        return picture;
    }

    public override void DrawRaster(RasterSurface surface)
    {
        _contentBox = null;
        Content.Draw(surface.LayoutRect, page => PlaceRaster(page, surface));
    }

    private void PlaceRaster(XGraphics page, RasterSurface surface)
    {
        using var picture = PdfImage.From(surface);
        Place(page, picture, surface.LayoutRect);
    }

    protected override void ApplyLayerEffects(RasterSurface surface, IReadOnlyList<LayerEffect> effects) => RasterLayerEffects.Apply(surface, effects);
}
