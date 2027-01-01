using System.Text;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>What a frame shows for an address. Each frame is 200 by 150 points, and stands 40 points from two edges of the page.</summary>
public class FrameTests
{
    private const string Page = "<style>body { margin: 0 } iframe, img { display: block; border: 0; width: 200pt; height: 150pt }</style>";

    private static readonly (byte, byte, byte) Red = (255, 0, 0), Blue = (0, 0, 255);

    /// <summary>A PNG of 40 by 20 pixels, red on the left and blue on the right, which is 30 by 15 points.</summary>
    private static readonly byte[] Picture = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAACgAAAAUCAIAAABwJOjsAAAAOElEQVR4nO3NoREAMAzDQMf775ziFAaooH6uU7X2SvvaesQZU4ydLhljzK2mjDHmVlPGGHMrfT4+ZjACJ7LPoMsAAAAASUVORK5CYII=");

    [Test]
    [Arguments("picture.png", "image/png")]
    [Arguments("picture.png", null)]
    [Arguments("picture", null)]
    [Arguments("picture", "application/octet-stream")]
    [Arguments("picture", "text/html")]
    [Arguments("picture?size=1&format=2", "image/png; q=1")]
    public async Task An_image_is_shown_at_its_own_size_in_the_corner(string address, string? type)
    {
        var (pdf, result) = await RenderAsync($"<iframe src='{address}'></iframe>", _ => new HtmlResource(Picture, type));

        ShouldShowThePicture(pdf, 40, 40, 30, 15);
        result.MissingResources.Should().BeEmpty();
    }

    [Test]
    [Arguments("width='40' height='20'", 40, 40, 30, 15)]
    [Arguments("width='30pt' height='15pt' viewBox='0 0 40 20'", 40, 40, 30, 15)]
    [Arguments("viewBox='0 0 40 20'", 40, 65, 200, 100)]
    [Arguments("viewBox='0 0 40 20' width='100%' height='20'", 125, 40, 30, 15)]
    public async Task An_SVG_drawing_has_its_own_size_or_fills_the_frame(string size, int left, int top, int width, int height)
    {
        var svg = Encoding.UTF8.GetBytes($"<svg xmlns='http://www.w3.org/2000/svg' {size}><title>words</title><rect width='20' height='20' fill='red'/><rect x='20' width='20' height='20' fill='blue'/></svg>");

        var (pdf, _) = await RenderAsync("<iframe src='drawing'></iframe>", _ => new HtmlResource(svg, "image/svg+xml"));

        ShouldShowThePicture(pdf, left, top, width, height);
    }

    [Test]
    public async Task An_image_shows_in_a_frame_and_in_the_page_when_both_name_it()
    {
        var asked = new List<string>();

        var (pdf, _) = await RenderAsync("<img src='picture'><iframe src='picture'></iframe><img src='picture'><iframe srcdoc=\"<body style='margin: 0'><iframe src='picture' style='border: 0'></iframe>\"></iframe>", address =>
        {
            asked.Add(address.AbsolutePath);
            return new HtmlResource(Picture);
        });

        asked.Should().Equal("/picture");
        var page = Pdfium.Render(pdf, 72)[0];
        page.At(60, 180).ShouldBeNear(Red, "the first image fills its box");
        page.At(54, 204).ShouldBeNear(Red, "the frame shows it at its own size");
        page.At(60, 300).ShouldBeNear((255, 255, 255), "the frame is empty below it");
        page.At(60, 480).ShouldBeNear(Red, "the second image fills its box");
        page.At(54, 504).ShouldBeNear(Red, "the frame in the frame shows it at its own size");
    }

    public static IEnumerable<(string Name, string? Type)> NoPages() =>
        from file in new[] { ("font.ttf", "font/ttf"), ("font", "application/octet-stream"), ("file.pdf", "application/pdf"), ("film.mp4", "video/mp4"), ("random", "application/zip"), ("cut.png", "image/png") }
        from type in new[] { file.Item2, null, "text/html", "text/css" }
        select (file.Item1, type);

    [Test]
    [MethodDataSource(nameof(NoPages))]
    public async Task What_is_neither_a_page_nor_an_image_leaves_the_frame_empty(string name, string? type)
    {
        var random = new byte[20_000];
        new Random(1).NextBytes(random);
        var content = Path.GetFileNameWithoutExtension(name) switch
        {
            "font" => TestFonts.Read("LiberationSans-Regular.ttf"),
            "file" => await Renderers.RenderAsync("<p>inside"),
            "cut" => Picture[..20],
            _ => random,
        };

        var (pdf, result) = await RenderAsync($"<iframe src='{name}'></iframe>", _ => new HtmlResource(content, type));

        ShouldBeBlank(pdf);
        result.MissingResources.Should().Equal("https://example.com/" + name);
    }

    [Test]
    [Arguments("<body style='background: red'>in the frame", "text/html", "in the frame")]
    [Arguments("<body style='background: red'>in the frame", null, "in the frame")]
    [Arguments("<body style='background: red'>in the frame", "application/xhtml+xml", "in the frame")]
    [Arguments("in the frame", "text/plain", "in the frame")]
    [Arguments("", "text/html", "")]
    public async Task A_page_is_shown(string html, string? type, string words)
    {
        foreach (var encoding in new Encoding[] { new UTF8Encoding(), new UnicodeEncoding() })
        {
            var (pdf, result) = await RenderAsync("<iframe src='page'></iframe>", _ => new HtmlResource((byte[])[.. encoding.GetPreamble(), .. encoding.GetBytes(html)], type));

            string.Join(' ', Renderers.Words(pdf)[0]).Should().Be(words);
            result.MissingResources.Should().BeEmpty();
        }
    }

    private static async Task<(byte[] Pdf, HtmlRenderResult Result)> RenderAsync(string html, Func<Uri, HtmlResource> loader)
    {
        var options = Renderers.Options(loader);
        var renderer = new HtmlDocumentRenderer(new HtmlRenderOptions
        {
            Fonts = { Renderers.Fonts[0] }, PageSize = options.PageSize, Margins = options.Margins, TimeLimit = options.TimeLimit,
            ResourceLoader = options.ResourceLoader, BaseAddress = new Uri("https://example.com/"),
        });
        var document = new PdfDocument();
        var result = await renderer.RenderAsync(Page + html, document);
        return (Renderers.Save(document), result);
    }

    private static void ShouldShowThePicture(byte[] pdf, int left, int top, int width, int height)
    {
        ShouldBeBlank(pdf, except: (left - 2, top - 2, left + width + 2, top + height + 2));
        var page = Pdfium.Render(pdf, 72)[0];
        foreach (var y in new[] { top + 2, top + height - 3 })
        {
            page.At(left + 2, y).ShouldBeNear(Red, "the left of the picture is red");
            page.At(left + width / 2 - 3, y).ShouldBeNear(Red, "the left of the picture is red");
            page.At(left + width / 2 + 2, y).ShouldBeNear(Blue, "the right of the picture is blue");
            page.At(left + width - 3, y).ShouldBeNear(Blue, "the right of the picture is blue");
        }
    }

    private static void ShouldBeBlank(byte[] pdf, (int Left, int Top, int Right, int Bottom)? except = null)
    {
        Renderers.Words(pdf).Should().ContainSingle().Which.Should().BeEmpty();
        var page = Pdfium.Render(pdf, 72)[0];
        if (except is { } drawn)
            page = page.Without(drawn.Left, drawn.Top, drawn.Right, drawn.Bottom);
        page.HasInkIn(0, 0, 595, 841).Should().BeFalse("nothing else may show");
    }
}
