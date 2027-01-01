using PdfPinata.Drawing;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <summary>
/// What the engine drew on a canvas from <see cref="PdfCanvas.CreateTile"/>, kept as the drawing it
/// is and not as pixels. The engine draws it back with an opacity, through a mask, or many times.
/// </summary>
internal sealed class PdfTile(double width, double height, XForm form, PdfCanvas drawn) : Image
{
    public XForm Form => form;

    /// <summary>Where the tile reads among the text of the page, which is where its first text does, or null for a tile with no text.</summary>
    public int? TextReads => drawn.TextReads;

    /// <summary>The box of what was drawn on the tile, or null for a tile with nothing on it.</summary>
    public Rect? Inked => drawn.Inked;

    public override double Width => width;

    public override double Height => height;

    public override bool Interpolate { get; set; } = true;

    public override void Dispose()
    {
    }
}
