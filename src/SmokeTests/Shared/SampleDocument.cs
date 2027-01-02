using System.IO.Compression;
using PdfPinata.Pdf;

namespace PdfPinata.Html.SmokeTests;

internal static class SampleDocument
{
    private const string Html = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <title>Smoke test document</title>
        <style>
        @font-face { font-family: 'Web Font'; src: url(data:font/otf;base64,{{font}}) format('opentype'); }
        @font-face { font-family: 'Paints'; src: url(data:font/ttf;base64,{{paints}}); }
        @font-face { font-family: 'Drawings'; src: url(data:font/ttf;base64,{{drawings}}); }
        @page { size: A5; margin: 40pt; @top-center { content: 'Page ' counter(page) ' of ' counter(pages); } }
        body { font-family: 'Liberation Sans'; font-size: 11pt; }
        h1, th { font-weight: normal; }
        table { border-collapse: collapse; width: 100%; }
        td, th { border: 1pt solid #336699; padding: 4pt; text-align: left; }
        .box { height: 50pt; margin: 8pt 0; }
        .gradient { background: linear-gradient(90deg, #cc0000, #0000cc); }
        .blurred { background: #008000; filter: blur(4px); }
        .web { font-family: 'Web Font'; }
        .second { break-before: page; }
        </style>
        </head>
        <body>
        <h1>Smoke test</h1>
        <p class="web">Set in the web font.</p>
        <table>
        <thead><tr><th>Item</th><th>Price</th></tr></thead>
        <tbody><tr><td>Pinata</td><td>12.50</td></tr><tr><td>Sweets</td><td>3.75</td></tr></tbody>
        </table>
        <div class="box gradient"></div>
        <div class="box blurred"></div>
        <div class="second">
        <p>The second page.</p>
        <p style="font-size: 30pt"><span style="font-family: Paints">&#x1F602;</span><span style="font-family: Drawings">&#x1F600;</span></p>
        <img src="data:image/png;base64,{{image}}" alt="" width="200">
        <img src="data:image/jpeg;base64,{{jpeg}}" alt="" width="80">
        <img src="data:image/gif;base64,{{gif}}" alt="" width="40">
        <img src="data:image/webp;base64,{{webp}}" alt="" width="40">
        <svg width="100" height="60"><circle cx="30" cy="30" r="25" fill="#ffaa00"/></svg>
        </div>
        </body>
        </html>
        """;

    public static async Task<byte[]> RenderAsync()
    {
        var options = new HtmlRenderOptions();
        options.Fonts.Add(Resource("LiberationSans-Regular.ttf"));
        var html = Html
            .Replace("{{font}}", Convert.ToBase64String(Resource("SourceCodePro-Regular.otf")))
            .Replace("{{paints}}", Convert.ToBase64String(Resource("PinataColourV1.ttf")))
            .Replace("{{drawings}}", Convert.ToBase64String(Resource("PinataSvg.ttf")))
            .Replace("{{image}}", Convert.ToBase64String(Resource("image.png")))
            .Replace("{{jpeg}}", Convert.ToBase64String(Resource("image.jpg")))
            .Replace("{{gif}}", Convert.ToBase64String(Resource("image.gif")))
            .Replace("{{webp}}", Convert.ToBase64String(Resource("image.webp")));

        var document = new PdfDocument();
        await new HtmlDocumentRenderer(options).RenderAsync(html, document);
        using var pdf = new MemoryStream();
        document.Save(pdf, closeStream: false);
        return pdf.ToArray();
    }

    /// <summary>Where there is one thread, only the wait for the loader lets a timer fire.</summary>
    public static async Task PassTimeLimitAsync()
    {
        var asked = false;
        var options = new HtmlRenderOptions
        {
            TimeLimit = TimeSpan.FromSeconds(3),
            ResourceLoader = async (_, cancellationToken) =>
            {
                asked = true;
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return HtmlResource.Missing;
            },
        };
        options.Fonts.Add(Resource("LiberationSans-Regular.ttf"));
        try
        {
            await new HtmlDocumentRenderer(options).RenderAsync("<img src='https://example.com/image.png'>", new PdfDocument());
        }
        catch (HtmlRenderLimitException e) when (asked && e.Limit == nameof(HtmlRenderOptions.TimeLimit))
        {
            return;
        }
        throw new InvalidOperationException("A call whose loader did not answer did not end with its time limit.");
    }

    /// <summary>What a browser says of a WOFF2 font, which it cannot read.</summary>
    public static async Task ReportWoff2Async()
    {
        try
        {
#pragma warning disable CA1416 // That a browser does not support it is what this tries.
            new BrotliStream(new MemoryStream(), CompressionMode.Decompress).Dispose();
#pragma warning restore CA1416
            throw new InvalidOperationException(".NET now has a Brotli decoder in a browser, so take out what the package says of WOFF2 there.");
        }
        catch (PlatformNotSupportedException)
        {
        }

        var woff2 = "wOF2"u8.ToArray();
        var options = new HtmlRenderOptions();
        options.Fonts.Add(woff2);
        try
        {
            _ = new HtmlDocumentRenderer(options);
            throw new InvalidOperationException("A WOFF2 font in the options was read.");
        }
        catch (ArgumentException e) when (e.Message.Contains("WOFF2 cannot be read in a browser") && e.Message.Contains("Use a TTF, OTF or WOFF file"))
        {
        }

        options.Fonts[0] = Resource("LiberationSans-Regular.ttf");
        var html = $"<style>@font-face {{ font-family: Brand; src: url(data:font/woff2;base64,{Convert.ToBase64String(woff2)}) }}</style><p>text</p>";
        var result = await new HtmlDocumentRenderer(options).RenderAsync(html, new PdfDocument());
        if (!result.UnreadableFontFamilies.SequenceEqual(["Brand"]))
            throw new InvalidOperationException("A WOFF2 font of an @font-face rule was not reported.");
    }

    private static byte[] Resource(string name)
    {
        using var resource = typeof(SampleDocument).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not embedded.");
        var bytes = new byte[resource.Length];
        resource.ReadExactly(bytes);
        return bytes;
    }
}
