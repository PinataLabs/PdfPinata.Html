using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <content>
/// Engine 0.10.2 rounds the place of an image, an inline SVG or a frame down to a whole point, and
/// its box is not rounded (jhaygood86/PeachPDF#2562, which the engine after it has mended). So a clear
/// background, which the engine draws first and does not round, marks the box of the content, and the
/// content is moved back to it. Content whose own style sets a <c>background</c> or
/// <c>background-image</c> has no mark, and stays where the engine puts it.
/// </content>
internal sealed partial class PdfCanvas
{
    // The mark is the second layer. A document that sets one background-image of its own has one layer, which keeps the
    // origin and the repeat that CSS gives it.
    public const string ContentBoxRule =
        "img, svg, object, embed, iframe, video { background: none, radial-gradient(farthest-side, rgb(1 2 3 / 0), rgb(3 2 1 / 0)) content-box border-box no-repeat }";

    private static readonly PaintColor MarkStart = PaintColor.FromArgb(0, 1, 2, 3), MarkEnd = PaintColor.FromArgb(0, 3, 2, 1);

    private Rect? _contentBox;

    /// <summary>The gradient is as large as the content, whatever is filled with it.</summary>
    private bool IsContentBoxMark(Brush brush)
    {
        if (brush is not RadialGradientBrush { Stops: [var first, .., var last] } mark || first.PaintColor != MarkStart || last.PaintColor != MarkEnd)
            return false;
        _contentBox = new Rect(mark.Center.X - mark.RadiusX, mark.Center.Y - mark.RadiusY, mark.RadiusX * 2, mark.RadiusY * 2);
        return true;
    }

    /// <summary>
    /// The engine draws the content as the first image or the first clip to a rectangle after the mark. So the mark
    /// ends there, and at a transform, whether or not it is used: content that is missing leaves it to nothing else.
    /// </summary>
    private Rect? TakeContentBox()
    {
        var box = _contentBox;
        _contentBox = null;
        return box;
    }

    private Rect InContentBox(Rect drawn) =>
        TakeContentBox() is { } box && IsIn(Rounded(box), drawn)
            ? new Rect(drawn.X + box.X - Math.Floor(box.X), drawn.Y + box.Y - Math.Floor(box.Y), drawn.Width, drawn.Height)
            : drawn;

    /// <summary>The engine draws some content under a clip to its rounded box, and all of it moves with the clip.</summary>
    private void MoveToContentBox(Rect clip)
    {
        if (TakeContentBox() is { } box && IsIn(Rounded(box), clip) && IsIn(clip, Rounded(box)))
            graphics.TranslateTransform(box.X - clip.X, box.Y - clip.Y);
    }

    private static Rect Rounded(Rect box) => new(Math.Floor(box.X), Math.Floor(box.Y), box.Width, box.Height);

    private static bool IsIn(Rect outer, Rect inner)
    {
        const double rounding = 0.01;
        return inner.X >= outer.X - rounding && inner.Y >= outer.Y - rounding && inner.Right <= outer.Right + rounding && inner.Bottom <= outer.Bottom + rounding;
    }
}
