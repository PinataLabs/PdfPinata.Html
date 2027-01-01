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
        {
            var file = Path.Combine(folder, $"{path.Replace('/', '_')}{(print ? "-print" : "")}-{index + 1}.png");
            // Two processes can draw the same reference, so each writes a file of its own and only a whole picture takes the name.
            var own = $"{file}.{Environment.ProcessId}";
            Png.Write(own, page);
            File.Move(own, file, overwrite: true);
        }
        return drawing;
    }
}
