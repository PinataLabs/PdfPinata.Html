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
    private const string ThreePages = "<p>one</p><p style='break-before: page'>two</p><p style='break-before: page'>three</p>";

    // Far more than any limit here, for a busy machine.
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    [Test]
    public async Task A_call_that_passes_the_time_limit_ends_while_its_work_goes_on()
    {
        var (document, cover) = DocumentWithACover();
        using var work = new WorkThatDoesNotStop();

        await ShouldPassAsync(nameof(HtmlRenderOptions.TimeLimit), _ => work.Options(TimeSpan.FromSeconds(3)), WorkThatDoesNotStop.Html, document).WaitAsync(Soon);

        await work.Started.WaitAsync(Soon);
        document.Pages.Cast<PdfPage>().Should().ContainSingle().Which.Should().BeSameAs(cover);
    }

    [Test]
    public async Task A_call_that_is_cancelled_ends_while_its_work_goes_on()
    {
        var (document, cover) = DocumentWithACover();
        using var work = new WorkThatDoesNotStop();
        using var cancellation = new CancellationTokenSource();

        var call = new HtmlDocumentRenderer(work.Options(Timeout.InfiniteTimeSpan)).RenderAsync(WorkThatDoesNotStop.Html, document, cancellation.Token);
        await work.Started.WaitAsync(Soon);
        cancellation.Cancel();

        var ending = () => call.WaitAsync(Soon);
        (await ending.Should().ThrowAsync<OperationCanceledException>()).Which.CancellationToken.Should().Be(cancellation.Token);
        document.Pages.Cast<PdfPage>().Should().ContainSingle().Which.Should().BeSameAs(cover);
    }

    /// <summary>
    /// The engine lays out each of these boxes twice for each time it lays out the one around it, and so never ends. It
    /// asks its host for something all that time.
    /// </summary>
    [Test]
    public async Task A_call_is_refused_while_others_work_on_and_work_that_asks_for_something_has_ended_by_then()
    {
        var endless = string.Concat(Enumerable.Repeat("<div style='display: flex; flex-wrap: wrap'><div>a</div>", 40));
        await ShouldPassAsync(nameof(HtmlRenderOptions.TimeLimit), options => With(options, timeLimit: TimeSpan.FromSeconds(1)), endless, new PdfDocument());
        var renderer = new HtmlDocumentRenderer(new HtmlRenderOptions { Fonts = { Renderers.Fonts[0] }, LeftBehindLimit = 1 });
        using (var work = new WorkThatDoesNotStop())
        {
            await ShouldPassAsync(nameof(HtmlRenderOptions.TimeLimit), _ => work.Options(TimeSpan.FromSeconds(3)), WorkThatDoesNotStop.Html, new PdfDocument());

            var refusal = await RefusalAsync(until: refusal => refusal?.Message.Contains("in the background: 1.") == true);
            refusal!.Limit.Should().Be(nameof(HtmlRenderOptions.LeftBehindLimit));
            refusal.Message.Should().Contain("in the background: 1.");
        }

        (await RefusalAsync(until: refusal => refusal is null)).Should().BeNull();

        async Task<HtmlRenderLimitException?> RefusalAsync(Func<HtmlRenderLimitException?, bool> until)
        {
            for (var started = Stopwatch.GetTimestamp(); ; await Task.Delay(100))
            {
                HtmlRenderLimitException? refusal = null;
                try
                {
                    await renderer.RenderAsync("<p>x</p>", new PdfDocument());
                }
                catch (HtmlRenderLimitException e)
                {
                    refusal = e;
                }
                if (until(refusal) || Stopwatch.GetElapsedTime(started) > Soon)
                    return refusal;
            }
        }
    }

    /// <summary>On busy processors a thread of low priority would not get to the end of ordinary HTML in time, and its call would count as one that does not stop.</summary>
    [Test]
    public async Task Work_has_a_lower_priority_only_once_it_does_not_stop()
    {
        using var work = new WorkThatDoesNotStop();

        await ShouldPassAsync(nameof(HtmlRenderOptions.TimeLimit), _ => work.Options(TimeSpan.FromSeconds(3)), WorkThatDoesNotStop.Html, new PdfDocument());

        var thread = await work.Started.WaitAsync(Soon);
        thread.Priority.Should().Be(ThreadPriority.Normal);
        for (var started = Stopwatch.GetTimestamp(); thread.Priority == ThreadPriority.Normal && Stopwatch.GetElapsedTime(started) < Soon; await Task.Delay(100))
        {
        }
        thread.Priority.Should().Be(ThreadPriority.Lowest);
    }

    /// <summary>Is laid out at once. Each box is then drawn as a picture of a whole page, which takes many seconds together.</summary>
    [Test]
    public async Task A_call_that_passes_the_time_limit_while_it_draws_does_not_reach_the_document()
    {
        var html = string.Concat(Enumerable.Repeat("<div style='position: absolute; top: 0; width: 500pt; height: 700pt; filter: blur(9pt)'>x</div>", 2000));
        var (document, _) = DocumentWithACover();
        var added = 0;
        document.PageAdded += (_, _) => added++;

        await ShouldPassAsync(nameof(HtmlRenderOptions.TimeLimit), options => With(options, timeLimit: TimeSpan.FromSeconds(3), totalPixels: long.MaxValue), html, document).WaitAsync(Soon);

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

    /// <summary>Only the first picture of an animation is decoded, and it has the size of the whole.</summary>
    [Test]
    public async Task An_animated_image_counts_as_one_picture_of_its_whole_size()
    {
        static string Html(byte[] gif) => $"<img src='data:image/gif;base64,{Convert.ToBase64String(gif)}' width=10 height=10>";

        await ShouldPassAsync(nameof(HtmlRenderOptions.ImagePixelLimit), options => options, Html(AnimatedGif(10_000, 8_000, pictures: 2)), new PdfDocument());
        await ShouldPassAsync(nameof(HtmlRenderOptions.TotalImagePixelLimit), options => With(options, totalPixels: 9_000), Html(AnimatedGif(100, 100, pictures: 2)), new PdfDocument());

        var result = await new HtmlDocumentRenderer(With(Renderers.Options(), totalPixels: 11_000)).RenderAsync(Html(AnimatedGif(100, 100, pictures: 50)), new PdfDocument());
        result.MissingResources.Should().BeEmpty();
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

    /// <summary>
    /// The engine adds a curve for each wave and asks for nothing meanwhile, so the time limit cannot stop it. These lines have
    /// a little over a million waves, which take over 1 GB. Longer ones take all the memory there is.
    /// </summary>
    [Test]
    [Arguments("{0}", 1_000_000)]
    [Arguments("{0}{0}{0}", 320_000)]
    [Arguments("<iframe srcdoc=\"{0}\"></iframe>", 1_000_000)]
    [Arguments("<svg width=400 height=400><foreignObject width=400 height=400>{0}</foreignObject></svg>", 1_000_000)]
    [Arguments("<style>@page { @top-left { content: element(head) } }</style><div style='position: running(head)'>{0}</div>words", 1_000_000)]
    public async Task Wavy_lines_of_a_million_waves_are_refused(string html, int spacing)
    {
        static string Line(int spacing) => $"<p style='text-decoration: underline wavy 1px; letter-spacing: {spacing}px'>words</p>";
        var document = new PdfDocument();

        var call = () => Renderers.Renderer.RenderAsync(html.Replace("{0}", Line(spacing)), document);

        (await call.Should().ThrowExactlyAsync<InvalidOperationException>()).Which.Message.Should().Contain("1,000,000 waves");
        document.PageCount.Should().Be(0);
        (await Renderers.Renderer.RenderAsync(html.Replace("{0}", Line(10_000)), document)).PageCount.Should().Be(1);
    }

    [Test]
    public async Task A_chart_of_more_than_a_million_points_is_drawn()
    {
        var renderer = new HtmlDocumentRenderer(With(Renderers.Options(), timeLimit: Timeout.InfiniteTimeSpan));
        var points = string.Concat(Enumerable.Repeat("v1v-1", 550_000));

        (await renderer.RenderAsync($"<svg><path stroke=red d='M0 0{points}'/></svg>", new PdfDocument())).PageCount.Should().Be(1);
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

    /// <summary>
    /// A loader that holds the thread of the call, and heeds nothing. It stands for the engine in a
    /// long step, and uses no processor for it.
    /// </summary>
    private sealed class WorkThatDoesNotStop : IDisposable
    {
        public const string Html = "<img src='https://example.com/a.png'>";

        private readonly TaskCompletionSource<Thread> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _end = new();

        /// <summary>The thread of the call, once it works.</summary>
        public Task<Thread> Started => _started.Task;

        public HtmlRenderOptions Options(TimeSpan timeLimit) => new()
        {
            Fonts = { Renderers.Fonts[0] }, TimeLimit = timeLimit,
            ResourceLoader = (_, _) =>
            {
                _started.TrySetResult(Thread.CurrentThread);
                _end.Task.Wait();
                return ValueTask.FromResult(HtmlResource.Missing);
            },
        };

        public void Dispose() => _end.SetResult();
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

    /// <summary>Each picture of it is one pixel in a corner.</summary>
    private static byte[] AnimatedGif(ushort width, ushort height, int pictures)
    {
        var size = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(size, width);
        BinaryPrimitives.WriteUInt16LittleEndian(size.AsSpan(2), height);
        byte[] picture = [0x2c, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x44, 1, 0];
        return [.. "GIF89a"u8, .. size, 0x80, 0, 0, 0, 0, 0, 255, 255, 255, .. Enumerable.Repeat(picture, pictures).SelectMany(bytes => bytes), 0x3b];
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
