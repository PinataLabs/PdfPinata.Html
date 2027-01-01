using System.Diagnostics;
using System.Text.Json;

namespace PdfPinata.Html.Wpt;

internal sealed class StoppedException(string message) : Exception(message);

/// <summary>Which web-platform-tests there are to run: one commit, and the directories taken from it.</summary>
internal sealed record TestSet(string Repository, string Commit, IReadOnlyList<string> Directories, IReadOnlyList<string> Support)
{
    public static TestSet Read(string file) => JsonSerializer.Deserialize<TestSet>(File.ReadAllText(file), Json.Options)!;
}

/// <summary>A folder that holds the files of a <see cref="TestSet"/>, and the only place a test is given a file from.</summary>
internal sealed class Checkout(string root)
{
    private static readonly string[] TestExtensions = [".html", ".htm", ".xht", ".xhtml", ".svg"];
    private static readonly string[] NotTestFolders = ["support", "resources", "reference", "references", "tools"];

    private readonly string _root = Path.GetFullPath(root) + Path.DirectorySeparatorChar;

    public static string FolderOf(string path) => path[..Math.Max(path.LastIndexOf('/'), 0)];

    /// <summary>The path in the checkout that a reference in a file of the folder names.</summary>
    public static string Resolve(string folder, string reference)
    {
        var address = new Uri(new Uri($"http://wpt.test/{folder}/"), reference.Trim());
        return address.Host == "wpt.test" ? Uri.UnescapeDataString(address.AbsolutePath)[1..] : address.ToString();
    }

    public byte[]? Read(string path)
    {
        var file = Path.GetFullPath(Path.Combine(_root, path));
        return file.StartsWith(_root, StringComparison.Ordinal) && File.Exists(file) ? File.ReadAllBytes(file) : null;
    }

    public string? ReadText(string path) => Read(path) is { } bytes ? new StreamReader(new MemoryStream(bytes)).ReadToEnd() : null;

    /// <summary>The files of a directory that say they are tests. A test that checks itself with script has no reference.</summary>
    public IReadOnlyList<Reftest> TestsIn(string directory)
    {
        var folder = Path.Combine(_root, directory);
        if (!Directory.Exists(folder))
            throw new StoppedException($"The directory {directory} is not in {_root}.");
        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(file => TestExtensions.Contains(Path.GetExtension(file)))
            .Select(file => Path.GetRelativePath(_root, file).Replace('\\', '/'))
            .Where(path => !path.Split('/').SkipLast(1).Any(NotTestFolders.Contains))
            .AsParallel().Select(path => Reftest.Parse(path, ReadText(path)!))
            .Where(test => test.Links.Count > 0 || test.NotRun == "checks itself with script")
            .OrderBy(test => test.Path, StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// Brings a folder to the files of the test set. Git checks every object it writes against the
    /// hash the commit gives it, and a second fetch of the same set only checks what is there.
    /// </summary>
    public static void Fetch(TestSet set, string folder)
    {
        Directory.CreateDirectory(folder);
        void Git(params string[] arguments) => RunGit(folder, arguments);

        Git("init", "--quiet");
        Git("config", "core.autocrlf", "false");
        Git("config", "core.longpaths", "true");
        // What checkout writes is then the same on Windows, which makes a link only where the user may.
        Git("config", "core.symlinks", "false");
        // A partial clone asks this remote for the files as checkout writes them.
        Git("config", "remote.origin.url", set.Repository);
        Git("config", "remote.origin.promisor", "true");
        Git("config", "remote.origin.partialclonefilter", "blob:none");
        Git(["sparse-checkout", "set", "--no-cone", .. set.Directories.Concat(set.Support).Select(directory => $"/{directory}/")]);
        if (RunGit(folder, ["rev-parse", "--quiet", "--verify", "HEAD"], mayFail: true).Trim() != set.Commit)
            Git("fetch", "--quiet", "--depth", "1", "--filter=blob:none", "origin", set.Commit);
        Git("checkout", "--quiet", "--force", "--detach", set.Commit);
        Verify(set, folder);
    }

    public static void Verify(TestSet set, string folder)
    {
        var commit = RunGit(folder, ["rev-parse", "HEAD"]).Trim();
        if (commit != set.Commit)
            throw new StoppedException($"{folder} holds commit {commit} of web-platform-tests, and the tests are of {set.Commit}.");
        var changed = RunGit(folder, ["status", "--porcelain"]);
        if (changed.Length > 0)
            throw new StoppedException($"{folder} is not what commit {set.Commit} holds:\n{changed}");
    }

    private static string RunGit(string folder, string[] arguments, bool mayFail = false)
    {
        var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in (string[])["-C", folder, .. arguments])
            start.ArgumentList.Add(argument);
        // Otherwise a folder that is not a repository yet takes the one around it.
        start.Environment["GIT_CEILING_DIRECTORIES"] = Path.GetDirectoryName(Path.GetFullPath(folder));
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        using var git = Process.Start(start)!;
        var errors = git.StandardError.ReadToEndAsync();
        var output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        if (git.ExitCode != 0 && !mayFail)
            throw new StoppedException($"git {string.Join(' ', arguments.Take(3))} ended with code {git.ExitCode}: {errors.Result.Trim()}");
        return output;
    }
}
