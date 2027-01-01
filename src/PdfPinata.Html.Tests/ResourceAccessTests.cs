using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class ResourceAccessTests
{
    private static readonly (byte, byte, byte) Red = (255, 0, 0);

    /// <summary>A PNG of one red pixel.</summary>
    private static readonly byte[] RedPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg==");

    [Test]
    public async Task By_default_no_reference_makes_a_network_request()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var folder = new Uri($"http://{server.LocalEndpoint}/");

        foreach (var (kind, address, html, isLoaded) in References.To(folder))
        {
            var result = await Renderers.Renderer.RenderAsync(html, new PdfDocument());

            server.Pending().Should().BeFalse("{0} may not reach the network", kind);
            result.RefusedResources.Should().BeEquivalentTo(isLoaded ? [address] : Array.Empty<string>(), "of {0}", kind);
            result.MissingResources.Should().NotContain(missing => missing.Contains("127.0.0.1"), "of {0}", kind);
        }

        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)server.LocalEndpoint);
        server.Pending().Should().BeTrue("the server sees a connection when there is one");
    }

    /// <summary>Each file is there and would show: an image is red, a style sheet, a page and an SVG image draw red, and a font is one the HTML names.</summary>
    [Test]
    public async Task By_default_no_reference_reads_a_file()
    {
        // The engine reads the background attribute in lower case, which is another name on Linux.
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "pdfpinata-html-" + Guid.NewGuid().ToString("N")));
        try
        {
            foreach (var extension in new[] { "png", "svg", "css", "html", "ttf", "js", "mp4", "mp3", "dtd" })
                await File.WriteAllBytesAsync(Path.Combine(folder.FullName, "resource." + extension), Visible("resource." + extension));
            var reading = new HtmlDocumentRenderer(Renderers.Options(address => new HtmlResource(File.ReadAllBytes(address.LocalPath))));

            foreach (var (kind, _, html, isLoaded) in References.To(new Uri(folder.FullName + Path.DirectorySeparatorChar)))
            {
                var without = await PageAsync(html, Renderers.Renderer);
                var document = new PdfDocument();
                var result = await Renderers.Renderer.RenderAsync(html, document);

                without.BoundsOf(Red).Should().BeNull("{0} may not read a file", kind);
                PdfFonts.In(Renderers.Save(document)).Should().NotContain(name => name.Contains("Pinata"), "{0} may not read a file", kind);
                result.RefusedResources.Should().HaveCount(isLoaded ? 1 : 0, "of {0}", kind);
                // Of the kinds that are loaded, these change no colour of this page.
                if (isLoaded && kind is not ("shape-outside" or "mask" or "SVG feImage" or "@font-face"))
                    (await PageAsync(html, reading)).BoundsOf(Red).Should().NotBeNull("the file of {0} would show if it were read", kind);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Test]
    public async Task The_loader_is_asked_for_each_resource_once_and_what_it_gives_is_used()
    {
        foreach (var (kind, address, html, isLoaded) in References.To(new Uri("https://example.com/files/")))
        {
            var asked = new List<string>();
            var renderer = new HtmlDocumentRenderer(Renderers.Options(uri =>
            {
                asked.Add(uri.AbsoluteUri);
                return new HtmlResource(Visible(uri.AbsolutePath));
            }));

            var result = await renderer.RenderAsync(html + html, new PdfDocument());

            asked.Should().BeEquivalentTo(isLoaded ? [address] : Array.Empty<string>(), "of {0}", kind);
            result.RefusedResources.Should().BeEmpty("of {0}", kind);
        }
    }

    [Test]
    public async Task What_was_refused_and_what_was_missing_is_told_apart_and_the_rest_is_drawn()
    {
        var renderer = new HtmlDocumentRenderer(Renderers.Options(address => address.AbsolutePath switch
        {
            "/there.png" => new HtmlResource(RedPng),
            "/broken.png" or "/broken-too.png" or "/broken.svg" => new HtmlResource("<html>Not found"u8.ToArray()),
            "/secret.png" or "/secret.css" => HtmlResource.Refused,
            _ => HtmlResource.Missing,
        }));
        const string html = """
            <base href="https://example.com/">
            <link rel="stylesheet" href="secret.css"><link rel="stylesheet" href="gone.css">
            <p>before</p><img src="secret.png"><img src="secret.png"><img src="gone.png"><img src="broken.png"><img src="broken-too.png"><img src="broken.svg">
            <svg width="50" height="50"><image href="gone-too.png" width="50" height="50" /></svg>
            <img src="data:image/png;base64,AAAA"><img src="there.png" width="50" height="50"><p>after</p>
            """;
        var document = new PdfDocument();

        var result = await renderer.RenderAsync(html, document);

        result.RefusedResources.Should().BeEquivalentTo("https://example.com/secret.css", "https://example.com/secret.png");
        result.MissingResources.Should().BeEquivalentTo("https://example.com/gone.css", "https://example.com/gone.png", "https://example.com/broken.png",
            "https://example.com/broken-too.png", "https://example.com/broken.svg", "https://example.com/gone-too.png", "data:image/png;base64,AAAA");
        var pdf = Renderers.Save(document);
        Renderers.Words(pdf).Should().ContainSingle().Which.Should().Equal("before", "after");
        Pdfium.Render(pdf, dpi: 72)[0].BoundsOf(Red).Should().NotBeNull();
    }

    [Test]
    public async Task A_relative_reference_is_resolved_against_the_base_address()
    {
        const string html = """<img src="a.png"><img src="/b.png"><link rel="stylesheet" href="../css/c.css">""";
        var asked = new List<string>();
        var options = Renderers.Options(address => { asked.Add(address.AbsoluteUri); return HtmlResource.Missing; });

        var withoutLoader = await Renderers.Renderer.RenderAsync(html, new PdfDocument());
        var withoutBase = await new HtmlDocumentRenderer(options).RenderAsync(html, new PdfDocument());
        asked.Should().BeEmpty("there is nothing to resolve the references against");
        await new HtmlDocumentRenderer(new HtmlRenderOptions
        {
            Fonts = { Renderers.Fonts[0] }, ResourceLoader = options.ResourceLoader, BaseAddress = new Uri("https://example.com/site/"),
        }).RenderAsync(html, new PdfDocument());

        withoutLoader.RefusedResources.Should().BeEquivalentTo("a.png", "b.png", "css/c.css");
        withoutBase.MissingResources.Should().BeEquivalentTo("a.png", "b.png", "css/c.css");
        asked.Should().BeEquivalentTo("https://example.com/site/a.png", "https://example.com/b.png", "https://example.com/css/c.css");
    }

    [Test]
    public async Task An_exception_of_the_loader_reaches_the_caller_whatever_asked_for_the_resource()
    {
        var renderer = new HtmlDocumentRenderer(Renderers.Options(_ => throw new TimeoutException("the store is down")));

        foreach (var (kind, _, html, _) in References.To(new Uri("https://example.com/")).Where(reference => reference.IsLoaded))
        {
            var document = new PdfDocument();
            var call = () => renderer.RenderAsync(html, document);

            (await call.Should().ThrowExactlyAsync<TimeoutException>("of {0}", kind)).WithMessage("the store is down");
            document.PageCount.Should().Be(0);
        }
    }

    /// <summary>The call waits for it on its own thread, and tells the engine that nothing may go on elsewhere.</summary>
    [Test]
    public async Task A_loader_that_answers_later_and_on_another_thread_gives_what_one_that_answers_at_once_does()
    {
        var atOnce = new HtmlDocumentRenderer(Renderers.Options(address => new HtmlResource(Visible(Path.GetFileName(address.AbsolutePath)))));
        var options = new HtmlRenderOptions
        {
            PageSize = Renderers.Options().PageSize, Margins = Renderers.Options().Margins,
            ResourceLoader = async (address, stop) =>
            {
                await Task.Delay(10, stop).ConfigureAwait(false);
                return new HtmlResource(Visible(Path.GetFileName(address.AbsolutePath)));
            },
        };
        foreach (var font in Renderers.Fonts)
            options.Fonts.Add(font);
        var later = new HtmlDocumentRenderer(options);

        foreach (var (kind, _, html, _) in References.To(new Uri("https://example.com/")))
        {
            var (page, expected) = (await PageAsync(html, later), await PageAsync(html, atOnce));
            page.Rgb.AsSpan().SequenceEqual(expected.Rgb).Should().BeTrue("of {0}", kind);
        }
    }

    /// <summary>A list that is searched for each address takes minutes for these.</summary>
    [Test]
    public async Task Many_addresses_that_are_refused_or_not_there_are_listed_once_and_in_order()
    {
        const int count = 20_000;
        var html = string.Concat(Enumerable.Range(0, count).Concat([0, 1]).Select(i => $"<img src='https://example.com/{i}' width=1 height=1>"));
        var renderer = new HtmlDocumentRenderer(Renderers.Options(address => address.AbsolutePath.EndsWith('1') ? HtmlResource.Refused : new HtmlResource("no image"u8.ToArray())));

        var result = await renderer.RenderAsync(html, new PdfDocument());

        var addresses = Enumerable.Range(0, count).Select(i => $"https://example.com/{i}").ToLookup(address => address.EndsWith('1'));
        result.RefusedResources.Should().Equal(addresses[true]);
        result.MissingResources.Should().Equal(addresses[false]);
    }

    [Test]
    public async Task What_one_loader_gives_is_not_seen_by_a_call_with_another()
    {
        const string html = """
            <style>@font-face { font-family: Linked; src: url(https://example.com/font) }</style>
            <p style="font-family: Linked">text</p><img src="https://example.com/image" width="50" height="50">
            """;
        var fonts = new ConcurrentDictionary<string, string>();

        await Parallel.ForEachAsync(Enumerable.Range(0, 24), async (call, _) =>
        {
            var (font, name) = (call % 3) switch
            {
                0 => ("LiberationSans-Regular.ttf", "Liberation Sans"), 1 => ("SourceCodePro-Regular.otf", "Source Code Pro"), _ => (null, null),
            };
            var document = new PdfDocument();
            var result = await new HtmlDocumentRenderer(Renderers.Options(address =>
                font is null ? HtmlResource.Refused : new HtmlResource(address.AbsolutePath == "/font" ? TestFonts.Read(font) : RedPng))).RenderAsync(html, document);

            var pdf = Renderers.Save(document);
            if (name is null)
                result.RefusedResources.Should().HaveCount(2);
            else
                PdfFonts.In(pdf).Should().Equal(name);
            (Pdfium.Render(pdf, dpi: 72)[0].BoundsOf(Red) is not null).Should().Be(name is not null);
        });
    }

    private static async Task<PageImage> PageAsync(string html, HtmlDocumentRenderer renderer) =>
        Pdfium.Render(await Renderers.RenderAsync(html, renderer), dpi: 72)[0];

    private static byte[] Visible(string file) => Path.GetExtension(file) switch
    {
        ".png" => RedPng,
        ".ttf" => TestFonts.Own("Regular"),
        ".svg" => "<svg xmlns='http://www.w3.org/2000/svg' width='50' height='50'><g id='a'><rect width='50' height='50' fill='#f00'/></g></svg>"u8.ToArray(),
        ".html" => "<body style='background: #f00'>text"u8.ToArray(),
        ".css" => "html, rect { background: #f00; fill: #f00 }"u8.ToArray(),
        _ => Encoding.UTF8.GetBytes("<!ENTITY a 'text'>"),
    };
}
