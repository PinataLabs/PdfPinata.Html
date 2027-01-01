using System.Globalization;
using System.Text;
using PdfPinata.Drawing;
using PdfPinata.Fonts;
using PeachBrackets.Svg;
using PeachDrawing.Core;
using PeachDrawing.Core.ColorGlyphs;
using PeachDrawing.Text;
using PeachDrawing.Text.Shaping;

namespace PdfPinata.Html.Engine;

/// <content>
/// Colour glyphs. A PDF has no font that holds them, so each is drawn as shapes or as a picture, and
/// its characters are written over it as text that does not show, which is what is copied and searched.
/// </content>
internal sealed partial class PdfCanvas
{
    // Set for the form of a glyph, whose own text is drawn as the font has it.
    private bool _inGlyph;

    /// <summary>Counts the colour glyphs of some text before the engine can paint any of them.</summary>
    private void CountColourGlyphs(string str, Font font, ShapeSettings settings)
    {
        var typeface = font.Typeface!;
        if (!ColourGlyphs.IsColourFont(typeface))
            return;
        foreach (var glyph in Shaper.Shape(typeface, str, settings).Glyphs)
            context.ColourGlyphs.Of(typeface, (ushort)glyph.GlyphIndex);
    }

    /// <summary>
    /// Draws a run of a colour font in parts: the glyphs the font draws as text go out as runs that
    /// show, and the others as runs that do not, with what has colour painted where they stand. A
    /// cluster is not split, so each character is written once.
    /// </summary>
    /// <returns>False where every glyph of the run is drawn as text, and nothing is drawn.</returns>
    private bool TryDrawInColour(string str, Font font, IReadOnlyList<ShapedGlyph> glyphs, XTextDirection direction,
        PaintColor color, double x, double baseline, FontPalette? palette)
    {
        var typeface = font.Typeface!;
        if (_inGlyph || InvisibleText || !ColourGlyphs.IsColourFont(typeface))
            return false;
        var coloured = ClustersWhere(glyph => context.ColourGlyphs.Of(typeface, glyph).Art != GlyphArt.Text);
        NoteWhatShowsNothing(typeface, str, glyphs, coloured);
        // A space, and a glyph that nothing can be drawn of, shows nothing however it is written.
        var shows = ClustersWhere(glyph => ColourGlyphs.HasOutline(typeface, glyph));
        shows.ExceptWith(coloured);
        if (glyphs.All(glyph => shows.Contains(glyph.Cluster)))
            return false;

        var starts = glyphs.Select(glyph => glyph.Cluster).Append(0).Append(str.Length).Distinct().Order().ToArray();
        var scale = font.Size / typeface.Metrics.UnitsPerEm;
        var (shown, hidden) = (ToXFont(font), ToXFont(font, hidden: true));
        for (int first = 0, end; first < glyphs.Count; first = end)
        {
            var visible = shows.Contains(glyphs[first].Cluster);
            var inColour = coloured.Contains(glyphs[first].Cluster);
            end = first + 1;
            while (end < glyphs.Count && shows.Contains(glyphs[end].Cluster) == visible && coloured.Contains(glyphs[end].Cluster) == inColour)
                end++;

            var part = glyphs.Skip(first).Take(end - first).ToArray();
            var from = part.Min(glyph => glyph.Cluster);
            var to = starts[Array.BinarySearch(starts, part.Max(glyph => glyph.Cluster)) + 1];
            var run = new ShapedRun(part.Select(glyph => new ShapedGlyph(glyph.GlyphId, glyph.Cluster - from, glyph.Advance, glyph.OffsetX, glyph.OffsetY)).ToList(),
                typeface.Metrics.UnitsPerEm, direction);
            if (inColour)
            {
                var at = x;
                foreach (var glyph in part)
                {
                    PaintGlyph(font, glyph.GlyphId, color, at + glyph.OffsetX * scale, baseline - glyph.OffsetY * scale, palette);
                    at += glyph.Advance * scale;
                }
            }
            Graphics.DrawShapedRun(run, str[from..to], visible ? shown : hidden, visible ? TextBrush(color) : new XSolidBrush(XColor.FromArgb(0, 0, 0, 0)),
                new XPoint(x, baseline));
            x += part.Sum(glyph => glyph.Advance) * scale;
        }
        return true;

        HashSet<int> ClustersWhere(Func<ushort, bool> holds) => glyphs.Where(glyph => holds(glyph.GlyphId)).Select(glyph => glyph.Cluster).ToHashSet();
    }

