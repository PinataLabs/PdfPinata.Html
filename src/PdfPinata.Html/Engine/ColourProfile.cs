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
    private const int HeaderLength = 128, EntryLength = 12, ShortestCurve = 12;

    // The engine also makes a list as long as 2 to the power of this. A printer with more inks is not a picture on a page.
    private const int MostChannels = 8;

    /// <returns>The same array where there was nothing to take out.</returns>
    public static byte[] RemovedFrom(byte[] image) =>
        image.AsSpan().StartsWith((byte[])[0x89, .. "PNG"u8]) ? WithoutPngChunk(image)
        : image.AsSpan().StartsWith("RIFF"u8) && image.AsSpan(4).IndexOf("WEBP"u8) == 4 ? WithoutWebpChunk(image)
        : image.AsSpan().StartsWith((byte[])[0xff, 0xd8]) ? InJpeg(image)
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

    private static byte[] InJpeg(byte[] image)
    {
        const int beforeTheName = 4, number = 16, data = 18;
        const byte startOfPixels = 0xda, profileSegment = 0xe2, filling = 0xff;
        var name = "ICC_PROFILE\0"u8;
        // A profile of more than 64 KB comes in parts, each with its number and how many there are. The engine puts together
        // those that it comes to. So only the segments that follow one another from the start count, and it gets to see no other.
        var (parts, places) = (new SortedDictionary<byte, byte[]>(), new List<int>());
        var (all, isWhole) = (0, true);
        for (int at = 2, next; at <= image.Length - beforeTheName && image[at] == filling; at = next)
        {
            next = at + 1;
            if (image[next] == filling)
                continue;
            // These markers have no length, and after the last of them the pixels come.
            if (image[next] is 0 or 1 or (>= 0xd0 and <= startOfPixels))
                break;
            next = at + 2 + BinaryPrimitives.ReadUInt16BigEndian(image.AsSpan(at + 2));
            if (next < at + beforeTheName || next > image.Length)
                break;
            if (image[at + 1] != profileSegment || next < at + data || !image.AsSpan(at + beforeTheName).StartsWith(name))
                continue;
            isWhole &= (all == 0 || all == image[at + number + 1]) && parts.TryAdd(image[at + number], image[(at + data)..next]);
            all = image[at + number + 1];
            places.Add(at + beforeTheName);
        }
        isWhole = isWhole && parts.Count == all && (all == 0 || (parts.Keys.First() == 1 && parts.Keys.Last() == all));
        return isWhole && all > 0 && IsSound(parts.Values.SelectMany(part => part).ToArray()) ? Renamed(image, name, places) : Renamed(image, name);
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
            if (offset + length > profile.Length || (copied += length) > MostCopies * (long)profile.Length
                || !IsSoundTag(profile.Slice((int)offset, (int)length)))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Whether a tag has as many numbers as it says. The engine makes no list for a type that is not here, nor for one
    /// that is shorter than its head. It would for the names of a profile, and nothing asks it for those.
    /// </summary>
    private static bool IsSoundTag(ReadOnlySpan<byte> tag)
    {
        const int headOfATable = 32;
        if (tag.StartsWith("curv"u8))
            return LengthOfCurve(tag) <= tag.Length;
        if (tag.Length < headOfATable)
            return true;
        if (tag.StartsWith("mft1"u8) || tag.StartsWith("mft2"u8))
            return Fits(tag[8], tag[9], tag.Length, tag[10]);
        if (!tag.StartsWith("mAB "u8) && !tag.StartsWith("mBA "u8))
            return true;
        const int grid = 16;
        var (inputs, outputs, points) = (tag[8], tag[9], Number(tag, 24));
        var curves = Math.Max(inputs, outputs);
        return (points == 0 || points > tag.Length - grid || (inputs <= MostChannels && Fits(inputs, outputs, tag.Length, tag.Slice((int)points, inputs))))
            && AreSoundCurves(tag, Number(tag, 12), curves) && AreSoundCurves(tag, Number(tag, 20), curves) && AreSoundCurves(tag, Number(tag, 28), curves);
    }

    /// <summary>Whether the curves that follow one another in a table have the points that they say.</summary>
    private static bool AreSoundCurves(ReadOnlySpan<byte> table, long start, int count)
    {
        var at = start;
        for (var i = 0; i < count && start != 0 && at <= table.Length - ShortestCurve; i++)
        {
            var length = LengthOfCurve(table[(int)at..]);
            if (length > table.Length)
                return false;
            // What is not a curve ends the reading.
            if (length == 0)
                break;
            // Each starts at a whole number of four bytes after the first.
            at = start + (at - start + length + 3) / 4 * 4;
        }
        return true;
    }

    /// <returns>0 where it is not a curve.</returns>
    private static long LengthOfCurve(ReadOnlySpan<byte> curve) =>
        curve.Length < ShortestCurve ? 0
        : curve.StartsWith("curv"u8) ? ShortestCurve + 2 * Number(curve, 8)
        : curve.StartsWith("para"u8) ? ShortestCurve + 4 * (curve[8] > 0 ? 7 : curve[9] switch { 0 => 1, 1 => 3, 2 => 4, 3 => 5, _ => 7 })
        : 0;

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

    private static long Number(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt32BigEndian(data[at..]);

    /// <summary>
    /// Changes the last letter of a name wherever it is but in some places, so that a reader does not know it. The array
    /// itself is the caller's, and stays as it is.
    /// </summary>
    private static byte[] Renamed(byte[] image, ReadOnlySpan<byte> name, List<int>? butAt = null)
    {
        var changed = image;
        for (int at = 0, next; (next = image.AsSpan(at).IndexOf(name)) >= 0; at += next + name.Length)
        {
            if (butAt?.Contains(at + next) == true)
                continue;
            changed = changed == image ? [.. image] : changed;
            changed[at + next + name.Length - 1] = (byte)'_';
        }
        return changed;
    }
}
