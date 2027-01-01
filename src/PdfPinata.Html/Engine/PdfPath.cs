using PdfPinata.Drawing;
using PeachDrawing.Core;
using PeachDrawing.Core.Geometry;

namespace PdfPinata.Html.Engine;

internal sealed class PdfPath : GraphicsPath
{
    public override FillMode FillMode { get; set; }

    public override GraphicsPath ClipToRect(Rect rect)
    {
        var kept = new List<(IReadOnlyList<(double X, double Y)> Points, bool Closed)>();
        foreach (var contour in Flatten(0.1))
        {
            var clipped = PolygonClipper.ClipToRect(contour.Points, rect);
            if (clipped.Count > 0)
                kept.Add((clipped.ConvertAll(p => (p.X, p.Y)), contour.Closed));
        }
        var result = new PdfPath { FillMode = FillMode };
        result.SeedFlatContours(kept);
        return result;
    }

    public override void Dispose()
    {
    }

    public Rect Bounds()
    {
        var points = Flatten(0.1).SelectMany(contour => contour.Points).ToList();
        return points.Count == 0
            ? default
            : Rect.FromLTRB(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
    }

    /// <summary>A box the path lies in: that of the ends of its lines and curves, and of the points that pull its curves. Null for a path with no line.</summary>
    public Rect? Reach()
    {
        var (left, top, right, bottom) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var contour in GetCurveContours().Where(contour => contour.Commands.Count > 0))
        {
            Add(contour.Start);
            foreach (var command in contour.Commands)
            {
                Add(command.End);
                if (command.Kind == PathCommandKind.Line)
                    continue;
                Add(command.Control1);
                Add(command.Control2);
            }
        }
        return left > right ? null : Rect.FromLTRB(left, top, right, bottom);

        void Add(PaintPoint point) =>
            (left, top, right, bottom) = (Math.Min(left, point.X), Math.Min(top, point.Y), Math.Max(right, point.X), Math.Max(bottom, point.Y));
    }

    /// <summary>
    /// How far a line drawn along the path reaches past its sharpest corner, in half widths of the pen.
    /// A corner sharper than the limit of the pen is cut off, and the line reaches half its width there.
    /// </summary>
    public double LongestMiter(double limit)
    {
        var longest = 1.0;
        foreach (var contour in GetCurveContours())
        {
            (double X, double Y)? first = null, arriving = null;
            var from = contour.Start;
            foreach (var command in contour.Closed ? contour.Commands.Append(PathCommand.LineTo(contour.Start)) : contour.Commands)
            {
                var leaving = Way(from, command.Control1) ?? Way(from, command.Control2) ?? Way(from, command.End);
                if (leaving is null)
                    continue;
                Turn(arriving, leaving);
                first ??= leaving;
                arriving = Way(command.Control2, command.End) ?? Way(command.Control1, command.End) ?? Way(from, command.End);
                from = command.End;
            }
            if (contour.Closed)
                Turn(arriving, first);
        }
        return longest;

        static (double X, double Y)? Way(PaintPoint from, PaintPoint to) => from == to ? null : (to.X - from.X, to.Y - from.Y);

        void Turn((double X, double Y)? arriving, (double X, double Y)? leaving)
        {
            if (arriving is not var (ax, ay) || leaving is not var (lx, ly))
                return;
            var cosine = (ax * lx + ay * ly) / (Math.Sqrt(ax * ax + ay * ay) * Math.Sqrt(lx * lx + ly * ly));
            var miter = Math.Sqrt(2 / (1 + cosine));
            // A reader can find a corner that is just over the limit to be within it.
            if (miter <= limit * 1.001)
                longest = Math.Max(longest, miter);
        }
    }

    public XGraphicsPath ToXPath()
    {
        var path = new XGraphicsPath { FillMode = FillMode == FillMode.EvenOdd ? XFillMode.Alternate : XFillMode.Winding };
        foreach (var contour in GetCurveContours())
        {
            path.StartFigure();
            var at = contour.Start;
            foreach (var command in contour.Commands)
            {
                if (command.Kind == PathCommandKind.Line)
                    path.AddLine(PdfCanvas.ToXPoint(at), PdfCanvas.ToXPoint(command.End));
                else
                    path.AddBezier(PdfCanvas.ToXPoint(at), PdfCanvas.ToXPoint(command.Control1), PdfCanvas.ToXPoint(command.Control2), PdfCanvas.ToXPoint(command.End));
                at = command.End;
            }
            if (contour.Closed && contour.Commands.Count > 0)
                path.CloseFigure();
        }
        return path;
    }
}
