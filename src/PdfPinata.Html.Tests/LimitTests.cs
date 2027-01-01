using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.IO.Hashing;
using System.Text;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class LimitTests
{
    /// <summary>The engine reads this in one step of more than 20 seconds, in which it asks nothing of its host.</summary>
    private static readonly string Slow = $"<style>p {{ font: {string.Concat(Enumerable.Repeat("1px/", 400))}serif }}</style><p>text</p>";

    private const string ThreePages = "<p>one</p><p style='break-before: page'>two</p><p style='break-before: page'>three</p>";

    // Far more than the limit, for a busy machine, and far less than the engine takes.
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    [Test]
    public async Task A_call_that_passes_the_time_limit_ends_near_it_while_the_engine_works_on()
    {
        var (document, cover) = DocumentWithACover();
        var started = Stopwatch.GetTimestamp();

        await ShouldPassAsync(nameof(HtmlRenderOptions.TimeLimit), options => With(options, timeLimit: TimeSpan.FromSeconds(1)), Slow, document);

        Stopwatch.GetElapsedTime(started).Should().BeLessThan(Soon);
        document.Pages.Cast<PdfPage>().Should().ContainSingle().Which.Should().BeSameAs(cover);
    }

    [Test]
    public async Task A_call_that_is_cancelled_ends_while_the_engine_works_on()
    {
        var (document, cover) = DocumentWithACover();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var started = Stopwatch.GetTimestamp();

        var call = () => Renderers.Renderer.RenderAsync(Slow, document, cancellation.Token);

        (await call.Should().ThrowAsync<OperationCanceledException>()).Which.CancellationToken.Should().Be(cancellation.Token);
        Stopwatch.GetElapsedTime(started).Should().BeLessThan(Soon);
        document.Pages.Cast<PdfPage>().Should().ContainSingle().Which.Should().BeSameAs(cover);
    }

    /// <summary>A page of 900,000 shadows is laid out at once and takes many seconds to draw.</summary>
    [Test]
    public async Task A_call_that_passes_the_time_limit_while_it_draws_does_not_reach_the_document()
    {
        var html = $"<style>div {{ height: 2px; box-shadow: {string.Join(',', Enumerable.Repeat("0 0 0 1px red", 3000))} }}</style>"
            + string.Concat(Enumerable.Repeat("<div></div>", 300));
        var (document, _) = DocumentWithACover();
        var added = 0;
        document.PageAdded += (_, _) => added++;
        var started = Stopwatch.GetTimestamp();

        await ShouldPassAsync(nameof(HtmlRenderOptions.TimeLimit), options => With(options, timeLimit: TimeSpan.FromSeconds(3)), html, document);

        Stopwatch.GetElapsedTime(started).Should().BeLessThan(Soon);
        added.Should().Be(0);
    }

    [Test]
    public async Task A_loader_gets_a_token_that_the_time_limit_cancels()
    {
        var cancelled = new TaskCompletionSource();
        // The first call of a process is slow, and this one has to reach its loader before the limit.
        await Renderers.RenderAsync("<p>text</p>");
        var options = new HtmlRenderOptions
        {
            Fonts = { Renderers.Fonts[0] }, TimeLimit = TimeSpan.FromSeconds(5),
            ResourceLoader = async (_, stop) =>
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, stop);
                }
                finally
                {
                    cancelled.SetResult();
                }
                return HtmlResource.Missing;
            },
        };

        var call = () => new HtmlDocumentRenderer(options).RenderAsync("<img src='https://example.com/a.png'>", new PdfDocument());

        (await call.Should().ThrowAsync<HtmlRenderLimitException>()).Which.Limit.Should().Be(nameof(HtmlRenderOptions.TimeLimit));
        await cancelled.Task.WaitAsync(Soon);
    }

    [Test]
    public async Task A_cancelled_call_ends_though_its_loader_does_not_and_asks_for_nothing_more()
    {
        var document = new PdfDocument();
        using var cancellation = new CancellationTokenSource();
        var (asked, answer) = (0, new TaskCompletionSource<HtmlResource>());
        var options = new HtmlRenderOptions
        {
            Fonts = { Renderers.Fonts[0] },
            ResourceLoader = (_, _) =>
            {
                asked++;
                cancellation.Cancel();
                return new ValueTask<HtmlResource>(answer.Task);
            },
        };

        var call = () => new HtmlDocumentRenderer(options).RenderAsync(
            "<img src='https://example.com/a.png'><img src='https://example.com/b.png'>", document, cancellation.Token);

        await call.Should().ThrowAsync<OperationCanceledException>().WaitAsync(Soon);
        answer.SetResult(HtmlResource.Missing);
        await Task.Delay(500);
        asked.Should().Be(1);
        document.PageCount.Should().Be(0);
    }

    [Test]
    public async Task A_cancelled_call_stops_waiting_for_a_loader_that_never_answers()
    {
        var answer = await AnswerOfALoaderThatNeverAnswersAsync();

        for (var started = Stopwatch.GetTimestamp(); answer.IsAlive && Stopwatch.GetElapsedTime(started) < Soon; await Task.Delay(50))
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        answer.IsAlive.Should().BeFalse("the thread of the call has stopped waiting for it");
    }

    private static async Task<WeakReference> AnswerOfALoaderThatNeverAnswersAsync()
    {
        using var cancellation = new CancellationTokenSource();
        WeakReference? answer = null;
        var options = new HtmlRenderOptions
        {
            Fonts = { Renderers.Fonts[0] },
            ResourceLoader = (_, _) =>
            {
                var never = new TaskCompletionSource<HtmlResource>().Task;
                answer = new WeakReference(never);
                cancellation.Cancel();
                return new ValueTask<HtmlResource>(never);
            },
        };

        var call = () => new HtmlDocumentRenderer(options).RenderAsync("<img src='https://example.com/a.png'>", new PdfDocument(), cancellation.Token);

        await call.Should().ThrowAsync<OperationCanceledException>().WaitAsync(Soon);
        return answer!;
    }

    [Test]
    public async Task A_call_that_makes_more_pages_than_the_limit_fails()
    {
        var document = new PdfDocument();

        await ShouldPassAsync(nameof(HtmlRenderOptions.PageLimit), options => With(options, pageLimit: 2), ThreePages, document);
        document.PageCount.Should().Be(0);

        (await new HtmlDocumentRenderer(With(Renderers.Options(), pageLimit: 3)).RenderAsync(ThreePages, document)).PageCount.Should().Be(3);
    }

    [Test]
    [Arguments("<img src='{0}'>")]
    [Arguments("<div style=\"background: url('{0}')\">x</div>")]
    [Arguments("<svg width=50 height=50><image href='{0}' width=50 height=50 /></svg>")]
    [Arguments("svg <image href='{0}' width='50' height='50'/>")]
    [Arguments("<iframe srcdoc=\"<img src='{0}'>\" width=100 height=100></iframe>")]
    public async Task An_image_larger_than_the_limit_is_refused_by_its_header(string html)
    {
        // The header alone: 10000 by 8000 pixels, and no data that could be decoded.
        html = html.Replace("{0}", "data:image/png;base64," + Convert.ToBase64String(Png(10_000, 8_000)));
        if (html.StartsWith("svg ", StringComparison.Ordinal))
            html = References.SvgImage(html[4..]);
        var document = new PdfDocument();

        await ShouldPassAsync(nameof(HtmlRenderOptions.ImagePixelLimit), options => options, html, document);
        document.PageCount.Should().Be(0);
    }

    [Test]
    public async Task Images_that_are_together_larger_than_the_limit_are_refused_and_one_used_twice_counts_once()
    {
        string Images(params int[] widths) => string.Concat(widths.Select(width => $"<img src='{RealPng(width)}' width=10 height=10>"))
            + References.SvgImage($"<image href='{RealPng(widths[0])}' width='50' height='50'/>");

        await ShouldPassAsync(nameof(HtmlRenderOptions.TotalImagePixelLimit), options => With(options, totalPixels: 7000), Images(40, 50, 60), new PdfDocument());

        var result = await new HtmlDocumentRenderer(With(Renderers.Options(), totalPixels: 7000)).RenderAsync(Images(40, 50, 40, 50), new PdfDocument());
        result.MissingResources.Should().BeEmpty();
    }

    /// <summary>
    /// A tile of a third of a pixel fills the page four million times over, and a reader steps through
    /// them all. The other backgrounds are few patterns, and a reader fills the page with each.
    /// </summary>
    [Test]
    [Arguments("<div style='height: 40px; box-shadow: 0 0 9px red'></div>", 20)]
    [Arguments("<div style='height: 40px; filter: blur(2px)'>x</div>", 20)]
    [Arguments("<div style='height: 600px; background: linear-gradient(red, blue) 0 0 / .3px .3px'></div>", 1)]
    [Arguments("<div style='height: 600px; background: url({0}) 0 0 / .3px .3px'></div>", 1)]
    [Arguments("<div style='height: 600px; background: linear-gradient(red, blue) 0 0 / 9px 9px'></div>", 80)]
    public async Task Effects_that_are_together_larger_than_the_limit_are_refused(string effect, int times)
    {
        var document = new PdfDocument();

        await ShouldPassAsync(nameof(HtmlRenderOptions.TotalImagePixelLimit), options => With(options, totalPixels: 1_000_000),
            string.Concat(Enumerable.Repeat(effect.Replace("{0}", RealPng(900)), times)), document);
        document.PageCount.Should().Be(0);
    }

    /// <summary>The engine holds a picture for each level at once, and only the outermost can be counted.</summary>
    [Test]
    [Arguments("<div style='height: 600px; filter: blur(1px)'>", "")]
    [Arguments("<svg width='500' height='600'><filter id='f'><feGaussianBlur stdDeviation='2'/></filter>", "<g filter='url(#f)'>")]
    public async Task Effects_in_effects_are_drawn_small_enough_to_hold_them_all(string outermost, string nested)
    {
        var (levels, limit) = (40, 4_000_000);
        var html = outermost + string.Concat(Enumerable.Repeat(nested.Length > 0 ? nested : outermost, levels)) + "<rect width='500' height='600'/>x";

        var pictures = SavedPdf.Images(await Renderers.RenderAsync(html, new HtmlDocumentRenderer(With(Renderers.Options(), totalPixels: limit))));

        pictures.Should().NotBeEmpty();
        pictures.Should().OnlyContain(picture => (long)picture.Width * picture.Height * levels <= limit);
    }

    /// <summary>A font file read as HTML has hundreds of levels, and 3 MB of random bytes can have more than the 400 that are allowed.</summary>
    [Test]
    public async Task What_is_not_the_page_of_a_frame_is_not_counted_as_HTML()
    {
        var random = new byte[3_000_000];
        new Random(1).NextBytes(random);
        var renderer = new HtmlDocumentRenderer(Renderers.Options(address => address.AbsolutePath switch
        {
            "/font" => new HtmlResource(TestFonts.Read("LiberationSans-Regular.ttf")), "/random" => new HtmlResource(random), _ => new HtmlResource("<p>x</p>"u8.ToArray()),
        }));
        string Html(string frame) => "<style>@font-face { font-family: Carried; src: url(https://example.com/font) }</style>"
            + $"<div style='height: 600px; filter: blur(1px); font-family: Carried'>x</div><img src='https://example.com/random'>{frame}";

        var without = SavedPdf.Images(await Renderers.RenderAsync(Html(""), renderer));

        foreach (var frame in new[] { "srcdoc='<p>x</p>'", "src='https://example.com/page'", "src='https://example.com/random'" })
            SavedPdf.Images(await Renderers.RenderAsync(Html($"<iframe {frame}></iframe>"), renderer)).Should().Equal(without, "of {0}", frame);
    }

    [Test]
    public async Task With_no_time_limit_and_no_token_a_document_renders()
    {
        var renderer = new HtmlDocumentRenderer(With(Renderers.Options(), timeLimit: Timeout.InfiniteTimeSpan));

        (await renderer.RenderAsync(ThreePages, new PdfDocument())).PageCount.Should().Be(3);
    }

    private static async Task ShouldPassAsync(string limit, Func<HtmlRenderOptions, HtmlRenderOptions> options, string html, PdfDocument document)
    {
        var renderer = new HtmlDocumentRenderer(options(Renderers.Options()));

        var call = () => renderer.RenderAsync(html, document);

        var exception = (await call.Should().ThrowExactlyAsync<HtmlRenderLimitException>()).Which;
        exception.Limit.Should().Be(limit);
        exception.Message.Should().Contain(limit);
    }

    private static HtmlRenderOptions With(HtmlRenderOptions options, TimeSpan? timeLimit = null, int? pageLimit = null, long? totalPixels = null)
    {
        var changed = new HtmlRenderOptions
        {
            PageSize = options.PageSize, Margins = options.Margins,
            TimeLimit = timeLimit ?? options.TimeLimit, PageLimit = pageLimit ?? options.PageLimit,
            TotalImagePixelLimit = totalPixels ?? options.TotalImagePixelLimit,
        };
        foreach (var font in options.Fonts)
            changed.Fonts.Add(font);
        return changed;
    }

    private static (PdfDocument Document, PdfPage Cover) DocumentWithACover()
    {
        var document = new PdfDocument();
        return (document, document.AddPage());
    }

    private static byte[] Png(int width, int height, byte[]? data = null)
    {
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        // 8 bits of grey for a pixel.
        header[8] = 8;
        return [0x89, .. "PNG\r\n\u001a\n"u8, .. Chunk("IHDR", header), .. Chunk("IDAT", data ?? []), .. Chunk("IEND", [])];
    }

    private static string RealPng(int width)
    {
        using var data = new MemoryStream();
        using (var deflate = new ZLibStream(data, CompressionLevel.Fastest))
            for (var row = 0; row < width; row++)
                deflate.Write(new byte[width + 1]);
        return "data:image/png;base64," + Convert.ToBase64String(Png(width, width, data.ToArray()));
    }

    private static byte[] Chunk(string type, byte[] data)
    {
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(chunk, 4);
        data.CopyTo(chunk, 8);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), Crc32.HashToUInt32(chunk.AsSpan(4, 4 + data.Length)));
        return chunk;
    }
}
