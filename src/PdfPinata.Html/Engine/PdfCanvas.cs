using System.Numerics;
using PdfPinata.Drawing;
using PdfPinata.Pdf;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <summary>
/// Draws what the engine paints onto a page, or onto a tile. A canvas that only measures has no
/// document, so it makes no tile and no picture of an effect.
/// </summary>
internal sealed partial class PdfCanvas(PdfRenderContext context, PdfDocument? document, XGraphics target, double width, double height)
    : Canvas(context, new Rect(0, 0, width, height))
{
    private readonly Stack<Matrix3x2> _outerTransforms = [];
    private Matrix3x2 _transform = Matrix3x2.Identity;

    public static PdfCanvas ForMeasuring(PdfRenderContext context) =>
        new(context, null, XGraphics.CreateMeasureContext(new XSize(1, 1), XGraphicsUnit.Point, XPageDirection.Downwards), 1, 1);

    public override Matrix3x2 CurrentTransform => _transform;

    public override (double X, double Y) TransformScale =>
        (Math.Sqrt(_transform.M11 * _transform.M11 + _transform.M12 * _transform.M12),
            Math.Sqrt(_transform.M21 * _transform.M21 + _transform.M22 * _transform.M22));

    public override void PushClip(Rect rect)
    {
        _clipStack.Push(rect);
        Graphics.Save();
        MoveToContentBox(rect);
        Graphics.IntersectClip(ToXRect(rect));
    }

    public override void PushClip(GraphicsPath path)
    {
        _clipStack.Push(_clipStack.Peek());
        Graphics.Save();
        Graphics.IntersectClip(((PdfPath)path).ToXPath());
    }

    public override void PushClipExclude(Rect rect)
    {
        _clipStack.Push(_clipStack.Peek());
        Graphics.Save();
        // Everything but the rectangle: a rectangle far larger than any page, with this one cut out of it.
        var outside = new XGraphicsPath { FillMode = XFillMode.Alternate };
        outside.AddRectangle(-20000, -20000, 40000, 40000);
        outside.AddRectangle(ToXRect(rect));
        Graphics.IntersectClip(outside);
    }

    public override void PopClip()
    {
        Graphics.Restore();
        _clipStack.Pop();
    }

    public override void PushTransform(Matrix3x2 matrix)
    {
        _contentBox = Turned(_contentBox, matrix);
        Graphics.Save();
        _outerTransforms.Push(_transform);
        _transform = matrix * _transform;
        var added = ToXMatrix(matrix);
        if (CanBeSeen(added * Graphics.Transform))
            Graphics.MultiplyTransform(added);
        else
            Graphics.IntersectClip(default(XRect));
    }

    public override void PopTransform()
    {
        _contentBox = null;
        Graphics.Restore();
        _transform = _outerTransforms.Pop();
    }

    public override object SetAntiAliasSmoothingMode() => this;

    public override void ReturnPreviousSmoothingMode(object? prevMode)
    {
    }

    public override GraphicsPath GetGraphicsPath()
    {
        context.ThrowIfStopped();
        return new PdfPath();
    }

    public override void Dispose()
    {
        try
        {
            DrawTiles();
        }
        finally
        {
            target.Dispose();
        }
    }

    private static XColor ToXColor(PaintColor color) => XColor.FromArgb(color.A, color.R, color.G, color.B);
}
