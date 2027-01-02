using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// Five documents of the trial, against PeachPDF's pages of the same HTML. The limits are what the
/// trial measured (PinataLabs/PdfPinata#700): the share of a page's pixels that differ visibly, on
/// the worst page, at 108 dpi.
/// <para>
/// The long invoice and the sustainability report draw differently from the trial's files in one
/// thing. Their page headers and footers name Liberation Sans, where the trial's named no font and
/// were drawn with a font of the machine. All five also name a generic font after their own, and the
/// totals tables and the table of holdings have a role. Neither changes a pixel.
/// </para>
/// <para>
/// The credit note, the investment statement and the sustainability report have limits of one more
/// digit than the trial reported. The trial's canvas, run again on the same files, differs from
/// PeachPDF in 38 and 42 pixels of the credit note in the two readers, 92 and 0 of the investment
/// statement, and 2023 and 2217 of the sustainability report. Those are the 0.003% and 0.004%,
/// 0.008% and 0.000%, and 0.179% and 0.197% of the trial, which the limits round up to.
/// </para>
/// <para>
/// Most of what differs in the sustainability report is the last wedge of its pie, which PeachPDF
/// leaves out. So the wedge is left out of the comparison. Without it the trial's pixels are 278 in
/// PDFium, and the 1123 of the second page in Ghostscript, which is the limit there.
/// </para>
/// <para>
/// The picture at the top of that report is left out too. PeachPDF draws it 0.6 and 0.7 points
/// away from its box, and the package draws it in its box. Without the picture too, the most that
/// differs in PDFium is the 277 pixels of the first page, and that is the limit there. PDFium puts a
/// glyph on one of a few places in a pixel, so text that is a ten-thousandth of a point away can
/// differ. It was 184 pixels while the text of the package was further from PeachPDF's than now.
/// </para>
/// </summary>
public class TrialDocumentTests
{
    private const int Dpi = 108;
    private const string SustainabilityReport = "08-sustainability-report";

    /// <summary>
    /// The pie of the sustainability report is 110 points wide, at the left of the content of the
    /// first page, and its middle is 111.7 points across and 362.5 down. The grey wedge is the last
    /// 8% of the turn, so it lies up and to the left of the middle. In points.
    /// </summary>
    private static readonly (double Left, double Top, double Right, double Bottom) Wedge = (84, 306, 113.5, 364);

    /// <summary>From a point before PeachPDF's picture to a point after the package's. In points.</summary>
    private static readonly (double Left, double Top, double Right, double Bottom) Picture = (347, 89, 539.6, 210.5);

    [Test]
    [Arguments("01-invoice")]
    [Arguments("02-invoice-long")]
    [Arguments("04-credit-note")]
    [Arguments("06-investment-statement")]
    [Arguments(SustainabilityReport)]
    public async Task Has_as_many_pages_as_PeachPdf(string name)
    {
        var (ours, theirs) = await RenderBothAsync(name);

        Pdfium.PageCount(ours).Should().Be(Pdfium.PageCount(theirs));
    }

    [Test]
    [Arguments("01-invoice", 0.007)]
    [Arguments("02-invoice-long", 0.009)]
    [Arguments("04-credit-note", 0.0034)]
    [Arguments("06-investment-statement", 0.0082)]
    [Arguments(SustainabilityReport, 0.0246)]
    public async Task Differs_from_PeachPdf_in_Pdfium_by_no_more_than_the_trial_did(string name, double limitPercent)
    {
        var (ours, theirs) = await RenderBothAsync(name);

        var worst = WorstPage(name, Pdfium.Render(ours, Dpi), Pdfium.Render(theirs, Dpi));

        Console.WriteLine($"{name}: {worst:0.0000}% of the worst page differs in PDFium");
        worst.Should().BeLessThanOrEqualTo(limitPercent);
    }

    [Test]
    [Arguments("01-invoice", 0.048)]
    [Arguments("02-invoice-long", 0.074)]
    [Arguments("04-credit-note", 0.0038)]
    [Arguments("06-investment-statement", 0.0000)]
    [Arguments(SustainabilityReport, 0.0996)]
    public async Task Differs_from_PeachPdf_in_Ghostscript_by_no_more_than_the_trial_did(string name, double limitPercent)
    {
        var (ours, theirs) = await RenderBothAsync(name);

        var worst = WorstPage(name, Ghostscript.Render(ours, Dpi), Ghostscript.Render(theirs, Dpi));

        Console.WriteLine($"{name}: {worst:0.0000}% of the worst page differs in Ghostscript");
        worst.Should().BeLessThanOrEqualTo(limitPercent);
    }

