using PdfPinata.Drawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

internal sealed partial class PdfCanvas
{
    /// <summary>
    /// The engine asks for a round dot as a dash of no length under a round cap. PdfPinata refuses a
    /// dash of no length, and PDFium draws one a tenth of a point long, which moves each dot that much
    /// further along the line than the one before. A dash this short is a dot in both.
    /// </summary>
    private const double DotDashLength = 0.001;

    /// <summary>
    /// The engine can write a repeating gradient out as millions of stops. A list this long whose
    /// repeat cannot be found has repeats too short to see, or a thousand stops in each, and is
    /// painted as its average.
    /// </summary>
    private const int MostStopsInAFile = 4000;

    public override void DrawLine(Pen pen, double x1, double y1, double x2, double y2)
    {
        if (ToXPen(pen) is { } stroke)
            Graphics.DrawLine(stroke, ToXPoint(x1, y1), ToXPoint(x2, y2));
    }

    public override void DrawRectangle(Pen pen, double x, double y, double width, double height)
    {
        if (ToXPen(pen) is { } stroke)
            Graphics.DrawRectangle(stroke, ToXRect(x, y, width, height));
    }

    public override void DrawRectangle(Brush brush, double x, double y, double width, double height)
    {
        context.ThrowIfStopped();
        if (TryMarkContentBox(brush))
            return;
        if (ToXBrush(brush) is { } fill)
        {
            Graphics.DrawRectangle(fill, ToXRect(x, y, width, height));
            return;
        }
        var area = new XGraphicsPath();
        area.AddRectangle(ToXRect(x, y, width, height));
        FillWithPicture(brush, area, new Rect(x, y, width, height));
    }

    public override void DrawPath(Pen pen, GraphicsPath path)
    {
        if (ToXPen(pen) is { } stroke)
            Graphics.DrawPath(stroke, ((PdfPath)path).ToXPath());
    }

    public override void DrawPath(Brush brush, GraphicsPath path)
    {
        context.ThrowIfStopped();
        if (TryMarkContentBox(brush))
            return;
        var area = ((PdfPath)path).ToXPath();
        if (ToXBrush(brush) is { } fill)
            Graphics.DrawPath(fill, area);
        else
            FillWithPicture(brush, area, ((PdfPath)path).Bounds());
    }

