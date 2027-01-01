using System.Buffers.Binary;
using System.Text;

namespace PdfPinata.Html.Engine;

/// <summary>
/// A font rewritten to hold what writing text takes: its metrics and one outline for each of its
/// glyphs, all alike. The glyphs of a colour run are painted as shapes and pictures, and its text is
/// written by the numbers of its glyphs in paint that does not show. So any outline serves for that
/// text, and one with an area has to: PDFium gives no text for a glyph with an empty one, and an emoji
/// font has many such.
/// </summary>
internal static class TextOnlyFont
{
    private const int HeaderLength = 12, EntryLength = 16, GlyphLength = 36;

    /// <returns>Whether a font with a single face has a table of outlines.</returns>
    public static bool HasOutlines(byte[] font) => Tables(font).Keys.Any(tag => tag is "glyf" or "CFF " or "CFF2");

    /// <param name="font">A font with a single face.</param>
    /// <param name="boxes">Whether each glyph is a box as wide as its advance, and not empty.</param>
    public static byte[] From(byte[] font, bool boxes)
    {
        var read = Tables(font);
        var glyphs = BinaryPrimitives.ReadUInt16BigEndian(read["maxp"].Span[4..]);
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var tag in (string[])["head", "hhea", "hmtx", "name", "post", "OS/2"])
        {
            if (read.TryGetValue(tag, out var table))
                tables[tag] = table.ToArray();
        }
        // The places in loca are four bytes each. The head read keeps the length of those the font has.
        BinaryPrimitives.WriteInt16BigEndian(tables["head"].AsSpan(50), 1);
        // One subtable of format 4, for Windows and Unicode, whose one segment maps nothing. PdfPinata asks for one.
        tables["cmap"] = [0, 0, 0, 1, 0, 3, 0, 1, 0, 0, 0, 12, 0, 4, 0, 24, 0, 0, 0, 2, 0, 2, 0, 0, 0, 0, 255, 255, 0, 0, 255, 255, 0, 1, 0, 0];

        var maxp = new byte[32];
        BinaryPrimitives.WriteInt32BigEndian(maxp, 0x00010000);
        // Then the number of glyphs, the most points and contours of one, and the zones.
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), glyphs);
        (maxp[7], maxp[9], maxp[15]) = (4, 1, 2);
        tables["maxp"] = maxp;

        var loca = new byte[(glyphs + 1) * 4];
        var glyf = new byte[boxes ? glyphs * GlyphLength : 4];
        if (boxes)
        {
            var (top, bottom) = (BinaryPrimitives.ReadInt16BigEndian(tables["hhea"].AsSpan(4)), BinaryPrimitives.ReadInt16BigEndian(tables["hhea"].AsSpan(6)));
            var widths = BinaryPrimitives.ReadUInt16BigEndian(tables["hhea"].AsSpan(34));
            for (var glyph = 0; glyph < glyphs; glyph++)
            {
                var width = BinaryPrimitives.ReadUInt16BigEndian(tables["hmtx"].AsSpan(Math.Min(glyph, widths - 1) * 4));
                // Each box starts at 0, and PdfPinata writes the metrics of every glyph into the document.
                var bearing = widths * 4 > glyph * 4 ? glyph * 4 + 2 : widths * 4 + (glyph - widths) * 2;
                BinaryPrimitives.WriteInt16BigEndian(tables["hmtx"].AsSpan(bearing), 0);
                // PDFium takes glyphs that lie on one another for one, if their boxes are alike. So a box is as high
                // as the outline of its glyph, where that has one, and as wide for a glyph with no advance.
                var own = Outline(read, glyph);
                var (left, low, right, high) = own.Length >= 10
                    ? (BinaryPrimitives.ReadInt16BigEndian(own[2..]), BinaryPrimitives.ReadInt16BigEndian(own[4..]),
                        BinaryPrimitives.ReadInt16BigEndian(own[6..]), BinaryPrimitives.ReadInt16BigEndian(own[8..]))
                    : ((short)0, bottom, (short)0, top);
                var wide = width > 0 ? width : right - left;
                Box(glyf.AsSpan(glyph * GlyphLength, GlyphLength), (short)Math.Clamp((int)wide, 1, short.MaxValue), low, high);
                BinaryPrimitives.WriteInt32BigEndian(loca.AsSpan((glyph + 1) * 4), (glyph + 1) * GlyphLength);
            }
        }
        (tables["glyf"], tables["loca"]) = (glyf, loca);

        var output = new byte[HeaderLength + tables.Count * EntryLength + tables.Values.Sum(table => Padded(table.Length))];
        BinaryPrimitives.WriteInt32BigEndian(output, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4), (ushort)tables.Count);
        var (entry, data) = (HeaderLength, HeaderLength + tables.Count * EntryLength);
        foreach (var (tag, table) in tables)
        {
            Encoding.Latin1.GetBytes(tag, output.AsSpan(entry));
            BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(entry + 8), data);
            BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(entry + 12), table.Length);
            table.CopyTo(output, data);
            (entry, data) = (entry + EntryLength, data + Padded(table.Length));
        }
        return output;

        static int Padded(int length) => (length + 3) & ~3;
    }

    /// <returns>The glyph as the font has it, or nothing where the font has no TrueType outline for it.</returns>
    private static ReadOnlySpan<byte> Outline(Dictionary<string, Memory<byte>> tables, int glyph)
    {
        if (!tables.TryGetValue("glyf", out var glyf) || !tables.TryGetValue("loca", out var loca))
            return default;
        var places = loca.Span;
        var isLong = BinaryPrimitives.ReadInt16BigEndian(tables["head"].Span[50..]) != 0;
        var (from, to) = isLong
            ? (BinaryPrimitives.ReadInt32BigEndian(places[(glyph * 4)..]), BinaryPrimitives.ReadInt32BigEndian(places[(glyph * 4 + 4)..]))
            : (BinaryPrimitives.ReadUInt16BigEndian(places[(glyph * 2)..]) * 2, BinaryPrimitives.ReadUInt16BigEndian(places[(glyph * 2 + 2)..]) * 2);
        return to > from ? glyf.Span[from..to] : default;
    }

    private static Dictionary<string, Memory<byte>> Tables(byte[] font)
    {
        var tables = new Dictionary<string, Memory<byte>>(StringComparer.Ordinal);
        var count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var at = HeaderLength; at < HeaderLength + count * EntryLength; at += EntryLength)
        {
            var offset = BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(at + 8));
            var length = BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(at + 12));
            tables[Encoding.Latin1.GetString(font, at, 4)] = font.AsMemory(offset, length);
        }
        return tables;
    }

    /// <summary>A glyph of one contour of four points, each on the curve and given in two bytes.</summary>
    private static void Box(Span<byte> glyph, short width, short bottom, short top)
    {
        // The contour count and the bounds, the last point of the contour, no instructions, four flags, then x and y, each as a step from the point before.
        short[] header = [1, 0, bottom, width, top, 3, 0];
        short[] steps = [0, width, 0, (short)-width, bottom, 0, (short)(top - bottom), 0];
        for (var i = 0; i < header.Length; i++)
            BinaryPrimitives.WriteInt16BigEndian(glyph[(i * 2)..], header[i]);
        glyph.Slice(14, 4).Fill(1);
        for (var i = 0; i < steps.Length; i++)
            BinaryPrimitives.WriteInt16BigEndian(glyph[(18 + i * 2)..], steps[i]);
    }
}
