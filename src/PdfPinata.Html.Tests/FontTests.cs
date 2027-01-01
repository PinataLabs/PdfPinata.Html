using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using PeachBrackets;
using PeachDrawing.Text;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class FontTests
{
    private static readonly string[] Styles = ["Regular", "Bold", "Italic", "BoldItalic"];

    // Families common on one system or another, and whatever this machine has first. No test depends on
    // any of them being installed: where one is not, it is a name alone.
    private static readonly string[] InstalledNames = InstalledByName.Take(3).Concat(["Arial", "Segoe UI", "DejaVu Sans"]).ToArray();

    // Names the HTML asks for and no one gives the renderer.
    private static readonly string[] NotGivenNames = InstalledByName.Skip(3).Take(3).Concat(["Verdana", "DejaVu Serif"]).ToArray();

    private static IEnumerable<string> InstalledByName =>
        FontSet.InstalledFamilyNames.Where(name => !name.Contains('\'') && !name.Contains('"')).Order(StringComparer.Ordinal);

    [Test]
    [Arguments("", "Pinata Testfont")]
    [Arguments("font-weight: bold", "Pinata Testfont,Bold")]
    [Arguments("font-style: italic", "Pinata Testfont,Italic")]
    [Arguments("font-weight: 700; font-style: italic", "Pinata Testfont,BoldItalic")]
    [Arguments("font-family: 'source code pro'", "Source Code Pro")]
    public async Task A_font_given_as_bytes_is_matched_by_family_weight_and_style(string style, string expected)
    {
        var renderer = Renderer([.. Styles.Reverse().Select(TestFonts.Own), TestFonts.Read("SourceCodePro-Regular.otf")]);

        var pdf = await Renderers.RenderAsync($"<p style=\"font-family: 'Pinata Testfont'; {style}\">text</p>", renderer);

        PdfFonts.In(pdf).Should().Equal(expected);
    }

    [Test]
    public async Task The_fonts_of_font_face_rules_are_matched_by_the_family_weight_and_style_of_the_rule()
    {
        var html = "<style>"
            + FontFace("Brand", "Regular", "")
            + FontFace("Brand", "Bold", "font-weight: bold")
            + FontFace("Brand", "Italic", "font-style: italic")
            + "p { font-family: Brand } p + p { break-before: page }</style>"
            + "<p style='font-weight: bold'>bold</p><p style='font-style: italic'>italic</p>";

        var pdf = await Renderers.RenderAsync(html, new HtmlDocumentRenderer());

        PdfFonts.In(pdf).Should().Equal("Pinata Testfont,Bold", "Pinata Testfont,Italic");
    }

    [Test]
    public async Task With_system_fonts_off_every_font_of_the_PDF_was_given_or_carried()
    {
        var installed = string.Join(", ", NotGivenNames.Select(name => $"'{name}'"));
        // Rules that give their font the name of an installed family, and text in a weight that only the machine has a font of.
        var shadowing = string.Concat(InstalledNames.Select(name => FontFace(name, "Italic", "font-style: italic")));
        var shadowed = string.Concat(InstalledNames.Select(name => $"<b style=\"font-family: '{name}'\">bold</b> "));
        var html = $$"""
            <style>
              {{shadowing}}
              @font-face { font-family: Local; src: local('{{NotGivenNames[0]}}') }
              @page {
                size: 300pt 300pt; margin: 40pt;
                @top-left { content: "header without a font" }
                @top-right { content: "header"; font-family: {{installed}} }
                @bottom-center { content: counter(page); font: bold 8pt/1.2 "Nothing Here", serif }
              }
              p + p { break-before: page }
            </style>
            <p>no font named</p>
            <p style="font-family: {{installed.Replace('"', '\'')}}; font-weight: bold">installed names</p>
            <p>{{shadowed}}</p>
            <p style="font-family: Local, sans-serif">local</p>
            <p style="font-family: monospace"><code>code</code> <b>bold</b> <i>italic</i> text שלום</p>
            <svg width="100" height="20"><text x="0" y="15" font-family="{{NotGivenNames[^1]}}">drawing</text></svg>
            <img src="data:image/svg+xml;base64,{{Svg(NotGivenNames[0])}}">
            <math><mi>x</mi><mo>=</mo><mn>1</mn></math>
            <p>characters no font given has: 漢 😀</p>
            """;
        var document = new PdfDocument();

        var result = await Renderer([TestFonts.Own("Regular")]).RenderAsync(html, document);

        var pdf = Renderers.Save(document);
        PdfFonts.In(pdf).Should().NotBeEmpty().And.AllSatisfy(name => name.Should().StartWith("Pinata Testfont"));
        Renderers.Words(pdf).Should().AllSatisfy(words => words.Should().Contain("header"));
        result.MissingFontFamilies.Should().Contain(NotGivenNames).And.Contain("Nothing Here").And.NotContain(InstalledNames);
    }

    [Test]
    public async Task A_missing_family_takes_the_fallback_that_was_chosen_and_is_reported()
    {
        var renderer = Renderer([TestFonts.Own("Regular"), TestFonts.Read("SourceCodePro-Regular.otf")], fallback: "Source Code Pro");
        var document = new PdfDocument();

        var result = await renderer.RenderAsync("""
            <style>@page { @top-left { content: "header"; font: italic 8pt 'No Header Font', serif } }</style>
            <p style="font-family: Nonesuch">one</p>
            <p style="font-family: nonesuch, 'Also Missing', sans-serif">two</p>
            <p>three</p>
            """, document);

        PdfFonts.In(Renderers.Save(document)).Should().Equal("Source Code Pro");
        result.MissingFontFamilies.Should().BeEquivalentTo(["Nonesuch", "Also Missing", "No Header Font"], options => options.Using(StringComparer.OrdinalIgnoreCase));
    }

    [Test]
    public async Task A_missing_family_gives_way_to_the_next_of_its_list()
    {
        var renderer = Renderer([TestFonts.Own("Regular"), TestFonts.Read("SourceCodePro-Regular.otf")]);
        var document = new PdfDocument();

        var result = await renderer.RenderAsync("""<p style="font-family: 'Segoe UI', Nonesuch, 'Source Code Pro'">text</p>""", document);

        PdfFonts.In(Renderers.Save(document)).Should().Equal("Source Code Pro");
        result.MissingFontFamilies.Should().Equal("Segoe UI", "Nonesuch");
    }

    [Test]
    public async Task A_page_header_passes_over_a_platform_default_font_that_was_not_given()
    {
        var renderer = Renderer([TestFonts.Own("Regular"), TestFonts.Read("SourceCodePro-Regular.otf")]);

        var listed = await Renderers.RenderAsync(Header($"font-family: '{FontDefaults.DefaultFamily}', sans-serif, 'Source Code Pro'"), renderer);
        var unnamed = await Renderers.RenderAsync(Header("color: black"), renderer);

        PdfFonts.In(listed).Should().Equal("Source Code Pro");
        PdfFonts.In(unnamed).Should().Equal("Pinata Testfont");
    }

    [Test]
    [Arguments("content: '{h}'; font-family: Nonesuch", "Nonesuch")]
    [Arguments("font: italic bold 9pt/1.2 Nonesuch, 'Source Code Pro' !important", "Nonesuch")]
    [Arguments("font-family: 'One, Two', Source   Code\\ Pro", "One, Two")]
    [Arguments("font-family: 'Source Code Pro', serif", null)]
    [Arguments("font-family: var(--none)", null)]
    public async Task The_missing_families_of_a_page_header_are_reported_by_the_names_CSS_gives_them(string declarations, string? missing)
    {
        var renderer = Renderer([TestFonts.Read("SourceCodePro-Regular.otf")]);
        const string inAComment = "<!-- <style>@page { @top-left { content: 'old'; font-family: Old } }</style> -->";

        var result = await renderer.RenderAsync(inAComment + Header(declarations), new PdfDocument());

        result.MissingFontFamilies.Should().Equal(missing is null ? [] : [missing]);
    }

    [Test]
    [Arguments(":where(html) { font-family: 'Source Code Pro' }")]
    [Arguments("@layer base { html { font-family: 'Source Code Pro' } }")]
    [Arguments("* { font-family: 'Source Code Pro' }")]
    public async Task Any_rule_of_the_HTML_that_names_a_font_for_its_root_applies(string rule)
    {
        var renderer = Renderer([TestFonts.Own("Regular"), TestFonts.Read("SourceCodePro-Regular.otf")]);

        var pdf = await Renderers.RenderAsync($"<style>{rule}</style><p>text</p>", renderer);

        PdfFonts.In(pdf).Should().Equal("Source Code Pro");
    }

    [Test]
    public async Task A_character_asked_for_as_an_emoji_comes_from_a_colour_font_given()
    {
        var renderer = Renderer([TestFonts.Read("LiberationSans-Regular.ttf"), TestFonts.InColour(TestFonts.Own("Regular"))]);

        var emoji = await Renderers.RenderAsync("<p style=\"font-family: 'Liberation Sans'\">\u263A\uFE0F</p>", renderer);
        var text = await Renderers.RenderAsync("<p style=\"font-family: 'Liberation Sans'\">\u263A\uFE0E</p>", renderer);

        PdfFonts.In(emoji).Should().Contain("Pinata Testfont");
        PdfFonts.In(text).Should().Equal("Liberation Sans");
    }

    [Test]
    public async Task Without_a_chosen_fallback_the_first_font_given_is_it_and_nothing_is_missing()
    {
        var renderer = Renderer([TestFonts.Read("SourceCodePro-Regular.otf"), TestFonts.Own("Regular")]);
        var document = new PdfDocument();

        var result = await renderer.RenderAsync("""
            <style>@page { @top-left { content: "header" } }</style>
            <p>text</p><p style="font-family: system-ui, serif">generic</p>
            """, document);

        PdfFonts.In(Renderers.Save(document)).Should().Equal("Source Code Pro");
        result.MissingFontFamilies.Should().BeEmpty();
    }

    [Test]
    public async Task A_character_the_font_of_its_text_lacks_comes_from_another_font_given()
    {
        var renderer = Renderer([TestFonts.Own("Regular"), TestFonts.Read("NotoSansArabic-Regular.ttf")]);

        var pdf = await Renderers.RenderAsync("<p dir=rtl>سلام</p>", renderer);

        PdfFonts.In(pdf).Should().Contain(name => name.StartsWith("Noto Sans Arabic"));
    }

    [Test]
    [Arguments("<p>text</p>")]
    [Arguments("<div style=\"width: 9px; height: 9px; background: red\"></div>")]
    public async Task With_no_font_at_all_the_error_says_what_to_do(string html)
    {
        var document = new PdfDocument();

        var call = () => new HtmlDocumentRenderer().RenderAsync(html, document);

        (await call.Should().ThrowAsync<InvalidOperationException>()).Which.Message
            .Should().Contain("no font").And.Contain("Fonts of the options").And.Contain("@font-face").And.Contain("UseSystemFonts");
        document.PageCount.Should().Be(0);
    }

    [Test]
    public async Task A_fallback_family_that_is_not_there_is_an_error()
    {
        var call = () => Renderer([TestFonts.Own("Regular")], fallback: "Nonesuch").RenderAsync("<p>text</p>", new PdfDocument());

        await call.Should().ThrowAsync<InvalidOperationException>().WithMessage("*'Nonesuch'*Fonts of the options*");
    }

    [Test]
    public async Task System_fonts_can_be_turned_on()
    {
        var (family, fromMachine) = await FirstUsableInstalledFamilyAsync();
        var html = $"<p style=\"font-family: '{family}'\">text</p>";
        var document = new PdfDocument();

        var on = await Renderer([TestFonts.Own("Regular")], systemFonts: true).RenderAsync(html, document);
        var off = await Renderer([TestFonts.Own("Regular")]).RenderAsync(html, new PdfDocument());

        PdfFonts.In(Renderers.Save(document)).Should().Equal(fromMachine, family);
        on.MissingFontFamilies.Should().BeEmpty();
        off.MissingFontFamilies.Should().Equal(family);
    }

    [Test]
    public async Task With_system_fonts_on_a_chosen_fallback_still_takes_text_without_a_font()
    {
        var renderer = Renderer([TestFonts.Own("Regular")], fallback: "Pinata Testfont", systemFonts: true);
        var document = new PdfDocument();

        var result = await renderer.RenderAsync(
            """<style>@page { @top-left { content: "header" } }</style><p>none named</p><p style="font-family: Nonesuch">missing</p>""", document);

        PdfFonts.In(Renderers.Save(document)).Should().Equal("Pinata Testfont");
        result.MissingFontFamilies.Should().Equal("Nonesuch");
    }

    /// <summary>
    /// An installed family whose font PdfPinata can embed, with the name of that font in a PDF. Not
    /// every installed font can be, and which are installed differs from machine to machine.
    /// </summary>
    private static async Task<(string Family, string[] Fonts)> FirstUsableInstalledFamilyAsync()
    {
        var renderer = Renderer([], systemFonts: true);
        foreach (var family in FontSet.InstalledFamilyNames.Where(name => !name.Contains('\'')).Order(StringComparer.Ordinal))
        {
            try
            {
                var document = new PdfDocument();
                var result = await renderer.RenderAsync($"<style>html {{ font-family: '{family}' }}</style><p>text</p>", document);
                var fonts = PdfFonts.In(Renderers.Save(document));
                if (result.MissingFontFamilies.Count == 0 && fonts.Count == 1)
                    return (family, [.. fonts]);
            }
            catch (InvalidOperationException)
            {
            }
        }
        Skip.Test("No installed font of this machine can be embedded.");
        return default;
    }

    private static HtmlDocumentRenderer Renderer(byte[][] fonts, string? fallback = null, bool systemFonts = false)
    {
        var options = new HtmlRenderOptions { FallbackFamily = fallback, UseSystemFonts = systemFonts };
        foreach (var font in fonts)
            options.Fonts.Add(font);
        return new HtmlDocumentRenderer(options);
    }

    private static string Header(string declarations) => $"<style>@page {{ @top-left {{ content: 'header'; {declarations} }} }}</style>";

    private static string Svg(string family) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
        $"<svg xmlns='http://www.w3.org/2000/svg' width='100' height='20'><text x='0' y='15' font-family=\"{family}\">image</text></svg>"));

    private static string FontFace(string family, string file, string descriptors) =>
        $"@font-face {{ font-family: '{family}'; {descriptors}; src: url(data:font/ttf;base64,{Convert.ToBase64String(TestFonts.Own(file))}) }}";
}