    public override void DrawPolygon(Brush brush, PaintPoint[] points)
    {
        if (points.Length == 0)
            return;
        var corners = Array.ConvertAll(points, ToXPoint);
        if (ToXBrush(brush) is { } fill)
        {
            Graphics.DrawPolygon(fill, corners, XFillMode.Winding);
            return;
        }
        var area = new XGraphicsPath { FillMode = XFillMode.Winding };
        area.AddPolygon(corners);
        FillWithPicture(brush, area, Rect.FromLTRB(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y)));
    }

    /// <summary>
    /// Fills an area with a conic gradient. PdfPinata has no brush for one (PinataLabs/PdfPinata#672),
    /// so the gradient is painted as a picture, and the area cuts the picture to its shape.
    /// A tile or a hatch is not drawn.
    /// </summary>
    private void FillWithPicture(Brush brush, XGraphicsPath area, Rect bounds)
    {
        if (brush is not ConicGradientBrush conic)
            return;
        var repeat = RepeatedStops.One(conic.Stops, endsAreStops: false);
        if (repeat is null && conic.Stops.Count > MostStopsInAFile)
        {
            Graphics.DrawPath(Average(conic.Stops), area);
            return;
        }
        if (BeginRasterSurface(bounds) is not { } picture)
            return;
        using (picture)
        {
            if (repeat is null)
                picture.Graphics.DrawRectangle(FromTheTop(conic), bounds.X, bounds.Y, bounds.Width, bounds.Height);
            else
                PaintRepeating(picture.Surface, conic, repeat);
            Graphics.Save();
            Graphics.IntersectClip(area);
            DrawRaster(picture.Surface);
            Graphics.Restore();
        }
    }

    /// <summary>
    /// A conic gradient with its first colour from the top on, where the engine would paint the last one.
    /// If its first two stops are at one place, the first is seen only before it, so the turn starts
    /// earlier. Otherwise the turn can start at the first stop, and the brush does not say.
    /// </summary>
    private static ConicGradientBrush FromTheTop(ConicGradientBrush conic)
    {
        if (conic.Stops is not [{ Position: > 0 } first, var second, ..] || second.Position != first.Position || conic.Stops[^1].Position > Math.Tau)
            return conic;
        return new ConicGradientBrush(conic.Center, conic.OuterRadius, [first with { Position = 0 }, .. conic.Stops], [0, .. conic.AnglesRadians]);
    }

    /// <summary>
    /// Paints a conic gradient that repeats. The engine looks through the stops of all the repeats for
    /// each pixel, which takes minutes where they are short, and it does not fill a repeat that the
    /// end of the turn cuts off.
    /// </summary>
    private void PaintRepeating(RasterSurface surface, ConicGradientBrush conic, IReadOnlyList<GradientStop> repeat)
    {
        var (start, length) = (repeat[0].Position, repeat[^1].Position - repeat[0].Position);
        var turnStart = RepeatedStops.StartOfTurn(conic.Stops, repeat);
        var pixels = surface.Pixels;
        for (var y = 0; y < surface.Height; y++)
        {
            context.ThrowIfStopped();
            for (var x = 0; x < surface.Width; x++)
            {
                var angle = Math.Atan2((surface.GridX + x + 0.5) / surface.PixelsPerUnitX - conic.Center.X, conic.Center.Y - (surface.GridY + y + 0.5) / surface.PixelsPerUnitY);
                angle = turnStart + Modulo(angle - turnStart, Math.Tau);
                var at = start + Modulo(angle - start, length);
                var next = 1;
                while (next < repeat.Count - 1 && repeat[next].Position <= at)
                    next++;
                var (from, to) = (repeat[next - 1], repeat[next]);
                var share = to.Position > from.Position ? Math.Clamp((at - from.Position) / (to.Position - from.Position), 0, 1) : 1;
                var (one, other) = (Premultiplied(from.PaintColor), Premultiplied(to.PaintColor));
                var pixel = pixels.Slice((y * surface.Width + x) * 4, 4);
                pixel[0] = Mixed(one.R, other.R);
                pixel[1] = Mixed(one.G, other.G);
                pixel[2] = Mixed(one.B, other.B);
                pixel[3] = Mixed(one.A, other.A);

                byte Mixed(double first, double second) => (byte)Math.Round(first + (second - first) * share);
            }
        }

        static double Modulo(double value, double by) => value - by * Math.Floor(value / by);

        static (double R, double G, double B, double A) Premultiplied(PaintColor colour)
        {
            var (red, green, blue) = colour.ToRgb();
            return (red * colour.A / 255.0, green * colour.A / 255.0, blue * colour.A / 255.0, colour.A);
        }
    }

    public override void DrawImage(Image image, Rect destRect) => Place(image, InContentBox(destRect));

    public override void DrawImage(Image image, Rect destRect, Rect srcRect)
    {
        if (!(srcRect.Width > 0) || !(srcRect.Height > 0))
            return;
        destRect = InContentBox(destRect);
        if (srcRect == new Rect(0, 0, image.Width, image.Height))
            AddTile(image, destRect);
        else
            PlacePart(image, destRect, srcRect);
    }

    private void PlacePart(Image image, Rect destRect, Rect srcRect)
    {
        var (scaleX, scaleY) = (destRect.Width / srcRect.Width, destRect.Height / srcRect.Height);
        Graphics.Save();
        Graphics.IntersectClip(ToXRect(destRect));
        Place(image, new Rect(destRect.X - srcRect.X * scaleX, destRect.Y - srcRect.Y * scaleY, image.Width * scaleX, image.Height * scaleY));
        Graphics.Restore();
    }

    private void Place(Image image, Rect destRect)
    {
        _contentBox = null;
        context.CountPlacing();
        switch (image)
        {
            case PdfTile tile:
                // A form is at least a point wide and high, and a tile can be smaller. So the tile's own size sets the scale.
                Graphics.DrawImage(tile.Form, ToXRect(destRect.X, destRect.Y, tile.Form.PointWidth * destRect.Width / tile.Width,
                    tile.Form.PointHeight * destRect.Height / tile.Height));
                break;
            case PdfImage decoded:
                Graphics.DrawImage(decoded.XImage, ToXRect(destRect));
                break;
        }
    }

    private XBrush? ToXBrush(Brush brush) => brush switch
    {
        SolidBrush solid => new XSolidBrush(ToXColor(solid.PaintColor)),
        // SVG paints the last colour where the gradient ends at the point it starts from.
        LinearGradientBrush { Spread: not GradientSpread.Repeat, Stops: [.., var last] } none when none.Start == none.End => new XSolidBrush(ToXColor(last.PaintColor)),
        LinearGradientBrush { Stops.Count: > 0 } linear => ToXBrush(linear),
        RadialGradientBrush { Stops.Count: > 0, RadiusX: > 0, RadiusY: > 0 } radial => ToXBrush(radial),
        // CSS gives a shape of no size a very small one instead, which leaves the last colour everywhere but at the middle.
        RadialGradientBrush { Stops: [.., var last] } => new XSolidBrush(ToXColor(last.PaintColor)),
        _ => null,
    };

    private XLinearGradientBrush ToXBrush(LinearGradientBrush linear)
    {
        var line = linear.Stops;
        if (linear.Spread == GradientSpread.Repeat)
        {
            var repeat = RepeatedStops.One(line);
            if (repeat is null ? line.Count > MostStopsInAFile : IsTooFineForALine(repeat, linear))
                return Average(repeat ?? line);
            line = repeat ?? line;
        }
        var (from, to, stops) = ToXStops(line, earliest: double.NegativeInfinity);
        return new XLinearGradientBrush(Along(from), Along(to), stops)
        {
            ExtendLeft = true, ExtendRight = true, Repeat = linear.Spread == GradientSpread.Repeat,
        };

        XPoint Along(double line) =>
            ToXPoint(linear.Start.X + (linear.End.X - linear.Start.X) * line, linear.Start.Y + (linear.End.Y - linear.Start.Y) * line);
    }

    /// <summary>
    /// PdfPinata's radial gradient runs between two circles. An ellipse is the circle of its
    /// horizontal radius, squashed towards the line through its centre.
    /// </summary>
    private static XBaseGradientBrush ToXBrush(RadialGradientBrush radial)
    {
        var repeat = radial.Spread == GradientSpread.Repeat ? RepeatedStops.One(radial.Stops) : null;
        if (repeat is null && radial.Spread == GradientSpread.Repeat && radial.Stops.Count > MostStopsInAFile)
            return Average(radial.Stops);
        var squash = radial.RadiusY / radial.RadiusX;
        var focus = ToXPoint(radial.Focus.X, radial.Center.Y + (radial.Focus.Y - radial.Center.Y) / squash);
        var toEllipse = new XMatrix(1, 0, 0, Number(squash), 0, Number(radial.Center.Y * (1 - squash)));
        var line = radial.Spread == GradientSpread.Repeat ? MovedPastStart(repeat ?? radial.Stops) : radial.Stops;
        // PDFium reads the colours at 256 places and takes the last of them, short of the end, for all that lies beyond the circle.
        const double ShareWhereTheLastPlaceIsStillAMixture = 1.0 / 16, PastTheLastPlace = 129.0 / 128;
        if (radial.Spread != GradientSpread.Repeat && line is [.., var before, var last] && Math.Max(last.Position, 1) is var end
            && end - before.Position < end * ShareWhereTheLastPlaceIsStillAMixture)
            line = [.. line, last with { Position = end * PastTheLastPlace }];
        // A circle has no radius below none, so the gradient starts at the start of its line.
        var (_, to, stops) = ToXStops(line, earliest: 0);
        var outer = ToXPoint(focus.X + (radial.Center.X - focus.X) * to, focus.Y + (radial.Center.Y - focus.Y) * to);
        return new XRadialGradientBrush(focus, outer, Number(radial.FocusRadius), Number(radial.FocusRadius + (radial.RadiusX - radial.FocusRadius) * to), stops)
        {
            ExtendLeft = true, ExtendRight = true, Repeat = radial.Spread == GradientSpread.Repeat,
            Transform = radial.Transform is { } own ? toEllipse * ToXMatrix(own) : toEllipse,
        };
    }

    /// <summary>
    /// Where neither reader can show a linear gradient's repeats. PDFium reads its colours at 256
    /// places, and Ghostscript leaves most of it white when it has about a thousand pieces. The line of
    /// a long element crosses many pages, and PdfPinata writes the repeats that one page can show.
    /// </summary>
    private bool IsTooFineForALine(IReadOnlyList<GradientStop> repeat, LinearGradientBrush linear)
    {
        const int PlacesPdfiumReads = 256, PiecesGhostscriptDraws = 750;
        var (across, down) = (linear.End.X - linear.Start.X, linear.End.Y - linear.Start.Y);
        var partOnThePage = Math.Min(1, (Math.Abs(across) * width + Math.Abs(down) * height) / (across * across + down * down));
        var repeats = partOnThePage / (repeat[^1].Position - repeat[0].Position);
        var pieces = repeat.Zip(repeat.Skip(1)).Count(pair => pair.Second.Position > pair.First.Position);
        return repeats > PlacesPdfiumReads && repeats * pieces > PiecesGhostscriptDraws;
    }

    /// <summary>The average colour of some stops. PdfPinata paints it for a repeating gradient that has no length to repeat along.</summary>
    private static XLinearGradientBrush Average(IReadOnlyList<GradientStop> stops)
    {
        // A hundred repeats or more have the average of them all, and a copy of millions of stops takes gigabytes.
        const int Enough = 100_000;
        var nowhere = new XPoint(0, 0);
        IReadOnlyList<GradientStop> some = stops.Count > Enough ? [.. stops.Take(Enough)] : stops;
        return new XLinearGradientBrush(nowhere, nowhere, ToXStops(some, earliest: double.NegativeInfinity).Stops) { Repeat = true };
    }

    /// <summary>
    /// A repeating gradient's stops, moved on by whole repeats until none lies before the start of the line. Stops
    /// with no length between them have no repeat to move by, and go to the start, to be painted as their average.
    /// </summary>
    private static IReadOnlyList<GradientStop> MovedPastStart(IReadOnlyList<GradientStop> stops)
    {
        if (stops is not [{ Position: < 0 } first, .., var last])
            return stops;
        var repeat = last.Position - first.Position;
        var onwards = repeat > 0 ? Math.Ceiling(-first.Position / repeat) * repeat : -first.Position;
        return [.. stops.Select(stop => stop with { Position = stop.Position + onwards })];
    }

    /// <summary>
    /// The stops, and the part of the gradient's line they are spread along. CSS lets a stop lie
    /// before the start of the line or after its end, and PdfPinata does not. So the part reaches as
    /// far as the stops do, and each stop is placed along the part. Stops before
    /// <paramref name="earliest"/> are left out, and the part starts there with the colour the
    /// gradient has there. PdfPinata also refuses a stop before the one it follows, and a list of one.
    /// </summary>
    private static (double From, double To, List<XGradientStop> Stops) ToXStops(IReadOnlyList<GradientStop> stops, double earliest)
    {
        stops = [.. stops.Select(stop => stop with { Position = Number(stop.Position) })];
        var from = Math.Max(Math.Min(stops[0].Position, 0), earliest);
        var to = Math.Max(stops[^1].Position, 1);
        var converted = new List<XGradientStop>(stops.Count + 1);
        var at = 0.0;
        for (var i = 0; i < stops.Count; i++)
        {
            var (stop, colour) = (stops[i], ToXColor(stops[i].PaintColor));
            if (stop.Position < from && i + 1 < stops.Count)
            {
                var next = stops[i + 1];
                if (next.Position <= from)
                    continue;
                colour = Between(colour, ToXColor(next.PaintColor), (from - stop.Position) / (next.Position - stop.Position));
            }
            at = Math.Max(at, Math.Clamp((stop.Position - from) / (to - from), 0, 1));
            converted.Add(new XGradientStop(colour, at));
        }
        if (converted.Count == 1)
            converted.Add(converted[0]);
        return (from, to, converted);
    }

    private static XColor Between(XColor first, XColor second, double share)
    {
        return XColor.FromArgb(Mixed(first.A * 255, second.A * 255), Mixed(first.R, second.R), Mixed(first.G, second.G), Mixed(first.B, second.B));

        int Mixed(double one, double other) => (int)Math.Round(one + (other - one) * share);
    }

    private XPen? ToXPen(Pen pen)
    {
        if (pen.Paint is null || ToXBrush(pen.Paint) is not { } stroke)
            return null;
        var width = Number(pen.Width);
        var converted = new XPen(stroke, width)
        {
            LineCap = pen.LineCap switch { LineCap.Round => XLineCap.Round, LineCap.Square => XLineCap.Square, _ => XLineCap.Flat },
            LineJoin = pen.LineJoin switch { LineJoin.Round => XLineJoin.Round, LineJoin.Bevel => XLineJoin.Bevel, _ => XLineJoin.Miter },
            // A pen that sets no miter limit has 0, which a PDF cannot hold. 10 is the limit a PDF page starts with.
            MiterLimit = pen.MiterLimit >= 1 ? Number(pen.MiterLimit) : 10,
            DashStyle = pen.DashStyle switch
            {
                DashStyle.Dash => XDashStyle.Dash,
                DashStyle.Dot => XDashStyle.Dot,
                DashStyle.DashDot => XDashStyle.DashDot,
                DashStyle.DashDotDot => XDashStyle.DashDotDot,
                _ => XDashStyle.Solid,
            },
        };

        // PdfPinata counts a dash in widths of the pen, and the engine in points.
        if (pen is { DashStyle: DashStyle.Dash, Width: < 2 })
        {
            // The dashes of PeachPDF for a thin line, which are longer than PdfPinata's.
            converted.DashPattern = [4, 4];
        }
        else if (pen is { DashStyle: DashStyle.Custom, Width: > 0, DashPattern.Length: > 0 })
        {
            converted.DashPattern = Array.ConvertAll(WithDots(Array.ConvertAll(pen.DashPattern, Number)), length => Number(length / width));
            converted.DashOffset = Number(pen.DashOffset / width);
        }
        return converted;
    }

    /// <summary>
    /// Gives each dash and gap of no length the length of a dot. The one after it gives up as much, so
    /// that the dots stay where they were asked for.
    /// </summary>
    private static double[] WithDots(double[] pattern)
    {
        var lengths = (double[])pattern.Clone();
        for (var i = 0; i < lengths.Length; i++)
        {
            var missing = DotDashLength - lengths[i];
            if (missing <= 0)
                continue;
            lengths[i] = DotDashLength;
            if (i + 1 < lengths.Length)
                lengths[i + 1] -= missing;
        }
        return lengths;
    }
}
