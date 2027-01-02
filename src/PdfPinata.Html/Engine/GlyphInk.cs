using PeachDrawing.Text;

namespace PdfPinata.Html.Engine;

/// <summary>The box a glyph's ink lies in, in the units of its font, from the left of the glyph and up from its baseline.</summary>
internal readonly record struct GlyphBox(double Left, double Bottom, double Right, double Top)
{
    /// <summary>For a glyph that nothing is known of.</summary>
    public static readonly GlyphBox Unbounded = new(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);
}

/// <summary>
/// Where each glyph of the fonts of one call has its ink. Text may be written later than the engine
/// drew it only where nothing else was drawn on its ink, so the box has to hold all of the ink.
/// </summary>
internal sealed class GlyphInk
{
    private readonly Dictionary<(Typeface Typeface, ushort Glyph), GlyphBox?> _boxes = [];

    /// <summary>
    /// The box of a glyph, or null where the engine reads no outline for it. That is so for a space,
    /// which has no ink, and for a glyph that is a picture, which has.
    /// </summary>
    public GlyphBox? Of(Typeface typeface, ushort glyph)
    {
        if (!_boxes.TryGetValue((typeface, glyph), out var box))
            _boxes[(typeface, glyph)] = box = Read(typeface, glyph);
        return box;
    }

    /// <summary>The box that the font says all its glyphs lie in.</summary>
    public static GlyphBox OfAny(Typeface typeface)
    {
        var font = typeface.Metrics;
        return font.XMax > font.XMin && font.YMax > font.YMin ? new GlyphBox(font.XMin, font.YMin, font.XMax, font.YMax) : GlyphBox.Unbounded;
    }

    private static GlyphBox? Read(Typeface typeface, ushort glyph)
    {
        if (!typeface.TryGetOutline(glyph, out var outline))
            return null;

        var (left, bottom, right, top) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var contour in outline.Contours)
        {
            Add(contour.Start.X, contour.Start.Y);
            foreach (var segment in contour.Segments)
            {
                Add(segment.End.X, segment.End.Y);
                if (!segment.IsCubic)
                    continue;
                Add(segment.Control1.X, segment.Control1.Y);
                Add(segment.Control2.X, segment.Control2.Y);
            }
        }
        return new GlyphBox(left, bottom, right, top);

        void Add(double x, double y) => (left, bottom, right, top) = (Math.Min(left, x), Math.Min(bottom, y), Math.Max(right, x), Math.Max(top, y));
    }
}
