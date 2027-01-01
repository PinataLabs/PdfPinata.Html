using PeachDrawing.Core;
using PeachDrawing.Text.Shaping;

namespace PdfPinata.Html.Engine;

/// <content>
/// What this canvas does not do yet. Each member gives the answer the engine defines for a canvas
/// that cannot, so the engine paints the content plainly: text it wanted as an outline as text,
/// content with no tag.
/// </content>
internal sealed partial class PdfCanvas
{
    public override GraphicsPath? GetTextOutline(string str, Font font, PaintPoint baselineOrigin, double letterSpacing = 0,
        ShapeSettings? features = null) => null;

    public override void BeginMarkedContent(string structureType, int mcid)
    {
    }

    public override void EndMarkedContent()
    {
    }

    public override void BeginArtifact()
    {
    }

    public override void BeginVariableText()
    {
    }

    public override void EndVariableText()
    {
    }
}
