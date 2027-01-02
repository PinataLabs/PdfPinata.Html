using System.Numerics;
using PdfPinata.Drawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <summary>
/// What is drawn on a page or a tile. A shape or a picture is written when the engine draws it. On a
/// page, text is kept and written later, in the order it reads. The engine paints a table before
/// the text around it, and a reader takes text in the order it is written.
/// </summary>
/// <remarks>
/// <para>
/// Two drawings may change places only where they share no pixel. So each kept text has the box its
/// ink lies in. Before something is drawn over that box, the text is written, with all the text
/// that reads before it. Text that is drawn over kept text is written after it. The page then looks
/// as it did, and only the text that cannot be written in its place reads out of order.
/// </para>
/// <para>
/// PdfPinata writes text as one text object until something else is written. In a PDF, a glyph takes
/// the place of a glyph beneath it in the same text object (the "text knockout" of ISO 32000). So
/// clear text would erase its own shadow. Ghostscript 10.08 was seen to do so, and PDFium not. Text that
/// is not opaque is therefore written in a text object of its own.
/// </para>
/// </remarks>
internal sealed class PdfContent(XGraphics graphics, bool keepsText) : IDisposable
{
    /// <summary>A pixel at 72 pixels per inch, in points.</summary>
    private const double Pixel = 1;

    /// <summary>
    /// How far round its ink a drawing counts as being. Two drawings that are closer than a pixel can both colour that pixel,
    /// and then the order still shows.
    /// </summary>
    private const double Reach = Pixel / 2;

    /// <summary>A box for ink that cannot be bounded. It lies under everything.</summary>
    private static readonly Rect Everywhere = Rect.FromLTRB(-1e9, -1e9, 1e9, 1e9);

    private readonly List<Kept> _kept = [];
    private Pushed? _pushed;

    /// <summary>Whether the state is saved for text that leaves it changed.</summary>
    private bool _isSavedForText;

    /// <summary>The kept text that the next text can join, or null where something else came after it.</summary>
    private Kept? _last;

    /// <summary>Whether the text written last is opaque, or null where its text object has ended.</summary>
    private bool? _open;

    /// <summary>The box of all that was drawn, on the page or the tile, or null where nothing that shows was.</summary>
    public Rect? Inked { get; private set; }

    /// <summary>Sets a clip, a transform or a blend mode for what is drawn until <see cref="Pop"/>.</summary>
    /// <param name="set">Sets it. Called again for each kept text that was drawn under it.</param>
    /// <param name="moved">The transform that <paramref name="set"/> sets, where it sets one.</param>
    /// <param name="clip">A rectangle that holds the clip that <paramref name="set"/> sets, where it sets one, under the transform it sets.</param>
    public void Push(Action<XGraphics> set, Matrix3x2? moved = null, Rect? clip = null)
    {
        var toSurface = (moved ?? Matrix3x2.Identity) * (_pushed?.ToSurface ?? Matrix3x2.Identity);
        var shown = _pushed is null ? Everywhere : _pushed.Shown;
        // A reader can colour the whole of a pixel that a clip cuts.
        if (clip is { } within && shown is { } outer)
            shown = Shared(outer, Rect.Inflate(Through(toSurface, within), Pixel, Pixel));
        _pushed = new Pushed(_pushed, set, toSurface, shown);
        PageFor(leavesState: false).Save();
        EndText();
        set(graphics);
    }

    public void Pop()
    {
        PageFor(leavesState: false).Restore();
        EndText();
        _pushed = _pushed!.Outer;
    }

    /// <summary>Draws now. The kept text that lies under the drawing is written first.</summary>
    /// <param name="bounds">What the drawing can colour, in the units the engine draws in.</param>
    /// <param name="draw">Draws it.</param>
    public void Draw(Rect bounds, Action<XGraphics> draw)
    {
        if (OnSurface(bounds) is { } box)
        {
            Inked = Rect.Union(Inked ?? box, box);
            if (Under(box) is { } last)
                WriteUpTo(last);
        }
        draw(PageFor(leavesState: false));
        EndText();
    }

