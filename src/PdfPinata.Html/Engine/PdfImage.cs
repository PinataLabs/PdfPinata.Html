using PdfPinata.Drawing;
using PeachDrawing.Core;
using PeachImage;
using static PinataLayout.DocumentObjectModel.Shapes.ImageSource;
using Image = PeachDrawing.Core.Image;
using PdfPixels = PinataLayout.DocumentObjectModel.Shapes.PixelBuffer;

namespace PdfPinata.Html.Engine;

/// <summary>A decoded image of the document, which becomes one image of the PDF the first time it is drawn.</summary>
internal sealed class PdfImage(int width, int height, byte[] bgra) : Image
{
    private XImage? _image;

    public override double Width => width;

    public override double Height => height;

    public override bool Interpolate { get; set; } = true;

    public XImage XImage => _image ??= XImage.FromImageSource(new Pixels(width, height, bgra));

    public static PdfImage Decode(Stream stream)
    {
        if (!PeachImage.Image.TryLoad(stream, out var decoded, new DecoderOptions { TargetPixelFormat = PixelFormat.Rgba32 }) || decoded is null)
            throw new InvalidDataException("The data is not an image that can be decoded.");
        using (decoded)
        {
            var pixels = decoded.PixelMemory.Span.ToArray();
            for (var i = 0; i < pixels.Length; i += 4)
                (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            return new PdfImage(decoded.Width, decoded.Height, pixels);
        }
    }

    public override void Dispose()
    {
    }

    private sealed class Pixels(int width, int height, byte[] bgra) : IImageSource
    {
        public int Width => width;

        public int Height => height;

        public string Name { get; } = "html-" + Guid.NewGuid().ToString("N");

        // False makes PdfPinata ask for a JPEG. True makes it take the pixels, and it writes no mask where every pixel is opaque.
        public bool Transparent => true;

        public void SaveAsJpeg(MemoryStream ms) => throw new NotSupportedException();

        public PdfPixels GetPixels() => new(width, height, bgra);
    }
}
