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
/// PdfPinata writes text as one text object until something else is written. Ghostscript draws
/// a text object in two ways. Up to its first transparent text it draws each glyph onto the page.
/// From there on it draws the glyphs apart from the page, where a glyph takes the place of a glyph
/// beneath it, and puts them on the page together. The two ways differ by a level of colour at the
/// edge of a glyph, and by whole glyphs where transparent text lies over other text. So a text is
/// written in the way it was drawn in, and text that shares a pixel with other text stays in one
/// text object with it, or out of it.
/// </para>
/// </remarks>
internal sealed class PdfContent(XGraphics graphics, bool keepsText) : IDisposable
{
    /// <summary>
    /// How far round its ink a drawing counts as being, in points. Two drawings that are closer than
    /// a pixel can both colour that pixel, and then the order still shows. Twice this is a pixel at 72
    /// pixels per inch.
    /// </summary>
    private const double Reach = 0.5;

    /// <summary>A box for ink that cannot be bounded. It lies under everything.</summary>
    private static readonly Rect Everywhere = Rect.FromLTRB(-1e9, -1e9, 1e9, 1e9);

    private readonly List<Kept> _kept = [];
    private Pushed? _pushed;

    /// <summary>The number of the text object that PdfPinata would write text in, were the text written now.</summary>
    private int _textObject;

    /// <summary>The piece with the last transparent text of the text object that text is now drawn in, or null where it has none.</summary>
    private (int TextObject, Kept Piece)? _transparent;

    private int _keeps;

    /// <summary>Whether the text that was kept last is made bold.</summary>
    private bool _keepsBold;

    /// <summary>Whether the state is saved for text that is made bold.</summary>
    private bool _isSavedForBold;

