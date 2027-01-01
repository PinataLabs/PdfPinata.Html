namespace PdfPinata.Html.Tests.Support;

internal sealed record PageImage(int Width, int Height, byte[] Rgb)
{
    private const int VisibleDifference = 32;

    public (byte R, byte G, byte B) At(int x, int y)
    {
        var i = (y * Width + x) * 3;
        return (Rgb[i], Rgb[i + 1], Rgb[i + 2]);
    }

    /// <summary>The page with a rectangle of it made white.</summary>
    public PageImage Without(int left, int top, int right, int bottom)
    {
        var rgb = (byte[])Rgb.Clone();
        for (var y = top; y < bottom; y++)
            rgb.AsSpan((y * Width + left) * 3, (right - left) * 3).Fill(255);
        return this with { Rgb = rgb };
    }

    /// <summary>
    /// Where a row of the page has the colour, between two of its columns: the first pixel of each
    /// stretch and the one after its last.
    /// </summary>
    public IReadOnlyList<(int Start, int End)> StretchesOf((byte R, byte G, byte B) colour, int y, int left, int right)
    {
        var stretches = new List<(int Start, int End)>();
        int? start = null;
        for (var x = left; x <= right; x++)
        {
            var (r, g, b) = x < right ? At(x, y) : default;
            var has = x < right && Math.Abs(r - colour.R) <= VisibleDifference && Math.Abs(g - colour.G) <= VisibleDifference
                && Math.Abs(b - colour.B) <= VisibleDifference;
            if (has)
                start ??= x;
            else if (start is { } from)
            {
                stretches.Add((from, x));
                start = null;
            }
        }
        return stretches;
    }

    public double PercentDifferentFrom(PageImage other)
    {
        if ((Width, Height) != (other.Width, other.Height))
            throw new ArgumentException($"The pages differ in size: {Width} x {Height} and {other.Width} x {other.Height} pixels.");
        var different = 0;
        for (var i = 0; i < Rgb.Length; i += 3)
            if (Math.Abs(Rgb[i] - other.Rgb[i]) > VisibleDifference || Math.Abs(Rgb[i + 1] - other.Rgb[i + 1]) > VisibleDifference
                || Math.Abs(Rgb[i + 2] - other.Rgb[i + 2]) > VisibleDifference)
                different++;
        return 100.0 * different / (Width * Height);
    }

    public (int Left, int Top, int Right, int Bottom)? BoundsOf((byte R, byte G, byte B) colour)
    {
        (int Left, int Top, int Right, int Bottom)? bounds = null;
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var (r, g, b) = At(x, y);
                if (Math.Abs(r - colour.R) > VisibleDifference || Math.Abs(g - colour.G) > VisibleDifference || Math.Abs(b - colour.B) > VisibleDifference)
                    continue;
                bounds = bounds is { } seen
                    ? (Math.Min(seen.Left, x), Math.Min(seen.Top, y), Math.Max(seen.Right, x + 1), Math.Max(seen.Bottom, y + 1))
                    : (x, y, x + 1, y + 1);
            }
        return bounds;
    }

    public bool HasInkIn(int left, int top, int right, int bottom)
    {
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
                if (At(x, y) is not (> 255 - VisibleDifference, > 255 - VisibleDifference, > 255 - VisibleDifference))
                    return true;
        return false;
    }
}
