using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// A background that repeats often is one pattern in the file. The box of these tests is 300 points by
/// 200 at the top left of the page's content, which is 40 points in from the page's edges.
/// </summary>
public class RepeatedBackgroundTests
{
    private const string Green = "url(data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNgaGAAAAEEAIFw9selAAAAAElFTkSuQmCC)";

    /// <summary>Two pixels by two: red and blue, and under them green and black.</summary>
    private const string Quarters = "url(data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAFElEQVR4nGP4z8DAwPCfgaEBRAMAF3kCf2CFuUkAAAAASUVORK5CYII=)";

    private const string SvgQuarters = "url(\"data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 2 2' preserveAspectRatio='none'%3E"
        + "%3Cpath d='M0 0h1v1h-1z' fill='red'/%3E%3Cpath d='M1 0h1v1h-1z' fill='blue'/%3E%3Cpath d='M0 1h1v1h-1z' fill='green'/%3E%3Cpath d='M1 1h1v1h-1z'/%3E%3C/svg%3E\")";

    private static readonly (int R, int G, int B) Red = (255, 0, 0), Blue = (0, 0, 255), DarkGreen = (0, 128, 0), Black = (0, 0, 0);

    [Test]
    public async Task An_image_of_one_pixel_colours_every_page_and_makes_a_small_file()
    {
        var pdf = await Renderers.RenderAsync($"<style>@page {{ size: A4; margin: 0 }} body {{ margin: 0 }} div {{ height: 297mm; break-after: page; background: {Green} }}</style>"
            + "<div></div><div></div><div></div>");

        pdf.Length.Should().BeLessThan(10_000);
        SavedPdf.Images(pdf).Should().Equal((1, 1));
        foreach (var page in Pdfium.Render(pdf, dpi: 40).Take(3))
        {
            page.At(1, 1).ShouldBeNear(DarkGreen, "the background starts at the top left");
            page.At(page.Width - 3, page.Height - 3).ShouldBeNear(DarkGreen, "the background reaches the bottom right");
        }
    }

    [Test]
    [MatrixDataSource]
    public async Task Every_tile_is_where_CSS_puts_it(
        [Matrix(Readers.Pdfium, Readers.Ghostscript)] string reader, [Matrix(Quarters, SvgQuarters)] string image,
        [Matrix("size", "position", "round", "space", "scale", "opacity")] string what)
    {
        const double roundX = 300.0 / 27, roundY = 200.0 / 22, spaceX = 11 + 3.0 / 26, spaceY = 9 + 2.0 / 21;
        var (style, left, top, width, height, stepX, stepY) = what switch
        {
            "size" => ("0 0 / 11.3pt 9.7pt", 0, 0, 11.3, 9.7, 11.3, 9.7),
            "position" => ("3.3pt 1.7pt / 11pt 9pt", 3.3 - 11, 1.7 - 9, 11, 9, 11, 9),
            "round" => ("0 0 / 11pt 9pt round", 0, 0, roundX, roundY, roundX, roundY),
            "space" => ("0 0 / 11pt 9pt space", 0, 0, 11, 9, spaceX, spaceY),
            "scale" => ("0 0 / 15pt 12pt; transform-origin: 0 0; transform: scale(0.7, 0.8)", 0, 0, 10.5, 9.6, 10.5, 9.6),
            _ => ("0 0 / 11pt 9pt; opacity: 0.5", 0.0, 0.0, 11.0, 9.0, 11.0, 9.0),
        };
        const int dpi = 288, pixels = dpi / 72;

        var page = Readers.Render(reader, await Renderers.RenderAsync(Box($"{image} {style}")), dpi)[0];

        foreach (var (column, row) in new[] { (1, 1), (9, 1), (1, 9), (17, 15) })
        {
            ShouldBe(0.25, 0.25, Red);
            ShouldBe(0.75, 0.25, Blue);
            ShouldBe(0.25, 0.75, DarkGreen);
            ShouldBe(0.75, 0.75, Black);

            void ShouldBe(double across, double down, (int R, int G, int B) colour)
            {
                if (what == "opacity")
                    colour = (128 + colour.R / 2, 128 + colour.G / 2, 128 + colour.B / 2);
                var (x, y) = (40 + left + column * stepX + across * width, 40 + top + row * stepY + down * height);
                page.At((int)(x * pixels), (int)(y * pixels)).ShouldBeNear(colour, $"of tile {column}, {row} at {across}, {down}");
            }
        }
    }

    [Test]
    [MatrixDataSource]
    public async Task There_are_no_seams_between_tiles(
        [Matrix(Readers.Pdfium, Readers.Ghostscript)] string reader, [Matrix(72, 130)] int dpi, [Matrix("0.75pt", "3.1pt", "7.3pt")] string size)
    {
        var page = Readers.Render(reader, await Renderers.RenderAsync(Box($"{Green} 0 0 / {size} {size}")), dpi)[0];

        for (var y = 42 * dpi / 72; y < 238 * dpi / 72; y++)
            page.StretchesOf((0, 128, 0), y, 42 * dpi / 72, 338 * dpi / 72).Should().ContainSingle("row {0} is whole", y)
                .Which.Should().Be((42 * dpi / 72, 338 * dpi / 72));
    }

    [Test]
    [Arguments(Readers.Pdfium)]
    [Arguments(Readers.Ghostscript)]
    public async Task Tiles_end_where_the_box_does_and_show_no_further(string reader)
    {
        var page = Readers.Render(reader, await Renderers.RenderAsync(Box($"{Green} 0 0 / 7pt 7pt; border-radius: 50pt")), 72)[0];

        page.At(337, 140).ShouldBeNear(DarkGreen, "the box reaches this far");
        page.At(190, 237).ShouldBeNear(DarkGreen, "the box reaches this far");
        foreach (var (x, y) in new[] { (45, 45), (342, 140), (190, 242) })
            page.At(x, y).ShouldBeNear((255, 255, 255), "this is outside the box, or cut off with its corner");
    }

    private static string Box(string background) =>
        "<style>body { margin: 0 } div { width: 300pt; height: 200pt; background: " + background + " }</style><div></div>";
}