    /// <summary>A glyph of a colour font can have no outline and nothing else that could be drawn, and then its place stays empty.</summary>
    private void NoteWhatShowsNothing(Typeface typeface, string str, IReadOnlyList<ShapedGlyph> glyphs, HashSet<int> coloured)
    {
        foreach (var glyph in glyphs)
        {
            if (!coloured.Contains(glyph.Cluster) && !ColourGlyphs.HasOutline(typeface, glyph.GlyphId) && IsVisible(Rune.GetRuneAt(str, glyph.Cluster)))
                context.ColourGlyphs.NoteUndrawn(typeface);
        }
    }

    private static bool IsVisible(Rune rune) => !Rune.IsWhiteSpace(rune) && rune != Rune.ReplacementChar
        && Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.NonSpacingMark);

    private void PaintGlyph(Font font, ushort glyph, PaintColor color, double x, double baseline, FontPalette? palette)
    {
        context.ThrowIfStopped();
        var typeface = font.Typeface!;
        var art = context.ColourGlyphs.Of(typeface, glyph);
        var scale = font.Size / typeface.Metrics.UnitsPerEm;
        if (art.Art == GlyphArt.Bitmap && typeface.TryGetBitmap(glyph, font.Size, out var bitmap)
            && context.DecodeGlyph(bitmap.Data) is { } picture)
        {
            var size = font.Size / bitmap.Ppem;
            Place(picture, new Rect(x + bitmap.BearingX * size, baseline - bitmap.BearingTop * size, bitmap.Width * size, bitmap.Height * size));
            return;
        }

        // An SVG document says what it reaches only once it is read, and the engine lets it reach no further than eight ems.
        var em = typeface.Metrics.UnitsPerEm;
        var bounds = art.Art switch
        {
            GlyphArt.Paint => art.Bounds,
            GlyphArt.Svg => new Rect(-8 * em, -8 * em, 16 * em, 16 * em),
            _ => OutlineBounds(typeface, glyph),
        };
        if (!(bounds.Width > 0 && bounds.Height > 0))
        {
            if (art.Art != GlyphArt.Paint)
                context.ColourGlyphs.NoteUndrawn(typeface);
            return;
        }

        var box = new Rect(bounds.X * scale, bounds.Y * scale, bounds.Width * scale, bounds.Height * scale);
        var overrides = palette?.Overrides ?? [];
        var key = new GlyphFormKey(document!, typeface, glyph, font.Size, color, palette?.BasePaletteIndex ?? 0,
            string.Join(';', overrides.Select(entry => $"{entry.Key}:{entry.Value.A},{entry.Value.R},{entry.Value.G},{entry.Value.B}")));
        if (!context.ColourGlyphs.Forms.TryGetValue(key, out var form))
        {
            context.ColourGlyphs.Count(typeface, art.Cost);
            context.ColourGlyphs.Forms[key] = form = DrawForm(typeface, glyph, art.Art, font.Size, color, palette, box);
        }
        if (form is not null)
            Place(form, new Rect(x + box.X, baseline + box.Y, box.Width, box.Height));
    }

    private PeachDrawing.Core.Image? DrawForm(Typeface typeface, ushort glyph, GlyphArt art, double size, PaintColor color, FontPalette? palette, Rect box)
    {
        if (CreateTile(box.Width, box.Height) is not var (canvas, tile))
            return null;
        var form = (PdfCanvas)canvas;
        form._inGlyph = true;
        var index = palette?.BasePaletteIndex ?? 0;
        // A rule may name an entry twice, and the last colour counts.
        var overrides = palette?.Overrides.GroupBy(entry => entry.Key).ToDictionary(entry => entry.Key, entry => entry.Last().Value);
        using (form)
        {
            if (art != GlyphArt.Svg || !typeface.TryGetSvgGlyph(glyph, out var svg)
                || !new SvgGlyphPainter(form, context).TryPaint(typeface, glyph, svg, size, -box.X, -box.Y, color, index, overrides))
            {
                var painter = new ColorGlyphPainter(typeface, size, color, yDown: true, index, overrides);
                painter.Paint(glyph, painter.Placement(-box.X, -box.Y), new CanvasColorGlyphTarget(form));
            }
        }
        return tile;
    }

    private static Rect OutlineBounds(Typeface typeface, ushort glyph)
    {
        if (!typeface.TryGetOutline(glyph, out var outline) || outline.IsEmpty)
            return default;
        var points = outline.Contours.SelectMany(contour => contour.Segments
            .SelectMany(segment => segment.IsCubic ? new[] { segment.Control1, segment.Control2, segment.End } : [segment.End])
            .Prepend(contour.Start)).ToArray();
        return Rect.FromLTRB(points.Min(p => p.X), -points.Max(p => p.Y), points.Max(p => p.X), -points.Min(p => p.Y));
    }
}
