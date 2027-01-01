using AwesomeAssertions;

namespace PdfPinata.Html.Tests.Support;

internal static class ColourAssertions
{
    /// <summary>
    /// A reader rounds a colour it mixes, and no two round alike. Eight levels of 255 is more than any
    /// of them is out by, and less than the eye sees.
    /// </summary>
    private const int Rounding = 8;

    public static void ShouldBeNear(this (byte R, byte G, byte B) colour, (int R, int G, int B) expected, string because)
    {
        var furthest = Math.Max(Math.Abs(colour.R - expected.R), Math.Max(Math.Abs(colour.G - expected.G), Math.Abs(colour.B - expected.B)));
        furthest.Should().BeLessThanOrEqualTo(Rounding, $"{because}, so the colour is {expected} and not {colour}");
    }
}
