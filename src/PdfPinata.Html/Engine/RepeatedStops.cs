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
        // A conic gradient of CSS that repeats always has one, and nothing else says that a conic gradient repeats.
        var start = AfterAnEarlyEnd(stops);
        if (start < 0)
            return endsAreStops ? From(stops, 0, null) : null;

        // Stops at an end of the line can have been moved there, so they are not compared.
        var cut = endsAreStops
            ? (Start: stops[0].Position, End: 1)
            : (Start: stops[0].Position == stops[1].Position ? stops[0].Position : Math.BitDecrement(stops[0].Position), End: Math.BitIncrement(stops[^1].Position));
        var inside = Array.FindIndex(stops, stop => stop.Position > cut.Start);
        return (stops[start].Position > cut.Start ? From(stops, start, cut) : null)
            ?? (inside >= 0 ? From(stops, inside, cut) : null) ?? (inside == 2 ? From(stops, 1, cut) : null);
    }

    /// <summary>
    /// Where the turn of a repeating conic gradient starts, which the stops do not always say. The turn
    /// has no stop between its start and the first of them. CSS starts it at the top, unless the
    /// gradient says otherwise.
    /// </summary>
    public static double StartOfTurn(IReadOnlyList<GradientStop> all, IReadOnlyList<GradientStop> repeat)
    {
        var (stops, count, length) = (all.ToArray(), repeat.Count - 1, repeat[^1].Position - repeat[0].Position);
        var first = stops[0].Position;
        if (StartsWithTheLine(stops, count))
            return first;
        var earliest = Math.Max(stops[count - 1].Position - length, stops[^1].Position - Math.Tau);
        var latest = Math.Min(first, stops[^count].Position + length - Math.Tau);
        return earliest <= 0 && latest >= 0 ? 0 : latest;
    }

    /// <summary>The first stop that has one the length of an early end before it, or -1.</summary>
    private static int AfterAnEarlyEnd(GradientStop[] stops)
    {
        var before = 0;
        for (var i = 0; i < stops.Length; i++)
        {
            while (stops[i].Position - stops[before].Position > EarlyEnd + Rounding)
                before++;
            if (stops[i].Position - stops[before].Position >= EarlyEnd - Rounding)
                return i;
        }
        return -1;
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
            {
                // Down a long element, other stops can lie between an early end and where it belongs.
                var early = Array.FindIndex(repeat, 0, i, stop => Same(repeat[i].Position - stop.Position, EarlyEnd));
                if (early < 0)
                    continue;
                var end = repeat[early] with { Position = repeat[i].Position };
                Array.Copy(repeat, early + 1, repeat, early, i - 1 - early);
                repeat[i - 1] = end;
            }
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
