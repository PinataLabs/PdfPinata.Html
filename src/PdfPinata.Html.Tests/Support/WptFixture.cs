using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PdfPinata.Html.Tests.Support;

/// <summary>
/// A few files written here, in a git repository of their own that stands in for the one of the
/// web-platform-tests, and the runner started on them as a program.
/// </summary>
internal sealed class WptFixture : IDisposable
{
    private static readonly string Runner = typeof(WptFixture).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "WptRunner").Value! + (OperatingSystem.IsWindows() ? ".exe" : "");

    private readonly string _root = Directory.CreateTempSubdirectory("pdfpinata-html-wpt-").FullName;

    public WptFixture(params (string Path, string Content)[] files)
    {
        var origin = Path.Combine(_root, "origin");
        foreach (var (path, content) in files)
            Write(Path.Combine(origin, path), content);
        Write(Path.Combine(origin, "fonts", "Ahem.ttf"), TestFonts.Read("LiberationSans-Regular.ttf"));
        Git(origin, "init", "--quiet");
        Git(origin, "config", "uploadpack.allowFilter", "true");
        Git(origin, "add", "--all");
        Git(origin, "-c", "user.name=test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "tests");
        Commit = Git(origin, "rev-parse", "HEAD").Trim();
        WriteTests(Commit, files.Select(file => string.Join('/', file.Path.Split('/').Take(2))).Distinct().ToArray());
    }

    public string Commit { get; }

    public string Checkout => Path.Combine(_root, "checkout");

    public void WriteTests(string commit, params string[] directories) =>
        Write(Path.Combine(_root, "tests.json"), JsonSerializer.Serialize(new { repository = new Uri(Path.Combine(_root, "origin")).AbsoluteUri, commit, directories, support = new[] { "fonts" } }));

    public void EditRecord(Action<JsonObject> edit)
    {
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, "record.json")))!.AsObject();
        edit(record);
        Write(Path.Combine(_root, "record.json"), record.ToJsonString());
    }

    public (int Code, string Output) Run(params string[] arguments) =>
        Start(Runner, [.. arguments, "--tests", Path.Combine(_root, "tests.json"), "--record", Path.Combine(_root, "record.json"), "--checkout", Checkout, "--workers", "2"]);

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_root, recursive: true);
    }

    private static string Git(string folder, params string[] arguments)
    {
        var (code, output) = Start("git", ["-C", folder, .. arguments]);
        return code == 0 ? output : throw new InvalidOperationException(output);
    }

    private static (int Code, string Output) Start(string program, IEnumerable<string> arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + errors.Result);
    }

    private static void Write(string file, string content) => Write(file, System.Text.Encoding.UTF8.GetBytes(content));

    private static void Write(string file, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, content);
    }
}
