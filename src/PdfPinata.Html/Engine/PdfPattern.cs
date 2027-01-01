using System.Globalization;
using System.Text;
using PdfPinata.Drawing;
using PdfPinata.Pdf;
using PdfPinata.Pdf.Advanced;
using PdfPinata.Pdf.Annotations;

namespace PdfPinata.Html.Engine;

/// <summary>
/// Tiles drawn as a PDF tiling pattern. PdfPinata has no brush for one, so the pattern is made of the
/// content of a form with the tile on it, and another form, which the canvas can draw, is filled with it.
/// </summary>
internal static class PdfPattern
{
    public static XForm Of(PdfDocument document, TileGrid tiles, double width, double height)
    {
        // The form of the cell is a point higher than the tile, so that the cell does not start at the origin.
        // PDFium would otherwise round the distance between the tiles up to a whole pixel.
        var (cellWidth, cellHeight) = tiles.Tile is PdfTile tile ? (tile.Width, tile.Height) : (100, 100);
        var cell = new XForm(document, new XSize(Math.Max(cellWidth, 1), cellHeight + 1));
        using (var graphics = XGraphics.FromForm(cell))
        {
            if (tiles.Tile is PdfTile { Form: var form })
                graphics.DrawImage(form, 0, 0);
            else
                graphics.DrawImage(((PdfImage)tiles.Tile).XImage, 0, 0, cellWidth, cellHeight);
        }

        var area = new XForm(document, new XSize(Math.Max(width, 1), Math.Max(height, 1)));
        using (XGraphics.FromForm(area))
        {
        }

        var (scaleX, scaleY) = (tiles.First.Width / cellWidth, tiles.First.Height / cellHeight);
        var (drawn, filled) = (DictionaryOf(document, cell), DictionaryOf(document, area));
        var pattern = new PdfTilingPattern(document)
        {
            Elements =
            {
                ["/PaintType"] = new PdfInteger(1),
                ["/TilingType"] = new PdfInteger(2),
                ["/BBox"] = new PdfRectangle(new XPoint(0, 1), new XPoint(cellWidth, cellHeight + 1)),
                ["/XStep"] = new PdfReal(tiles.StepX / scaleX),
                ["/YStep"] = new PdfReal(tiles.StepY / scaleY),
                ["/Resources"] = drawn.Elements["/Resources"],
            },
        };
        pattern.Elements.SetMatrix("/Matrix", new XMatrix(scaleX, 0, 0, scaleY, 0, area.PointHeight - (cellHeight + 1) * scaleY));
        pattern.CreateStream(drawn.Stream.UnfilteredValue);
        document.Internals.AddObject(pattern);

        filled.Elements["/Resources"] = new PdfDictionary(document)
        {
            Elements = { ["/Pattern"] = new PdfDictionary(document) { Elements = { ["/P"] = pattern.Reference } } },
        };
        filled.Elements.Remove("/Filter");
        filled.Stream.Value = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"/Pattern cs /P scn 0 {area.PointHeight - height:0.####} {width:0.####} {height:0.####} re f"));
        return area;
    }

    /// <summary>What a form is in the file. Of what PdfPinata makes public, only an annotation gives it.</summary>
    private static PdfDictionary DictionaryOf(PdfDocument document, XForm form)
    {
        var annotation = new PdfRubberStampAnnotation(document);
        annotation.SetAppearance(form);
        return annotation.Elements.GetDictionary("/AP").Elements.GetDictionary("/N");
    }
}
