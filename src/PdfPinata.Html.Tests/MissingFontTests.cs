using System.Text;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using PeachBrackets;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// That a caller learns of each family that text asked for and did not get, and of no other. The
/// engine treats the default family of the platform in a way of its own, so each case is tried with that one too.
/// </summary>
public class MissingFontTests
{
    private const string First = "Pinata Testfont", Second = "Source Code Pro", Third = "Pinata Morefont";

    private const string SvgText = "<svg width='100' height='20'><text y='15'>letters</text></svg>";

    private const string DrawingInData = "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='100' height='20'%3E%3Ctext y='15' font-family%3D'{0}'%3Eletters%3C/text%3E%3C/svg%3E";

    /// <summary>What a document can name the family <c>{0}</c> in, for text that it shows.</summary>
    public static IEnumerable<Func<(string, string)>> Uses()
    {
        foreach (var use in new[]
        {
            "<p style=\"font-family: '{0}', serif\">letters</p>",
            "<p style=\"font-family: '{0}', 'Source Code Pro'\">letters</p>",
            "<svg width='100' height='20'><text y='15' font-family='{0}'>letters</text></svg>",
            "<svg width='100' height='20'><text y='15' font-family=\"'{0}', 'Source Code Pro'\">letters</text></svg>",
            "<svg width='100' height='20' font-family=\"&quot;{0}&quot;, serif\"><g><text y='15'>letters</text></g></svg>",
            "<svg width='100' height='20' font-family='{0}'><svg><text y='15'>letters</text></svg></svg>",
            "<style>svg {{ font-family: {0} }}</style>" + SvgText,
            "<svg width='100' height='20'><text y='15' style=\"font: bold 9pt/1.2 {0}, serif\">letters</text></svg>",
            "<style>text {{ font-family: {0} }}</style>" + SvgText,
            "<style>text {{ font: italic 12px '{0}' !important }}</style>" + SvgText,
            "<style>:root {{ --stack: '{0}', 'Source Code Pro' }} text {{ font-family: var(--stack) }}</style>" + SvgText,
            "<style>text {{ font-family: var(--none, '{0}') }}</style>" + SvgText,
            "<link rel='stylesheet' href='https://example.com/linked.css'>" + SvgText,
            "<style>@import 'https://example.com/importing.css';</style>" + SvgText,
            "<img src='https://example.com/drawing.svg'>",
            "<div style=\"height: 30px; background: url('https://example.com/drawing.svg')\"></div>",
            "<iframe srcdoc=\"<svg width='100' height='20'><text y='15' font-family='{0}'>letters</text></svg>\"></iframe>",
            "<iframe src=\"data:text/html,%3Csvg width='100' height='20'%3E%3Ctext y='15' font-family%3D'{0}'%3Eletters%3C/text%3E%3C/svg%3E\"></iframe>",
            "<svg width='100' height='20'><image width='100' height='20' href=\"" + DrawingInData + "\"/></svg>",
            "<img src='https://example.com/holding-a-drawing.svg'>",
            "<iframe src='https://example.com/frame.html'></iframe>",
            "<iframe src='https://example.com/drawing.svg'></iframe>",
            "<object data='https://example.com/drawing.svg'></object>",
            "<style>@page {{ @top-left {{ content: 'letters'; font-family: '{0}', serif }} }}</style>",
            "<style>@page {{ font: 9pt '{0}'; @top-left {{ content: 'letters' }} }}</style>",
            "<style>:root {{ --stack: '{0}', serif }} @page {{ @top-left {{ content: 'letters'; font-family: var(--stack) }} }}</style>",
            "<style>:root {{ --brand: '{0}'; --stack: var(--brand), serif }} @page {{ @top-left {{ content: 'letters'; font: 9pt var(--stack) }} }}</style>",
            "<style>@page {{ @top-left {{ content: 'letters'; font-family: var(--none, '{0}') }} }}</style>",
            "<link rel='stylesheet' href='https://example.com/page.css'>",
            "<style>@import 'https://example.com/importing-page.css';</style>",
        })
        {
            yield return () => (use, "Nonesuch Sans");
            yield return () => (use, FontDefaults.DefaultFamily);
        }
    }

