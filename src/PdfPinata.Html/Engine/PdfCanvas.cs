using System.Numerics;
using PdfPinata.Drawing;
using PdfPinata.Pdf;
using PeachDrawing.Core;
using PeachPDF;

namespace PdfPinata.Html.Engine;

/// <summary>
/// Draws what the engine paints onto a page, or onto a tile. A canvas that only measures has no
/// document, so it makes no tile and no picture of an effect. The canvas of a page writes its text in
/// the order it reads, which <c>order</c> says. A tile writes its text as the engine paints it.
/// </summary>
internal sealed partial class PdfCanvas(PdfRenderContext context, PdfDocument? document, XGraphics target, double width, double height,
    ReadingOrder? order = null, bool ofPage = false)
    : Canvas(context, new Rect(0, 0, width, height))
{
    private readonly PdfContent _content = new(target, keepsText: ofPage);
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
        var area = ToXRect(rect);
        if (ToContentBox(rect) is { } box)
            Content.Push(page =>
            {
                page.TranslateTransform(box.X, box.Y);
                page.IntersectClip(area);
            }, Matrix3x2.CreateTranslation((float)box.X, (float)box.Y), rect);
        else
            Content.Push(page => page.IntersectClip(area), clip: rect);
    }

    public override void PushClip(GraphicsPath path)
    {
        _clipStack.Push(_clipStack.Peek());
        var (area, reach) = (((PdfPath)path).ToXPath(), ((PdfPath)path).Reach());
        // PDFium takes a clip with no line in it for no clip, so it is made a clip that is off the page.
        if (reach is null)
            area.AddRectangle(-20000, -20000, 1, 1);
        Content.Push(page => page.IntersectClip(area), clip: reach ?? new Rect(-20000, -20000, 1, 1));
    }

    public override void PushClipExclude(Rect rect)
    {
        _clipStack.Push(_clipStack.Peek());
        // Everything but the rectangle: a rectangle far larger than any page, with this one cut out of it.
        var outside = new XGraphicsPath { FillMode = XFillMode.Alternate };
        outside.AddRectangle(-20000, -20000, 40000, 40000);
        outside.AddRectangle(ToXRect(rect));
        Content.Push(page => page.IntersectClip(outside));
    }

    public override void PopClip()
    {
        Content.Pop();
        _clipStack.Pop();
    }

    public override void PushTransform(Matrix3x2 matrix)
    {
        _contentBox = Turned(_contentBox, matrix);
        var moved = ToXMatrix(matrix);
        Content.Push(page => page.MultiplyTransform(moved), matrix);
        // The engine moves the page before it clips to the content of it, and all else after.
        if (ofPage && _outerTransforms.Count == 0 && _clipStack.Count == 1)
            _toPage = matrix;
        _outerTransforms.Push(_transform);
        _transform = matrix * _transform;
    }

    public override void PopTransform()
    {
        _contentBox = null;
        Content.Pop();
        _transform = _outerTransforms.Pop();
        if (_outerTransforms.Count == 0)
            _toPage = Matrix3x2.Identity;
    }

    public override object SetAntiAliasSmoothingMode() => this;

    public override void ReturnPreviousSmoothingMode(object? prevMode)
    {
    }

    public override GraphicsPath GetGraphicsPath() => new PdfPath();

    public Rect? Inked => Content.Inked;

    /// <summary>
    /// Writes the text of a page that is still to be written. Nothing may be drawn after it. Text that
    /// cannot be written fails here and not in the paint of its box, where the engine would have
    /// said so in its own exception. So it is said the same way.
    /// </summary>
    public void Finish()
    {
        try
        {
            Content.Finish();
        }
        catch (Exception e)
        {
            throw new HtmlRenderException("The text of a page cannot be written.", HtmlRenderErrorType.Paint, e);
        }
    }

    public override void Dispose() => Content.Dispose();

    private static XRect ToXRect(Rect rect) => new(rect.X, rect.Y, Math.Max(rect.Width, 0), Math.Max(rect.Height, 0));

    private static XColor ToXColor(PaintColor color) => XColor.FromArgb(color.A, color.R, color.G, color.B);

    private static XMatrix ToXMatrix(Matrix3x2 matrix) => new(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31, matrix.M32);
}
