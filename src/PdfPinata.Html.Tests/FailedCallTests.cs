using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class FailedCallTests
{
    private const string ThreePages = """
        <style>body { font: 12pt 'Liberation Sans'; margin: 0 } p { margin: 0 }</style>
        <p>one</p><p style="break-before: page">two</p><p style="break-before: page">three</p>
        """;

    [Test]
    public async Task A_call_that_fails_while_it_draws_leaves_the_document_the_pages_it_had()
    {
        var (document, cover) = DocumentWithACover();
        OnSecondSurface(document, () => throw new NotSupportedException("the second page"));

        var call = () => Renderers.Renderer.RenderAsync(ThreePages, document);

        await call.Should().ThrowAsync<NotSupportedException>().WithMessage("the second page");
        document.Pages.Cast<PdfPage>().Should().ContainSingle().Which.Should().BeSameAs(cover);
        Renderers.Words(Renderers.Save(document)).Should().ContainSingle().Which.Should().BeEmpty();
    }

    [Test]
    public async Task A_call_that_is_cancelled_while_it_draws_leaves_the_document_the_pages_it_had()
    {
        var (document, cover) = DocumentWithACover();
        using var cancellation = new CancellationTokenSource();
        OnSecondSurface(document, cancellation.Cancel);

        var call = () => Renderers.Renderer.RenderAsync(ThreePages, document, cancellation.Token);

        await call.Should().ThrowAsync<OperationCanceledException>();
        document.Pages.Cast<PdfPage>().Should().ContainSingle().Which.Should().BeSameAs(cover);
    }

    /// <summary>The engine asks for nothing more on a page with nothing on it, so the call looks once more at its end.</summary>
    [Test]
    public async Task A_call_that_is_cancelled_on_an_empty_last_page_does_not_succeed()
    {
        var (document, cover) = DocumentWithACover();
        using var cancellation = new CancellationTokenSource();
        document.PageGraphicsCreated += (_, _) => cancellation.Cancel();

        var call = () => Renderers.Renderer.RenderAsync("<div style='height: 9pt'></div>", document, cancellation.Token);

        await call.Should().ThrowAsync<OperationCanceledException>();
        document.Pages.Cast<PdfPage>().Should().ContainSingle().Which.Should().BeSameAs(cover);
    }

    [Test]
    public async Task HTML_the_engine_refuses_fails_with_an_exception_that_says_why()
    {
        var call = () => Renderers.RenderAsync(string.Concat(Enumerable.Repeat("<div>", 1000)));

        (await call.Should().ThrowExactlyAsync<InvalidOperationException>()).WithMessage("*levels deep*");
    }

    private static (PdfDocument Document, PdfPage Cover) DocumentWithACover()
    {
        var document = new PdfDocument();
        return (document, document.AddPage());
    }

    private static void OnSecondSurface(PdfDocument document, Action action)
    {
        var surfaces = 0;
        document.PageGraphicsCreated += (_, _) =>
        {
            if (++surfaces == 2)
                action();
        };
    }
}