    [Test]
    [MethodDataSource(nameof(Uses))]
    public async Task A_missing_family_that_text_asks_for_is_reported(string use, string family)
    {
        var (missing, _) = await RenderAsync(string.Format(use, family), family);

        missing.Should().Equal(family);
    }

    /// <summary>What a document can name the family <c>{0}</c> in, with no text that asks for it.</summary>
    public static IEnumerable<Func<(string, string)>> Mentions()
    {
        foreach (var mention in new[]
        {
            "<p>Set the property font-family: '{0}' for this.</p>",
            "<!-- <style>text {{ font-family: '{0}' }}</style> -->" + SvgText,
            "<style>.unused {{ font-family: '{0}' }}</style>" + SvgText,
            "<style>.unused {{ font-family: '{0}' }}</style><p>letters</p>",
            "<style>@media screen {{ text {{ font-family: '{0}' }} }}</style>" + SvgText,
            "<svg width='100' height='20' font-family='{0}'><rect width='10' height='10'/></svg>",
            "<svg width='100' height='20'><text y='15' font-family='{0}' style='display: none'>letters</text></svg>",
            "<svg width='100' height='20'><text y='15' font-family='{0}' style='font-family: Source Code Pro'>letters</text></svg>",
            "<style>:root {{ --stack: '{0}' }}</style>" + SvgText,
            "<style>:root {{ --stack: '{0}' }} @page {{ @top-left {{ content: 'letters'; color: var(--stack) }} }}</style>",
        })
        {
            yield return () => (mention, "Nonesuch Sans");
            yield return () => (mention, FontDefaults.DefaultFamily);
        }
    }

    [Test]
    [MethodDataSource(nameof(Mentions))]
    public async Task A_family_that_no_text_asks_for_is_not_reported(string mention, string family)
    {
        var (missing, _) = await RenderAsync(string.Format(mention, family), family);

        missing.Should().BeEmpty();
    }

    /// <summary>What the engine reads as text can hold the name. A file that it does not read so cannot.</summary>
    [Test]
    [Arguments("<iframe src='https://example.com/file.bin'></iframe><p>letters</p><iframe srcdoc='<p>letters</p>'></iframe>")]
    [Arguments("<img src='https://example.com/file.bin'><iframe src='https://example.com/page.html'></iframe>")]
    public async Task What_looks_like_a_family_in_a_file_that_is_not_text_is_not_reported(string html)
    {
        foreach (var family in new[] { "Nonesuch Sans", FontDefaults.DefaultFamily })
        {
            var (missing, _) = await RenderAsync(html, family);

            missing.Should().BeEmpty();
        }
    }

    [Test]
    public async Task A_family_of_a_page_rule_that_no_page_uses_is_not_reported()
    {
        foreach (var family in new[] { "Nonesuch Sans", FontDefaults.DefaultFamily })
        {
            var (missing, _) = await RenderAsync(
                $"<style>@page unused {{ @top-left {{ content: 'x'; font-family: '{family}' }} }} @page {{ @top-left {{ font-family: '{family}' }} }}</style>");

            missing.Should().BeEmpty();
        }
    }

    [Test]
    [Arguments("text { font-family: SERIF }")]
    [Arguments("text { font-family: 'source code pro', serif }")]
    [Arguments("text { font-family: Source   Code\\ Pro }")]
    [Arguments("text { font-family: '\\53 ource Code Pro' }")]
    [Arguments("@page { @top-left { content: 'x'; font: 9pt Source Code Pro } }")]
    public async Task A_family_that_is_there_is_not_reported(string rule)
    {
        var (missing, fonts) = await RenderAsync($"<style>{rule}</style>{SvgText}");

        missing.Should().BeEmpty();
        fonts.Should().NotBeEmpty();
    }

