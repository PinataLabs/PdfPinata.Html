using System.Buffers.Binary;

namespace PdfPinata.Html.Engine;

/// <summary>
/// Takes the colour profile out of an image. The engine reads it, and makes room for as much as the
/// profile says it has before it looks whether that is there: an image of 99 bytes can take 17 GB.
/// </summary>
/// <remarks>
/// Only a CMYK JPEG is drawn by its profile, so a JPEG keeps one that is sound. The pixels of any other
/// image are drawn as they are. The profile of a JPEG XL image is compressed with its pixels, and stays.
/// </remarks>
internal static class ColourProfile
{
    private const int HeaderLength = 128, EntryLength = 12;

    // The engine also makes a list as long as 2 to the power of this. A printer with more inks is not a picture on a page.
    private const int MostChannels = 8;

    /// <returns>The same array where there was nothing to take out.</returns>
    public static byte[] RemovedFrom(byte[] image) =>
        image.AsSpan().StartsWith((byte[])[0x89, .. "PNG"u8]) ? WithoutPngChunk(image)
        : image.AsSpan().StartsWith("RIFF"u8) && image.AsSpan(4).IndexOf("WEBP"u8) == 4 ? WithoutWebpChunk(image)
        : image.AsSpan().StartsWith((byte[])[0xff, 0xd8]) ? InJpeg(image, "ICC_PROFILE\0"u8)
        // An AVIF image. Nothing but a colour box has these eight bytes, and one of a type that is not known is left out.
        : image.AsSpan(Math.Min(4, image.Length)).StartsWith("ftyp"u8) ? Renamed(Renamed(image, "colrprof"u8), "colrrICC"u8)
        : image;

    private static byte[] WithoutPngChunk(byte[] image)
    {
        const int signature = 8, aroundTheData = 12;
        var kept = new MemoryStream();
        var (from, isChanged) = (0, false);
        long next;
        for (var at = signature; at <= image.Length - 8; at = (int)next)
        {
            next = at + (long)BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(at)) + aroundTheData;
            if (next > image.Length)
                next = image.Length;
            if (!image.AsSpan(at + 4).StartsWith("iCCP"u8))
                continue;
            kept.Write(image, from, at - from);
            (from, isChanged) = ((int)next, true);
        }
        if (!isChanged)
            return image;
        kept.Write(image, from, image.Length - from);
        return kept.ToArray();
    }

    private static byte[] WithoutWebpChunk(byte[] image)
    {
        const int signature = 12, head = 8;
        var changed = image;
        for (long at = signature; at <= image.Length - head;)
        {
            var chunk = image.AsSpan((int)at);
            if (chunk.StartsWith("ICCP"u8))
            {
                changed = changed == image ? [.. image] : changed;
                changed[at] = (byte)'_';
            }
            var length = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            at += head + (long)length + (length & 1);
        }
        return changed;
    }

    private static byte[] InJpeg(byte[] image, ReadOnlySpan<byte> name)
    {
        const int beforeTheName = 4, number = 12, data = 14;
        // A profile of more than 64 KB comes in parts, each with its number and how many there are.
        var profile = new MemoryStream();
        var (parts, all) = (0, 0);
        var isSound = true;
        for (int at = 0, next; isSound && (next = image.AsSpan(at).IndexOf(name)) >= 0; at += next + name.Length)
        {
            var segment = at + next - beforeTheName;
            var end = segment < 0 ? 0 : segment + 2 + BinaryPrimitives.ReadUInt16BigEndian(image.AsSpan(segment + 2));
            var start = segment + beforeTheName + data;
            isSound = segment >= 0 && image.AsSpan(segment).StartsWith((byte[])[0xff, 0xe2]) && end <= image.Length && start <= end
                && image[segment + beforeTheName + number] == ++parts && (parts == 1 || image[segment + beforeTheName + number + 1] == all);
            if (!isSound)
                break;
            all = image[segment + beforeTheName + number + 1];
            profile.Write(image, start, end - start);
        }
        return isSound && parts == all && (parts == 0 || IsSound(profile.ToArray())) ? image : Renamed(image, name);
    }

    /// <summary>Whether all that a profile says it has is in it.</summary>
    private static bool IsSound(ReadOnlySpan<byte> profile)
    {
        // Three curves of one colour can share their bytes. The engine copies each tag.
        const int MostCopies = 4;
        if (profile.Length < HeaderLength + 4)
            return false;
        var count = Number(profile, HeaderLength);
        if (count > (profile.Length - HeaderLength - 4) / EntryLength)
            return false;
        var copied = 0L;
        for (var i = 0; i < count; i++)
        {
            var entry = profile[(HeaderLength + 4 + i * EntryLength)..];
            var (offset, length) = (Number(entry, 4), Number(entry, 8));
            if (offset + length > profile.Length || (copied += length) > MostCopies * (long)profile.Length)
                return false;
        }
        // Curves are also inside other tags, at an offset that those give. So each is found by its name.
        return All(profile, "curv"u8, static curve => curve.Length < 12 || Number(curve, 8) <= curve.Length / 2)
            && All(profile, "mft1"u8, static table => table.Length < 11 || Fits(table[8], table[9], table.Length, table[10]))
            && All(profile, "mft2"u8, static table => table.Length < 11 || Fits(table[8], table[9], table.Length, table[10]))
            && All(profile, "mluc"u8, static names => names.Length < 16 || Number(names, 12) <= names.Length)
            && All(profile, "mAB "u8, IsSoundTable) && All(profile, "mBA "u8, IsSoundTable);
    }

    private static bool IsSoundTable(ReadOnlySpan<byte> table)
    {
        const int grid = 16;
        if (table.Length < 28)
            return true;
        var (inputs, outputs, offset) = (table[8], table[9], Number(table, 24));
        return offset == 0 || offset > table.Length - grid || (inputs <= MostChannels && Fits(inputs, outputs, table.Length, table.Slice((int)offset, inputs)));
    }

    /// <summary>Whether a table with so many points along each input has room for them all.</summary>
    private static bool Fits(byte inputs, byte outputs, int length, params ReadOnlySpan<byte> points)
    {
        if (inputs > MostChannels)
            return false;
        long values = outputs;
        for (var i = 0; i < inputs && values <= length; i++)
            values *= points[points.Length == 1 ? 0 : i];
        return values <= length;
    }

    private static bool All(ReadOnlySpan<byte> profile, ReadOnlySpan<byte> name, Predicate isSound)
    {
        for (int at = 0, next; (next = profile[at..].IndexOf(name)) >= 0; at += next + name.Length)
            if (!isSound(profile[(at + next)..]))
                return false;
        return true;
    }

    private delegate bool Predicate(ReadOnlySpan<byte> tag);

    private static long Number(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt32BigEndian(data[at..]);

    /// <summary>Changes the last letter of a name wherever it is, so that a reader does not know it. The array itself is the caller's, and stays as it is.</summary>
    private static byte[] Renamed(byte[] image, ReadOnlySpan<byte> name)
    {
        var changed = image;
        for (int at = 0, next; (next = image.AsSpan(at).IndexOf(name)) >= 0; at += next + name.Length)
        {
            changed = changed == image ? [.. image] : changed;
            changed[at + next + name.Length - 1] = (byte)'_';
        }
        return changed;
    }
}
