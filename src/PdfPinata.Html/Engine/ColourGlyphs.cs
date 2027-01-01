using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using PeachDrawing.Core;
using PeachDrawing.Core.ColorGlyphs;
using PeachDrawing.Text;
using PeachDrawing.Text.Outlines;
using Image = PeachDrawing.Core.Image;

namespace PdfPinata.Html.Engine;

/// <summary>What a font has to draw a glyph with.</summary>
internal enum GlyphArt
{
    /// <summary>Nothing but what any font has. The glyph is drawn as text.</summary>
    Text,
    /// <summary>The paint or the layers of a COLR table.</summary>
    Paint,
    /// <summary>A picture of an sbix or CBDT table.</summary>
    Bitmap,
    /// <summary>A document of an SVG table.</summary>
    Svg,
}

/// <summary>A glyph as it is drawn. The bounds are what its paint reaches, in units of the font, with the baseline at 0 and down positive.</summary>
internal readonly record struct ColourGlyph(GlyphArt Art, long Cost = 0, Rect Bounds = default);

/// <summary>What one glyph is drawn from where it is drawn again: the same form is placed each time.</summary>
internal readonly record struct GlyphFormKey(object Document, Typeface Typeface, ushort Glyph, double Size, PaintColor Foreground,
    int Palette, string Overrides);

/// <summary>
/// The colour glyphs of one call: what each one is, the forms that were drawn of them, and the bounds
/// on the work that a font can ask for.
/// </summary>
/// <remarks>
/// The engine's painter bounds how deep a glyph goes and not how wide, so a few bytes of a font can ask
/// for more work than there is time or memory. So each glyph is counted before anything paints it. The
/// engine paints some text into pictures itself, where this canvas is not asked, and so a glyph is
/// counted when its text is measured, which is before any of it is painted.
/// </remarks>
internal sealed partial class ColourGlyphs
{
    // A unit is one paint, one layer, one line or curve of an outline, or one colour stop. The largest glyphs
    // of the emoji fonts of Windows and of Google are some thousands.
    private const long MostForAGlyph = 200_000, MostForACall = 20_000_000;

    // The painter repeats the stops of a gradient up to this many times.
    private const int MostRepeats = 25;

    private readonly Dictionary<(Typeface, ushort), ColourGlyph> _glyphs = [];
    private long _drawn;
    private readonly List<string> _undrawn = [];

    public Dictionary<GlyphFormKey, Image?> Forms { get; } = [];

    /// <summary>The names of the fonts that had a glyph for some text that nothing could be drawn of.</summary>
    public IReadOnlyList<string> Undrawn => _undrawn.ToArray();

    public static bool IsColourFont(Typeface typeface) => typeface.HasColorGlyphs || typeface.HasBitmapGlyphs || typeface.HasSvgGlyphs;

    /// <exception cref="InvalidOperationException">The glyph asks for too much.</exception>
    public ColourGlyph Of(Typeface typeface, ushort glyph)
    {
        if (!_glyphs.TryGetValue((typeface, glyph), out var found))
            _glyphs[(typeface, glyph)] = found = Read(typeface, glyph);
        return found;
    }

    /// <summary>Counts the paint of one more form towards the call.</summary>
    /// <exception cref="InvalidOperationException">The call asks for too much.</exception>
    public void Count(Typeface typeface, long cost)
    {
        if ((_drawn += cost) > MostForACall)
            throw TooMuch(typeface, "has colour glyphs that are too much to draw together");
    }

    /// <summary>Notes that a glyph for some text showed nothing.</summary>
    public void NoteUndrawn(Typeface typeface)
    {
        if (!_undrawn.Contains(typeface.FullName))
            _undrawn.Add(typeface.FullName);
    }

    public static bool HasOutline(Typeface typeface, ushort glyph) => typeface.TryGetOutline(glyph, out var outline) && !outline.IsEmpty;

    private static ColourGlyph Read(Typeface typeface, ushort glyph)
    {
        if (!IsColourFont(typeface))
            return new ColourGlyph(GlyphArt.Text);
        if (typeface.HasBitmapGlyphs && typeface.TryGetBitmap(glyph, 20, out _))
            return new ColourGlyph(GlyphArt.Bitmap);

        var paint = typeface.GetColorPaint(glyph);
        var hasLayers = typeface.TryGetColorLayers(glyph, out var layers);
        if (paint is null && !hasLayers)
        {
            // A text element could name the font it is in. OpenType allows none in a glyph.
            return typeface.HasSvgGlyphs && typeface.TryGetSvgGlyph(glyph, out var svg) && !TextElement().IsMatch(svg.Document)
                ? new ColourGlyph(GlyphArt.Svg)
                : new ColourGlyph(GlyphArt.Text);
        }

        var visits = 0L;
        var cost = paint is null
            ? layers!.Take((int)MostForAGlyph + 1).Sum(layer => 1 + Lines(typeface, layer.GlyphId))
            : Measure(typeface, paint, 0, ref visits).Cost;
        if (cost > MostForAGlyph)
            throw TooMuch(typeface, "has a colour glyph that is too much to draw");

        var bounds = new BoundsOfPaint();
        var painter = new ColorGlyphPainter(typeface, typeface.Metrics.UnitsPerEm, PaintColor.FromArgb(255, 0, 0, 0));
        try
        {
            painter.Paint(glyph, painter.Placement(0, 0), bounds);
        }
        // The painter fails on some gradients, for example one that repeats and starts far from its middle.
        catch (ArgumentException)
        {
            return new ColourGlyph(GlyphArt.Text);
        }
        return new ColourGlyph(GlyphArt.Paint, cost, bounds.Bounds);
    }

