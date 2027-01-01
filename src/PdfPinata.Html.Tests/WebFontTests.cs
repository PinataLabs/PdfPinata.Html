using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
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

        var named = await PagesAsync(TestFonts.Read(sans), TestFonts.Read(mono));
        var namedTheSame = await PagesAsync(TestFonts.Read(sans), TestFonts.Renamed(TestFonts.Read(mono), "Source Code Pro", "Liberation Sans"));

        named.Should().HaveCount(2);
        named[0].Rgb.AsSpan().SequenceEqual(named[1].Rgb).Should().BeFalse("the fonts have different glyphs");
        namedTheSame.Should().HaveCount(2);
        namedTheSame.Zip(named).Should().AllSatisfy(pair => pair.First.Rgb.AsSpan().SequenceEqual(pair.Second.Rgb).Should().BeTrue());
    }

    [Test]
    [Arguments("AxA", true)]
    [Arguments("xAx", true)]
    [Arguments("xxx", false)]
    public async Task A_glyph_that_a_damaged_font_names_and_does_not_have_is_not_drawn(string text, bool showsCapitals)
    {
        var font = TestFonts.WithNoSmallLetters(TestFonts.Own("Regular"));

        var pdf = await Renderers.RenderAsync(Face("Damaged", Source(font)) + $"<p style='font: 40pt Damaged'>{text}</p>", new HtmlDocumentRenderer());

        (Pdfium.Render(pdf, dpi: 72)[0].BoundsOf((0, 0, 0)) is not null).Should().Be(showsCapitals);
    }

    public static IEnumerable<Func<(string, byte[])>> UnreadableFonts() =>
    [
        () => ("not a font", "This is not a font."u8.ToArray()),
        () => ("a font cut short", TestFonts.Own("Bold")[..2000]),
        () => ("a font the engine fails on", TestFonts.WithoutTable(TestFonts.Own("Bold"), "head")),
        () => ("a font the engine can read and PdfPinata cannot", TestFonts.WithoutTable(TestFonts.Own("Bold"), "post")),
        () => ("a damaged WOFF2 font", TestFonts.AsWoff2(TestFonts.Own("Bold"))[..^5000]),
    ];

    [Test]
    [MethodDataSource(nameof(UnreadableFonts))]
    public async Task A_web_font_that_cannot_be_read_is_reported_by_its_family(string what, byte[] font)
    {
        var (result, fonts) = await RenderAsync(Face("Brand", Source(font)) + Face("Unused", Source(font)) + "<p style='font-family: brand'>text</p>");

        result.UnreadableFontFamilies.Should().Equal(["Brand", "Unused"], what);
        result.MissingFontFamilies.Should().Equal("brand");
        result.MissingResources.Should().BeEmpty();
        fonts.Should().Equal("Liberation Sans");
    }

    [Test]
    public async Task A_web_font_that_cannot_be_read_is_reported_though_its_family_has_another_font()
    {
        var (result, fonts) = await RenderAsync(Face("Brand", Source(TestFonts.Own("Regular"))) + Face("Brand", Source(Unreadable), "font-weight: bold")
            + Face("brand", Source(Unreadable), "unicode-range: U+400-4FF") + "<p style='font-family: Brand'>text</p>");

        result.UnreadableFontFamilies.Should().Equal("Brand");
        result.MissingFontFamilies.Should().BeEmpty();
        fonts.Should().Equal("Pinata Testfont");
    }

    [Test]
    public async Task A_web_font_that_another_source_or_rule_gives_is_not_reported()
    {
        var good = Source(TestFonts.Own("Regular"));
        var (result, fonts) = await RenderAsync(
            Face("Sources", $"{Source(Unreadable)}, url(https://example.com/old.eot) format('embedded-opentype'), {good}")
            + Face("Rules", Source(Unreadable), "font-weight: bold; unicode-range: U+0-7F") + Face("Rules", good, "font-weight: 700; unicode-range: U+0-7F")
            + Face("Packed", Source(TestFonts.AsWoff2(TestFonts.Own("Regular"))))
            + "<p style='font-family: Sources'>a <b style='font-family: Rules'>b</b> <i style='font-family: Packed'>c</i></p>",
            _ => new HtmlResource(Unreadable));

        result.UnreadableFontFamilies.Should().BeEmpty();
        result.MissingFontFamilies.Should().BeEmpty();
        fonts.Should().Equal("Pinata Testfont");
    }

    [Test]
    public async Task A_web_font_with_only_a_format_that_is_not_known_is_reported()
    {
        var (result, _) = await RenderAsync(Face("Brand", "url(https://example.com/old.eot) format('embedded-opentype')"), _ => new HtmlResource(Unreadable));

        result.UnreadableFontFamilies.Should().Equal("Brand");
    }

    [Test]
    public async Task A_web_font_that_was_refused_or_missing_is_not_also_reported_as_unreadable()
    {
        var (result, _) = await RenderAsync(
            Face("Refused", "url(https://example.com/refused.woff)") + Face("Missing", "url(https://example.com/missing.woff)"),
            address => address.AbsolutePath == "/refused.woff" ? HtmlResource.Refused : HtmlResource.Missing);

        result.RefusedResources.Should().Equal("https://example.com/refused.woff");
        result.MissingResources.Should().Equal("https://example.com/missing.woff");
        result.UnreadableFontFamilies.Should().BeEmpty();
    }

    private static byte[] Unreadable => "This is not a font."u8.ToArray();

    private static string Source(byte[] font) => $"url(data:font/sfnt;base64,{Convert.ToBase64String(font)})";

    private static string Face(string family, string source, string descriptors = "") =>
        $"<style>@font-face {{ font-family: {family}; {descriptors}; src: {source} }}</style>";

    private static async Task<(HtmlRenderResult Result, IReadOnlyList<string> Fonts)> RenderAsync(string html, Func<Uri, HtmlResource>? loader = null)
    {
        var options = new HtmlRenderOptions { ResourceLoader = loader is null ? null : (address, _) => ValueTask.FromResult(loader(address)) };
        options.Fonts.Add(TestFonts.Read("LiberationSans-Regular.ttf"));
        var document = new PdfDocument();
        var result = await new HtmlDocumentRenderer(options).RenderAsync(html + "<p></p>", document);
        return (result, PdfFonts.In(Renderers.Save(document)));
    }

    private static async Task<IReadOnlyList<PageImage>> PagesAsync(byte[] first, byte[] second) =>
        Pdfium.Render(await Renderers.RenderAsync(Html(("first", first), ("second", second)), new HtmlDocumentRenderer()), dpi: 72);

    private static string Html(params (string Family, byte[] File)[] fonts) =>
        $"<style>p {{ font-size: 20pt; margin: 0 }} p + p {{ break-before: page }} {string.Concat(fonts.Select(font =>
            $"@font-face {{ font-family: {font.Family}; src: url(data:font/sfnt;base64,{Convert.ToBase64String(font.File)}) }}"))}</style>"
        + string.Concat(fonts.Select(font => $"<p style='font-family: {font.Family}'>illuminate</p>"));
}
