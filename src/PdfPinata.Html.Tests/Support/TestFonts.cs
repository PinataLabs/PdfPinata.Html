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

    /// <summary>
    /// A face of Liberation Sans under a name no machine has a font of, so that a PDF that names it
    /// took it from here.
    /// </summary>
    public static byte[] Own(string style) =>
        Renamed(Renamed(Read($"LiberationSans-{style}.ttf"), "Liberation Sans", "Pinata Testfont"), "LiberationSans", "PinataTestfont");
}
