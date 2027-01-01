using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace PdfPinata.Html.SmokeTests;

internal static class BlazorApp
{
    /// <summary>Serves a published app, has its page render the document, and saves what the browser downloads.</summary>
    public static async Task DownloadAsync(string wwwroot, string file)
    {
        await using var server = Serve(Path.GetFullPath(wwwroot));
        await server.StartAsync();

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync();
        page.SetDefaultTimeout(120_000);
        // Blazor logs an exception that nothing caught as an error. Waiting for the download alone would only time out.
        var failed = new TaskCompletionSource<IDownload>();
        page.Console += (_, message) =>
        {
            if (message.Type == "error")
                failed.TrySetException(new InvalidOperationException($"The page logged an error: {message.Text}"));
        };
        page.PageError += (_, error) => failed.TrySetException(new InvalidOperationException($"The page threw: {error}"));

        var download = await await Task.WhenAny(RenderAsync(), failed.Task);
        await download.SaveAsAsync(file);

        async Task<IDownload> RenderAsync()
        {
            await page.GotoAsync(server.Urls.Single());
            return await page.RunAndWaitForDownloadAsync(() => page.Locator("#render").ClickAsync());
        }
    }

    private static WebApplication Serve(string wwwroot)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.UseFileServer(new FileServerOptions
        {
            FileProvider = new PhysicalFileProvider(wwwroot),
            StaticFileOptions = { ServeUnknownFileTypes = true },
        });
        return app;
    }
}
