namespace PdfPinata.Html.Engine;

/// <content>
/// What this canvas does not do yet. Each member gives the answer the engine defines for a canvas
/// that cannot, so the engine paints the content with no tag.
/// </content>
internal sealed partial class PdfCanvas
{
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
