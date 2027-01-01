using System.Text.Json;

namespace PdfPinata.Html.Wpt;

/// <summary>What is known of one directory.</summary>
/// <param name="Tests">How many tests it has that need no script.</param>
/// <param name="Engine">How many of those the engine passes when it draws a screen itself, with the fonts the package is given.</param>
/// <param name="EnginePrint">How many it passes when it draws the pages that the package gives it.</param>
/// <param name="Shortfall">Why the package passes over 2% fewer than <paramref name="Engine"/>, where it does.</param>
internal sealed record DirectoryRecord(int Tests, int? Engine = null, int? EnginePrint = null, string? Shortfall = null)
{
    private const double Bar = 0.98;

    public IReadOnlyList<string> Passing { get; init; } = [];

    /// <summary>The tests with a character no font has. Nobody can pass them, so they are not counted for the engine either.</summary>
    public IReadOnlyList<string> NoGlyph { get; init; } = [];

    public bool NeedsExplaining(int passes) => passes < Engine * Bar && string.IsNullOrWhiteSpace(Shortfall);
}

/// <summary>The committed passes, and the tests known to end their process or run out of time.</summary>
internal sealed record Record(string Commit)
{
    public SortedDictionary<string, DirectoryRecord> Directories { get; init; } = new(StringComparer.Ordinal);

    public SortedDictionary<string, string> Stops { get; init; } = new(StringComparer.Ordinal);

    public static Record Read(string file, string commit)
    {
        if (!File.Exists(file))
            throw new StoppedException($"There is no record at {file}.");
        var record = JsonSerializer.Deserialize<Record>(File.ReadAllText(file), Json.Options)!;
        return record.Commit == commit ? record
            : throw new StoppedException($"{file} is of commit {record.Commit} of web-platform-tests, and the tests are of {commit}.");
    }

    public void Write(string file) => File.WriteAllText(file, JsonSerializer.Serialize(this, Json.Options) + "\n");
}
