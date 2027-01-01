using System.Net;
using System.Text;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>As in a browser, an SVG drawing that is used as an image loads nothing, and one that is a document loads the images it names.</summary>
public class SvgImageTests
{
    private const string Folder = "https://example.com/", Drawing = Folder + "drawing.svg", Picture = Folder + "picture.png";

    private static readonly (byte, byte, byte) Red = (255, 0, 0), Blue = (0, 0, 255);

    private static readonly byte[] RedPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg==");

    private static readonly string Carried = Data("image/svg+xml", Svg($"<image href='{Picture}' y='50' width='50' height='50'/>"));

    // The engine reads a count from byte 128 of a colour profile, and makes a list of that length before it looks further.
    // As ASCII that is gigabytes. As bytes over 127 it is a negative number, which the engine refuses.
    private static readonly string CarriedAsProfile = Data("image/svg+xml", $"<!--{new string('\u00e9', 99)}-->" + Svg($"<image href='{Picture}'/>"));

    private static readonly Dictionary<string, string> Images = new()
    {
        ["img"] = $"<img src='{Drawing}'>",
        ["img that carries it"] = $"<img src='{Carried}'>",
        ["background"] = $"<div style=\"height: 200px; background: url('{Drawing}')\"></div>",
        ["background that carries it"] = $"<div style=\"height: 200px; background: url({Carried})\"></div>",
        ["object-fit"] = $"<img src='{Drawing}' style='width: 200px; height: 50px; object-fit: cover; object-position: top'>",
        ["content"] = $"<style>p::before {{ content: url('{Drawing}') }}</style><p>x",
        ["image in an inline SVG"] = Inline($"<image href='{Drawing}' width='50' height='100'/>"),
        ["image in an inline SVG that carries it"] = Inline($"<image href='{Carried}' width='50' height='100'/>"),
        ["colour profile in an inline SVG that carries it"] = Inline($"<color-profile name='p' href='{CarriedAsProfile}'/><image href='{Carried}' width='50' height='100'/>"),
        ["the same by xlink, with character references"] = Inline($"<image xlink:href='{Carried.Replace(":", "&colon;").Replace("a", "&#97;")}' width='50' height='100'/>"),
        ["the same in a page that carries its frames"] = Framed(Framed(Inline($"<image href='{Carried}' width='50' height='100'/>"))),
        ["the same in a frame by data: URI"] = $"<iframe height=300 src='{Data("text/html", Inline($"<image href='{Carried}' width='50' height='100'/>"))}'></iframe>",
        ["image in an SVG image that carries it"] = $"<img src='{Data("image/svg+xml", Svg($"<image href='{Carried}' width='50' height='100'/>"))}'>",
    };

    private static readonly Dictionary<string, string> Documents = new()
    {
        ["object"] = $"<object data='{Drawing}'></object>",
        ["object that carries it"] = $"<object data='{Carried}'></object>",
        ["embed"] = $"<embed src='{Drawing}'>",
        ["frame"] = $"<iframe height=300 src='{Drawing}'></iframe>",
        ["object in a frame"] = Framed("<base href='https://example.com/a/'><object data='../drawing.svg'></object>"),
    };

    public static IEnumerable<string> ImageKinds() => Images.Keys;

    public static IEnumerable<string> DocumentKinds() => Documents.Keys;

    [Test]
    [MethodDataSource(nameof(ImageKinds))]
    public async Task A_drawing_used_as_an_image_loads_nothing(string kind)
    {
        foreach (var names in new[] { "href", "xlink:href" })
        {
            var (asked, result, page) = await RenderAsync(Images[kind], $"<image {names}='picture.png' y='50' width='50' height='50'/>");

            asked.Should().NotContain(Picture);
            page.BoundsOf(Blue).Should().NotBeNull("the rest of the drawing shows");
            page.BoundsOf(Red).Should().BeNull("the picture does not");
            result.RefusedResources.Concat(result.MissingResources).Should().BeEmpty("a browser does not load it either");
        }
    }

    [Test]
    [MethodDataSource(nameof(DocumentKinds))]
    public async Task A_drawing_that_is_a_document_loads_the_images_it_names(string kind)
    {
        var (asked, result, page) = await RenderAsync(Documents[kind], "<image href='picture.png' y='50' width='50' height='50'/>");

        asked.Should().Contain(Picture).And.OnlyHaveUniqueItems();
        page.BoundsOf(Blue).Should().NotBeNull();
        page.BoundsOf(Red).Should().NotBeNull();
        result.MissingResources.Should().BeEmpty();
    }

    [Test]
    [Arguments("<image href='inner.svg' y='50' width='50' height='50'/>")]
    [Arguments("<image href='{0}' y='50' width='50' height='50'/>")]
    public async Task An_image_of_a_document_loads_nothing(string image)
    {
        var (asked, _, page) = await RenderAsync($"<object data='{Drawing}'></object>", string.Format(image, Carried));

        asked.Should().NotContain(Picture);
        page.BoundsOf(Red).Should().BeNull();
    }

    /// <summary>The engine reads a data: URI with what follows a number sign in it.</summary>
    [Test]
    public async Task A_drawing_is_not_a_document_because_another_one_starts_as_it_does()
    {
        const string start = "data:image/svg+xml,<svg xmlns='http://www.w3.org/2000/svg' width='50' height='50'><rect width='50' height='50' fill='#";

        var (asked, _, _) = await RenderAsync($"<object data=\"{start}00f'/></svg>\"></object><img src=\"{start}0f0'/><image href='{Picture}' width='9' height='9'/></svg>\">", "");

        asked.Should().BeEmpty();
    }

    /// <summary>Its style sheet takes more than half of the brackets that a call may have.</summary>
    [Test]
    public async Task A_page_that_is_written_anew_is_not_counted_twice()
    {
        var css = $"<style>p {{ --a: {string.Concat(Enumerable.Repeat("()", 25_000))} }}</style>";

        var (asked, _, page) = await RenderAsync(css + Inline($"<image href='{Carried}' width='50' height='100'/>"), "");

        asked.Should().BeEmpty();
        page.BoundsOf(Blue).Should().NotBeNull();
    }

    [Test]
    [Arguments("<feImage href='picture.png'/>")]
    [Arguments("<color-profile href='picture.png' name='p'/>")]
    [Arguments("<style>@import 'picture.png'; @font-face { font-family: f; src: url(picture.png) } rect { fill: url(picture.png#a) }</style>")]
    public async Task Nothing_else_in_a_drawing_is_loaded(string content)
    {
        var (asked, _, _) = await RenderAsync(Images["img"], $"<filter id='f'>{content}</filter><text filter='url(#f)' font-family='f'>x</text>");

        asked.Should().Equal(Drawing);
    }

    [Test]
    public async Task What_a_document_type_declares_is_not_loaded_either()
    {
        const string declared = "<!DOCTYPE svg [<!ENTITY e 'https://example.com/picture.png'><!ATTLIST image href CDATA 'https://example.com/picture.png'>]>";
        var (asked, _, page) = await RenderAsync(Images["img"], "<image href='&e;' y='50' width='50' height='50'/><image y='50' width='50' height='50'/>", declared);

        asked.Should().Equal(Drawing);
        page.BoundsOf(Blue).Should().NotBeNull();
    }

    [Test]
    [Arguments("img")]
    [Arguments("image in an inline SVG")]
    public async Task A_drawing_shows_the_images_that_it_carries(string kind)
    {
        var (_, _, page) = await RenderAsync(Images[kind],
            $"<image href='picture.png' width='1' height='1'/><image href='{Data("image/png", RedPng)}' y='50' width='50' height='50'/>");

        page.BoundsOf(Red).Should().NotBeNull();
    }

    /// <summary>The page is written anew when an image that it carries has to change.</summary>
    [Test]
    [Arguments("<!DOCTYPE html>")]
    [Arguments("")]
    [Arguments("<!DOCTYPE html PUBLIC '-//W3C//DTD HTML 4.01 Transitional//EN' 'http://www.w3.org/TR/html4/loose.dtd'>")]
    public async Task Taking_a_reference_out_changes_nothing_else_of_the_page(string doctype)
    {
        const string rest = """
            <title>t</title><style>td > p { color: #0000ff } [data-mode] { font-weight: bold }</style>
            <table style="font-size: 20pt"><tr><td>a &amp; b &lt; c<td><p data-mode=x>cell</table><font size=5>font ShadowRootMode</font>
            <div><template shadowrootmode="closed"><style>b { color: #ff0000 }</style><b>shadow</b><slot></slot></template>light</div><pre>

            a  b</pre><textarea>
            x</textarea>
            """;
        foreach (var lineEnding in new[] { "\n", "\r\n" })
        {
            var page = doctype + rest.ReplaceLineEndings(lineEnding);
            var with = await Renderers.RenderAsync(page + Inline($"<image href='{Carried}' width='50' height='100'/>"));
            var without = await Renderers.RenderAsync(page + Inline($"<image href='{Data("image/svg+xml", Svg(""))}' width='50' height='100'/>"));

            Pdfium.Render(with, 72)[0].PercentDifferentFrom(Pdfium.Render(without, 72)[0]).Should().Be(0);
            Renderers.Words(with).Should().BeEquivalentTo(Renderers.Words(without));
        }
    }

    private static async Task<(IReadOnlyList<string> Asked, HtmlRenderResult Result, PageImage Page)> RenderAsync(string html, string content, string doctype = "")
    {
        var asked = new List<string>();
        var renderer = new HtmlDocumentRenderer(Renderers.Options(address =>
        {
            asked.Add(address.AbsoluteUri);
            return new HtmlResource(address.AbsolutePath switch
            {
                "/drawing.svg" => Encoding.UTF8.GetBytes(doctype + Svg(content)),
                "/inner.svg" => Encoding.UTF8.GetBytes(Svg("<image href='picture.png' width='50' height='50'/>")),
                _ => RedPng,
            });
        }));
        var document = new PdfDocument();
        var result = await renderer.RenderAsync(html, document);
        return (asked, result, Pdfium.Render(Renderers.Save(document), 72)[0]);
    }

    private static string Svg(string content) =>
        $"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='50' height='100'><rect width='50' height='50' fill='#0000ff'/>{content}</svg>";

    private static string Inline(string content) => $"<svg width='50' height='100'>{content}</svg>";

    private static string Framed(string html) => $"<iframe height=300 srcdoc='{WebUtility.HtmlEncode(html)}'></iframe>";

    private static string Data(string type, string content) => Data(type, Encoding.UTF8.GetBytes(content));

    private static string Data(string type, byte[] content) => $"data:{type};base64,{Convert.ToBase64String(content)}";
}
