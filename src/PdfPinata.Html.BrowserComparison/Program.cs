using System.Diagnostics;
using PdfPinata.Html.BrowserComparison;

const int BrowsersAtOnce = 4;

try
{
    var clock = Stopwatch.StartNew();
    var (browserPath, outputFolder, files) = Arguments(args);
    var browser = Browser.Find(browserPath);
    Directory.CreateDirectory(outputFolder);

    var results = new Comparison[files.Count];
    await Parallel.ForEachAsync(files.Index(), new ParallelOptions { MaxDegreeOfParallelism = BrowsersAtOnce }, async (file, _) =>
    {
        var name = Path.GetFileNameWithoutExtension(file.Item);
        var result = await Comparison.RunAsync(browser, name, await File.ReadAllTextAsync(file.Item, CancellationToken.None));
        foreach (var (writer, rendering) in new[] { ("browser", result.Browser), ("package", result.Package), ("peachpdf", result.Peach) })
            await File.WriteAllBytesAsync(Path.Combine(outputFolder, $"{name}-{writer}.pdf"), rendering.Pdf, CancellationToken.None);
        result.WriteImages(outputFolder);
        results[file.Index] = result;
    });

    var report = Report.Write(browser.Version, results);
    await File.WriteAllTextAsync(Path.Combine(outputFolder, "report.md"), report);
    Console.WriteLine(report);
    Console.WriteLine($"The report, the PDFs and an image of each page are in {outputFolder}. It took {clock.Elapsed.TotalSeconds:0} seconds.");
    return 0;
}
catch (UsageException e)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}

static (string? Browser, string Output, IReadOnlyList<string> Files) Arguments(string[] args)
{
    string? browser = null, output = null;
    var files = new List<string>();
    for (var i = 0; i < args.Length; i++)
        switch (args[i])
        {
            case "--browser" when i + 1 < args.Length: browser = args[++i]; break;
            case "--output" when i + 1 < args.Length: output = args[++i]; break;
            case var file when File.Exists(file): files.Add(file); break;
            default: throw new UsageException($"'{args[i]}' is no HTML file. Usage: [--browser <path>] [--output <folder>] [file.html ...]");
        }
    if (files.GroupBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1) is { } same)
        throw new UsageException($"The output files take the name of the HTML file, and two files have the name '{same.Key}': {string.Join(" and ", same)}.");
    if (files.Count == 0)
        files.AddRange(new[] { "Documents", "Cases" }.SelectMany(folder =>
            Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, folder), "*.html").Order(StringComparer.Ordinal)));
    return (browser, Path.GetFullPath(output ?? Path.Combine("artifacts", "browser-comparison")), files);
}
