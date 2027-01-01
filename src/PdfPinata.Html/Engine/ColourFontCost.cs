using PeachDrawing.Core.ColorGlyphs;
using PeachDrawing.Text;
using PeachDrawing.Text.Outlines;

namespace PdfPinata.Html.Engine;

/// <summary>
/// Refuses a font with a colour glyph that asks for more work than there is time or memory. A few bytes
/// of a font can: the engine's painter bounds how deep a glyph goes and not how wide.
/// </summary>
/// <remarks>
/// In a font of an <c>@font-face</c> rule, which the caller may not trust, every glyph is counted when the
/// font is read. The engine paints some text into pictures itself, such as the text of an SVG drawing with
/// a filter, and asks no one before it does. In the fonts of the caller and of the machine, a glyph is
/// counted when it is drawn.
/// </remarks>
internal sealed class ColourFontCost
{
    // A unit is one paint, one layer, one line or curve of an outline, or one colour stop. All the glyphs of an
    // emoji font of Windows or of Google together are under 5 million, and the largest of them is under 100,000.
    public const long MostForAGlyph = 200_000, MostForAFont = 20_000_000;

    // The pictures of Noto Color Emoji have 17,000 pixels.
    private const long MostPixels = 1_000_000;

    // The painter repeats the stops of a gradient up to this many times, and goes no deeper than this.
    private const int MostRepeats = 25, DeepestPaint = 64;

    private readonly Typeface _typeface;
    private readonly Dictionary<int, long> _lines = [];
    private long _cost;

    private ColourFontCost(Typeface typeface) => _typeface = typeface;

    private bool IsOver => _cost > MostForAGlyph;

    /// <param name="typeface">The font.</param>
    /// <param name="throwIfStopped">Throws if the call is over, because a font can make this take long.</param>
    /// <exception cref="ArgumentException">A glyph of the font, or all of them together, ask for too much.</exception>
    public static void Check(Typeface typeface, Action throwIfStopped)
    {
        if (!ColourGlyphs.IsColourFont(typeface))
            return;
        var (count, total) = (new ColourFontCost(typeface), 0L);
        for (var glyph = 0; glyph <= ushort.MaxValue; glyph++)
        {
            throwIfStopped();
            if (typeface.HasColorGlyphs)
                total += count.Of((ushort)glyph);
            if (count.IsOver || total > MostForAFont)
                throw new ArgumentException($"The font '{typeface.FullName}' has colour glyphs that are too much to draw.");
            if (typeface.HasBitmapGlyphs && !HasSmallPictures(typeface, (ushort)glyph))
                throw new ArgumentException($"The font '{typeface.FullName}' has a picture that is too large, that moves, or that has a damaged colour profile.");
        }
    }

    /// <summary>The work that painting a glyph takes, or a little more, as far as it is counted: to just over the most.</summary>
    public static long Of(Typeface typeface, ushort glyph) => new ColourFontCost(typeface).Of(glyph);

    private long Of(ushort glyph)
    {
        _cost = 0;
        if (_typeface.GetColorPaint(glyph) is { } paint)
        {
            Add(paint, 0, 1);
        }
        else if (_typeface.TryGetColorLayers(glyph, out var layers))
        {
            for (var i = 0; i < layers.Count && !IsOver; i++)
                _cost += 1 + Lines(layers[i].GlyphId);
        }
        return _cost;
    }

    private static bool HasSmallPictures(Typeface typeface, ushort glyph)
    {
        // The engine gives the picture for the size asked for or the next larger one, and the largest where there is none.
        for (var size = 1; typeface.TryGetBitmap(glyph, size, out var picture); size = picture.Ppem + 1)
        {
            if (!IsSmall(picture.Data))
                return false;
            if (picture.Ppem < size)
                break;
        }
        return true;
    }

