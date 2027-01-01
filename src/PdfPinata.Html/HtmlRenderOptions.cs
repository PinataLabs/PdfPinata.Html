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
}
