using PeachBrackets.Svg;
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
internal readonly record struct GlyphFormKey(Typeface Typeface, ushort Glyph, double Size, PaintColor Foreground, int Palette, string Overrides);

/// <summary>The colour glyphs of one call: what each one is, the forms that were drawn of them, and what could not be drawn.</summary>
internal sealed class ColourGlyphs(DocumentResources resources)
{
    // Of the units of ColourFontCost. All the glyphs of Segoe UI Emoji take 5 million, and make a file of 200 MB.
    private const long MostForACall = 10_000_000;

    private readonly Dictionary<(Typeface, ushort), ColourGlyph> _glyphs = [];
    private readonly Dictionary<(Typeface, int), SvgGlyphDrawing?> _drawings = [];
    private readonly Dictionary<GlyphFormKey, Image?> _forms = [];
    private readonly List<string> _undrawn = [];
    private long _drawn;

    /// <summary>The names of the fonts that had a glyph for some text that nothing could be drawn of.</summary>
    public IReadOnlyList<string> Undrawn => _undrawn.ToArray();

    public static bool IsColourFont(Typeface typeface) => typeface.HasColorGlyphs || typeface.HasBitmapGlyphs || typeface.HasSvgGlyphs;

    public static bool HasOutline(Typeface typeface, ushort glyph) => typeface.TryGetOutline(glyph, out var outline) && !outline.IsEmpty;

    /// <summary>The largest picture the font has of a glyph, so that it stays sharp in print and every size of text shares it.</summary>
    public static bool TryGetPicture(Typeface typeface, ushort glyph, out EmbeddedBitmap picture) =>
        typeface.TryGetBitmap(glyph, double.MaxValue, out picture) && picture.Ppem > 0;

    /// <summary>Starts afresh, because the pages are drawn twice, and a form belongs to one document.</summary>
    public void StartDrawing()
    {
        _forms.Clear();
        _drawn = 0;
    }

    public ColourGlyph Of(Typeface typeface, ushort glyph)
    {
        if (!_glyphs.TryGetValue((typeface, glyph), out var found))
            _glyphs[(typeface, glyph)] = found = Read(typeface, glyph);
        return found;
    }

    /// <returns>The form, or null where there is nothing to place.</returns>
    /// <exception cref="InvalidOperationException">The forms of the call take too much to draw.</exception>
    public Image? FormOf(GlyphFormKey key, Func<Image?> draw)
    {
        if (_forms.TryGetValue(key, out var form))
            return form;
        _drawn += Of(key.Typeface, key.Glyph).Cost;
        if (_drawn > MostForACall)
            throw resources.Failed(new InvalidOperationException("The HTML cannot be rendered. It has more different colour glyphs, in more sizes and colours, than can be drawn together."));
        return _forms[key] = draw();
    }

    /// <summary>Notes that a glyph for some text showed nothing.</summary>
    public void NoteUndrawn(Typeface typeface)
    {
        if (!_undrawn.Contains(typeface.FullName))
            _undrawn.Add(typeface.FullName);
    }

    /// <summary>Draws the SVG glyphs, and not one that <see cref="SvgGlyphDrawing"/> refuses: that one is drawn as its outline.</summary>
    public ISvgGlyphPainter PainterFor(Canvas host, RenderContext context) => new SvgPainter(this, new SvgGlyphPainter(host, context));

