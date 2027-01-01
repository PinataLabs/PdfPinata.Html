namespace PdfPinata.Html.Tests.Support;

/// <summary>One page drawn as pixels: three bytes a pixel, red, green and blue, row by row from the top.</summary>
internal sealed record PageImage(int Width, int Height, byte[] Rgb)
{
    /// <summary>How far apart two channel values have to be before the eye tells the pixels apart.</summary>
    private const int VisibleDifference = 32;

    public (byte R, byte G, byte B) At(int x, int y)
    {
        var i = (y * Width + x) * 3;
        return (Rgb[i], Rgb[i + 1], Rgb[i + 2]);
    }

    /// <summary>The share of this page's pixels, in percent, that differ visibly from the other page's.</summary>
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

    /// <summary>The smallest rectangle that holds every pixel of a colour, within a tolerance for the smoothed edge.</summary>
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

    /// <summary>Whether anything is drawn in a rectangle of the page, which is white where nothing is.</summary>
    public bool HasInkIn(int left, int top, int right, int bottom)
    {
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
                if (At(x, y) is not (> 255 - VisibleDifference, > 255 - VisibleDifference, > 255 - VisibleDifference))
                    return true;
        return false;
    }

    /// <summary>Writes the page as a binary PPM file, which any image viewer opens.</summary>
    public void Save(string path)
    {
        using var file = File.Create(path);
        file.Write(System.Text.Encoding.ASCII.GetBytes($"P6\n{Width} {Height}\n255\n"));
        file.Write(Rgb);
    }
}
