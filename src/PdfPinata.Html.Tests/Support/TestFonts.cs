using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace PdfPinata.Html.Tests.Support;

internal static class TestFonts
{
    public static byte[] Read(string file) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", file));

    /// <summary>Writes another name of the same length over the name of a font, in both encodings a font holds it in.</summary>
    public static byte[] Renamed(byte[] font, string name, string other)
    {
        if (name.Length != other.Length)
            throw new ArgumentException("The other name has to be as long as the name.", nameof(other));
        foreach (var encoding in new[] { Encoding.BigEndianUnicode, Encoding.Latin1 })
        {
            var (from, to) = (encoding.GetBytes(name), encoding.GetBytes(other));
            for (int at = 0, next; (next = font.AsSpan(at).IndexOf(from)) >= 0; at += next + from.Length)
                to.CopyTo(font, at + next);
        }
        return font;
    }

    /// <summary>The font with the two tables that make it a colour font. They give no glyph a colour.</summary>
    public static byte[] InColour(byte[] font)
    {
        const int headerLength = 12, entryLength = 16;
        byte[] colr = [0, 0, 0, 0, 0, 0, 0, 14, 0, 0, 0, 14, 0, 0, 0, 0];
        byte[] cpal = [0, 0, 0, 1, 0, 1, 0, 1, 0, 0, 0, 14, 0, 0, 0, 0, 0, 255, 0, 0];
        var tables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var directoryEnd = headerLength + tables * entryLength;
        var padding = -font.Length & 3;
        var output = new byte[font.Length + 2 * entryLength + padding + colr.Length + cpal.Length];

        font.AsSpan(0, headerLength).CopyTo(output);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4), (ushort)(tables + 2));
        var colrAt = font.Length + 2 * entryLength + padding;
        // A table directory has to be in the order of its tags.
        var entries = font.AsSpan(headerLength, tables * entryLength).ToArray().Chunk(entryLength)
            .Select(entry =>
            {
                BinaryPrimitives.WriteInt32BigEndian(entry.AsSpan(8), BinaryPrimitives.ReadInt32BigEndian(entry.AsSpan(8)) + 2 * entryLength);
                return entry;
            })
            .Append(Entry("COLR", colrAt, colr.Length)).Append(Entry("CPAL", colrAt + colr.Length, cpal.Length))
            .OrderBy(entry => Encoding.Latin1.GetString(entry, 0, 4), StringComparer.Ordinal);
        entries.SelectMany(entry => entry).ToArray().CopyTo(output, headerLength);
        font.AsSpan(directoryEnd).CopyTo(output.AsSpan(directoryEnd + 2 * entryLength));
        colr.CopyTo(output, colrAt);
        cpal.CopyTo(output, colrAt + colr.Length);
        return output;
    }

    /// <summary>The font with another name for one of its tables, so that a reader does not find it.</summary>
    public static byte[] WithoutTable(byte[] font, string tag)
    {
        font[Tables(font).Single(table => table.Tag == tag).EntryAt + 3] = (byte)'~';
        return font;
    }

    /// <summary>The font with capital letters only. Its character map sends each small letter to a glyph that it does not have.</summary>
    public static byte[] WithNoSmallLetters(byte[] font)
    {
        const ushort glyphOfA = 36, noGlyph = 60_000;
        ushort[] map =
        [
            0, 1, 3, 1, 0, 12, // one table, for Windows and Unicode, at byte 12
            4, 40, 0, 6, 4, 1, 2, // format 4, 40 bytes, three segments
            'Z', 'z', 0xffff, 0, 'A', 'a', 0xffff, // where each segment ends and starts
            unchecked((ushort)(glyphOfA - 'A')), noGlyph - 'a', 1, 0, 0, 0,
        ];
        var at = Tables(font).Single(table => table.Tag == "cmap").Offset;
        foreach (var number in map)
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan((at += 2) - 2), number);
        return font;
    }

    /// <summary>The font as WOFF2, with no table transformed.</summary>
    public static byte[] AsWoff2(byte[] font)
    {
        var tables = Tables(font).ToArray();
        using var directory = new MemoryStream();
        using var content = new MemoryStream();
        foreach (var (tag, _, offset, length) in tables)
        {
            // 0x3f is a table named by the four bytes that follow, and 0xc0 says that glyf or loca is not transformed.
            directory.WriteByte((byte)(0x3f | (tag is "glyf" or "loca" ? 0xc0 : 0)));
            directory.Write(Encoding.Latin1.GetBytes(tag));
            for (var shift = 28; shift >= 0; shift -= 7)
            {
                if (length >> shift != 0 || shift == 0)
                    directory.WriteByte((byte)(length >> shift & 0x7f | (shift == 0 ? 0 : 0x80)));
            }
            content.Write(font, offset, length);
        }
        using var compressed = new MemoryStream();
        using (var brotli = new BrotliStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            brotli.Write(content.ToArray());

        var header = new byte[48];
        "wOF2"u8.CopyTo(header);
        font.AsSpan(0, 4).CopyTo(header.AsSpan(4));
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(8), (int)(header.Length + directory.Length + compressed.Length));
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(12), (ushort)tables.Length);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16), font.Length);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(20), (int)compressed.Length);
        return [.. header, .. directory.ToArray(), .. compressed.ToArray()];
    }

    private static IEnumerable<(string Tag, int EntryAt, int Offset, int Length)> Tables(byte[] font) =>
        from at in Enumerable.Range(0, BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4))).Select(index => 12 + index * 16)
        select (Encoding.Latin1.GetString(font, at, 4), at, BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(at + 8)),
            BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(at + 12)));

    private static byte[] Entry(string tag, int offset, int length)
    {
        var entry = new byte[16];
        Encoding.Latin1.GetBytes(tag).CopyTo(entry, 0);
        BinaryPrimitives.WriteInt32BigEndian(entry.AsSpan(8), offset);
        BinaryPrimitives.WriteInt32BigEndian(entry.AsSpan(12), length);
        return entry;
    }

    /// <summary>
    /// A face of Liberation Sans under a name no machine has a font of, so that a PDF that names it
    /// took it from here, and so that it is not the default family of a Linux machine.
    /// </summary>
    public static byte[] Own(string style) => Own(style, "Pinata Testfont");

    /// <summary>The same under another such name, of the same length.</summary>
    public static byte[] Own(string style, string name) =>
        Renamed(Renamed(Read($"LiberationSans-{style}.ttf"), "Liberation Sans", name), "LiberationSans", name.Replace(" ", ""));
}
