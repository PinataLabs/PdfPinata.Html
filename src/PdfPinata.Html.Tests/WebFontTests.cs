using System.Text;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class WebFontTests
{
    /// <summary>
    /// The subsets of one web font all carry its name, so two different fonts of one document can
    /// call themselves the same. Each has to be drawn from its own glyphs.
    /// </summary>
    [Test]
    public async Task Two_web_fonts_that_call_themselves_the_same_are_each_drawn_with_their_own_glyphs()
    {
        const string sans = "LiberationSans-Regular.ttf", mono = "SourceCodePro-Regular.otf";

        var named = await PagesAsync(Font(sans), Font(mono));
        var namedTheSame = await PagesAsync(Font(sans), Renamed(Font(mono), "Source Code Pro", "Liberation Sans"));

        named.Should().HaveCount(2);
        named[0].Rgb.AsSpan().SequenceEqual(named[1].Rgb).Should().BeFalse("the fonts have different glyphs");
        namedTheSame.Should().HaveCount(2);
        namedTheSame.Zip(named).Should().AllSatisfy(pair => pair.First.Rgb.AsSpan().SequenceEqual(pair.Second.Rgb).Should().BeTrue());
    }

    private static async Task<IReadOnlyList<PageImage>> PagesAsync(byte[] first, byte[] second) =>
        Pdfium.Render(await Renderers.RenderAsync(Html(("first", first), ("second", second)), new HtmlDocumentRenderer()), dpi: 72);

    private static string Html(params (string Family, byte[] File)[] fonts) =>
        $"<style>p {{ font-size: 20pt; margin: 0 }} p + p {{ break-before: page }} {string.Concat(fonts.Select(font =>
            $"@font-face {{ font-family: {font.Family}; src: url(data:font/sfnt;base64,{Convert.ToBase64String(font.File)}) }}"))}</style>"
        + string.Concat(fonts.Select(font => $"<p style='font-family: {font.Family}'>illuminate</p>"));

    private static byte[] Font(string file) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", file));

    /// <summary>Writes another name of the same length over the name of a font, in both encodings a font holds it in.</summary>
    private static byte[] Renamed(byte[] font, string name, string other)
    {
        foreach (var encoding in new[] { Encoding.BigEndianUnicode, Encoding.Latin1 })
        {
            var (from, to) = (encoding.GetBytes(name), encoding.GetBytes(other));
            for (int at = 0, next; (next = font.AsSpan(at).IndexOf(from)) >= 0; at += next + from.Length)
                to.CopyTo(font, at + next);
        }
        return font;
    }
}
