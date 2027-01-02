using System.Globalization;
using System.Numerics;
using System.Text;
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
        NoteText(ReadingOrder.Last);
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
        DrawRun(str, font, color, x, baseline, letterSpacing: 0, ShapeSettings.Default, palette: null, isOfALine: false);
    }

    /// <summary>Draws a word. The text of a page margin box is of no line that says where it reads.</summary>
    private void DrawRun(string str, Font font, PaintColor color, double x, double baseline, double letterSpacing, ShapeSettings settings,
        FontPalette? palette, bool isOfALine = true)
    {
        // Text of no size cannot be seen, and its glyphs would be spaced by a part of nothing.
        if (str.Length == 0 || !(font.Size > 0))
            return;
        var typeface = font.Typeface!;
        var unitsPerEm = typeface.Metrics.UnitsPerEm;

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
        // A reader takes a wide advance for a space between two words, and does not where PdfPinata is given the space by itself.
        // The engine measures one after each glyph. PdfPinata puts one after each letter, in thousandths of a point.
        var (spacing, inAdvances) = (0.0, Number(letterSpacing * unitsPerEm / font.Size));
        if (inAdvances != 0 && IsAGlyphForEachLetter(str, clusters) && shaped.All(glyph => glyph.GlyphIndex < glyphCount))
        {
            spacing = Math.Round(Number(letterSpacing), 3, MidpointRounding.AwayFromZero);
            inAdvances = Number((letterSpacing - spacing) * unitsPerEm / font.Size);
        }

        var glyphs = new List<ShapedGlyph>(shaped.Count);
        for (var i = 0; i < shaped.Count; i++)
        {
            var glyph = shaped[i];
            var advance = typeface.GetAdvance((ushort)glyph.GlyphIndex) + glyph.XAdvanceDelta + inAdvances;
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

        var run = new ShapedRun(glyphs, unitsPerEm, settings.ReverseForDisplay ? XTextDirection.RightToLeft : XTextDirection.LeftToRight);
        if (isOfALine)
            NoteLine(str, x, run.WidthAt(font.Size) + glyphs.Count * spacing, baseline);
        if (!TryDrawInColour(str, font, glyphs, run.Direction, color, x, baseline, spacing, palette))
            KeepRun(run, str, font, ToXFont(font), TextBrush(color), ToXPoint(x, baseline), spacing);
    }

    /// <summary>Whether no letter of a text is drawn with more than one glyph, and none has a mark or a joiner after it.</summary>
    private static bool IsAGlyphForEachLetter(string str, int[] clusters) =>
        clusters.Distinct().Count() == clusters.Length
        && !str.EnumerateRunes().Any(rune => rune.Value is '\u200C' or '\u200D' || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark);

    private void KeepRun(ShapedRun run, string text, Font font, XFont drawn, XSolidBrush fill, XPoint at, double spacing = 0) =>
        Content.KeepText(_reads, InkOf(run, text, font, at, spacing), fill.Color.A, leavesState: IsMadeBold(font) || spacing != 0, page =>
        {
            context.ThrowIfStopped();
            page.DrawShapedRun(run, text, drawn, fill, at, spacing);
        });

    public override void DrawGlyphs(IReadOnlyList<GlyphPlacement> glyphs, Font font, PaintColor color)
    {
        if (!(font.Size > 0))
            return;
        var typeface = font.Typeface!;
        var drawn = ToXFont(font);
        var fill = TextBrush(color);
        NoteText(_reads);
        foreach (var glyph in glyphs.Where(glyph => glyph.GlyphIndex < context.FacesOf(typeface).GlyphCount))
        {
            ShapedGlyph[] only = [new((ushort)glyph.GlyphIndex, 0, typeface.GetAdvance((ushort)glyph.GlyphIndex))];
            // A glyph reached by its number alone stands for no character, and a run has to name one.
            var text = string.IsNullOrEmpty(glyph.Text) ? "\uFFFD" : glyph.Text;
            if (!TryDrawInColour(text, font, only, XTextDirection.LeftToRight, color, glyph.X, glyph.Y, spacing: 0, palette: null))
                KeepRun(new ShapedRun(only, typeface.Metrics.UnitsPerEm), text, font, drawn, fill, ToXPoint(glyph.X, glyph.Y));
        }
    }

    /// <summary>Where the text drawn last reads among the text of the page. Text that the engine has no line for reads after the text drawn before it.</summary>
    private int _reads = ReadingOrder.First;

    /// <summary>How the engine moves the content of a page whose margins are its own. Lines are given where this puts them.</summary>
    private Matrix3x2 _toPage = Matrix3x2.Identity;

    /// <summary>Where the text on this canvas that reads first reads, or null where no text was drawn.</summary>
    public int? TextReads { get; private set; }

    private void NoteText(int reads)
    {
        // The form of a colour glyph is kept and drawn in many places.
        if (_inGlyph)
            return;
        _reads = reads;
        TextReads = Math.Min(TextReads ?? reads, reads);
    }

    /// <summary>
    /// Finds the line of a word, which says where the word reads. The engine has no line for the text
    /// of a footnote, which is below all the lines of its page and reads after them, nor for the text
    /// of an SVG drawing or of a formula.
    /// </summary>
    private void NoteLine(string word, double start, double width, double baseline)
    {
        // The engine draws the space between two words before the second of them, so it is of the line of the first.
        if (order is null || string.IsNullOrWhiteSpace(word))
        {
            NoteText(_reads);
            return;
        }
        // The engine says where a line was laid out, and a transform of the CSS only draws it somewhere else.
        var place = order.PlaceOf(start + _toPage.M31, width, baseline + _toPage.M32, word, isMoved: _transform != _toPage);
        var drawn = Vector2.Transform(new Vector2((float)(start + width / 2), (float)baseline), _transform);
        NoteText(place ?? (order.IsBelowAll(drawn.Y) ? ReadingOrder.Last : _reads));
    }

    /// <summary>
    /// The box that the ink of a run lies in. The engine reads no outline for a space, nor for a glyph
    /// that is a picture. So a glyph with no outline has no ink where it stands for white space, and
    /// can have ink anywhere in the box of its font where it stands for anything else.
    /// </summary>
    private Rect InkOf(ShapedRun run, string? text, Font font, XPoint origin, double spacing)
    {
        // PdfPinata leans by the sine of 20 degrees. For bold it draws a line of a fiftieth or a thirty-fifth of the size round
        // each glyph, which reaches ten times half its width at a sharp corner, and it sets each glyph a fiftieth further on.
        const double SlantOfItalics = 0.35, ReachOfBold = 0.15, SpaceOfBold = 0.02;
        var typeface = font.Typeface!;
        var unit = font.Size / run.UnitsPerEm;
        var (left, top, right, bottom) = (origin.X, origin.Y, origin.X, origin.Y);
        var pen = origin.X;
        foreach (var glyph in run.Glyphs)
        {
            var ofGlyph = context.Ink.Of(typeface, glyph.GlyphId);
            if (ofGlyph is null && !(text is not null && glyph.Cluster < text.Length && char.IsWhiteSpace(text[glyph.Cluster])))
                ofGlyph = GlyphInk.OfAny(typeface);
            if (ofGlyph is { } ink)
            {
                var (start, rise) = (pen + glyph.OffsetX * unit, Math.Abs(glyph.OffsetY) * unit);
                (left, right) = (Math.Min(left, start + ink.Left * unit), Math.Max(right, start + ink.Right * unit));
                (top, bottom) = (Math.Min(top, origin.Y - ink.Top * unit - rise), Math.Max(bottom, origin.Y - ink.Bottom * unit + rise));
            }
            pen += glyph.Advance * unit + spacing;
        }

        if (IsMadeBold(font))
        {
            var reach = font.Size * ReachOfBold;
            (left, top, right, bottom) = (left - reach, top - reach, right + reach + font.Size * SpaceOfBold * run.Glyphs.Count, bottom + reach);
        }
        if ((font.SyntheticStyle & SyntheticStyle.Italic) != 0)
            (left, right) = (left - (bottom - origin.Y) * SlantOfItalics, right + (origin.Y - top) * SlantOfItalics);
        return Rect.FromLTRB(left, top, right, bottom);
    }

    /// <summary>
    /// The engine asks for invisible text over a picture or an outline it has drawn of the same text,
    /// so that the text can still be selected and searched. PdfPinata has no text that is not painted,
    /// so the text is painted fully transparent.
    /// </summary>
    private XSolidBrush TextBrush(PaintColor color) => new(InvisibleText ? XColor.FromArgb(0, 0, 0, 0) : ToXColor(color));

    private static bool IsMadeBold(Font font) => (font.SyntheticStyle & SyntheticStyle.Bold) != 0;

    private XFont ToXFont(Font font, bool hidden = false)
    {
        var style = XFontStyle.Regular;
        if (IsMadeBold(font))
            style |= XFontStyle.Bold;
        if ((font.SyntheticStyle & SyntheticStyle.Italic) != 0)
            style |= XFontStyle.Italic;
        var faces = context.FacesOf(font.Typeface!);
        return new XFont(hidden || InvisibleText ? faces.Hidden : faces.Shown, Number(font.Size), style);
    }
}