    /// <summary>The engine does not read var() in a page rule, so the header is not set in the font that it names.</summary>
    [Test]
    public async Task A_page_header_that_asks_for_a_font_with_var_and_does_not_get_it_is_reported()
    {
        var (missing, fonts) = await RenderAsync(
            "<style>:root { --stack: Nonesuch, 'Source Code Pro' } @page { @top-left { content: 'x'; font-family: var(--stack) } @top-right { content: 'x'; font-family: var(--stack) } }</style>");

        missing.Should().Equal("Nonesuch", "var(--stack)");
        fonts.Should().Equal(First);
    }

    [Test]
    [Arguments(":root { --accent: red } @page { @top-left { content: 'x'; color: var(--accent); font-family: 'Source Code Pro' } }")]
    [Arguments("@page { @top-left { content: 'x'; font-family: var(--none); font-family: 'Source Code Pro' } }")]
    public async Task A_page_header_that_gets_its_font_is_not_reported_for_a_var_that_is_not_in_its_font(string css)
    {
        var (missing, fonts) = await RenderAsync($"<style>{css}</style>");

        missing.Should().BeEmpty();
        fonts.Should().Equal(Second);
    }

    [Test]
    [Arguments("@media screen { :root { --brand: Other } }")]
    [Arguments("html.dark, .other :root { --brand: Other }")]
    [Arguments("/* :root { --brand: Other } */ p { --brand: Other }")]
    public async Task A_page_header_takes_its_var_from_the_root_as_it_is_printed(string other)
    {
        var (missing, _) = await RenderAsync(
            $"<style>:root {{ --brand: 'Source Code Pro' }} {other} @page {{ @top-left {{ content: 'x'; font-family: var(--brand) }} }}</style>");

        missing.Should().Equal("var(--brand)");
    }

    [Test]
    public async Task A_page_header_whose_var_cannot_be_worked_out_is_reported_by_the_var()
    {
        foreach (var root in new[] { "html.dark { --brand: 'Source Code Pro' }", $":root {{ --brand: {new string('x', 100_000)} }}", ":root { --brand: var(--brand) }" })
        {
            var (missing, _) = await RenderAsync($"<style>{root} @page {{ @top-left {{ content: 'x'; font-family: var(--brand) }} }}</style>");

            missing.Should().Equal(["var(--brand)"], root[..Math.Min(root.Length, 40)]);
        }
    }

    /// <summary>On a machine with no fonts this took some other font of the options, and elsewhere it cannot fail.</summary>
    [Test]
    public async Task With_the_fonts_of_a_machine_that_has_none_text_takes_the_fallback_though_SVG_text_names_the_default_family()
    {
        var options = new HtmlRenderOptions { UseSystemFonts = true, FallbackFamily = Second };
        foreach (var font in new[] { TestFonts.Own("Regular"), TestFonts.Read("SourceCodePro-Regular.otf"), TestFonts.Own("Regular", Third) })
            options.Fonts.Add(font);

        var pdf = await Renderers.RenderAsync($"<svg width='100' height='20'><text font-family='{FontDefaults.DefaultFamily}'></text></svg><p style='font-family: Other'>word</p>",
            new HtmlDocumentRenderer(options));

        PdfFonts.In(pdf).Should().Equal(Second);
    }