    /// <summary>The piece that was written last, or null where a state was set or put back after it.</summary>
    private Kept? _written;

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
            shown = Shared(outer, Rect.Inflate(Through(toSurface, within), Reach, Reach));
        _pushed = new Pushed(_pushed, set, toSurface, shown);
        (_textObject, _written) = (_textObject + 1, null);
        PageFor(madeBold: false).Save();
        set(graphics);
    }

    public void Pop()
    {
        (_textObject, _written) = (_textObject + 1, null);
        PageFor(madeBold: false).Restore();
        _pushed = _pushed!.Outer;
    }

    /// <summary>Draws now. The kept text that lies under the drawing is written first.</summary>
    /// <param name="bounds">What the drawing can colour, in the units the engine draws in.</param>
    /// <param name="draw">Draws it.</param>
    public void Draw(Rect bounds, Action<XGraphics> draw)
    {
        _textObject++;
        if (OnSurface(bounds) is { } box)
        {
            Inked = Rect.Union(Inked ?? box, box);
            if (Under(box) is { } last)
                WriteUpTo(last);
        }
        draw(PageFor(madeBold: false));
    }

    /// <summary>Keeps text, to write it where it reads. A tile keeps nothing, and draws now.</summary>
    /// <param name="place">
    /// Where the text reads among the text of the page. Text with the same place stays in the order it
    /// was drawn in, and text drawn over kept text does not read before it.
    /// </param>
    /// <param name="bounds">What the text can colour, in the units the engine draws in.</param>
    /// <param name="isOpaque">False for text that is partly or fully transparent.</param>
    /// <param name="isMadeBold">
    /// True for text of a font with no bold face, which PdfPinata makes bold with a line round each glyph.
    /// </param>
    /// <param name="draw">Draws it, now or when the text is written.</param>
    public void KeepText(int place, Rect bounds, bool isOpaque, bool isMadeBold, Action<XGraphics> draw) =>
        Keep(place, bounds, draw, _textObject, isOpaque, isMadeBold);

    /// <summary>Keeps a picture that has text in it, as <see cref="KeepText"/> keeps text.</summary>
    public void KeepPicture(int place, Rect bounds, Action<XGraphics> draw) => Keep(place, bounds, draw, textObject: null, isOpaque: true, isMadeBold: false);

    private void Keep(int place, Rect bounds, Action<XGraphics> draw, int? textObject, bool isOpaque, bool isMadeBold)
    {
        if (!keepsText)
        {
            Inked = OnSurface(bounds) is { } box ? Rect.Union(Inked ?? box, box) : Inked;
            draw(PageFor(isMadeBold));
            return;
        }
        // The text of a picture is in no text object of the page, and a line of bold text ends one. See PageFor.
        if (textObject is null)
            _textObject++;
        else if (isMadeBold != _keepsBold)
            textObject = ++_textObject;
        _keepsBold = isMadeBold;
        var kept = new Kept(_pushed, textObject, isOpaque, isMadeBold, OnSurface(bounds), (_keeps++, draw));
        if (kept.Box is { } inked)
            Inked = Rect.Union(Inked ?? inked, inked);
        // Ghostscript draws opaque text that comes after transparent text of its text object apart from the page.
        var drawnApartWith = isOpaque && _transparent is var (of, leader) && of == textObject ? leader : null;
        var beneath = _kept.FindAll(before => before == drawnApartWith || before.Overlaps(kept));
        foreach (var before in beneath)
            place = Math.Max(place, before.Place);
        var piece = textObject is { } own ? Joined(beneath, own) ?? LineAt(own, place) : null;
        if (piece is null)
            _kept.Add(piece = kept);
        else
            piece.Join(kept);
        piece.Place = place;
        if (textObject is { } drawnIn && (!isOpaque || drawnApartWith is not null))
            _transparent = (drawnIn, piece);
    }

    /// <summary>Joins the pieces of a text object into the first of them. Gives that piece, or null where there is none.</summary>
    private Kept? Joined(List<Kept> pieces, int textObject)
    {
        Kept? first = null;
        foreach (var piece in pieces)
        {
            if (piece.TextObject != textObject)
                continue;
            if (first is null)
            {
                first = piece;
                continue;
            }
            first.Join(piece);
            _kept.Remove(piece);
        }
        return first;
    }

    /// <summary>The piece that was kept last, where text of a text object and a place goes on the line it holds.</summary>
    private Kept? LineAt(int textObject, int place) =>
        _kept is [.., var last] && last.TextObject == textObject && last.Place == place ? last : null;

    /// <summary>Writes the text that is still kept.</summary>
    public void Finish() => WriteUpTo(int.MaxValue);

    public void Dispose() => PageFor(madeBold: false).Dispose();

    /// <summary>The last place of the kept text that lies under a box.</summary>
    private int? Under(Rect box)
    {
        int? last = null;
        foreach (var kept in _kept)
            if (kept.Place >= (last ?? int.MinValue) && kept.Box is { } inked && inked.IntersectsWith(box))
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
            else if (_written is { TextObject: { } open } && kept.TextObject is { } next && (open != next || !_written.IsOpaque))
            {
                // PdfPinata ends a text object where the state is saved. Ghostscript would draw text that is
                // written on after transparent text apart from the page, and it was not drawn so.
                graphics.Save();
                graphics.Restore();
            }
            foreach (var (_, draw) in kept.Draws)
                draw(PageFor(kept.IsMadeBold));
            _written = kept;
        }
        _kept.RemoveAll(kept => kept.Place <= place);
        if (set != _pushed)
            Change(set, _pushed);
    }

    /// <summary>
    /// The page to write on, in a state of its own for text that is made bold. PdfPinata leaves the line round the glyphs set. A
    /// form that is drawn in that state has the line round its own text, which PdfPinata takes to be plain.
    /// </summary>
    private XGraphics PageFor(bool madeBold)
    {
        if (madeBold && !_isSavedForBold)
            graphics.Save();
        else if (!madeBold && _isSavedForBold)
            graphics.Restore();
        _isSavedForBold = madeBold;
        return graphics;
    }

    private void Change(Pushed? from, Pushed? to)
    {
        PageFor(madeBold: false);
        var shared = to;
        while (shared is not null && !IsIn(shared, from))
            shared = shared.Outer;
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
        _written = null;
    }

    private static bool IsIn(Pushed pushed, Pushed? innermost)
    {
        while (innermost is not null && innermost.Depth > pushed.Depth)
            innermost = innermost.Outer;
        return innermost == pushed;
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

    /// <summary>A piece of kept text: text of one text object that is written together, in the order it was drawn in.</summary>
    private sealed class Kept(Pushed? pushed, int? textObject, bool isOpaque, bool isMadeBold, Rect? box, (int Order, Action<XGraphics> Draw) draw)
    {
        public Pushed? Pushed => pushed;

        /// <summary>The number of the text object that PdfPinata would have written the text in, or null for a picture.</summary>
        public int? TextObject => textObject;

        public bool IsOpaque { get; private set; } = isOpaque;

        public bool IsMadeBold => isMadeBold;

        /// <summary>The box of its ink, or null where the clips let none of it show.</summary>
        public Rect? Box { get; private set; } = box;

        public List<(int Order, Action<XGraphics> Draw)> Draws { get; } = [draw];

        public int Place { get; set; }

        public bool Overlaps(Kept other) => Box is { } one && other.Box is { } two && one.IntersectsWith(two);

        public void Join(Kept other)
        {
            Box = other.Box is { } added && Box is { } sofar ? Rect.Union(sofar, added) : other.Box ?? Box;
            IsOpaque &= other.IsOpaque;
            var isInOrder = Draws[^1].Order < other.Draws[0].Order;
            Draws.AddRange(other.Draws);
            if (!isInOrder)
                Draws.Sort((one, next) => one.Order.CompareTo(next.Order));
        }
    }
}
