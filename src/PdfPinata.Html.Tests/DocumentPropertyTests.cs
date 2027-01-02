using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using PdfPinata.Pdf.IO;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class DocumentPropertyTests
{
    private const string Described = """
        <html lang="en-GB">
        <head>
        <title>
          Invoice &amp;
          statement
        </title>
        <meta name="author" content=" Northwind ">
        <meta name="subject" content="Invoice 1001">
        <meta name="description" content="Not the subject">
        <meta name="keywords" content="invoice, January">
        </head>
        <body><p>text</p></body>
        </html>
        """;

    private static readonly Properties Nothing = new(null, null, null, null, null, null);

    private static readonly Properties OfDescribed = new("Invoice & statement", "en-GB", "Northwind", "Invoice 1001", "invoice, January", true);

    [Test]
    public async Task The_saved_file_says_what_the_HTML_says_about_itself()
    {
        var pdf = await Renderers.RenderAsync(Described);

        Read(pdf).Should().Be(OfDescribed);
    }

    [Test]
    [Arguments("<meta name='description' content='D'>")]
    [Arguments("<meta NAME='Description' content='D'><meta name='subject' content=''>")]
    [Arguments("<meta name='subject' content='  '><meta name='description' content='D'>")]
    public async Task The_description_is_the_subject_where_there_is_no_other(string html)
    {
        var pdf = await Renderers.RenderAsync(html);

        Read(pdf).Subject.Should().Be("D");
    }

    [Test]
    public async Task The_title_is_the_first_of_the_page_and_not_that_of_a_drawing()
    {
        var pdf = await Renderers.RenderAsync(
            "<body><svg width='9' height='9'><title>An icon</title></svg><title>First</title><title>Second</title>");

        Read(pdf).Title.Should().Be("First");
    }

    [Test]
    public async Task The_first_that_is_not_blank_gives_each_value()
    {
        var pdf = await Renderers.RenderAsync(
            "<title> </title><meta name='author'><meta name='subject' content=' '><meta name='keywords' content=''>" + Described
            + "<title>Later</title><meta name='author' content='Later'><meta name='subject' content='Later'><meta name='keywords' content=''>");

        Read(pdf).Should().Be(OfDescribed);
    }

    /// <summary>The check of the page marks this word wherever it is, and takes the mark out again.</summary>
    [Test]
    public async Task A_value_about_shadow_roots_is_copied_as_it_is()
    {
        var pdf = await Renderers.RenderAsync(
            "<html lang='x-shadowrootmode'><title>ShadowRootMode</title><meta name='author' content='shadowrootmode'><meta name='description' content='shadowrootmode'>");

        Read(pdf).Should().Be(new Properties("ShadowRootMode", "x-shadowrootmode", "shadowrootmode", "shadowrootmode", null, true));
    }

    [Test]
    public async Task The_page_of_a_frame_does_not_describe_the_document()
    {
        var renderer = new HtmlDocumentRenderer(Renderers.Options(_ =>
            new HtmlResource("<title>Of the frame</title><meta name='description' content='Of the frame'><p>in</p>"u8.ToArray(), "text/html")));

        var pdf = await Renderers.RenderAsync("<base href='https://example.com/'><iframe src='frame.html'></iframe>", renderer);

        Read(pdf).Should().Be(Nothing);
    }

    [Test]
    public async Task What_the_caller_set_stays()
    {
        var document = new PdfDocument();
        document.Info.Title = "mine";
        document.Info.Author = "me";
        document.Info.Subject = "my subject";
        document.Info.Keywords = "my keywords";
        document.Language = "de";

        await Renderers.Renderer.RenderAsync(Described, document);

        Read(Renderers.Save(document)).Should().Be(new Properties("mine", "de", "me", "my subject", "my keywords", null));
    }

    [Test]
    public async Task A_caller_who_does_not_want_the_title_shown_is_heeded()
    {
        var document = new PdfDocument();
        document.ViewerPreferences.DisplayDocTitle = false;

        await Renderers.Renderer.RenderAsync(Described, document);

        Read(Renderers.Save(document)).Should().Be(OfDescribed with { DisplayDocTitle = false });
    }

    [Test]
    public async Task The_first_of_several_HTML_documents_that_has_a_value_gives_it()
    {
        var document = new PdfDocument();

        await Renderers.Renderer.RenderAsync("<meta name='author' content='first'><p>one</p>", document);
        await Renderers.Renderer.RenderAsync(Described, document);
        await Renderers.Renderer.RenderAsync("<html lang='fr'><title>third</title><meta name='keywords' content='third'>", document);

        Read(Renderers.Save(document)).Should().Be(OfDescribed with { Author = "first" });
    }

    [Test]
    [Arguments("<h1>A heading</h1>")]
    [Arguments("<html lang=' '><title>  </title><meta name='author' content=' '><meta name='subject' content=''><meta name='keywords'><h1>A heading</h1>")]
    [Arguments("<svg width='9' height='9'><title>An icon</title></svg>")]
    [Arguments("<title></title><svg width='9' height='9'><title>An icon</title></svg>")]
    [Arguments("<template><title>Of a template</title><meta name='author' content='T'><meta name='subject' content='T'><meta name='description' content='T'><meta name='keywords' content='T'></template>")]
    [Arguments("<iframe srcdoc=\"<html lang='fr'><title>Of a frame</title><meta name='author' content='F'><meta name='subject' content='F'><meta name='keywords' content='F'>\"></iframe>")]
    public async Task A_value_that_the_HTML_does_not_have_is_left_out(string html)
    {
        var pdf = await Renderers.RenderAsync(html);

        Read(pdf).Should().Be(Nothing);
    }

    [Test]
    public async Task A_title_in_other_scripts_is_right_in_the_saved_file()
    {
        const string title = "\u0641\u0627\u062a\u0648\u0631\u0629 \u8acb\u6c42\u66f8 \U0001F600";

        var pdf = await Renderers.RenderAsync($"<title>{title}</title><p>text</p>");

        Read(pdf).Title.Should().Be(title);
        Pdfium.Meta(pdf, "Title").Should().Be(title);
    }

    /// <summary>What hostile HTML can give as a language is written as it is, and does not end the call.</summary>
    [Test]
    [Arguments("not a tag (\\)")]
    [Arguments("en\u0001\nGB")]
    [Arguments("\u0627\U0001F600")]
    public async Task A_language_that_is_no_language_tag_does_not_fail_the_call(string language)
    {
        var pdf = await Renderers.RenderAsync($"<html lang='{language}{new string('a', 70_000)}'><p style='hyphens: auto'>hyphenation</p>");

        Read(pdf).Language.Should().EndWith("aaa").And.HaveLength(language.Length + 70_000);
    }

    [Test]
    public async Task A_call_that_fails_while_it_draws_says_nothing_about_the_document()
    {
        var document = new PdfDocument();
        document.AddPage();
        document.PageGraphicsCreated += (_, _) => throw new NotSupportedException();

        var call = () => Renderers.Renderer.RenderAsync(Described, document);

        await call.Should().ThrowAsync<NotSupportedException>();
        Read(Renderers.Save(document)).Should().Be(Nothing);
    }

    [Test]
    public async Task A_call_that_is_cancelled_while_it_draws_says_nothing_about_the_document()
    {
        var document = new PdfDocument();
        document.AddPage();
        using var cancellation = new CancellationTokenSource();
        document.PageGraphicsCreated += (_, _) => cancellation.Cancel();

        var call = () => Renderers.Renderer.RenderAsync(Described, document, cancellation.Token);

        await call.Should().ThrowAsync<OperationCanceledException>();
        Read(Renderers.Save(document)).Should().Be(Nothing);
    }

    [Test]
    public async Task A_call_that_passes_a_limit_says_nothing_about_the_document()
    {
        var options = new HtmlRenderOptions { PageLimit = 1 };
        foreach (var font in Renderers.Fonts)
            options.Fonts.Add(font);
        var document = new PdfDocument();
        document.AddPage();

        var call = () => new HtmlDocumentRenderer(options).RenderAsync(Described + "<p style='break-before: page'>two</p>", document);

        await call.Should().ThrowAsync<HtmlRenderLimitException>();
        Read(Renderers.Save(document)).Should().Be(Nothing);
    }

    /// <summary>PdfPinata throws on these through its own properties, which must not end a call that has drawn its pages.</summary>
    [Test]
    public async Task An_opened_file_with_entries_of_the_wrong_kind_keeps_them()
    {
        var source = new PdfDocument();
        source.AddPage();
        source.Info.Elements.SetInteger("/Author", 5);
        source.Internals.Catalog.Elements.SetInteger("/Lang", 5);
        source.Internals.Catalog.Elements.SetInteger("/ViewerPreferences", 5);
        var document = PdfReader.Open(new MemoryStream(Renderers.Save(source)), PdfDocumentOpenMode.Modify);

        await Renderers.Renderer.RenderAsync(Described, document);

        document.PageCount.Should().Be(2);
        document.Info.Title.Should().Be("Invoice & statement");
        document.Info.Elements.GetInteger("/Author").Should().Be(5);
        document.Internals.Catalog.Elements.GetInteger("/Lang").Should().Be(5);
        document.Internals.Catalog.Elements.GetInteger("/ViewerPreferences").Should().Be(5);
    }

    /// <summary>What the saved file holds, with null for an entry that is not there.</summary>
    private static Properties Read(byte[] pdf)
    {
        using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        var info = document.Info.Elements;
        var catalog = document.Internals.Catalog.Elements;
        var preferences = catalog.GetDictionary("/ViewerPreferences");
        return new Properties(
            Text(info, "/Title"), Text(catalog, "/Lang"), Text(info, "/Author"), Text(info, "/Subject"), Text(info, "/Keywords"),
            preferences is null ? null : preferences.Elements.GetBoolean("/DisplayDocTitle"));

        static string? Text(PdfDictionary.DictionaryElements entries, string key) => entries.ContainsKey(key) ? entries.GetString(key) : null;
    }

    private sealed record Properties(string? Title, string? Language, string? Author, string? Subject, string? Keywords, bool? DisplayDocTitle);
}
