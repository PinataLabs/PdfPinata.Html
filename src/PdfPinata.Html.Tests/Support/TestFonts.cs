using System.Buffers.Binary;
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
        // A table directory is in the order of its tags, and these two come before those in lower case.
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
    /// took it from here.
    /// </summary>
    public static byte[] Own(string style) =>
        Renamed(Renamed(Read($"LiberationSans-{style}.ttf"), "Liberation Sans", "Pinata Testfont"), "LiberationSans", "PinataTestfont");
}
