using System.Numerics;
using PdfPinata.Drawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <summary>
/// The engine's paint surface, written as PdfPinata drawing on one page. One layout unit is one
/// point.
/// </summary>
internal sealed partial class PdfCanvas(PdfRenderContext context, XGraphics graphics, double width, double height)
    : Canvas(context, new Rect(0, 0, width, height))
{
    private readonly Stack<Matrix3x2> _outerTransforms = [];
    private Matrix3x2 _transform = Matrix3x2.Identity;

    /// <summary>
    /// A canvas for the engine to lay a document out against, before there is a page. It measures as
    /// a page canvas does, and what is drawn on it goes nowhere.
    /// </summary>
    public static PdfCanvas ForMeasuring(PdfRenderContext context) =>
        new(context, XGraphics.CreateMeasureContext(new XSize(1, 1), XGraphicsUnit.Point, XPageDirection.Downwards), 1, 1);

    public override Matrix3x2 CurrentTransform => _transform;

    public override (double X, double Y) TransformScale =>
        (Math.Sqrt(_transform.M11 * _transform.M11 + _transform.M12 * _transform.M12),
            Math.Sqrt(_transform.M21 * _transform.M21 + _transform.M22 * _transform.M22));

    public override void PushClip(Rect rect)
    {
        _clipStack.Push(rect);
        graphics.Save();
        graphics.IntersectClip(ToXRect(rect));
    }

    public override void PushClip(GraphicsPath path)
    {
        _clipStack.Push(_clipStack.Peek());
        graphics.Save();
        graphics.IntersectClip(((PdfPath)path).ToXPath());
    }

    public override void PushClipExclude(Rect rect)
    {
        _clipStack.Push(_clipStack.Peek());
        graphics.Save();
        // Everything but the rectangle: a rectangle far larger than any page, with this one cut out of it.
        var outside = new XGraphicsPath { FillMode = XFillMode.Alternate };
        outside.AddRectangle(-20000, -20000, 40000, 40000);
        outside.AddRectangle(ToXRect(rect));
        graphics.IntersectClip(outside);
    }

    public override void PopClip()
    {
        graphics.Restore();
        // The engine pops once more than it pushed when it suspends clipping, and the page's own clip stays.
        if (_clipStack.Count > 1)
            _clipStack.Pop();
    }

    public override void PushTransform(Matrix3x2 matrix)
    {
        graphics.Save();
        graphics.MultiplyTransform(new XMatrix(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31, matrix.M32));
        _outerTransforms.Push(_transform);
        _transform = matrix * _transform;
    }

    public override void PopTransform()
    {
        graphics.Restore();
        _transform = _outerTransforms.Pop();
    }

    public override object SetAntiAliasSmoothingMode() => this;

    public override void ReturnPreviousSmoothingMode(object? prevMode)
    {
    }

    public override GraphicsPath GetGraphicsPath() => new PdfPath();

    public override void Dispose() => graphics.Dispose();

    private static XRect ToXRect(Rect rect) => new(rect.X, rect.Y, Math.Max(rect.Width, 0), Math.Max(rect.Height, 0));

    private static XColor ToXColor(PaintColor color) => XColor.FromArgb(color.A, color.R, color.G, color.B);
}
