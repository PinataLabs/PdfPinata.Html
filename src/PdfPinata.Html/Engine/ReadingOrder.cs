using PeachBrackets.Text;

namespace PdfPinata.Html.Engine;

/// <summary>
/// Where the text of one page comes in the order of the HTML. The engine gives the lines of a page
/// in that order, each with the box it is laid out in, and a word is found by where it is drawn.
/// </summary>
internal sealed class ReadingOrder
{
    /// <summary>Before the first line of the page.</summary>
    public const int First = -1;

    /// <summary>After the last line of the page: where a footnote reads, and a page header or footer.</summary>
    public const int Last = int.MaxValue;

    // A word is drawn where its line is, but for the rounding of its place.
    private const double Rounding = 0.5;

    private readonly IReadOnlyList<TextRun> _lines;
    private readonly int[] _fromTheTop;
    private readonly double[] _tops;
    private readonly double _tallest;
    private readonly double _bottom = double.MinValue;

    private ReadingOrder(IReadOnlyList<TextRun> lines)
    {
        _lines = lines;
        _fromTheTop = Enumerable.Range(0, lines.Count).OrderBy(line => lines[line].Bounds.Top).ToArray();
        _tops = Array.ConvertAll(_fromTheTop, line => lines[line].Bounds.Top);
        foreach (var line in lines)
            (_tallest, _bottom) = (Math.Max(_tallest, line.Bounds.Height), Math.Max(_bottom, line.Bounds.Bottom));
    }

    /// <summary>The order of each page, from the lines of a document, which come page by page.</summary>
    public static IReadOnlyList<ReadingOrder> OfPages(IReadOnlyList<TextRun> lines, int pages)
    {
        var ofPages = new ReadingOrder[pages];
        var from = 0;
        for (var page = 0; page < pages; page++)
        {
            var to = from;
            while (to < lines.Count && lines[to].PageIndex == page)
                to++;
            ofPages[page] = new ReadingOrder([.. lines.Skip(from).Take(to - from)]);
            from = to;
        }
        return ofPages;
    }

    /// <summary>The place of the line that has a point on the page, or null where no line has it.</summary>
    /// <param name="x">The middle of a word.</param>
    /// <param name="baseline">The baseline of the word. Of two lines that have the point, the one whose baseline is nearer is taken.</param>
    /// <param name="word">
    /// A word that the line has to have in its text. A word that reads from the right is drawn turned
    /// round, and not as its line has it, so it is of any line that has the point.
    /// </param>
    public int? PlaceOf(double x, double baseline, string word)
    {
        var isTurned = word.AsSpan().ContainsAnyInRange('\u0590', '\u08FF') || word.AsSpan().ContainsAnyInRange('\uFB1D', '\uFEFC') || word.Contains('\uD802')
            || word.Contains('\uD803') || word.Contains('\uD83A') || word.Contains('\uD83B');
        int? place = null;
        var nearest = double.MaxValue;
        var (below, end) = (0, _tops.Length);
        while (below < end)
        {
            var middle = (below + end) / 2;
            (below, end) = _tops[middle] <= baseline ? (middle + 1, end) : (below, middle);
        }
        for (var i = below - 1; i >= 0 && _tops[i] >= baseline - _tallest; i--)
        {
            var line = _lines[_fromTheTop[i]];
            var away = Math.Abs(line.Baseline - baseline);
            if (away < nearest && baseline <= line.Bounds.Bottom && x >= line.Bounds.Left - Rounding && x <= line.Bounds.Right + Rounding
                && (isTurned || line.IsRtl || line.Text.Contains(word, StringComparison.Ordinal)))
                (place, nearest) = (_fromTheTop[i], away);
        }
        return place;
    }

    /// <summary>Whether a baseline is below every line of the page, as the text of a footnote is.</summary>
    public bool IsBelowAll(double baseline) => baseline > _bottom;
}
