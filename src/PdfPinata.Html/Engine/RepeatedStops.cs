using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <summary>
/// The engine writes a repeating gradient out as copies of its stops, one after another, and does
/// not say how long one is. This finds one repeat among them.
/// </summary>
internal static class RepeatedStops
{
    /// <summary>
    /// The engine puts the last stop of each copy of a CSS gradient this much early, to keep it
    /// before the next copy. A document's own stops are not exactly this far apart, because the
    /// engine reads their numbers with seven digits.
    /// </summary>
    private const double EarlyEnd = 0.0001;

    private const double Rounding = 1e-12;

    /// <summary>The longest repeat to look for and the longest list to look in, so that a list with no repeat does not take long.</summary>
    private const int MostStopsOfARepeat = 1000, MostStops = 100_000;

    /// <summary>
    /// The stops of one repeat, from any stop to where the same one comes again, or null where the
    /// list does not show that. The copies of a CSS gradient are cut off at the ends of its line, so
    /// a list can hold less than two. The copies of an SVG gradient are all whole.
    /// </summary>
    /// <param name="stops">All the stops.</param>
    /// <param name="endsAreStops">
    /// Whether the engine puts a stop at each end of the line, as it does for all but a conic gradient.
    /// </param>
    public static IReadOnlyList<GradientStop>? One(IReadOnlyList<GradientStop> stops, bool endsAreStops = true)
    {
        if (stops.Count is < 2 or > MostStops)
            return null;
        return One(stops.ToArray(), endsAreStops);
    }

    private static IReadOnlyList<GradientStop>? One(GradientStop[] stops, bool endsAreStops)
    {
        if (!HasAnEarlyEnd(stops))
            return From(stops, 0, null);

        // Stops at an end of the line can have been moved there, so they are not compared.
        var cut = endsAreStops
            ? (Start: stops[0].Position, End: 1)
            : (Start: stops[0].Position == stops[1].Position ? stops[0].Position : Math.BitDecrement(stops[0].Position), End: Math.BitIncrement(stops[^1].Position));
        var inside = Array.FindIndex(stops, stop => stop.Position > cut.Start);
        return (inside >= 0 ? From(stops, inside, cut) : null) ?? (inside == 2 ? From(stops, 1, cut) : null);
    }

    private static bool HasAnEarlyEnd(GradientStop[] stops)
    {
        var before = 0;
        foreach (var stop in stops)
        {
            while (stop.Position - stops[before].Position > EarlyEnd + Rounding)
                before++;
            if (stop.Position - stops[before].Position >= EarlyEnd - Rounding)
                return true;
        }
        return false;
    }

    private static IReadOnlyList<GradientStop>? From(GradientStop[] stops, int start, (double Start, double End)? cut)
    {
        for (var next = start + 1; next < stops.Length && next <= start + MostStopsOfARepeat; next++)
        {
            if (stops[next].PaintColor != stops[start].PaintColor || !(stops[next].Position > stops[start].Position)
                || stops[next].Position >= cut?.End || !Repeats(stops, next - start, stops[next].Position - stops[start].Position, cut))
                continue;

            var (repeat, length) = (stops[start..(next + 1)], stops[next].Position - stops[start].Position);
            for (var i = 1; i < repeat.Length; i++)
                if (Same(repeat[i].Position - repeat[i - 1].Position, EarlyEnd))
                    repeat[i - 1] = repeat[i - 1] with { Position = repeat[i].Position };
            // The first stop comes again at the end, so the two move together.
            repeat[^1] = repeat[^1] with { Position = repeat[0].Position + length };
            return repeat;
        }
        return null;
    }

    /// <summary>Whether each stop comes again so many stops and so far on, and came before, but for those that a cut took away or moved to the end of the line.</summary>
    private static bool Repeats(GradientStop[] stops, int count, double length, (double Start, double End)? cut)
    {
        var whole = stops[^1].Position - stops[0].Position;
        if (cut is null && !Same(Math.Round(whole / length) * length, whole))
            return false;
        // The end of one copy and the start of the next come again together, so one stop that does is chance.
        var matches = StartsWithTheLine(stops, count) ? 2 : 0;
        for (var i = 0; i < stops.Length; i++)
        {
            var position = stops[i].Position;
            var (comesAgain, cameBefore) = cut is var (start, end)
                ? (position > start && position + length <= end + Rounding, position < end - Rounding && position - length > start + Rounding)
                : (i + count < stops.Length, false);
            if ((comesAgain && !Match(i, i + count)) || (cameBefore && !Match(i - count, i)))
                return false;
            matches += comesAgain ? 1 : 0;
        }
        return cut is null || matches > 1;

        bool Match(int one, int other) => one >= 0 && other < stops.Length
            && stops[one].PaintColor == stops[other].PaintColor && Same(stops[other].Position - stops[one].Position, length);
    }

    /// <summary>A copy that starts where the line does has the end of the copy before it at the same place, and not early.</summary>
    private static bool StartsWithTheLine(GradientStop[] stops, int count) => count + 1 < stops.Length && stops[1].Position == stops[0].Position
        && stops[0].PaintColor == stops[count].PaintColor && stops[1].PaintColor == stops[count + 1].PaintColor
        && Same(stops[count + 1].Position - stops[count].Position, EarlyEnd);

    private static bool Same(double one, double other) => Math.Abs(one - other) <= Rounding;
}
