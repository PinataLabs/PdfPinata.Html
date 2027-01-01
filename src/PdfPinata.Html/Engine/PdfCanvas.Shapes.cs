using PdfPinata.Drawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

internal sealed partial class PdfCanvas
{
    public override void DrawLine(Pen pen, double x1, double y1, double x2, double y2)
    {
        if (ToXPen(pen) is { } stroke)
            graphics.DrawLine(stroke, x1, y1, x2, y2);
    }

    public override void DrawRectangle(Pen pen, double x, double y, double width, double height)
    {
        if (ToXPen(pen) is { } stroke)
            graphics.DrawRectangle(stroke, x, y, width, height);
    }

    public override void DrawRectangle(Brush brush, double x, double y, double width, double height)
    {
        if (ToXBrush(brush) is { } fill)
            graphics.DrawRectangle(fill, x, y, width, height);
    }

    public override void DrawPath(Pen pen, GraphicsPath path)
    {
        if (ToXPen(pen) is { } stroke)
            graphics.DrawPath(stroke, ((PdfPath)path).ToXPath());
    }

    public override void DrawPath(Brush brush, GraphicsPath path)
    {
        if (ToXBrush(brush) is { } fill)
            graphics.DrawPath(fill, ((PdfPath)path).ToXPath());
    }

    public override void DrawPolygon(Brush brush, PaintPoint[] points)
    {
        if (ToXBrush(brush) is { } fill)
            graphics.DrawPolygon(fill, Array.ConvertAll(points, p => new XPoint(p.X, p.Y)), XFillMode.Winding);
    }

    public override void DrawImage(Image image, Rect destRect)
    {
        if (image is not PdfImage decoded)
            return;
        var drawn = decoded.XImage;
        drawn.Interpolate = image.Interpolate;
        graphics.DrawImage(drawn, ToXRect(destRect));
    }

    public override void DrawImage(Image image, Rect destRect, Rect srcRect)
    {
        if (!(srcRect.Width > 0) || !(srcRect.Height > 0))
            return;
        var (scaleX, scaleY) = (destRect.Width / srcRect.Width, destRect.Height / srcRect.Height);
        graphics.Save();
        graphics.IntersectClip(ToXRect(destRect));
        DrawImage(image, new Rect(destRect.X - srcRect.X * scaleX, destRect.Y - srcRect.Y * scaleY, image.Width * scaleX, image.Height * scaleY));
        graphics.Restore();
    }

    /// <summary>Null for a paint that is not drawn yet: a gradient, a pattern or a hatch.</summary>
    private static XSolidBrush? ToXBrush(Brush brush) =>
        brush is SolidBrush solid ? new XSolidBrush(ToXColor(solid.PaintColor)) : null;

    /// <summary>A pen is drawn solid: its dash pattern is not written yet.</summary>
    private static XPen? ToXPen(Pen pen)
    {
        if (pen.Paint is null || ToXBrush(pen.Paint) is not { } stroke)
            return null;
        return new XPen(stroke, pen.Width)
        {
            LineCap = pen.LineCap switch { LineCap.Round => XLineCap.Round, LineCap.Square => XLineCap.Square, _ => XLineCap.Flat },
            LineJoin = pen.LineJoin switch { LineJoin.Round => XLineJoin.Round, LineJoin.Bevel => XLineJoin.Bevel, _ => XLineJoin.Miter },
            // A pen that sets no miter limit has 0, which a PDF cannot hold. 10 is the limit a PDF page starts with.
            MiterLimit = pen.MiterLimit >= 1 ? pen.MiterLimit : 10,
        };
    }
}