    /// <summary>Keeps text, to write it where it reads. A tile keeps nothing, and draws now.</summary>
    /// <param name="place">
    /// Where the text reads among the text of the page. Text with the same place stays in the order it
    /// was drawn in, and text drawn over kept text does not read before it.
    /// </param>
    /// <param name="bounds">What the text can colour, in the units the engine draws in.</param>
    /// <param name="opacity">How opaque the text is, from 0 to 1.</param>
    /// <param name="leavesState">
    /// True for text that PdfPinata makes bold with a line round each glyph, for a font with no bold face, and for text with a
    /// space between its letters. Both stay set in the page after the text.
    /// </param>
    /// <param name="draw">Draws it, now or when the text is written.</param>
    public void KeepText(int place, Rect bounds, double opacity, bool leavesState, Action<XGraphics> draw) =>
        Keep(place, bounds, draw, opacity, leavesState);

    /// <summary>Keeps a picture that has text in it, as <see cref="KeepText"/> keeps text.</summary>
    public void KeepPicture(int place, Rect bounds, Action<XGraphics> draw) => Keep(place, bounds, draw, opacity: null, leavesState: false);

    private void Keep(int place, Rect bounds, Action<XGraphics> draw, double? opacity, bool leavesState)
    {
        var box = OnSurface(bounds);
        if (box is { } inked)
            Inked = Rect.Union(Inked ?? inked, inked);
        if (!keepsText)
        {
            Write(draw, IsOpaque(opacity), leavesState);
            return;
        }
        if (box is { } own)
            foreach (var before in _kept)
                if (before.Place > place && before.Box is { } beneath && beneath.IntersectsWith(own))
                    place = before.Place;
        if (_last is null || _last.Place != place || _last.LeavesState != leavesState)
            _kept.Add(_last = new Kept(_pushed, place, leavesState));
        _last.Add(box, opacity, draw);
    }

    private void EndText()
    {
        _last = null;
        _open = null;
    }

    /// <summary>Writes the text that is still kept.</summary>
    public void Finish() => WriteUpTo(int.MaxValue);

    public void Dispose() => PageFor(leavesState: false).Dispose();

    /// <summary>The last place of the kept text that lies under a box.</summary>
    private int? Under(Rect box)
    {
        int? last = null;
        foreach (var kept in _kept)
            if (kept.Place >= (last ?? int.MinValue) && kept.Colours is { } inked && inked.IntersectsWith(box))
                last = kept.Place;
        return last;
    }

    private void WriteUpTo(int place)
    {
        var set = _pushed;
        // The sort keeps text of one place in the order it was drawn in.
        foreach (var kept in _kept.Where(kept => kept.Place <= place).OrderBy(kept => kept.Place).ToArray())
        {
            if (set != kept.Pushed)
            {
                Change(set, kept.Pushed);
                set = kept.Pushed;
            }
            foreach (var (isOpaque, draw) in kept.Draws)
                Write(draw, isOpaque, kept.LeavesState);
        }
        _kept.RemoveAll(kept => kept.Place <= place);
        _last = null;
        if (set != _pushed)
            Change(set, _pushed);
    }

    /// <summary>Whether text of an opacity is opaque, or null for a picture, which has none.</summary>
    private static bool? IsOpaque(double? opacity) => opacity is { } own ? own >= 1 : null;

    /// <summary>Writes text or a picture, and ends the text object before it where either text is clear.</summary>
    private void Write(Action<XGraphics> draw, bool? isOpaque, bool leavesState)
    {
        // PdfPinata ends a text object where the state is saved or restored.
        if (_open is { } open && isOpaque is { } next && !(open && next))
        {
            PageFor(!_isSavedForText);
            PageFor(!_isSavedForText);
        }
        draw(PageFor(leavesState));
        _open = isOpaque;
    }

    /// <summary>
    /// The page to write on, in a state of its own for text that leaves the state changed. A form that is drawn in that state has
    /// the line round its own text, or the space between its letters, and PdfPinata takes that text to be plain.
    /// </summary>
    private XGraphics PageFor(bool leavesState)
    {
        if (leavesState != _isSavedForText)
            _open = null;
        if (leavesState && !_isSavedForText)
            graphics.Save();
        else if (!leavesState && _isSavedForText)
            graphics.Restore();
        _isSavedForText = leavesState;
        return graphics;
    }

