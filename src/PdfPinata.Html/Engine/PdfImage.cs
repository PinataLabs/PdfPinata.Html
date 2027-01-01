using PdfPinata.Drawing;
using PeachDrawing.Core;
using PeachImage;
using static PinataLayout.DocumentObjectModel.Shapes.ImageSource;
using Image = PeachDrawing.Core.Image;
using PdfPixels = PinataLayout.DocumentObjectModel.Shapes.PixelBuffer;

namespace PdfPinata.Html.Engine;

internal sealed class PdfImage(int width, int height, byte[] bgra, int exifOrientation = 1) : Image
{
    private XImage? _image;

    public override double Width => width;

    public override double Height => height;

    public override int ExifOrientation => exifOrientation;

    public override bool Interpolate { get; set; } = true;

    public XImage XImage
    {
        get
        {
            _image ??= XImage.FromImageSource(new Pixels(width, height, () => bgra));
            _image.Interpolate = Interpolate;
            return _image;
        }
    }

    /// <summary>The engine draws an image from these when it paints one into a picture of an effect.</summary>
    public override PixelBuffer? GetPixels()
    {
        var premultipliedRgba = new byte[bgra.Length];
        for (var i = 0; i < bgra.Length; i += 4)
        {
            var alpha = bgra[i + 3];
            premultipliedRgba[i] = Premultiplied(bgra[i + 2], alpha);
            premultipliedRgba[i + 1] = Premultiplied(bgra[i + 1], alpha);
            premultipliedRgba[i + 2] = Premultiplied(bgra[i], alpha);
            premultipliedRgba[i + 3] = alpha;
        }
        return new PixelBuffer(width, height, premultipliedRgba);

        static byte Premultiplied(byte channel, byte alpha) => (byte)((channel * alpha + 127) / 255);
    }

    public static PdfImage From(RasterSurface surface)
    {
        var premultipliedRgba = surface.Pixels;
        var pixels = new byte[premultipliedRgba.Length];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = premultipliedRgba[i + 3];
            pixels[i] = Straight(premultipliedRgba[i + 2], alpha);
            pixels[i + 1] = Straight(premultipliedRgba[i + 1], alpha);
            pixels[i + 2] = Straight(premultipliedRgba[i], alpha);
            pixels[i + 3] = alpha;
        }
        SpreadColourIntoClearPixels(pixels, surface.Width, surface.Height);
        return new PdfImage(surface.Width, surface.Height, pixels);

        static byte Straight(byte channel, byte alpha) => alpha == 0 ? (byte)0 : (byte)Math.Min(255, (channel * 255 + alpha / 2) / alpha);
    }

    /// <summary>
    /// Gives each clear pixel within two of a visible one the colour of the pixels beside it. A reader
    /// that smooths a picture it enlarges mixes the colour of each pixel with its neighbours', so a
    /// clear pixel left black draws a dark line round every shape in the picture.
    /// </summary>
    private static void SpreadColourIntoClearPixels(byte[] bgra, int width, int height)
    {
        const int Reach = 2;
        // The step of the spreading a clear pixel took its colour in, so that a step reads only what the steps before it wrote.
        var colouredIn = new byte[width * height];
        for (byte step = 1; step <= Reach; step++)
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var pixel = y * width + x;
                    if (bgra[pixel * 4 + 3] != 0 || colouredIn[pixel] != 0)
                        continue;
                    int blue = 0, green = 0, red = 0, count = 0;
                    for (var nearY = Math.Max(y - 1, 0); nearY <= Math.Min(y + 1, height - 1); nearY++)
                        for (var nearX = Math.Max(x - 1, 0); nearX <= Math.Min(x + 1, width - 1); nearX++)
                        {
                            var near = nearY * width + nearX;
                            if (bgra[near * 4 + 3] == 0 && (colouredIn[near] == 0 || colouredIn[near] == step))
                                continue;
                            (blue, green, red, count) = (blue + bgra[near * 4], green + bgra[near * 4 + 1], red + bgra[near * 4 + 2], count + 1);
                        }
                    if (count == 0)
                        continue;
                    (bgra[pixel * 4], bgra[pixel * 4 + 1], bgra[pixel * 4 + 2]) = ((byte)(blue / count), (byte)(green / count), (byte)(red / count));
                    colouredIn[pixel] = step;
                }
    }

    public static PdfImage Decode(Stream stream, ImageOrientation orientation)
    {
        if (!PeachImage.Image.TryLoad(stream, out var decoded, new DecoderOptions { TargetPixelFormat = PixelFormat.Rgba32 }) || decoded is null)
            throw new InvalidDataException("The data is not an image that can be decoded.");
        using (decoded)
        {
            var pixels = decoded.PixelMemory.Span.ToArray();
            for (var i = 0; i < pixels.Length; i += 4)
                (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            return new PdfImage(decoded.Width, decoded.Height, pixels, (int)orientation);
        }
    }

    /// <summary>
    /// Lets go of the pixels. PdfPinata compresses them into the document when it draws the image, but
    /// the document holds on to the image, and so to its pixels, for as long as it lives.
    /// </summary>
    public override void Dispose() => bgra = [];

    private sealed class Pixels(int width, int height, Func<byte[]> bgra) : IImageSource
    {
        public int Width => width;

        public int Height => height;

        public string Name { get; } = "html-" + Guid.NewGuid().ToString("N");

        // False makes PdfPinata ask for a JPEG. True makes it take the pixels, and it writes no mask where every pixel is opaque.
        public bool Transparent => true;

        public void SaveAsJpeg(MemoryStream ms) => throw new NotSupportedException();

        public PdfPixels GetPixels() => new(width, height, bgra());
    }
}
