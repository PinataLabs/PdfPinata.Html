using PdfPinata.Html.Tests.Support;

namespace PdfPinata.Html.Wpt;

/// <summary>Goes wrong in the way the name of the file says, so that the tests of this runner can see what a run makes of it.</summary>
internal sealed class FaultyRenderer : IPageRenderer
{
    public Task<Drawing> RenderAsync(string path, bool print)
    {
        switch (Path.GetFileNameWithoutExtension(path))
        {
            case "crash":
                Environment.FailFast("The renderer crashed.");
                break;
            case "hang":
                Thread.Sleep(Timeout.Infinite);
                break;
            case "memory":
                var held = new List<byte[]>();
                while (true)
                    held.Add(GC.AllocateUninitializedArray<byte>(16 * 1024 * 1024));
        }
        return Task.FromResult(new Drawing([new PageImage(1, 1, [0, 128, 0])]));
    }
}
