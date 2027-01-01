using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// The plain invoice and the 140-row invoice of the trial, against PeachPDF's pages of the same HTML.
/// The limits are what the trial measured (PinataLabs/PdfPinata#700): the share of a page's pixels
/// that differ visibly, on the worst page, at 108 dpi.
/// <para>
/// The long invoice draws differently from the trial's file in one thing. Its page header and footer
/// name Liberation Sans, where the trial's named no font and were drawn with a font of the machine.
/// Both files also have a fallback font and a role on the totals table, which change no pixel.
/// </para>
/// </summary>
public class TrialDocumentTests
{
    private const int Dpi = 108;

    [Test]
    [Arguments("01-invoice")]
    [Arguments("02-invoice-long")]
    public async Task Has_as_many_pages_as_PeachPdf(string name)
    {
        var (ours, theirs) = await RenderBothAsync(name);

        Pdfium.PageCount(ours).Should().Be(Pdfium.PageCount(theirs));
    }

    [Test]
    [Arguments("01-invoice", 0.007)]
    [Arguments("02-invoice-long", 0.009)]
    public async Task Differs_from_PeachPdf_in_Pdfium_by_no_more_than_the_trial_did(string name, double limitPercent)
    {
        var (ours, theirs) = await RenderBothAsync(name);

        var worst = WorstPage(Pdfium.Render(ours, Dpi), Pdfium.Render(theirs, Dpi));

        Console.WriteLine($"{name}: {worst:0.0000}% of the worst page differs in PDFium");
        worst.Should().BeLessThanOrEqualTo(limitPercent);
    }

    [Test]
    [Arguments("01-invoice", 0.048)]
    [Arguments("02-invoice-long", 0.074)]
    public async Task Differs_from_PeachPdf_in_Ghostscript_by_no_more_than_the_trial_did(string name, double limitPercent)
    {
        var (ours, theirs) = await RenderBothAsync(name);

        var worst = WorstPage(Ghostscript.Render(ours, Dpi), Ghostscript.Render(theirs, Dpi));

        Console.WriteLine($"{name}: {worst:0.0000}% of the worst page differs in Ghostscript");
        worst.Should().BeLessThanOrEqualTo(limitPercent);
    }

    private static async Task<(byte[] Ours, byte[] Theirs)> RenderBothAsync(string name)
    {
        var html = Renderers.Document(name);
        return (await Renderers.RenderAsync(html), await Renderers.RenderWithPeachPdfAsync(html));
    }

    private static double WorstPage(IReadOnlyList<PageImage> ours, IReadOnlyList<PageImage> theirs)
    {
        ours.Should().HaveSameCount(theirs);
        return ours.Zip(theirs, (mine, its) => mine.PercentDifferentFrom(its)).Max();
    }
}
