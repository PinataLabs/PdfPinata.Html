using PdfPinata.Drawing;

namespace PdfPinata.Html;

/// <summary>
/// The space between the edge of a page and its content, used where the HTML gives no margin in an
/// <c>@page</c> rule.
/// </summary>
/// <param name="Top">The margin above the content.</param>
/// <param name="Right">The margin to the right of the content.</param>
/// <param name="Bottom">The margin below the content.</param>
/// <param name="Left">The margin to the left of the content.</param>
public readonly record struct HtmlPageMargins(XUnit Top, XUnit Right, XUnit Bottom, XUnit Left)
{
    /// <summary>Makes the same margin on all four sides.</summary>
    /// <param name="all">The margin on each side.</param>
    public HtmlPageMargins(XUnit all) : this(all, all, all, all)
    {
    }
}
