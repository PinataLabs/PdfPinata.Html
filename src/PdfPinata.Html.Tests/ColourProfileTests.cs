using System.Buffers.Binary;
using System.Text;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using PeachImage;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// The engine makes room for as much as a colour profile says it has before it looks whether that is
/// there. No other test may run, because what is allocated is counted for the whole process.
/// </summary>
[NotInParallel]
public class ColourProfileTests
{
    // At 8 bytes each these take 256 MB, and with the largest count 17 GB.
    private const int Claimed = 32_000_000;
    private const long Little = 100_000_000;

    private static readonly (byte R, byte G, byte B) Blue = (0, 0, 255);

    [Test]
    [Arguments("png")]
    [Arguments("jpeg")]
    [Arguments("webp")]
    [Arguments("avif")]
    public async Task An_image_is_drawn_without_the_memory_that_its_profile_claims(string format)
    {
        var image = Blue16(format, ProfileThatClaims(Claimed));

        var (allocated, page) = await RenderAsync($"<img src='{Data($"image/{format}", image)}' width='50' height='50'>");

        allocated.Should().BeLessThan(Little);
        page.BoundsOf(Blue).Should().NotBeNull();
    }

    [Test]
    [Arguments("<svg width='50' height='50'>{0}</svg>")]
    [Arguments("<img src='{1}'>")]
    [Arguments("<object data='{1}'></object>")]
    public async Task A_profile_in_an_SVG_drawing_is_not_read(string html)
    {
        var content = $"<rect width='50' height='50' fill='#0000ff'/><color-profile name='p' href='{Data("application/vnd.iccprofile", ProfileThatClaims(Claimed))}'/>";
        var drawing = Data("image/svg+xml", Encoding.UTF8.GetBytes($"<svg xmlns='http://www.w3.org/2000/svg' width='50' height='50'>{content}</svg>"));

        var (allocated, page) = await RenderAsync(string.Format(html, content, drawing));

        allocated.Should().BeLessThan(Little);
        page.BoundsOf(Blue).Should().NotBeNull();
    }

    /// <summary>The renderer reads the pictures of a font of the HTML before it draws, and the engine draws the blurred text by itself.</summary>
    [Test]
    [Arguments("ProfilePng")]
    [Arguments("ProfileJpeg")]
    [Arguments("ProfileSvg")]
    public async Task A_profile_in_a_glyph_of_a_font_is_not_read(string font)
    {
        var file = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ColourFonts", $"Pinata{font}.ttf"));

        var (allocated, _) = await RenderAsync($$"""
            <style>@font-face { font-family: Theirs; src: url({{Data("font/ttf", file)}}) } p { font: 20pt Theirs }</style>
            <p>&#x1F600;</p><p style="filter: blur(2pt)">&#x1F600;</p>
            """);

        allocated.Should().BeLessThan(Little);
    }

    /// <summary>The profile makes every ink the same red. Without it the image, which is all cyan, is not red.</summary>
    [Test]
    [Arguments("as it is")]
    [Arguments("in two parts of which the second comes first")]
    [Arguments("after bytes that fill")]
    [Arguments("after a small picture with a profile of its own")]
    [Arguments("before another picture with a profile of its own")]
    [Arguments("with words that are also names of its data")]
    public async Task A_CMYK_photograph_is_drawn_by_its_profile(string where)
    {
        var profile = ProfileOfRed();
        byte[] other = CyanInks(Part(1, 1, new byte[200]));
        var image = where switch
        {
            "in two parts of which the second comes first" => CyanInks(Part(2, 2, profile[500..]), Part(1, 2, profile[..500])),
            "after bytes that fill" => CyanInks([0xFF, 0xFF, 0xFF], Part(1, 1, profile)),
            "after a small picture with a profile of its own" => CyanInks(Segment(0xE1, [.. "Exif\0\0"u8, .. other]), Part(1, 1, profile)),
            "before another picture with a profile of its own" => [.. CyanInks(Part(1, 1, profile)), .. other],
            // That of Windows for American magazines, RSWOP.icm, says that it has a "curve correction".
            "with words that are also names of its data" => CyanInks(Part(1, 1, [.. profile, .. "curve correction"u8])),
            _ => CyanInks(Part(1, 1, profile)),
        };

        var (_, page) = await RenderAsync($"<img src='{Data("image/jpeg", image)}' width='50' height='50'>");

        var (r, g, b) = page.At(25, 25);
        r.Should().BeGreaterThan(150);
        g.Should().BeLessThan(100);
        b.Should().BeLessThan(100);
    }

