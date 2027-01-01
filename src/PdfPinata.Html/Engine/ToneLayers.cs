using System.Numerics;
using PdfPinata.Drawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <summary>
/// The layers of plain colour that, painted one over another in their blend modes, change the colours
/// under them as a colour filter does: <c>brightness()</c>, <c>contrast()</c> and <c>invert()</c>,
/// which take each of red, green and blue to a multiple of itself plus a constant, held to 0 to 1.
/// </summary>
internal static class ToneLayers
{
    /// <summary>
    /// The order the layers are painted in, each with the value that leaves a channel as it was. A
    /// blend mode works on each channel by itself, so one layer holds a different value for each.
    /// </summary>
    private static readonly (XBlendMode Mode, double Unchanged)[] Order =
    [
        (XBlendMode.Difference, 0), (XBlendMode.ColorDodge, 0), (XBlendMode.ColorBurn, 1), (XBlendMode.Multiply, 1), (XBlendMode.Screen, 0),
    ];

    /// <summary>
    /// Nothing for a matrix the layers cannot follow: one that mixes channels or changes the alpha.
    /// The engine paints those as pixels and does not ask for them here.
    /// </summary>
    public static IEnumerable<(XBlendMode Mode, XColor Colour)> For(ColorMatrix matrix)
    {
        var (linear, offset) = (matrix.Linear, matrix.Offset);
        var keepsAlpha = new Vector4(linear.M14, linear.M24, linear.M34, linear.M44) == Vector4.UnitW && offset.W == 0;
        if (!matrix.IsChannelIndependent || !keepsAlpha)
            yield break;

        double[][] channels = [Of(linear.M11, offset.X), Of(linear.M22, offset.Y), Of(linear.M33, offset.Z)];
        for (var layer = 0; layer < Order.Length; layer++)
        {
            var (mode, unchanged) = Order[layer];
            if (channels.Any(channel => Math.Abs(channel[layer] - unchanged) > 1e-6))
                yield return (mode, XColor.FromArgb(Level(channels[0][layer]), Level(channels[1][layer]), Level(channels[2][layer])));
        }

        static int Level(double value) => (int)Math.Round(Math.Clamp(value, 0, 1) * 255);
    }

    /// <summary>
    /// The value of each layer, in <see cref="Order"/>, that takes a channel from v to
    /// <paramref name="scale"/> × v + <paramref name="offset"/>.
    /// <list type="bullet">
    /// <item>Difference with 1 turns v into 1 − v, for a scale below 0.</item>
    /// <item>Colour dodge with 1 − 1/k multiplies by k, and stops at 1.</item>
    /// <item>Colour burn with 1/m multiplies the distance from 1 by m, and stops at 0.</item>
    /// <item>Multiply with s multiplies by s.</item>
    /// <item>Screen with t multiplies the distance from 1 by 1 − t.</item>
    /// </list>
    /// </summary>
    private static double[] Of(double scale, double offset)
    {
        var difference = 0.0;
        if (scale < 0)
            (difference, scale, offset) = (1, -scale, scale + offset);

        var white = scale + offset;
        if (offset >= 1)
            return [difference, 0, 1, 1, 1];
        if (white <= 0)
            return [difference, 0, 1, 0, 0];
        return (offset >= 0, white <= 1) switch
        {
            (true, true) => [difference, 0, 1, scale / (1 - offset), offset],
            (true, false) => [difference, 1 - (1 - offset) / scale, 1, 1, offset],
            (false, true) => [difference, 0, white / scale, white, 0],
            (false, false) => [difference, 1 - (1 - offset) / scale, 1 / (1 - offset), 1, 0],
        };
    }
}