    private void Change(Pushed? from, Pushed? to)
    {
        PageFor(leavesState: false);
        var (shared, other) = (to, from);
        while (shared != other)
            (shared, other) = (shared?.Depth ?? 0) >= (other?.Depth ?? 0) ? (shared!.Outer, other) : (shared, other!.Outer);
        for (var taken = from; taken != shared; taken = taken!.Outer)
            graphics.Restore();
        var wanted = new Stack<Pushed>();
        for (var next = to; next != shared; next = next!.Outer)
            wanted.Push(next!);
        foreach (var next in wanted)
        {
            graphics.Save();
            next.Set(graphics);
        }
        _open = null;
    }

    /// <summary>
    /// The box on the page or the tile of what is drawn within a rectangle, or null where the clips let
    /// none of it show. It reaches a little past the ink, for the pixels at the edge.
    /// </summary>
    private Rect? OnSurface(Rect bounds)
    {
        var box = Through(_pushed?.ToSurface ?? Matrix3x2.Identity, bounds);
        var shown = _pushed is null ? box : _pushed.Shown is { } within ? Shared(box, within) : null;
        return shown is { } seen ? Rect.Inflate(seen, Reach, Reach) : null;
    }

    private static Rect? Shared(Rect one, Rect other)
    {
        var (left, top) = (Math.Max(one.Left, other.Left), Math.Max(one.Top, other.Top));
        var (right, bottom) = (Math.Min(one.Right, other.Right), Math.Min(one.Bottom, other.Bottom));
        return right < left || bottom < top ? null : Rect.FromLTRB(left, top, right, bottom);
    }

    private static Rect Through(Matrix3x2 to, Rect bounds)
    {
        ReadOnlySpan<Vector2> corners =
        [
            Vector2.Transform(new Vector2((float)bounds.Left, (float)bounds.Top), to),
            Vector2.Transform(new Vector2((float)bounds.Right, (float)bounds.Top), to),
            Vector2.Transform(new Vector2((float)bounds.Left, (float)bounds.Bottom), to),
            Vector2.Transform(new Vector2((float)bounds.Right, (float)bounds.Bottom), to),
        ];
        var (left, top, right, bottom) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var corner in corners)
            (left, top, right, bottom) = (Math.Min(left, corner.X), Math.Min(top, corner.Y), Math.Max(right, corner.X), Math.Max(bottom, corner.Y));
        return double.IsFinite(left + top + right + bottom) ? Rect.FromLTRB(left, top, right, bottom) : Everywhere;
    }

    private sealed class Pushed(Pushed? outer, Action<XGraphics> set, Matrix3x2 toSurface, Rect? shown)
    {
        public Pushed? Outer => outer;

        public Action<XGraphics> Set => set;

        public Matrix3x2 ToSurface => toSurface;

        /// <summary>A rectangle on the page or the tile that holds all that the clips let show, or null where they let nothing show.</summary>
        public Rect? Shown => shown;

        public int Depth { get; } = (outer?.Depth ?? 0) + 1;
    }

    /// <summary>Kept text and pictures that are written together, in the order they were drawn in: those of a line, where nothing else comes between.</summary>
    private sealed class Kept(Pushed? pushed, int place, bool leavesState)
    {
        public Pushed? Pushed => pushed;

        public int Place => place;

        public bool LeavesState => leavesState;

        /// <summary>The box of its ink, or null where the clips let none of it show.</summary>
        public Rect? Box { get; private set; }

        /// <summary>The box of the ink that is not fully transparent. What is painted over the rest can be painted before it.</summary>
        public Rect? Colours { get; private set; }

        /// <summary>What draws each, and whether it is opaque text, or null for a picture.</summary>
        public List<(bool? IsOpaque, Action<XGraphics> Draw)> Draws { get; } = [];

        public void Add(Rect? box, double? opacity, Action<XGraphics> draw)
        {
            if (box is { } inked)
            {
                Box = Rect.Union(Box ?? inked, inked);
                if (opacity is not 0)
                    Colours = Rect.Union(Colours ?? inked, inked);
            }
            Draws.Add((IsOpaque(opacity), draw));
        }
    }
}