    /// <summary>This is why the wedge is left out. When PeachPDF draws it, this fails, and the wedge can be compared like the rest.</summary>
    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task The_wedge_of_the_pie_that_PeachPdf_leaves_out_is_drawn(string reader)
    {
        var (ours, theirs) = await RenderBothAsync(SustainabilityReport);
        // The middle of the wedge: 35 points from the middle of the pie, 14.4 degrees back from the top.
        var (x, y) = ((int)(103 * Dpi / 72.0), (int)(328.6 * Dpi / 72.0));

        Readers.Render(reader, ours, Dpi)[0].At(x, y).ShouldBeNear((204, 204, 204), "the last 8% of the pie is #ccc");
        Readers.Render(reader, theirs, Dpi)[0].At(x, y).Should().Be((255, 255, 255), "PeachPDF draws nothing there");
    }

    [Test]
    public async Task The_picture_that_PeachPdf_draws_away_from_its_box_is_in_its_box()
    {
        const int PixelsInAPoint = 4;
        const double PageWidth = 595.28, Margin = 20 * 72 / 25.4, WidthOfThePicture = 190, LeftOfTheBox = PageWidth - Margin - WidthOfThePicture;
        var (wholePoint, firstWholePixel) = ((int)LeftOfTheBox * PixelsInAPoint, (int)Math.Ceiling(LeftOfTheBox * PixelsInAPoint));
        var (topOfTheDarkHalf, bottomOfTheDarkHalf) = (150 * PixelsInAPoint, 200 * PixelsInAPoint);
        var (ours, theirs) = await RenderBothAsync(SustainabilityReport);

        var page = Pdfium.Render(ours, 72 * PixelsInAPoint)[0];
        page.HasInkIn(wholePoint, topOfTheDarkHalf, wholePoint + 2, bottomOfTheDarkHalf).Should().BeFalse("the box starts over half a point after the whole point");
        page.HasInkIn(firstWholePixel, topOfTheDarkHalf, firstWholePixel + 1, bottomOfTheDarkHalf).Should().BeTrue("the picture starts where its box does");
        Pdfium.Render(theirs, 72 * PixelsInAPoint)[0].HasInkIn(wholePoint, topOfTheDarkHalf, wholePoint + 2, bottomOfTheDarkHalf).Should().BeTrue(
            "PeachPDF rounds the picture down to the whole point, which is why the picture is left out of the comparison. Now that it does not, compare the picture like the rest");
    }

    [Test]
    [Arguments("04-credit-note")]
    [Arguments("06-investment-statement")]
    [Arguments(SustainabilityReport)]
    public async Task Is_drawn_with_the_fonts_of_the_repository_and_none_of_the_machine(string name)
    {
        var (ours, theirs) = await RenderBothAsync(name);

        // The credit note carries Source Code Pro in its own HTML, under another name.
        SavedPdf.Fonts(ours).Concat(SavedPdf.Fonts(theirs)).Should()
            .AllSatisfy(font => font.Replace("#20", " ").Should().Match(family => family.StartsWith("Liberation Sans") || family.StartsWith("Source Code Pro")));
    }

    private static async Task<(byte[] Ours, byte[] Theirs)> RenderBothAsync(string name)
    {
        var html = Renderers.Document(name);
        return (await Renderers.RenderAsync(html), await Renderers.RenderWithPeachPdfAsync(html));
    }

    private static double WorstPage(string name, IReadOnlyList<PageImage> ours, IReadOnlyList<PageImage> theirs)
    {
        ours.Should().HaveSameCount(theirs);
        return ours.Zip(theirs).Select((pages, index) =>
            name == SustainabilityReport && index == 0
                ? WithoutWhatPeachPdfGetsWrong(pages.First).PercentDifferentFrom(WithoutWhatPeachPdfGetsWrong(pages.Second))
                : pages.First.PercentDifferentFrom(pages.Second)).Max();
    }

    private static PageImage WithoutWhatPeachPdfGetsWrong(PageImage page) =>
        new[] { Wedge, Picture }.Aggregate(page, (rest, part) =>
            rest.Without((int)(part.Left * Dpi / 72), (int)(part.Top * Dpi / 72), (int)Math.Ceiling(part.Right * Dpi / 72), (int)Math.Ceiling(part.Bottom * Dpi / 72)));
}
