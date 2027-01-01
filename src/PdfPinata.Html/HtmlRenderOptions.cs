using PdfPinata.Drawing;

namespace PdfPinata.Html;

/// <summary>
/// What an <see cref="HtmlDocumentRenderer"/> renders with. The renderer reads the options once, when
/// it is made, so a change afterwards does not reach it.
/// </summary>
public sealed class HtmlRenderOptions
{
    /// <summary>
    /// The size of a page in points, used where the HTML gives no <c>size</c> in an <c>@page</c>
    /// rule. A4 by default.
    /// </summary>
    public XSize PageSize { get; init; } = new(XUnit.FromMillimeter(210).Point, XUnit.FromMillimeter(297).Point);

    /// <summary>
    /// The page margins, used where the HTML gives no margin in an <c>@page</c> rule. 20 points on
    /// each side by default.
    /// </summary>
    public HtmlPageMargins Margins { get; init; } = new(XUnit.FromPoint(20));

    /// <summary>
    /// The font files the HTML may use: TrueType, OpenType, WOFF or WOFF2, each as the bytes of the
    /// whole file. The HTML names a font by the family the file gives itself, and the weight and
    /// style are matched as CSS matches them. A variable font is drawn at its default weight and
    /// width only, so give a file for each weight the HTML uses.
    /// </summary>
    public IList<ReadOnlyMemory<byte>> Fonts { get; } = [];

    /// <summary>
    /// Whether the HTML may also use the fonts installed on the machine. Off by default, so that a
    /// document looks the same on every machine.
    /// </summary>
    public bool UseSystemFonts { get; init; }

    /// <summary>
    /// The family of the text that names no font, or only fonts that are not there. It is one of
    /// <see cref="Fonts"/>, a family of an <c>@font-face</c> rule, or, with
    /// <see cref="UseSystemFonts"/>, an installed family. Where it is <see langword="null"/>, it is
    /// the family of the first of <see cref="Fonts"/>, or else of the first <c>@font-face</c> rule.
    /// With <see cref="UseSystemFonts"/>, it is the default family of the platform, if that is there.
    /// </summary>
    /// <remarks>
    /// With <see cref="UseSystemFonts"/>, a family chosen here is also used where the HTML names the
    /// default family of the platform, unless <see cref="Fonts"/> or an <c>@font-face</c> rule
    /// holds that family.
    /// </remarks>
    public string? FallbackFamily { get; init; }

    /// <summary>
    /// The resolution, in pixels per inch, of the pictures that stand in for what a PDF cannot
    /// draw as shapes: a blur, as in a soft shadow, a filter that mixes colours, and a conic
    /// gradient. 150 by default. A higher value makes those sharper and the file larger. A picture
    /// that would have more than 64 million pixels, or more than 16,384 along a side, is made at a
    /// lower resolution.
    /// </summary>
    public double EffectResolution { get; init; } = 150;
}
