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
    /// gradient. 150 by default. A higher value makes those sharper and the file larger.
    /// </summary>
    /// <remarks>
    /// A picture is made at a lower resolution where it would have more than 64 million pixels, more
    /// than 16,384 along a side, or more than <see cref="ImagePixelLimit"/>. It is also where that
    /// many pixels for every level of elements in the HTML would pass
    /// <see cref="TotalImagePixelLimit"/>, because each level can have a picture in the one before. At
    /// the default limits, an A4 page is drawn at 150 pixels per inch in HTML up to 45 levels deep.
    /// </remarks>
    public double EffectResolution { get; init; } = 150;

    /// <summary>
    /// Loads what the HTML refers to and does not carry in a <c>data:</c> URI. It is asked for each
    /// address and may refuse it. Without one, the default, nothing is read from a file or the
    /// network, and every such reference is refused.
    /// </summary>
    public HtmlResourceLoader? ResourceLoader { get; init; }

    /// <summary>
    /// The absolute address the relative references in the HTML start from, where the HTML has no
    /// <c>base</c> element. Without one, the default, the loader is not asked for them.
    /// </summary>
    public Uri? BaseAddress { get; init; }

    /// <summary>
    /// How long a call may take. 30 seconds by default.
    /// <see cref="Timeout.InfiniteTimeSpan"/> is no limit.
    /// </summary>
    /// <remarks>
    /// On a fast desktop machine a plain table of 100 pages takes about 10 seconds, and one of 300
    /// pages about 40. The limit ends the call and not always the work: the layout engine cannot be
    /// interrupted, so with some HTML its thread works on for minutes after the call has ended. See
    /// <see cref="LeftBehindLimit"/>.
    /// </remarks>
    public TimeSpan TimeLimit { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How many calls that were stopped may still work in the background before a new call is refused.
    /// 16 by default. <see cref="int.MaxValue"/> is no limit.
    /// </summary>
    /// <remarks>
    /// Those of the whole process count, of every renderer, from 5 seconds after they passed their
    /// <see cref="TimeLimit"/> or were cancelled. Ordinary HTML stops sooner than that. So this limit is
    /// passed only where hostile HTML keeps the processors busy, and a call later can go through.
    /// </remarks>
    public int LeftBehindLimit { get; init; } = 16;

    /// <summary>How many pages the HTML may make. 1000 by default.</summary>
    public int PageLimit { get; init; } = 1000;

    /// <summary>
    /// How many pixels one image may have, by the size its header gives. 50 million by default. A
    /// pixel takes 4 bytes, and several times that for a moment while it is decoded.
    /// </summary>
    public long ImagePixelLimit { get; init; } = 50_000_000;

    /// <summary>
    /// How many pixels the images of one call may have together, with the pictures its effects are
    /// drawn as. 100 million by default, which is also 46 whole A4 pages of effects at the default
    /// <see cref="EffectResolution"/>.
    /// </summary>
    /// <remarks>
    /// An image used twice counts once, and each time it is drawn counts as 256 pixels more. So does
    /// each tile of a background that repeats up to 64 times. One that repeats more often is drawn as
    /// a pattern. It counts as 1536 pixels, one for each 16 square points it covers, and one for each
    /// 4 tiles: 255,000 pixels for an A4 page filled with a background of one CSS pixel.
    /// </remarks>
    public long TotalImagePixelLimit { get; init; } = 100_000_000;
}