    [Test]
    [Arguments("tags")]
    [Arguments("the length of a tag")]
    [Arguments("the points of a table")]
    [Arguments("the channels of a table")]
    [Arguments("a curve")]
    [Arguments("the points of a table of version 4")]
    [Arguments("a curve of a table of version 4")]
    public async Task A_CMYK_photograph_is_drawn_without_the_memory_that_its_profile_claims(string claim)
    {
        var profile = ProfileOfRed();
        const int firstTag = 132, table = 144;
        switch (claim)
        {
            case "tags":
                BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(firstTag - 4), Claimed);
                break;
            case "the length of a tag":
                BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(firstTag + 8), 8 * Claimed);
                break;
            case "the points of a table":
                profile[table + 10] = 60;
                break;
            case "the channels of a table":
                (profile[table + 8], profile[table + 10]) = (22, 1);
                break;
            case "the points of a table of version 4":
                // Three curves of no points, and a table of 60 points along each of the four inks.
                WriteTable(points: 68, inks: 0);
                profile.AsSpan(table + 68, 4).Fill(60);
                break;
            case "a curve of a table of version 4":
                WriteTable(points: 0, inks: 68);
                "curv"u8.CopyTo(profile.AsSpan(table + 68));
                BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(table + 76), Claimed);
                break;
            default:
                "GRAY"u8.CopyTo(profile.AsSpan(16));
                "kTRC"u8.CopyTo(profile.AsSpan(firstTag));
                "curv"u8.CopyTo(profile.AsSpan(table));
                BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(table + 8), Claimed);
                break;
        }
        var image = CyanInks(Part(1, 1, profile));

        var (allocated, page) = await RenderAsync($"<img src='{Data("image/jpeg", image)}' width='50' height='50'>");

        allocated.Should().BeLessThan(Little);
        page.At(25, 25).R.Should().BeLessThan(100, "cyan inks leave no red");

        void WriteTable(int points, int inks)
        {
            profile.AsSpan(table, 100).Clear();
            "mAB "u8.CopyTo(profile.AsSpan(table));
            (profile[table + 8], profile[table + 9]) = (4, 3);
            BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(table + 12), 32);
            BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(table + 24), points);
            BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(table + 28), inks);
            for (var at = 32; at < 68; at += 12)
                "curv"u8.CopyTo(profile.AsSpan(table + at));
        }
    }

    /// <summary>The engine puts a profile together from the parts that it comes to. Without the second part, the third is the number of tags.</summary>
    [Test]
    [Arguments((byte)0xE1)]
    [Arguments((byte)0xFE)]
    public async Task A_part_of_a_profile_that_is_inside_something_else_does_not_count(byte marker)
    {
        var claim = ProfileThatClaims(Claimed);
        var image = CyanInks(Part(1, 3, claim[..128]), Segment(marker, Part(2, 3, new byte[4])), Part(3, 3, claim[128..]));

        var (allocated, _) = await RenderAsync($"<img src='{Data("image/jpeg", image)}' width='50' height='50'>");

        allocated.Should().BeLessThan(Little);
    }

    private static async Task<(long Allocated, PageImage Page)> RenderAsync(string html)
    {
        var renderer = new HtmlDocumentRenderer(Renderers.Options());
        html = $"<style>@page {{ margin: 0 }} body {{ margin: 0 }}</style>{html}";
        // The first call of a process takes much more than another.
        await renderer.RenderAsync("<p>x", new PdfDocument());
        var document = new PdfDocument();
        var before = GC.GetTotalAllocatedBytes();
        await renderer.RenderAsync(html, document);
        var allocated = GC.GetTotalAllocatedBytes() - before;
        return (allocated, Pdfium.Render(Renderers.Save(document), dpi: 96)[0]);
    }

    private static string Data(string type, byte[] content) => $"data:{type};base64,{Convert.ToBase64String(content)}";

    private static byte[] Blue16(string format, byte[] profile)
    {
        const int size = 16;
        var pixels = Enumerable.Repeat<byte[]>([0, 0, 255], size * size).SelectMany(pixel => pixel).ToArray();
        using var image = Image.FromPixels(pixels, size, size, PixelFormat.Rgb24);
        image.Metadata.Profiles.Add(new RawMetadataProfile { Kind = MetadataProfileKind.Icc, Data = profile });
        using var file = new MemoryStream();
        image.Save(file, format);
        return file.ToArray();
    }

    /// <summary>A JPEG of 8 by 8 pixels in four inks, of which only the first is there, and fully.</summary>
    private static byte[] CyanInks(params byte[][] beforeTheRest)
    {
        byte[] oneTable = [0, .. Enumerable.Repeat((byte)8, 64)];
        return
        [
            0xFF, 0xD8,
            .. beforeTheRest.SelectMany(bytes => bytes),
            .. Segment(0xDB, oneTable),
            .. Segment(0xC0, [8, 0, 8, 0, 8, 4, 1, 0x11, 0, 2, 0x11, 0, 3, 0x11, 0, 4, 0x11, 0]),
            // The code 0 stands for 7 bits of brightness and the code 10 for 8, and the other table has only the end.
            .. Segment(0xC4, [0x00, 1, 1, .. new byte[14], 7, 8]),
            .. Segment(0xC4, [0x10, 1, .. new byte[15], 0]),
            .. Segment(0xDA, [4, 1, 0, 2, 0, 3, 0, 4, 0, 0, 63, 0]),
            // 127 above the middle for the first ink, and 128 below it for the others.
            0x7F, 0x4F, 0xE9, 0xFD, 0x3F, 0xBF,
            0xFF, 0xD9,
        ];
    }

    private static byte[] Segment(byte marker, byte[] content) =>
        [0xFF, marker, (byte)((content.Length + 2) >> 8), (byte)(content.Length + 2), .. content];

    private static byte[] Part(byte number, byte all, byte[] data) => Segment(0xE2, [.. "ICC_PROFILE\0"u8, number, all, .. data]);

    private static byte[] ProfileThatClaims(int tags)
    {
        var profile = new byte[140];
        BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(128), tags);
        return profile;
    }

    /// <summary>A profile of a printer with one table, of two points along each of its four inks.</summary>
    private static byte[] ProfileOfRed()
    {
        var table = new List<byte>([.. "mft1"u8, 0, 0, 0, 0, 4, 3, 2, 0]);
        foreach (var number in new[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 })
            table.AddRange([0, (byte)number, 0, 0]);
        var straight = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
        for (var ink = 0; ink < 4; ink++)
            table.AddRange(straight);
        // Lab: a lightness of half, and as far towards red and yellow as half of the way.
        for (var point = 0; point < 16; point++)
            table.AddRange([128, 192, 176]);
        for (var output = 0; output < 3; output++)
            table.AddRange(straight);

        var profile = new byte[144 + table.Count];
        BinaryPrimitives.WriteInt32BigEndian(profile, profile.Length);
        profile[8] = 2;
        "prtr"u8.CopyTo(profile.AsSpan(12));
        "CMYK"u8.CopyTo(profile.AsSpan(16));
        "Lab "u8.CopyTo(profile.AsSpan(20));
        "acsp"u8.CopyTo(profile.AsSpan(36));
        BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(128), 1);
        "A2B0"u8.CopyTo(profile.AsSpan(132));
        BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(136), 144);
        BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(140), table.Count);
        table.CopyTo(profile, 144);
        return profile;
    }
}
