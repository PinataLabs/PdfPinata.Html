using PdfPinata.Html.BrowserComparison;

namespace PdfPinata.Html.Wpt;

/// <summary>Keeps what a renderer drew as PNG files, to look at.</summary>
internal sealed class PictureFolder(IPageRenderer renderer, string folder) : IPageRenderer
{
    public async Task<Drawing> RenderAsync(string path, bool print)
    {
        var drawing = await renderer.RenderAsync(path, print);
        Directory.CreateDirectory(folder);
        foreach (var (page, index) in drawing.Pages.Select((page, index) => (page, index)))
            Png.Write(Path.Combine(folder, $"{path.Replace('/', '_')}-{index + 1}.png"), page);
        return drawing;
    }
}