    private ColourGlyph Read(Typeface typeface, ushort glyph)
    {
        if (!IsColourFont(typeface))
            return new ColourGlyph(GlyphArt.Text);
        if (typeface.HasBitmapGlyphs && TryGetPicture(typeface, glyph, out _))
            return new ColourGlyph(GlyphArt.Bitmap);
        if (typeface.GetColorPaint(glyph) is null && !typeface.TryGetColorLayers(glyph, out _))
        {
            var costOfSvg = typeface.HasSvgGlyphs && typeface.TryGetSvgGlyph(glyph, out var svg) ? CostOf(typeface, svg) : null;
            return costOfSvg <= ColourFontCost.MostForAGlyph ? new ColourGlyph(GlyphArt.Svg, costOfSvg.Value) : new ColourGlyph(GlyphArt.Text);
        }

        var cost = ColourFontCost.Of(typeface, glyph);
        if (cost > ColourFontCost.MostForAGlyph)
            return new ColourGlyph(GlyphArt.Text);
        var bounds = new BoundsOfPaint(typeface.Metrics.UnitsPerEm);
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

    /// <returns>Null where the document cannot be used.</returns>
    private long? CostOf(Typeface typeface, SvgGlyph svg)
    {
        if (!_drawings.TryGetValue((typeface, svg.FirstGlyph), out var drawing))
            _drawings[(typeface, svg.FirstGlyph)] = drawing = SvgGlyphDrawing.Read(svg.Document);
        return drawing?.CostOf(svg.ElementId);
    }

    private sealed class SvgPainter(ColourGlyphs glyphs, SvgGlyphPainter painter) : ISvgGlyphPainter
    {
        public bool TryPaint(Typeface typeface, ushort glyph, SvgGlyph svg, double fontSize, double originX, double baselineY,
            PaintColor foreground, int paletteIndex, IReadOnlyDictionary<int, PaintColor>? overrides) =>
            glyphs.Of(typeface, glyph).Art == GlyphArt.Svg && painter.TryPaint(typeface, glyph, svg, fontSize, originX, baselineY, foreground, paletteIndex, overrides);
    }

    /// <summary>A target that draws nothing and keeps what the outlines reach. Every fill is cut to one.</summary>
    private sealed class BoundsOfPaint(int unitsPerEm) : IColorGlyphTarget
    {
        // The widest glyphs are some tens of ems wide. A PDF has no number for what a font can ask for.
        private const int MostEms = 1000;

        private double _left = double.MaxValue, _top = double.MaxValue, _right = double.MinValue, _bottom = double.MinValue;

        public Rect Bounds => _right > _left && _bottom > _top ? Rect.FromLTRB(_left, _top, _right, _bottom) : default;

        public bool SupportsAdditiveComposite => false;

        public bool SupportsPeriodicConeGradients => false;

        public void FillOutline(GlyphOutline outline, Affine2x3 transform, PaintColor color) => Include(outline, transform);

        public void PushOutlineClip(GlyphOutline outline, Affine2x3 transform) => Include(outline, transform);

        public bool PushOutlineComplementClip(GlyphOutline outline, Affine2x3 transform, Rect bounds)
        {
            Include(outline, transform);
            return true;
        }

        public void PopClip()
        {
        }

        public void FillRegion(Rect region, ColorGlyphPaint paint)
        {
            switch (paint)
            {
                case LinearColorGlyphPaint linear:
                    Check(linear.Start.X, linear.Start.Y, linear.End.X, linear.End.Y);
                    break;
                case RadialColorGlyphPaint radial:
                    Check(radial.Center.X, radial.Center.Y, radial.Focal.X, radial.Focal.Y, radial.Radius, radial.FocalRadius);
                    break;
                case SweepColorGlyphPaint sweep:
                    Check(sweep.Center.X, sweep.Center.Y, sweep.Radius);
                    // The painter gives a sweep of one stop two colours and one angle, which no canvas can draw.
                    if (sweep.Colors.Count != sweep.AnglesRadians.Count)
                        throw new ArgumentException("The sweep gradient has a single stop.");
                    break;
            }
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
            Check(x, y);
            (_left, _top, _right, _bottom) = (Math.Min(_left, x), Math.Min(_top, y), Math.Max(_right, x), Math.Max(_bottom, y));
        }

        private void Check(params ReadOnlySpan<double> places)
        {
            foreach (var place in places)
            {
                if (!(Math.Abs(place) <= (double)MostEms * unitsPerEm))
                    throw new ArgumentException("The glyph reaches too far.");
            }
        }
    }
}
