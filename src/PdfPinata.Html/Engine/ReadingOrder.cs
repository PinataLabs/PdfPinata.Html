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
    /// <param name="start">Where the word starts from the left.</param>
    /// <param name="width">How wide the word is.</param>
    /// <param name="baseline">The baseline of the word. Of two lines that have the point, the one whose baseline is nearer is taken.</param>
    /// <param name="word">
    /// A word that the line has to have in its text. A word that reads from the right is drawn turned
    /// round, and not as its line has it, so it is of any line that has the point.
    /// </param>
    /// <param name="isMoved">
    /// Whether the word is drawn under a transform. It can then be a word of an SVG drawing or a frame, which are laid out
    /// from zero and have no line, so the line has to have the word at the very place.
    /// </param>
    public int? PlaceOf(double start, double width, double baseline, string word, bool isMoved)
    {
        var x = start + width / 2;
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
            if (away < nearest && baseline <= line.Bounds.Bottom && x >= line.Bounds.Left && x <= line.Bounds.Right
                && (isTurned || line.IsRtl || (isMoved ? HasAt(line, start, word) : line.Text.Contains(word, StringComparison.Ordinal))))
                (place, nearest) = (_fromTheTop[i], away);
        }
        return place;
    }

    private static bool HasAt(TextRun line, double start, string word)
    {
        const double rounding = 0.01;
        for (var at = line.Text.IndexOf(word, StringComparison.Ordinal); at >= 0; at = line.Text.IndexOf(word, at + 1, StringComparison.Ordinal))
            if (Math.Abs(line.CharacterOffsets[at] - start) <= rounding)
                return true;
        return false;
    }

    /// <summary>Whether a baseline is below every line of the page, as the text of a footnote is.</summary>
    public bool IsBelowAll(double baseline) => baseline > _bottom;
}
