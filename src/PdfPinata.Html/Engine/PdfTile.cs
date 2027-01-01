using PdfPinata.Drawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <summary>
/// What the engine drew on a canvas from <see cref="PdfCanvas.CreateTile"/>, kept as the drawing it
/// is and not as pixels. The engine draws it back with an opacity, through a mask, or many times.
/// </summary>
internal sealed class PdfTile(double width, double height, XForm form) : Image
{
    public XForm Form => form;

    public override double Width => width;

    public override double Height => height;

    public override bool Interpolate { get; set; } = true;

    public override void Dispose()
    {
    }
}
