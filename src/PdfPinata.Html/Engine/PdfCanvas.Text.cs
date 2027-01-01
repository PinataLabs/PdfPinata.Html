using PdfPinata.Drawing;
using PdfPinata.Fonts;
using PeachDrawing;
using PeachDrawing.Core;
using PeachDrawing.Text;
using PeachDrawing.Text.Shaping;

namespace PdfPinata.Html.Engine;

internal sealed partial class PdfCanvas
{
    private const double DefaultSize = 11;

    public override Size MeasureString(string str, Font font, ShapeSettings? features = null)
    {
        context.ThrowIfStopped();
        return TextMeasurement.Measure(str, font.Typeface!, font.Size, font.SyntheticStyle, features ?? ShapeSettings.Default);
    }

    public override void MeasureString(string str, Font font, double maxWidth, out int charFit, out double charFitWidth)
    {
        (charFit, charFitWidth) = (0, 0);
        for (var length = 1; length <= str.Length; length++)
        {
            if (char.IsHighSurrogate(str[length - 1]) && length < str.Length)
                continue;
            var fitWidth = MeasureString(str[..length], font).Width;
            if (fitWidth > maxWidth)
                break;
            (charFit, charFitWidth) = (length, fitWidth);
        }
    }

    public override int CountShapedGlyphs(string str, Font font, ShapeSettings? features = null) =>
        Shaper.Shape(font.Typeface!, str, features ?? ShapeSettings.Default).Glyphs.Count;

    public override IReadOnlyList<InkSpan>? GetInkCrossings(string str, Font font, PaintPoint origin, double bandTop, double bandBottom,
        double letterSpacing = 0, ShapeSettings? features = null)
    {
        var typeface = font.Typeface!;
        var metrics = typeface.Metrics;
        var baseline = origin.Y + font.Size * metrics.CellAscent / metrics.UnitsPerEm;
        return InkCrossings.Measure(typeface, str, font.Size / metrics.UnitsPerEm, bandTop - baseline, bandBottom - baseline, letterSpacing,
                features ?? ShapeSettings.Default)
            ?.Select(span => new InkSpan(span.Start + origin.X, span.End + origin.X)).ToArray();
    }

    /// <summary>
    /// Null tells the engine the font has no outlines, and it then paints a background that is to be
    /// cut to the text over the whole box. A lone no-break space has no outline in any font, and is
    /// no reason for that, so it is an empty outline.
    /// </summary>
    public override GraphicsPath? GetTextOutline(string str, Font font, PaintPoint baselineOrigin, double letterSpacing = 0,
        ShapeSettings? features = null) =>
        string.IsNullOrWhiteSpace(str)
            ? GetGraphicsPath()
            : TextOutlineBuilder.Build(GetGraphicsPath(), font, PixelsPerPoint, str, baselineOrigin, letterSpacing, features ?? ShapeSettings.Default);

    /// <summary>
    /// Draws a word. A word turned round for right-to-left display arrives in the order it is drawn,
    /// its brackets mirrored, and is recorded as the characters drawn, which is what PDFium turns back
    /// into the text of the HTML. The engine also offers the word before its brackets were mirrored,
    /// through another overload. Recorded that way, PDFium reads the brackets back swapped.
    /// </summary>
    public override void DrawString(string str, Font font, PaintColor color, PaintPoint point, Size size, double letterSpacing = 0,
        FontPalette? fontPalette = null, ShapeSettings? features = null)
    {
        var metrics = font.Typeface!.Metrics;
        DrawRun(str, font, color, point.X, point.Y + font.Size * metrics.CellAscent / metrics.UnitsPerEm, letterSpacing,
            features ?? ShapeSettings.Default, fontPalette);
    }

    /// <summary>
    /// Draws the text of a page margin box. The engine would place it by the height of the font. This
    /// places it by the ascent and descent of the font's cell, as PeachPDF does, so that a page header
    /// or footer sits where PeachPDF puts it. The engine reads a size in an <c>@page</c> rule that holds
    /// <c>var()</c> as 0, so such text is set in the engine's own size for print.
    /// </summary>
    public override void DrawStringInRect(string str, Font font, PaintColor color, Rect rect, BoxAlignment horizontal, BoxAlignment vertical,
        string? logicalText = null)
    {
        if (str.Length == 0)
            return;
        if (font is StandInFont)
            context.NoteMarginBoxWithStandIn();
        if (font.Size == 0 && context.MarginBoxSizeHasVariable)
            font = new TypefaceFont(font.Typeface!, DefaultSize, font.SyntheticStyle, font.ObliqueSkewSinus);
        var metrics = font.Typeface!.Metrics;
        var ascent = font.Height * metrics.CellAscent / metrics.LineSpacing;
        var descent = font.Height * metrics.CellDescent / metrics.LineSpacing;
        var width = MeasureString(str, font).Width;
        var x = horizontal switch
        {
            BoxAlignment.Center => rect.X + (rect.Width - width) / 2,
            BoxAlignment.End => rect.X + rect.Width - width,
            _ => rect.X,
        };
        var baseline = vertical switch
        {
            // Three quarters of the ascent stands in for the height of a capital letter, which is what gets centred.
            BoxAlignment.Center => rect.Y + rect.Height / 2 + ascent * 3 / 8,
            BoxAlignment.End => rect.Y + rect.Height - descent,
            _ => rect.Y + ascent,
        };
        DrawRun(str, font, color, x, baseline, letterSpacing: 0, ShapeSettings.Default, palette: null);
    }

