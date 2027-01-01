namespace PdfPinata.Html;

/// <summary>What <see cref="HtmlDocumentRenderer.RenderAsync"/> did.</summary>
public sealed class HtmlRenderResult
{
    internal HtmlRenderResult(int pageCount, IReadOnlyList<string> missingFontFamilies, IReadOnlyList<string> unreadableFontFamilies,
        IReadOnlyList<string> fontsWithUndrawnGlyphs, IReadOnlyList<string> refusedResources, IReadOnlyList<string> missingResources)
    {
        RefusedResources = refusedResources;
        MissingResources = missingResources;
        PageCount = pageCount;
        MissingFontFamilies = missingFontFamilies;
        UnreadableFontFamilies = unreadableFontFamilies;
        FontsWithUndrawnGlyphs = fontsWithUndrawnGlyphs;
    }

    /// <summary>The number of pages added to the end of the document.</summary>
    public int PageCount { get; }

    /// <summary>
    /// The font families the HTML named for its text and that were not there, each once. The text
    /// took the next family of its list, or <see cref="HtmlRenderOptions.FallbackFamily"/>. A
    /// generic family such as <c>sans-serif</c> is not listed, nor is a family that no text asks for.
    /// </summary>
    /// <remarks>
    /// A page header or footer cannot take its font from a <c>var()</c>. Where this changes its font,
    /// the <c>var()</c> is listed too, as in <c>var(--brand)</c>. This and the families it stands for
    /// can be listed for an <c>@page</c> rule that no page uses. In HTML with a frame, a container
    /// query or an SVG image, the default family of the platform, such as Segoe UI on Windows, can be
    /// listed where the HTML names it and no text asks for it.
    /// </remarks>
    public IReadOnlyList<string> MissingFontFamilies { get; }

    /// <summary>
    /// The families of the <c>@font-face</c> rules whose font could not be read, or has colour glyphs
    /// that are too much to draw, each once. The text took another font of the family, or the family
    /// is in <see cref="MissingFontFamilies"/> too. A rule is not listed where a later source of it, or a later rule for the same weight, style and
    /// characters, could be read, nor for a font that is in <see cref="RefusedResources"/> or
    /// <see cref="MissingResources"/>.
    /// </summary>
    /// <remarks>In a browser a WOFF2 font cannot be read, because .NET has no Brotli decoder there.</remarks>
    public IReadOnlyList<string> UnreadableFontFamilies { get; }

    /// <summary>
    /// The colour fonts that left a place empty on a page, each once. The font was found and used, but
    /// has nothing that can be drawn for a character: no outline, and no colour picture or paint that
    /// can be read. Or it lacks the character, as every other font does, and has no missing-glyph box.
    /// The character can still be copied. A colour glyph that is drawn in the colour of the text
    /// because its colours cannot be drawn is not listed.
    /// </summary>
    /// <remarks>
    /// A font is listed by the full name its file gives itself, such as <c>Noto Color Emoji</c>, and not by
    /// the family that the HTML names. Text in a picture that the engine draws, such as a blur, is not looked at.
    /// </remarks>
    public IReadOnlyList<string> FontsWithUndrawnGlyphs { get; }

    /// <summary>
    /// The addresses the HTML refers to and may not have, each once: those the loader refused, or,
    /// with no <see cref="HtmlRenderOptions.ResourceLoader"/>, all that are not <c>data:</c> URIs.
    /// A relative address with nothing to resolve it against is listed by its path. An address
    /// longer than 200 characters is cut off there. What an SVG drawing names is not listed where the
    /// drawing is used as an image, because it is never loaded.
    /// </summary>
    public IReadOnlyList<string> RefusedResources { get; }

    /// <summary>
    /// The addresses, as in <see cref="RefusedResources"/>, of what was not there: those the loader
    /// did not have, a relative address where there is a loader and no
    /// <see cref="HtmlRenderOptions.BaseAddress"/>, an image that cannot be decoded, and what a frame
    /// names that is neither a page nor an image. An image in a <c>data:</c> URI of an SVG drawing has
    /// no address, and is listed as such. A font that cannot be read is seen in
    /// <see cref="UnreadableFontFamilies"/>.
    /// </summary>
    public IReadOnlyList<string> MissingResources { get; }
}
