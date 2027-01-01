using AwesomeAssertions;
using PdfPinata.Drawing;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class ArgumentTests
{
    [Test]
    public async Task A_call_that_is_cancelled_before_it_starts_leaves_the_document_as_it_was()
    {
        var document = new PdfDocument();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var call = () => Renderers.Renderer.RenderAsync("<p>text</p>", document, cancelled.Token);

        await call.Should().ThrowAsync<OperationCanceledException>();
        document.PageCount.Should().Be(0);
    }

    [Test]
    public async Task The_HTML_and_the_document_are_required()
    {
        var withoutHtml = () => Renderers.Renderer.RenderAsync(null!, new PdfDocument());
        var withoutDocument = () => Renderers.Renderer.RenderAsync("<p>text</p>", null!);

        (await withoutHtml.Should().ThrowAsync<ArgumentNullException>()).WithParameterName("html");
        (await withoutDocument.Should().ThrowAsync<ArgumentNullException>()).WithParameterName("document");
    }

    [Test]
    public void A_font_that_cannot_be_read_is_refused_when_the_renderer_is_made()
    {
        var options = Renderers.Options();
        options.Fonts.Add("not a font"u8.ToArray());

        var make = () => new HtmlDocumentRenderer(options);

        make.Should().Throw<ArgumentException>().WithMessage($"Font {options.Fonts.Count - 1} of the options*");
    }

    [Test]
    [Arguments(0, 100)]
    [Arguments(double.NaN, 100)]
    [Arguments(100, double.PositiveInfinity)]
    public void A_page_size_that_is_not_positive_is_refused(double width, double height)
    {
        var make = () => new HtmlDocumentRenderer(new HtmlRenderOptions { PageSize = new XSize(width, height) });

        make.Should().Throw<ArgumentException>().WithMessage("The page size*");
    }

    public static IEnumerable<HtmlRenderOptions> OptionsThatMakeNoSense() =>
    [
        new() { TimeLimit = TimeSpan.Zero }, new() { TimeLimit = TimeSpan.MaxValue }, new() { PageLimit = 0 }, new() { LeftBehindLimit = 0 }, new() { ImagePixelLimit = 0 },
        new() { TotalImagePixelLimit = -1 }, new() { BaseAddress = new Uri("folder/", UriKind.Relative) },
    ];

    [Test]
    [MethodDataSource(nameof(OptionsThatMakeNoSense))]
    public void A_limit_that_is_not_positive_and_a_base_address_that_is_not_absolute_are_refused(HtmlRenderOptions options)
    {
        var make = () => new HtmlDocumentRenderer(options);

        make.Should().Throw<ArgumentException>().WithParameterName("options");
    }

    [Test]
    [Arguments(0)]
    [Arguments(-150)]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    public void An_effect_resolution_that_is_not_positive_is_refused(double resolution)
    {
        var make = () => new HtmlDocumentRenderer(new HtmlRenderOptions { EffectResolution = resolution });

        make.Should().Throw<ArgumentException>().WithMessage("The effect resolution*").WithParameterName("options");
    }

    [Test]
    public void A_negative_margin_is_refused()
    {
        var make = () => new HtmlDocumentRenderer(new HtmlRenderOptions { Margins = new HtmlPageMargins(Top: 0, Right: 0, Bottom: -1, Left: 0) });

        make.Should().Throw<ArgumentException>().WithMessage("A page margin*");
    }
}
