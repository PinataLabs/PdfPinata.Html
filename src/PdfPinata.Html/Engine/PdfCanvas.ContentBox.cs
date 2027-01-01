using System.Numerics;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <content>
/// Engine 0.10.2 rounds the place of an image, an inline SVG or a frame down to a whole point, and
/// its box is not rounded (jhaygood86/PeachPDF#2562, fixed there and not yet released). So a clear
/// background, which the engine draws first and does not round, marks the box of the content, and the
/// content is moved back to it.
/// </content>
internal sealed partial class PdfCanvas
{
    // The mark is the second layer. A document that sets one background-image of its own has one layer, which keeps the
    // origin and the repeat that CSS gives it.
    public const string ContentBoxRule =
        "img, svg, object, embed, iframe, video { background: none, radial-gradient(farthest-side, rgb(1 2 3 / 0), rgb(3 2 1 / 0)) content-box border-box no-repeat }";

    private static readonly PaintColor MarkStart = PaintColor.FromArgb(0, 1, 2, 3), MarkEnd = PaintColor.FromArgb(0, 3, 2, 1);

    private ContentBox? _contentBox;

    /// <summary>The box as the engine rounds it, and how far the content has to move from there.</summary>
    private readonly record struct ContentBox(Rect Rounded, double MoveX, double MoveY);

    private bool TryMarkContentBox(Brush brush)
    {
        if (brush is not RadialGradientBrush { Stops: [var first, .., var last] } mark || first.PaintColor != MarkStart || last.PaintColor != MarkEnd)
            return false;
        var (x, y) = (mark.Center.X - mark.RadiusX, mark.Center.Y - mark.RadiusY);
        _contentBox = new ContentBox(new Rect(Math.Floor(x), Math.Floor(y), mark.RadiusX * 2, mark.RadiusY * 2), x - Math.Floor(x), y - Math.Floor(y));
        return true;
    }

    /// <summary>The engine draws the content as the first image or the first clip to a rectangle after the mark.</summary>
    private ContentBox? TakeContentBox()
    {
        var box = _contentBox;
        _contentBox = null;
        return box;
    }

    private Rect InContentBox(Rect drawn) =>
        TakeContentBox() is { } box && IsIn(box.Rounded, drawn)
            ? new Rect(drawn.X + box.MoveX, drawn.Y + box.MoveY, drawn.Width, drawn.Height)
            : drawn;

    /// <summary>The engine draws some content under a clip to its rounded box. This is how far the content is from its box.</summary>
    private (double X, double Y)? ToContentBox(Rect clip) =>
        TakeContentBox() is { } box && IsIn(box.Rounded, clip) && IsIn(clip, box.Rounded) ? (box.MoveX, box.MoveY) : null;

    /// <summary>The engine draws an image that its EXIF data or image-orientation turns under a transform of its own. The box is then needed in the space of the image.</summary>
    private static ContentBox? Turned(ContentBox? contentBox, Matrix3x2 matrix)
    {
        if (contentBox is not { } box || matrix is not ({ M12: 0, M21: 0 } or { M11: 0, M22: 0 }) || !Matrix3x2.Invert(matrix, out var inverse))
            return null;
        var (first, second) = (Vector2.Transform(new Vector2((float)box.Rounded.X, (float)box.Rounded.Y), inverse),
            Vector2.Transform(new Vector2((float)box.Rounded.Right, (float)box.Rounded.Bottom), inverse));
        var move = Vector2.TransformNormal(new Vector2((float)box.MoveX, (float)box.MoveY), inverse);
        return new ContentBox(Rect.FromLTRB(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y), Math.Max(first.X, second.X), Math.Max(first.Y, second.Y)), move.X, move.Y);
    }

    private static bool IsIn(Rect outer, Rect inner)
    {
        const double rounding = 0.01;
        return inner.X >= outer.X - rounding && inner.Y >= outer.Y - rounding && inner.Right <= outer.Right + rounding && inner.Bottom <= outer.Bottom + rounding;
    }
}