    [Test]
    [Arguments("<svg width='100' height='20'><text y='15' font-family=\"'{0}', 'Source Code Pro'\">two words</text></svg>")]
    [Arguments("<svg width='100' height='20'><text y='15' font-family=\"Nonesuch, '{0}', serif, 'Source Code Pro'\">two words</text></svg>")]
    [Arguments("<style>text {{ font: 9pt '{0}', Source Code Pro }}</style><svg width='100' height='20'><text y='15'>two words</text></svg>")]
    [Arguments("<img src='https://example.com/drawing.svg'>")]
    [Arguments("<style>@page {{ @top-left {{ content: 'two words'; font-family: '{0}', sans-serif, 'Source Code Pro' }} }}</style>")]
    [Arguments("<link rel='stylesheet' href='https://example.com/page.css'>")]
    [Arguments("<p style=\"font-family: '{0}', 'Source Code Pro'\">two words</p>")]
    public async Task A_list_goes_on_from_a_family_that_is_missing_to_its_next_family(string use)
    {
        foreach (var family in new[] { "Nonesuch Sans", FontDefaults.DefaultFamily })
        {
            var (missing, fonts) = await RenderAsync(string.Format(use, family), $"{family}', '{Second}");

            fonts.Should().Equal([Second], family);
            missing.Should().Contain(family);
        }
    }

    [Test]
    public async Task Lists_of_SVG_text_that_start_with_the_same_missing_family_each_go_on_to_their_own_next_family()
    {
        foreach (var family in new[] { "Nonesuch Sans", FontDefaults.DefaultFamily })
        {
            static string Text(string families) => $"<svg width='100' height='20'><text y='15' font-family=\"{families}\">word</text></svg>";

            var (missing, fonts) = await RenderAsync(Text($"'{family}', '{Second}'") + Text($"'{family}', '{Third}'") + Text("Other") + Text($"'{family}'"));

            fonts.Should().BeEquivalentTo([First, Second, Third], family);
            missing.Should().BeEquivalentTo([family, "Other"]);
        }
    }

    [Test]
    public async Task HTML_text_with_no_family_that_is_there_takes_the_fallback_whatever_another_list_goes_on_to()
    {
        foreach (var family in new[] { "Nonesuch Sans", FontDefaults.DefaultFamily })
        {
            var (_, fonts) = await RenderAsync(
                $"<style>@page {{ @top-left {{ content: 'x'; font-family: '{family}', '{Second}' }} }}</style><p style='font-family: Other'>word</p>");

            fonts.Should().Equal([First, Second], family);
        }
    }

    private static async Task<(IReadOnlyList<string> Missing, IReadOnlyList<string> Fonts)> RenderAsync(string html, string family = "")
    {
        var files = new Dictionary<string, string>
        {
            ["/linked.css"] = $"text {{ font-family: '{family}' }}",
            ["/page.html"] = "<p>letters</p>",
            ["/importing.css"] = "@import 'linked.css';",
            ["/page.css"] = $"/* @page */ @page {{ @top-left {{ content: 'letters'; font-family: '{family}' }} }}",
            ["/frame.html"] = $"<svg width='100' height='20'><text y='15' font-family=\"'{family}'\">letters</text></svg>",
            ["/file.bin"] = $"\0\u0001 font-family: '{family}'; <text>",
            ["/importing-page.css"] = "@import 'page.css';",
            ["/holding-a-drawing.svg"] = $"<svg xmlns='http://www.w3.org/2000/svg' width='100' height='20'><image width='100' height='20' href=\"{string.Format(DrawingInData, family)}\"/></svg>",
            ["/drawing.svg"] = $"<svg xmlns='http://www.w3.org/2000/svg' width='100' height='20'><text y='15' font-family=\"'{family}'\">letters</text></svg>",
        };
        var options = new HtmlRenderOptions
        {
            ResourceLoader = (address, _) => ValueTask.FromResult(new HtmlResource(Encoding.UTF8.GetBytes(files[address.AbsolutePath]))),
        };
        options.Fonts.Add(TestFonts.Own("Regular"));
        options.Fonts.Add(TestFonts.Read("SourceCodePro-Regular.otf"));
        options.Fonts.Add(TestFonts.Own("Regular", Third));
        var document = new PdfDocument();
        var result = await new HtmlDocumentRenderer(options).RenderAsync(html, document);
        return (result.MissingFontFamilies, PdfFonts.In(Renderers.Save(document)).Select(name => name.Split(',')[0]).Distinct().Order(StringComparer.Ordinal).ToArray());
    }
}
