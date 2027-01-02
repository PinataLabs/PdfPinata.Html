using PdfPinata.Drawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <content>
/// A background that repeats. The engine draws its tiles one at a time, between a clip to the
/// background and the end of that clip. Where they are many, one pattern is drawn in their place.
/// </content>
internal sealed partial class PdfCanvas
{
    // Readers place tiles more exactly where each is drawn by itself, and a few take no longer. Between the
    // turned tiles of a pattern Ghostscript leaves gaps, so there it has to be worth it.
    private const int FewTiles = 64, FewTurnedTiles = 4096;

    private TileGrid? _tiles;

    /// <summary>What is drawn through this comes after the tiles that wait to be drawn.</summary>
    private PdfContent Content
    {
        get
        {
            context.ThrowIfStopped();
            DrawTiles();
            return _content;
        }
    }

    private void AddTile(Image image, Rect place)
    {
        context.CountPatternTile();
        if (_tiles?.TryAdd(image, place) == true)
            return;
        DrawTiles();
        _tiles = new TileGrid(image, place);
    }

    private void DrawTiles()
    {
        if (_tiles is not { } tiles)
            return;
        _tiles = null;
        var whole = tiles.Rows;
        var rows = tiles.Rest > 0 ? whole + 1 : whole;
        var area = new Rect(tiles.First.X, tiles.First.Y, (tiles.Columns - 1) * tiles.StepX + tiles.First.Width, (rows - 1) * tiles.StepY + tiles.First.Height);
        _content.Draw(area, page =>
        {
            var interpolate = tiles.Tile.Interpolate;
            tiles.Tile.Interpolate = tiles.Interpolate;
            var isTurned = _transform is not ({ M12: 0, M21: 0 } or { M11: 0, M22: 0 });
            if (document is not null && whole * tiles.Columns > (isTurned ? FewTurnedTiles : FewTiles))
            {
                var (width, height) = ((tiles.Columns - 1) * tiles.StepX + tiles.First.Width, (whole - 1) * tiles.StepY + tiles.First.Height);
                context.CountPattern(width * height);
                var pattern = PdfPattern.Of(document, tiles, width, height);
                page.DrawImage(pattern, tiles.First.X, tiles.First.Y, pattern.PointWidth, pattern.PointHeight);
            }
            else
            {
                for (var row = 0; row < whole; row++)
                    for (var column = 0; column < tiles.Columns; column++)
                        PlaceWhole(page, tiles.Tile, tiles.At(column, row));
            }
            for (var column = 0; column < tiles.Rest; column++)
                PlaceWhole(page, tiles.Tile, tiles.At(column, whole));
            tiles.Tile.Interpolate = interpolate;
        });
    }

    private void PlaceWhole(XGraphics page, Image image, Rect place) => PlacePart(page, image, place, new Rect(0, 0, image.Width, image.Height));
}
