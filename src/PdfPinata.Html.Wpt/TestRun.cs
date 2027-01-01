using System.Diagnostics;

namespace PdfPinata.Html.Wpt;

/// <summary>One run of the tests: what it found in each directory, held against the record.</summary>
internal sealed class TestRun(TestSet set, PoolOptions pool, string recordFile, int every, string? only, string? resultsFile)
{
    private sealed record DirectoryRun(string Name, int Tests, int NotRun, IReadOnlyList<TestResult> Results)
    {
        public int Count(Outcome outcome) => Results.Count(result => result.Outcome == outcome);

        public IReadOnlyList<string> Of(Outcome outcome) => Results.Where(result => result.Outcome == outcome).Select(result => result.Path).ToArray();
    }

    public async Task<int> CheckAsync()
    {
        if (only is not null || pool.Renderer.StartsWith("engine", StringComparison.Ordinal))
        {
            await RunAsync(null);
            return 0;
        }

        var record = Record.Read(recordFile, set.Commit);
        var (lower, unexplained) = (false, false);
        foreach (var directory in await RunAsync(record))
        {
            var known = record.Directories[directory.Name];
            var ran = directory.Results.Select(result => result.Path).ToHashSet();
            var before = known.Passing.Where(ran.Contains).ToHashSet();
            var passing = directory.Of(Outcome.Pass);
            foreach (var test in directory.Results.Where(result => before.Contains(result.Path) && result.Outcome != Outcome.Pass))
                Console.WriteLine($"lost {test.Path}: {test.Outcome} {test.Detail}");
            foreach (var test in passing.Where(test => !before.Contains(test)))
                Console.WriteLine($"gained {test}");
            if (passing.Count < before.Count)
            {
                lower = true;
                Console.WriteLine($"LOWER. {directory.Name} passes {passing.Count} tests, and the record has {before.Count}.");
            }
            // A part of the tests cannot be held against the engine's count of them all, so the record's own count is.
            var passes = every == 1 ? passing.Count : known.Passing.Count;
            if (known.Engine is null)
            {
                unexplained = true;
                Console.WriteLine($"NOT COMPARED. The record has no count of the engine for {directory.Name}. Run raise --with engine.");
            }
            else if (known.NeedsExplaining(passes))
            {
                unexplained = true;
                Console.WriteLine($"UNEXPLAINED. {directory.Name} passes {passes} tests and the engine {known.Engine}, and the record does not say why.");
            }
        }
        if (!lower && !unexplained)
            Console.WriteLine("COMPLETE. No directory passes fewer tests than the record.");
        return lower || unexplained ? 1 : 0;
    }

    public async Task<int> RaiseAsync()
    {
        if (every != 1 || only is not null)
            throw new StoppedException("The record is of every test.");
        var ours = pool.Renderer == "pinata";
        var old = !ours || File.Exists(recordFile) ? Record.Read(recordFile, set.Commit) : new Record(set.Commit);
        var directories = await RunAsync(null);
        var record = new Record(set.Commit) { Stops = ours ? [] : old.Stops };
        foreach (var directory in directories)
        {
            var before = old.Directories.GetValueOrDefault(directory.Name) ?? new DirectoryRecord(directory.Tests);
            var passing = directory.Of(Outcome.Pass);
            if (ours)
                foreach (var test in before.Passing.Except(passing))
                    Console.WriteLine($"lost {test}");
            if (ours && passing.Count < before.Passing.Count)
            {
                Console.WriteLine($"LOWER. {directory.Name} passes {passing.Count} tests, and the record has {before.Passing.Count}. Nothing is written.");
                return 1;
            }
            record.Directories[directory.Name] = pool.Renderer switch
            {
                "pinata" => before with { Tests = directory.Tests, Passing = passing, NoGlyph = directory.Of(Outcome.NoGlyph) },
                "engine" => before with { Engine = passing.Except(before.NoGlyph).Count() },
                "engine-print" => before with { EnginePrint = passing.Except(before.NoGlyph).Count() },
                _ => throw new StoppedException($"The record does not hold what {pool.Renderer} does."),
            };
            if (ours)
                foreach (var test in directory.Results.Where(result => result.Stopped))
                    record.Stops[test.Path] = test.Outcome.ToString();
        }
        record.Write(recordFile);
        Console.WriteLine($"Written to {recordFile}.");
        return 0;
    }

