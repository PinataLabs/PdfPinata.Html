using System.Globalization;
using System.Text;
using PdfPinata.Drawing;
using PdfPinata.Fonts;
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

    /// <summary>
    /// Draws a run of a colour font in parts: the glyphs the font draws as text go out as runs that
    /// show, and the others as runs that do not, with what has colour painted where they stand. A
    /// cluster is not split, so each character is written once.
    /// </summary>
    /// <returns>False where every glyph of the run is drawn as text, and nothing is drawn.</returns>
    private bool TryDrawInColour(string str, Font font, IReadOnlyList<ShapedGlyph> glyphs, XTextDirection direction,
        PaintColor color, double x, double baseline, double spacing, FontPalette? palette)
    {
        var typeface = font.Typeface!;
        if (_inGlyph || InvisibleText || !ColourGlyphs.IsColourFont(typeface))
            return false;
        var coloured = ClustersWhere(glyph => context.ColourGlyphs.Of(typeface, glyph).Art != GlyphArt.Text);
        // A space, and a glyph that nothing can be drawn of, shows nothing however it is written.
        var shows = ClustersWhere(glyph => ColourGlyphs.HasOutline(typeface, glyph));
        if (glyphs.Any(glyph => !coloured.Contains(glyph.Cluster) && !shows.Contains(glyph.Cluster) && IsVisible(Rune.GetRuneAt(str, glyph.Cluster))))
            context.ColourGlyphs.NoteUndrawn(typeface);
        shows.ExceptWith(coloured);
        if (glyphs.All(glyph => shows.Contains(glyph.Cluster)))
            return false;

        var starts = glyphs.Select(glyph => glyph.Cluster).Append(0).Append(str.Length).Distinct().Order().ToArray();
        var scale = font.Size / typeface.Metrics.UnitsPerEm;
        // PdfPinata moves each glyph that it makes bold further on, as the engine does where it measures.
        var further = spacing + (IsMadeBold(font) ? font.Size * TextMeasurement.BoldEmphasis : 0);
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
                    at += glyph.Advance * scale + further;
                }
            }
            KeepRun(run, str[from..to], font, visible ? shown : hidden, visible ? TextBrush(color) : new XSolidBrush(XColor.FromArgb(0, 0, 0, 0)),
                ToXPoint(x, baseline), spacing);
            x += part.Sum(glyph => glyph.Advance) * scale + part.Length * further;
        }
        return true;

        HashSet<int> ClustersWhere(Func<ushort, bool> holds) => glyphs.Where(glyph => holds(glyph.GlyphId)).Select(glyph => glyph.Cluster).ToHashSet();
    }

    private static bool IsVisible(Rune rune) => !Rune.IsWhiteSpace(rune) && rune != Rune.ReplacementChar
        && Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.NonSpacingMark);

    /// <summary>Paints a glyph as the browsers do: how opaque the text is counts, and its colour only where the glyph asks for it.</summary>
    private void PaintGlyph(Font font, ushort glyph, PaintColor color, double x, double baseline, FontPalette? palette)
    {
        context.ThrowIfStopped();
        if (color.A == 0 || PictureOf(font, glyph, PaintColor.FromArgb(255, color.R, color.G, color.B), palette) is not var (picture, box))
            return;
        var place = new Rect(x + box.X, baseline + box.Y, box.Width, box.Height);
        // The picture goes where the characters of the glyph go. What is painted over it is painted over them too.
        if ((picture is PdfTile form ? InkOf(form, place) : place) is { } inked)
            Content.KeepPicture(_reads, inked, page =>
            {
                if (color.A == 255)
                    Place(page, picture, place);
                else
                    PlaceWithOpacity(page, picture, place, color.A / 255.0, PaintBlendMode.Normal);
            });
    }

    /// <returns>What to place for a glyph, and where from the start of the glyph on the baseline. Null where it shows nothing.</returns>
    private (PeachDrawing.Core.Image Picture, Rect Box)? PictureOf(Font font, ushort glyph, PaintColor color, FontPalette? palette)
    {
        var typeface = font.Typeface!;
        var art = context.ColourGlyphs.Of(typeface, glyph);
        if (art.Art == GlyphArt.Bitmap && ColourGlyphs.TryGetPicture(typeface, glyph, out var bitmap)
            && context.DecodeGlyph(bitmap.Data) is { } picture)
        {
            var size = font.Size / bitmap.Ppem;
            return (picture, new Rect(bitmap.BearingX * size, -bitmap.BearingTop * size, bitmap.Width * size, bitmap.Height * size));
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
            if (art.Art == GlyphArt.Bitmap)
                context.ColourGlyphs.NoteUndrawn(typeface);
            return null;
        }

        var scale = font.Size / em;
        var box = new Rect(bounds.X * scale, bounds.Y * scale, bounds.Width * scale, bounds.Height * scale);
        var overrides = palette?.Overrides ?? [];
        var key = new GlyphFormKey(typeface, glyph, font.Size, color, palette?.BasePaletteIndex ?? 0,
            string.Join(';', overrides.Select(entry => $"{entry.Key}:{entry.Value.A},{entry.Value.R},{entry.Value.G},{entry.Value.B}")));
        return context.ColourGlyphs.FormOf(key, () => DrawForm(key, art.Art, palette, box)) is { } form ? (form, box) : null;
    }

    private PeachDrawing.Core.Image? DrawForm(GlyphFormKey key, GlyphArt art, FontPalette? palette, Rect box)
    {
        if (CreateTile(box.Width, box.Height) is not var (canvas, tile))
            return null;
        var (typeface, glyph, size, color, index, _) = key;
        // A rule may name an entry twice, and the last colour counts.
        var overrides = palette?.Overrides.GroupBy(entry => entry.Key).ToDictionary(entry => entry.Key, entry => entry.Last().Value);
        using var form = (PdfCanvas)canvas;
        form._inGlyph = true;
        if (art == GlyphArt.Svg && typeface.TryGetSvgGlyph(glyph, out var svg)
            && context.CreateSvgGlyphPainter(form).TryPaint(typeface, glyph, svg, size, -box.X, -box.Y, color, index, overrides))
            return tile;
        var painter = new ColorGlyphPainter(typeface, size, color, yDown: true, index, overrides);
        var (place, target) = (painter.Placement(-box.X, -box.Y), new CanvasColorGlyphTarget(form));
        if (art == GlyphArt.Paint)
            painter.Paint(glyph, place, target);
        else if (typeface.TryGetOutline(glyph, out var outline) && !outline.IsEmpty)
            target.FillOutline(outline, place, color);
        else
            context.ColourGlyphs.NoteUndrawn(typeface);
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
