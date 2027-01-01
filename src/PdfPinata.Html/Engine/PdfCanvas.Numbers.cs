using System.Numerics;
using PdfPinata.Drawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <content>
/// The numbers of the engine as PdfPinata takes them. The engine passes on what the CSS or an SVG
/// works out to, and that can be infinite or no number at all. PdfPinata refuses those, because a
/// PDF cannot hold them, and the whole call would fail. So every number goes through here.
/// </content>
internal sealed partial class PdfCanvas
{
    // Far outside any page, and small enough that what is worked out from a few of them can still be written.
    private const double Largest = 1e9;

    /// <summary>The number as CSS has it: what is not a number is 0, and what is infinite is the largest there is.</summary>
    private static double Number(double value) => double.IsNaN(value) ? 0 : Math.Clamp(value, -Largest, Largest);

    /// <summary>
    /// Whether anything drawn with a transform could be seen. What is scaled to nothing, or as far as
    /// transforms in transforms can take it, cannot, and PdfPinata refuses such a transform.
    /// </summary>
    private static bool CanBeSeen(XMatrix matrix)
    {
        const double largestProduct = 1e18, smallestArea = 1e-12;
        return matrix.GetElements().Sum(Math.Abs) < largestProduct && Math.Abs(matrix.Determinant) > smallestArea;
    }

    public static XPoint ToXPoint(PaintPoint point) => ToXPoint(point.X, point.Y);

    private static XPoint ToXPoint(double x, double y) => new(Number(x), Number(y));

    private static XRect ToXRect(Rect rect) => ToXRect(rect.X, rect.Y, rect.Width, rect.Height);

    private static XRect ToXRect(double x, double y, double width, double height) =>
        new(Number(x), Number(y), Math.Max(Number(width), 0), Math.Max(Number(height), 0));

    private static XMatrix ToXMatrix(Matrix3x2 matrix) =>
        new(Number(matrix.M11), Number(matrix.M12), Number(matrix.M21), Number(matrix.M22), Number(matrix.M31), Number(matrix.M32));
}