    private static bool IsSmall(byte[] file)
    {
        try
        {
            var withoutProfile = ColourProfile.RemovedFrom(file);
            // For a picture of an effect the engine decodes the file as it is in the font, and it reads the profile of a JPEG.
            if (withoutProfile != file && file is [0xff, 0xd8, ..])
                return false;
            var header = PeachImage.Image.Identify(new MemoryStream(withoutProfile));
            return (long)header.Width * header.Height <= MostPixels && !header.IsAnimated;
        }
        // What is no image cannot be decoded either.
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return true;
        }
    }

    /// <summary>Adds what a paint takes that the painter goes through some number of times.</summary>
    private void Add(ColorPaint? paint, int depth, long times)
    {
        if (paint is null || depth > DeepestPaint || IsOver)
            return;
        _cost += times;
        switch (paint)
        {
            case PaintColrLayers list:
                for (var i = 0; i < list.NumLayers && !IsOver; i++)
                    Add(_typeface.GetColorLayerPaint(list.FirstLayerIndex + i), depth + 1, times);
                break;
            case PaintGlyph shape:
                _cost += times * Lines(shape.GlyphId);
                Add(shape.Paint, depth + 1, times);
                break;
            case PaintColrGlyph other:
                Add(_typeface.GetColorPaint((ushort)other.GlyphId), depth + 1, times);
                break;
            case PaintTransform moved:
                Add(moved.Paint, depth + 1, times);
                break;
            case PaintComposite composite:
                var (under, over) = (1L, 1L);
                // Each of these modes cuts one side to the outlines of the other, and "in" and "atop" paint it once for each.
                if (composite.Mode is >= 5 and <= 11)
                {
                    var (ofBackdrop, ofSource) = (Shapes(composite.Backdrop, 0, times), Shapes(composite.Source, 0, times));
                    if (composite.Mode is 5 or 9)
                        over = Math.Max(ofBackdrop, 1);
                    else if (composite.Mode is 6 or 10)
                        under = Math.Max(ofSource, 1);
                }
                Add(composite.Backdrop, depth + 1, times * under);
                Add(composite.Source, depth + 1, times * over);
                break;
            case PaintLinearGradient linear:
                AddStops(linear.Line, times);
                break;
            case PaintRadialGradient radial:
                AddStops(radial.Line, times);
                break;
            case PaintSweepGradient sweep:
                AddStops(sweep.Line, times);
                break;
        }
    }

    private void AddStops(ColorLine line, long times) =>
        _cost += times * line.Stops.Count * (line.Extend == ColorExtend.Pad ? 1 : MostRepeats);

    /// <summary>Adds what it takes to gather the outlines of a paint, which the painter starts at no depth wherever the paint is, and counts them.</summary>
    private long Shapes(ColorPaint? paint, int depth, long times)
    {
        if (paint is null || depth > DeepestPaint || IsOver)
            return 0;
        _cost += times;
        switch (paint)
        {
            case PaintGlyph shape:
                _cost += times * Lines(shape.GlyphId);
                return 1;
            case PaintColrLayers list:
                var shapes = 0L;
                for (var i = 0; i < list.NumLayers && !IsOver; i++)
                    shapes += Shapes(_typeface.GetColorLayerPaint(list.FirstLayerIndex + i), depth + 1, times);
                return shapes;
            case PaintColrGlyph other:
                return Shapes(_typeface.GetColorPaint((ushort)other.GlyphId), depth + 1, times);
            case PaintTransform moved:
                return Shapes(moved.Paint, depth + 1, times);
            case PaintComposite composite:
                return Shapes(composite.Backdrop, depth + 1, times) + Shapes(composite.Source, depth + 1, times);
            default:
                return 0;
        }
    }

    private long Lines(int glyph)
    {
        if (!_lines.TryGetValue(glyph, out var lines))
        {
            _lines[glyph] = lines = _typeface.TryGetOutline((ushort)glyph, out var outline)
                ? outline.Contours.Sum(contour => 1L + contour.Segments.Count) : 0;
        }
        return lines;
    }
}