    /// <summary>The work a paint asks of the painter, no less than it does, and the outlines it cuts others to.</summary>
    private static (long Cost, long Shapes) Measure(Typeface typeface, ColorPaint? paint, int depth, ref long visits)
    {
        if (paint is null || depth > 64)
            return (1, 0);
        if (++visits > MostForAGlyph)
            return (MostForAGlyph + 1, 0);
        switch (paint)
        {
            case PaintColrLayers list:
                var (cost, shapes) = (1L, 0L);
                for (var i = 0; i < list.NumLayers && cost <= MostForAGlyph; i++)
                {
                    var layer = Measure(typeface, typeface.GetColorLayerPaint(list.FirstLayerIndex + i), depth + 1, ref visits);
                    (cost, shapes) = (Most(cost + layer.Cost), Most(shapes + layer.Shapes));
                }
                return (cost, shapes);
            case PaintGlyph shape:
                var inside = Measure(typeface, shape.Paint, depth + 1, ref visits);
                return (Most(1 + Lines(typeface, shape.GlyphId) + inside.Cost), 1);
            case PaintColrGlyph other:
                return Measure(typeface, typeface.GetColorPaint((ushort)other.GlyphId), depth + 1, ref visits);
            case PaintTransform moved:
                return Measure(typeface, moved.Paint, depth + 1, ref visits);
            case PaintComposite composite:
                var under = Measure(typeface, composite.Backdrop, depth + 1, ref visits);
                var over = Measure(typeface, composite.Source, depth + 1, ref visits);
                // The source in or atop the backdrop is painted once for each outline of the backdrop, and the
                // other way round for the backdrop in or atop the source. Every other mode paints each side once.
                var again = composite.Mode switch
                {
                    5 or 9 => (Math.Max(under.Shapes, 1) - 1) * over.Cost,
                    6 or 10 => (Math.Max(over.Shapes, 1) - 1) * under.Cost,
                    _ => 0,
                };
                return (Most(1 + under.Cost + over.Cost + again), Most(under.Shapes + over.Shapes));
            case PaintLinearGradient linear:
                return (Stops(linear.Line), 0);
            case PaintRadialGradient radial:
                return (Stops(radial.Line), 0);
            case PaintSweepGradient sweep:
                return (Stops(sweep.Line), 0);
            default:
                return (1, 0);
        }

        static long Most(long value) => Math.Min(value, MostForAGlyph + 1);

        static long Stops(ColorLine line) => Most(1 + (long)line.Stops.Count * (line.Extend == ColorExtend.Pad ? 1 : MostRepeats));
    }

    private static long Lines(Typeface typeface, int glyph) =>
        typeface.TryGetOutline((ushort)glyph, out var outline) ? outline.Contours.Sum(contour => 1L + contour.Segments.Count) : 0;

    private static InvalidOperationException TooMuch(Typeface typeface, string what) =>
        new($"The font '{typeface.FullName}' {what}.");

    [GeneratedRegex(@"<([\w.-]+:)?text[\s/>]")]
    private static partial Regex TextElement();

    /// <summary>A target that draws nothing and keeps what the outlines reach. Every fill is cut to one.</summary>
    private sealed class BoundsOfPaint : IColorGlyphTarget
    {
        private double _left = double.MaxValue, _top = double.MaxValue, _right = double.MinValue, _bottom = double.MinValue;

        public Rect Bounds => _right > _left && _bottom > _top ? Rect.FromLTRB(_left, _top, _right, _bottom) : default;

        public bool SupportsAdditiveComposite => false;

        public bool SupportsPeriodicConeGradients => false;

        public void FillOutline(GlyphOutline outline, Affine2x3 transform, PaintColor color) => Include(outline, transform);

        public void PushOutlineClip(GlyphOutline outline, Affine2x3 transform) => Include(outline, transform);

        public bool PushOutlineComplementClip(GlyphOutline outline, Affine2x3 transform, Rect bounds) => true;

        public void PopClip()
        {
        }

        public void FillRegion(Rect region, ColorGlyphPaint paint)
        {
        }

        public void PushBlendMode(PaintBlendMode mode)
        {
        }

        public void PopBlendMode()
        {
        }

        // A curve stays within its control points.
        private void Include(GlyphOutline outline, Affine2x3 t)
        {
            foreach (var contour in outline.Contours)
            {
                Include(t, contour.Start);
                foreach (var segment in contour.Segments)
                {
                    if (segment.IsCubic)
                    {
                        Include(t, segment.Control1);
                        Include(t, segment.Control2);
                    }
                    Include(t, segment.End);
                }
            }
        }

        private void Include(Affine2x3 t, OutlinePoint point)
        {
            var x = t.XX * point.X + t.XY * point.Y + t.DX;
            var y = t.YX * point.X + t.YY * point.Y + t.DY;
            (_left, _top, _right, _bottom) = (Math.Min(_left, x), Math.Min(_top, y), Math.Max(_right, x), Math.Max(_bottom, y));
        }
    }
}