    /// <exception cref="StoppedException">The run did not do all it was asked to.</exception>
    private async Task<IReadOnlyList<DirectoryRun>> RunAsync(Record? record)
    {
        Checkout.Verify(set, pool.Checkout);
        var clock = Stopwatch.StartNew();
        var checkout = new Checkout(pool.Checkout);
        var found = set.Directories.Select(name =>
        {
            var tests = checkout.TestsIn(name);
            return (Name: name, Runs: tests.Where(test => test.NotRun is null).Select(test => test.Path).ToArray(), NotRun: tests.Count(test => test.NotRun is not null));
        }).ToArray();
        if (record is not null)
        {
            if (record.Directories.Keys.Except(set.Directories).FirstOrDefault() is { } missing)
                throw new StoppedException($"{missing} is in the record, and not among the directories to run.");
            foreach (var (name, runs, _) in found)
                if (record.Directories.GetValueOrDefault(name)?.Tests is var expected && expected != runs.Length)
                    throw new StoppedException($"{name} has {runs.Length} tests, and the record expects {expected?.ToString() ?? "no such directory"}.");
        }

        var chosen = found.Select(directory => directory with
        {
            Runs = directory.Runs.Where((test, index) => index % every == 0 && (only is null || test.Contains(only, StringComparison.Ordinal))).ToArray(),
        }).ToArray();
        var asked = chosen.Sum(directory => directory.Runs.Length);
        var results = (await new WorkerPool(pool).RunAsync(chosen.SelectMany(directory => directory.Runs).ToArray())).ToDictionary(result => result.Path);
        if (resultsFile is not null)
            File.WriteAllLines(resultsFile, results.Values.Select(result => $"{result.Path}\t{result.Outcome}\t{result.Detail}"));
        if (results.Count != asked || asked == 0)
            throw new StoppedException($"{results.Count} tests ran, of {asked}.");

        var directories = chosen.Zip(found, (directory, all) =>
            new DirectoryRun(directory.Name, all.Runs.Length, directory.NotRun, directory.Runs.Select(test => results[test]).ToArray())).ToArray();
        Print(directories, record);
        Console.WriteLine($"{asked} tests in {clock.Elapsed.TotalSeconds:0} s, {pool.Workers} at a time.");
        if (only is not null)
            foreach (var result in results.Values)
                Console.WriteLine($"{result.Outcome} {result.Path} {result.Detail}");

        var stopped = results.Values.Where(result => result.Stopped).ToArray();
        foreach (var test in stopped)
            Console.WriteLine($"{test.Outcome} {test.Path} {test.Detail}");
        if (record is not null && stopped.Where(test => !record.Stops.ContainsKey(test.Path)).Select(test => test.Path).ToArray() is { Length: > 0 } unknown)
            throw new StoppedException($"{unknown.Length} tests ended their process, and the record does not know them: {string.Join(", ", unknown)}");
        return directories;
    }

    private void Print(IReadOnlyList<DirectoryRun> directories, Record? record)
    {
        static string Row(string name, params object?[] cells) => $"{name,-24}" + string.Concat(cells.Select(cell => $"{cell,13}"));

        Console.WriteLine(Row("directory", "passes", "record", "engine", "engine print", "fails", "blank", "no glyph", "stopped", "needs script"));
        foreach (var directory in directories)
        {
            var known = record?.Directories[directory.Name];
            var ran = directory.Results.Select(result => result.Path).ToHashSet();
            var whole = every == 1 && only is null;
            Console.WriteLine(Row(directory.Name, directory.Count(Outcome.Pass), known?.Passing.Count(ran.Contains), whole ? known?.Engine : null, whole ? known?.EnginePrint : null,
                directory.Count(Outcome.Fail), directory.Count(Outcome.Blank), directory.Count(Outcome.NoGlyph), directory.Results.Count(result => result.Stopped), directory.NotRun));
        }
        var everyTest = directories.SelectMany(directory => directory.Results).Select(result => result.Path).ToHashSet();
        Console.WriteLine(Row("all", directories.Sum(directory => directory.Count(Outcome.Pass)), record?.Directories.Values.Sum(known => known.Passing.Count(everyTest.Contains))));
    }
}
