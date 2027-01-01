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
