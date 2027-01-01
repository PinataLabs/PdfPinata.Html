using System.Text;
using PeachDrawing;
using PeachDrawing.Core;
using PeachDrawing.Text;
using PeachDrawing.Text.OpenType;
using PeachDrawing.Text.Shaping;
using PeachDrawing.Text.Unicode;

namespace PdfPinata.Html.Engine;

/// <summary>
/// A font that can say it has no glyph. The engine then asks for the font of each character by the
/// whole family list of the text, and this one is left with the spaces and the height of the line.
/// </summary>
/// <param name="font">The font it stands for.</param>
/// <param name="hidesGlyphs">Whether it has no glyph. The engine keeps a font, and what the document names can come later.</param>
internal sealed class StandInFont(Font font, Func<bool> hidesGlyphs) : Font
{
    public override bool HasGlyph(Rune rune) => !hidesGlyphs() && font.HasGlyph(rune);

    public override double Size => font.Size;
    public override Typeface? Typeface => font.Typeface;
    public override SyntheticStyle SyntheticStyle => font.SyntheticStyle;
    public override double Height => font.Height;
    public override double? ObliqueSkewSinus => font.ObliqueSkewSinus;
    public override double UnderlineOffset => font.UnderlineOffset;
    public override double UnderlineThickness => font.UnderlineThickness;
    public override double UnderlinePosition => font.UnderlinePosition;
    public override double Ascent => font.Ascent;
    public override double TextBaselineOffset => font.TextBaselineOffset;
    public override double LeftPadding => font.LeftPadding;
    public override string FaceKey => font.FaceKey;
    public override int PaletteCount => font.PaletteCount;
    public override int PaletteEntryCount => font.PaletteEntryCount;
    public override bool HasVerticalMetrics => font.HasVerticalMetrics;
    public override bool HasVerticalOrigin => font.HasVerticalOrigin;
    public override double NormalLineHeight => font.NormalLineHeight;
    public override bool HasMathTable => font.HasMathTable;
    public override MathTable? MathTable => font.MathTable;
    public override double FontUnitsPerEm => font.FontUnitsPerEm;
    public override double? XHeightEm => font.XHeightEm;
    public override double? CapHeightEm => font.CapHeightEm;
    public override double GetWhitespaceWidth(Canvas graphics) => font.GetWhitespaceWidth(graphics);
    public override bool SupportsFontVariantCaps(CapsMode feature) => font.SupportsFontVariantCaps(feature);
    public override bool SupportsFontVariantPosition(SubSuperMode feature) => font.SupportsFontVariantPosition(feature);
    public override (double SizeScale, double BaselineShift)? GetSubSuperscriptMetrics(bool superscript) => font.GetSubSuperscriptMetrics(superscript);
    public override int? FirstLightPalette() => font.FirstLightPalette();
    public override int? FirstDarkPalette() => font.FirstDarkPalette();
    public override bool TryGetPaletteColor(int paletteIndex, int entryIndex, out PaintColor color) => font.TryGetPaletteColor(paletteIndex, entryIndex, out color);
    public override double GetVerticalAdvance(Rune rune) => font.GetVerticalAdvance(rune);
    public override double GetVerticalOriginY(Rune rune) => font.GetVerticalOriginY(rune);
    public override bool MatchesEmojiPresentation(Rune baseCodepoint, EmojiPresentation presentation) => font.MatchesEmojiPresentation(baseCodepoint, presentation);
    public override int GetGlyphIndex(Rune rune) => font.GetGlyphIndex(rune);
    public override int GetGlyphAdvanceWidthDesignUnits(int glyphIndex) => font.GetGlyphAdvanceWidthDesignUnits(glyphIndex);
    public override double? GetBaselineHeightEm(string baselineTag, bool vertical) => font.GetBaselineHeightEm(baselineTag, vertical);
}