    private void DrawRun(string str, Font font, PaintColor color, double x, double baseline, double letterSpacing, ShapeSettings settings,
        FontPalette? palette)
    {
        // Text of no size cannot be seen, and its glyphs would be spaced by a part of nothing.
        if (str.Length == 0 || !(font.Size > 0))
            return;
        var typeface = font.Typeface!;
        var unitsPerEm = typeface.Metrics.UnitsPerEm;

        var spacing = Number(letterSpacing * unitsPerEm / font.Size);
        var shaped = Shaper.Shape(typeface, str, settings).Glyphs;
        var clusters = new int[shaped.Count];
        for (var i = 0; i < shaped.Count; i++)
        {
            var glyph = shaped[i];
            // A glyph of no length is a mark cut from the letter before it, and belongs to that letter.
            var cluster = glyph.ClusterLength == 0 ? Math.Max(glyph.ClusterStart - 1, 0) : glyph.ClusterStart;
            if (cluster > 0 && char.IsLowSurrogate(str[cluster]))
                cluster--;
            clusters[i] = cluster;
        }

        // PdfPinata says which characters a cluster stands for, so a cluster may not go backwards in the
        // text. The shaper leaves a vowel sign that it draws before its letter as a cluster of its own.
        var lowest = int.MaxValue;
        for (var i = 0; i < shaped.Count; i++)
        {
            var fromTheEndOfTheText = settings.ReverseForDisplay ? i : shaped.Count - 1 - i;
            clusters[fromTheEndOfTheText] = lowest = Math.Min(lowest, clusters[fromTheEndOfTheText]);
        }

        var glyphCount = context.FacesOf(typeface).GlyphCount;
        var glyphs = new List<ShapedGlyph>(shaped.Count);
        for (var i = 0; i < shaped.Count; i++)
        {
            var glyph = shaped[i];
            var advance = typeface.GetAdvance((ushort)glyph.GlyphIndex) + glyph.XAdvanceDelta + spacing;
            if (glyph.GlyphIndex < glyphCount)
                glyphs.Add(new ShapedGlyph((ushort)glyph.GlyphIndex, clusters[i], advance, glyph.XOffset, glyph.YOffset));
            // As in a browser, a glyph that a damaged font names and does not have takes its space and shows nothing.
            else if (glyphs.Count == 0)
                x += advance * font.Size / unitsPerEm;
            else
                glyphs[^1] = new ShapedGlyph(glyphs[^1].GlyphId, glyphs[^1].Cluster, glyphs[^1].Advance + advance, glyphs[^1].OffsetX, glyphs[^1].OffsetY);
        }
        if (glyphs.Count == 0)
            return;

        var direction = settings.ReverseForDisplay ? XTextDirection.RightToLeft : XTextDirection.LeftToRight;
        if (!TryDrawInColour(str, font, glyphs, direction, color, x, baseline, palette))
            Graphics.DrawShapedRun(new ShapedRun(glyphs, unitsPerEm, direction), str, ToXFont(font), TextBrush(color), ToXPoint(x, baseline));
    }

    public override void DrawGlyphs(IReadOnlyList<GlyphPlacement> glyphs, Font font, PaintColor color)
    {
        if (!(font.Size > 0))
            return;
        var typeface = font.Typeface!;
        var drawn = ToXFont(font);
        var fill = TextBrush(color);
        foreach (var glyph in glyphs.Where(glyph => glyph.GlyphIndex < context.FacesOf(typeface).GlyphCount))
        {
            ShapedGlyph[] only = [new((ushort)glyph.GlyphIndex, 0, typeface.GetAdvance((ushort)glyph.GlyphIndex))];
            // A glyph reached by its number alone stands for no character, and a run has to name one.
            var text = string.IsNullOrEmpty(glyph.Text) ? "\uFFFD" : glyph.Text;
            if (!TryDrawInColour(text, font, only, XTextDirection.LeftToRight, color, glyph.X, glyph.Y, palette: null))
                Graphics.DrawShapedRun(new ShapedRun(only, typeface.Metrics.UnitsPerEm), text, drawn, fill, ToXPoint(glyph.X, glyph.Y));
        }
    }

    /// <summary>
    /// The engine asks for invisible text over a picture or an outline it has drawn of the same text,
    /// so that the text can still be selected and searched. PdfPinata has no text that is not painted,
    /// so the text is painted fully transparent.
    /// </summary>
    private XSolidBrush TextBrush(PaintColor color) => new(InvisibleText ? XColor.FromArgb(0, 0, 0, 0) : ToXColor(color));

    private XFont ToXFont(Font font, bool hidden = false)
    {
        var style = XFontStyle.Regular;
        if ((font.SyntheticStyle & SyntheticStyle.Bold) != 0)
            style |= XFontStyle.Bold;
        if ((font.SyntheticStyle & SyntheticStyle.Italic) != 0)
            style |= XFontStyle.Italic;
        var faces = context.FacesOf(font.Typeface!);
        return new XFont(hidden || InvisibleText ? faces.Hidden : faces.Shown, Number(font.Size), style);
    }
}
