using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using PdfPinata.Html.Tests.Support;

namespace PdfPinata.Html.BrowserComparison;

internal sealed partial class Browser(string path)
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    private static readonly (string File, string Family, int Weight, string Style)[] FontFaces =
    [
        ("LiberationSans-Regular.ttf", "Liberation Sans", 400, "normal"),
        ("LiberationSans-Bold.ttf", "Liberation Sans", 700, "normal"),
        ("LiberationSans-Italic.ttf", "Liberation Sans", 400, "italic"),
        ("LiberationSans-BoldItalic.ttf", "Liberation Sans", 700, "italic"),
        ("NotoSansArabic-Regular.ttf", "Noto Sans Arabic", 400, "normal"),
        ("NotoSansDevanagari-Regular.ttf", "Noto Sans Devanagari", 400, "normal"),
        ("SourceCodePro-Regular.otf", "Source Code Pro", 400, "normal"),
    ];

    /// <summary>The rules go first in the head, so a rule of the document wins.</summary>
    private static readonly Lazy<string> PageAndFontRules = new(() => "<style>" + Renderers.PageRule + string.Concat(FontFaces.Select(face =>
        $"@font-face{{font-family:'{face.Family}';font-weight:{face.Weight};font-style:{face.Style};src:url(data:font/sfnt;base64,"
        + Convert.ToBase64String(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", face.File))) + ")}")) + "</style>");

    public string Version { get; private init; } = "";

    public static Browser Find(string? path)
    {
        var found = path is not null
            ? File.Exists(path) ? path : throw new UsageException($"There is no browser at '{path}'.")
            : Candidates().FirstOrDefault(File.Exists)
              ?? throw new UsageException("No Chromium browser was found. Install Microsoft Edge, Chrome or Chromium, or name one with --browser <path>.");
        return new Browser(found) { Version = VersionOf(found) };
    }

    public async Task<byte[]> PrintAsync(string html)
    {
        var head = Head().Match(html);
        if (!head.Success)
            throw new UsageException("The HTML has no <head>, which is where the browser's copy of the fonts goes.");

        var folder = Directory.CreateTempSubdirectory("pdfpinata-html-browser-").FullName;
        try
        {
            var (input, output) = (Path.Combine(folder, "in.html"), Path.Combine(folder, "out.pdf"));
            // The byte order mark tells the browser the encoding.
            await File.WriteAllTextAsync(input, html.Insert(head.Index + head.Length, PageAndFontRules.Value), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            var start = new ProcessStartInfo(path)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList =
                {
                    "--headless", "--disable-gpu", "--disable-extensions", "--no-first-run", "--no-default-browser-check",
                    "--user-data-dir=" + Path.Combine(folder, "profile"), "--no-pdf-header-footer", "--print-to-pdf=" + output,
                    new Uri(input).AbsoluteUri,
                },
            };
            using var process = Process.Start(start)!;
            var (standard, errors) = (process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
            using var limit = new CancellationTokenSource(Limit);
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                throw new InvalidOperationException($"The browser did not print within {Limit.TotalSeconds} seconds.");
            }
            if (!File.Exists(output))
                throw new InvalidOperationException($"The browser ended with code {process.ExitCode} and wrote no PDF: {await standard} {await errors}");
            return await File.ReadAllBytesAsync(output);
        }
        finally
        {
            await DeleteAsync(folder);
        }
    }

    [GeneratedRegex(@"<head(\s[^>]*)?>", RegexOptions.IgnoreCase)]
    private static partial Regex Head();

    /// <summary>The helper processes of a browser can hold files of its profile for a moment after it ends.</summary>
    private static async Task DeleteAsync(string folder)
    {
        for (var attempt = 1; ; attempt++)
            try
            {
                Directory.Delete(folder, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (attempt == 20)
                {
                    Console.Error.WriteLine($"The browser's temporary folder was left at {folder}: {e.Message}");
                    return;
                }
                await Task.Delay(100);
            }
    }

    private static IEnumerable<string> Candidates()
    {
        if (OperatingSystem.IsWindows())
            return from product in new[] { @"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe", @"Chromium\Application\chrome.exe" }
                   from root in new[] { "ProgramFiles(x86)", "ProgramFiles", "LocalAppData" }
                   select Path.Combine(Environment.GetEnvironmentVariable(root) ?? "", product);
        if (OperatingSystem.IsMacOS())
            return from product in new[] { "Microsoft Edge", "Google Chrome", "Chromium" }
                   select $"/Applications/{product}.app/Contents/MacOS/{product}";
        return from product in new[] { "microsoft-edge", "google-chrome", "chromium", "chromium-browser" }
               from folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
               select Path.Combine(folder, product);
    }

    /// <summary>On Windows, --version opens the browser, so the version is read from the file.</summary>
    private static string VersionOf(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return $"{info.ProductName} {info.ProductVersion}";
        }
        using var process = Process.Start(new ProcessStartInfo(path, "--version") { RedirectStandardOutput = true })!;
        return process.StandardOutput.ReadToEnd().Trim();
    }
}
