using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <summary>
/// The places the engine has drawn one tile of a background at, for as long as they are whole rows
/// of a grid. The engine draws row after row, each from its first column.
/// </summary>
internal sealed class TileGrid(Image tile, Rect first)
{
    private int _count = 1;

    public Image Tile => tile;

    /// <summary>The engine sets this on the tile for as long as it draws it.</summary>
    public bool Interpolate { get; } = tile.Interpolate;

    /// <summary>The place of the tile in the top left corner.</summary>
    public Rect First => first;

    /// <summary>How many there are in the first row, which ends where the second starts.</summary>
    public int Columns { get; private set; } = 1;

    public int Rows => _count / Columns;

    /// <summary>How many there are in a last row that is not whole.</summary>
    public int Rest => _count % Columns;

    public double StepX { get; private set; } = first.Width;

    public double StepY { get; private set; } = first.Height;

    public Rect At(int column, int row) => new(first.X + column * StepX, first.Y + row * StepY, first.Width, first.Height);

    /// <returns>False where the tile is not the next of the grid. It is then not added.</returns>
    public bool TryAdd(Image image, Rect place)
    {
        if (image != tile || image.Interpolate != Interpolate || !IsNear(place.Width, first.Width, first.Width) || !IsNear(place.Height, first.Height, first.Height))
            return false;

        var inFirstRow = _count == Columns;
        if (inFirstRow && IsNear(place.Y, first.Y, first.Height))
        {
            var step = _count == 1 ? place.X - first.X : StepX;
            if (!IsStep(step, first.Width) || !IsNear(place.X, first.X + _count * step, first.Width))
                return false;
            StepX = step;
            Columns++;
        }
        else
        {
            var step = inFirstRow ? place.Y - first.Y : StepY;
            if (!IsStep(step, first.Height))
                return false;
            var (column, row) = (_count % Columns, _count / Columns);
            if (!IsNear(place.X, first.X + column * StepX, first.Width) || !IsNear(place.Y, first.Y + row * step, first.Height))
                return false;
            StepY = step;
        }
        _count++;
        return true;
    }

    // Tiles that lie over each other are drawn one by one, because in a pattern nothing says which of them is on top.
    private static bool IsStep(double step, double size) => step > size || IsNear(step, size, size);

    private static bool IsNear(double value, double expected, double size) => Math.Abs(value - expected) <= size / 1000;
}
