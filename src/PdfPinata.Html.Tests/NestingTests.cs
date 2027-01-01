using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class NestingTests
{
    private const string InChild = "PDFPINATA_HTML_NESTING_CHILD";
    private const int SmallStack = 256 * 1024;

    private static readonly (string What, int Renders, int Fails, Func<int, string> Html)[] Cases =
    [
        ("elements", 300, 100_000, n => Repeat("<div>", n) + "x"),
        ("inline elements", 300, 100_000, n => Repeat("<span>", n) + "x"),
        ("inline SVG", 300, 100_000, n => $"<svg>{Repeat("<g>", n)}</svg>"),
        ("SVG image", 390, 100_000, n => References.SvgImage(Repeat("<g>", n) + Repeat("</g>", n))),
        ("text of an SVG image", 390, 100_000, n => References.SvgImage($"<text>{Repeat("<tspan>", n)}x{Repeat("</tspan>", n)}</text>")),
        ("SVG image in an inline SVG", 390, 100_000, n => $"<svg>{References.SvgImage(Repeat("<g>", n) + "<image href='a.png'/>" + Repeat("</g>", n)).Replace("<img src", "<image href")}</svg>"),
        ("SVG image in an inline SVG that says it is in UTF-16", 390, 100_000, n => $"<svg><image width='9' height='9' href='data:image/svg+xml;base64,{Base64($"<?xml version='1.0' encoding='utf-16'?><svg xmlns='http://www.w3.org/2000/svg'>{Repeat("<g>", n)}<rect width='9' height='9'/>{Repeat("</g>", n)}</svg>")}'/></svg>"),
        ("calc()", 38_000, 400_000, n => Styled(Calc(n))),
        ("calc() in a style attribute", 38_000, 400_000, n => $"<p style='{Calc(n)}'>x"),
        ("long sums", 120_000, 2_000_000, n => Styled($"width: calc(1px{Repeat("/1", n)})")),
        ("calc() in an imported style sheet", 38_000, 400_000, n => $"<link rel=stylesheet href='data:text/css,p{{{Calc(n)}}}'>"),
        ("calc() in a frame", 38_000, 400_000, n => $"<iframe srcdoc='{WebUtility.HtmlEncode(Styled(Calc(n)))}'></iframe>"),
        ("calc() in a frame by address", 38_000, 400_000, n => $"<iframe src='data:text/html;base64,{Base64(Styled(Calc(n)))}'></iframe>"),
        ("calc() in a frame whose address has a space before it", 38_000, 400_000, n => $"<iframe src='\u00a0 data:text/html;base64,{Base64(Styled(Calc(n)))}'></iframe>"),
        ("calc() in a frame whose address a base element completes", 30_000, 400_000, n => $"<base href='data:'><iframe src='text/html;base64,{Base64(Styled(Calc(n)))}'></iframe>"),
        ("calc() in a frame whose address the frame around it completes", 30_000, 400_000, n => $"<iframe src='data:text/html;base64,{Base64($"<iframe src='html;base64,{Base64(Styled(Calc(n)))}'></iframe>")}'></iframe>"),
        ("calc() in a frame that a loader gives in UTF-16", 38_000, 400_000, n => $"<iframe src='https://example.com/{n}'></iframe>"),
        ("calc() in a closed shadow tree", 38_000, 400_000, n => $"<div><template shadowrootmode=closed>{Styled(Calc(n))}</template></div>"),
        ("calc() in an SVG image", 1000, 400_000, n => References.SvgImage($"<style>rect{{{Calc(n)}}}</style><rect/>")),
        ("nested rules", 300, 400_000, n => $"<style>{Repeat("p{", n)}</style>"),
        ("nested rules in what starts as an embedded file", 300, 400_000, n => $"<style>data:{Repeat("p{", n)};base64,</style>"),
        ("media rules", 3000, 400_000, n => $"<style>{Repeat("@media all{", n)}</style>"),
        ("supports conditions", 10_000, 400_000, n => $"<style>@supports {Repeat("(", n)}color:red{Repeat(")", n)}{{}}</style>"),
        ("selectors", 1000, 400_000, n => $"<style>{Repeat(":not(", n)}a{Repeat(")", n)}{{}}</style>"),
        ("custom properties", 1000, 400_000, n => Styled(string.Concat(Enumerable.Range(0, n).Select(i => $"--a{i}: var(--a{i + 1});")) + "width: var(--a0)")),
        ("custom properties of style attributes, named with escapes", 1000, 30_000, n => string.Concat(Enumerable.Range(0, 20).Select(i =>
            $"<div style='\\2d\\2d a{i}: calc({Repeat("(", n)}{(i == 0 ? "1px" : $"var(\\2d\\2d a{i - 1})")}{Repeat(")", n)})'>")) + "<p style='width: var(\\2d\\2d a19)'>x"),
        ("siblings", 1000, 400_000, n => Repeat("a<br>", n)),
    ];

    /// <summary>
    /// A stack overflow ends the process, so the work is done in a child: this same test, in this same
    /// program, which an environment variable tells to do it.
    /// </summary>
    [Test]
    public async Task Deep_nesting_on_a_small_stack_is_an_error_and_never_a_stack_overflow()
    {
        if (Environment.GetEnvironmentVariable(InChild) is not null)
        {
            foreach (var nesting in Cases)
            {
                Console.Error.WriteLine(nesting.What);
                RenderOnASmallStack(nesting.Html(nesting.Renders)).Should().BeNull("{0} levels of {1} render", nesting.Renders, nesting.What);
                var failure = RenderOnASmallStack(nesting.Html(nesting.Fails));
                failure.Should().BeOfType<InvalidOperationException>("of {0}", nesting.What).Which.Message.Should().ContainAny(["nested too deeply", "levels deep"], "of {0}", nesting.What);
            }
            return;
        }

        var results = Directory.CreateTempSubdirectory("pdfpinata-html-");
        try
        {
            var program = Environment.ProcessPath!;
            var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, Environment = { [InChild] = "1" } };
            if (Path.GetFileNameWithoutExtension(program) == "dotnet")
                start.ArgumentList.Add(typeof(NestingTests).Assembly.Location);
            foreach (var argument in new[] { "--treenode-filter", $"/*/*/{nameof(NestingTests)}/*", "--results-directory", results.FullName, "--no-ansi" })
                start.ArgumentList.Add(argument);
            using var child = Process.Start(start)!;
            var output = Task.WhenAll(child.StandardOutput.ReadToEndAsync(), child.StandardError.ReadToEndAsync());
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            try
            {
                await child.WaitForExitAsync(timeout.Token);
            }
            finally
            {
                child.Kill(entireProcessTree: true);
            }

            child.ExitCode.Should().Be(0, "the child wrote {0}", string.Join('\n', await output));
        }
        finally
        {
            results.Delete(recursive: true);
        }
    }

    private static Exception? RenderOnASmallStack(string html)
    {
        Exception? failure = null;
        var renderer = new HtmlDocumentRenderer(new HtmlRenderOptions
        {
            Fonts = { Renderers.Fonts[0] }, TimeLimit = Timeout.InfiniteTimeSpan,
            // The engine reads the page of a frame in what its byte order mark says.
            ResourceLoader = (address, _) => ValueTask.FromResult(new HtmlResource((byte[])
                [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Styled(Calc(int.Parse(address.AbsolutePath[1..], CultureInfo.InvariantCulture))))])),
        });
        var thread = new Thread(() =>
        {
            try
            {
                renderer.RenderAsync(html, new PdfDocument()).GetAwaiter().GetResult();
            }
            catch (Exception e)
            {
                failure = e;
            }
        }, SmallStack);
        thread.Start();
        thread.Join();
        return failure;
    }

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    private static string Styled(string declarations) => $"<style>p{{{declarations}}}</style><p>x</p>";

    private static string Calc(int depth) => $"width:calc({Repeat("(", depth)}1px{Repeat(")", depth)})";

    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
}
