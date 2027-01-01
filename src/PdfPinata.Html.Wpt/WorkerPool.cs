using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace PdfPinata.Html.Wpt;

internal sealed record PoolOptions(string Checkout, string Renderer, string? Pictures, int Workers, TimeSpan TimeLimit);

/// <summary>Evaluates tests in processes of their own, so that one that crashes, hangs or fills its memory ends one test and no more.</summary>
internal sealed class WorkerPool(PoolOptions options)
{
    // Tests next to each other often share a reference, which a worker draws once.
    private const int TestsAtATime = 8;
    private const int TestsInAProcess = 400;
    private const long HeapLimit = 1L << 30;
    private const long MemoryLimit = 2L << 30;
    private const int ErrorLinesKept = 4;

    public async Task<IReadOnlyList<TestResult>> RunAsync(IReadOnlyList<string> tests)
    {
        var waiting = new ConcurrentQueue<string[]>(tests.Chunk(TestsAtATime));
        var results = new ConcurrentBag<TestResult>();
        await Task.WhenAll(Enumerable.Range(0, options.Workers).Select(_ => Task.Run(async () =>
        {
            WorkerProcess? worker = null;
            try
            {
                while (waiting.TryDequeue(out var batch))
                    foreach (var test in batch)
                    {
                        worker ??= new WorkerProcess(options);
                        results.Add(await worker.EvaluateAsync(test));
                        if (!worker.CanGoOn)
                        {
                            worker.Dispose();
                            worker = null;
                        }
                    }
            }
            finally
            {
                worker?.Dispose();
            }
        })));
        return results.OrderBy(result => result.Path, StringComparer.Ordinal).ToArray();
    }

    private sealed class WorkerProcess : IDisposable
    {
        private readonly Process _process;
        private readonly TimeSpan _timeLimit;
        private readonly ConcurrentQueue<string> _errors = new();
        private int _evaluated;
        private bool _ended;

        public WorkerProcess(PoolOptions options)
        {
            _timeLimit = options.TimeLimit;
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            {
                ArgumentList = { "worker", "--checkout", options.Checkout, "--with", options.Renderer },
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            if (options.Pictures is not null)
            {
                start.ArgumentList.Add("--pictures");
                start.ArgumentList.Add(options.Pictures);
            }
            start.Environment["DOTNET_GCHeapHardLimit"] = HeapLimit.ToString("x");
            start.Environment["DOTNET_DbgEnableMiniDump"] = "0";
            _process = Process.Start(start)!;
            _process.ErrorDataReceived += (_, line) =>
            {
                // A process that ends says why first, and then where, which can be long.
                if (line.Data is { Length: > 0 } && _errors.Count < ErrorLinesKept)
                    _errors.Enqueue(line.Data);
            };
            _process.BeginErrorReadLine();
        }

        public bool CanGoOn => !_ended && _evaluated < TestsInAProcess;

        public async Task<TestResult> EvaluateAsync(string test)
        {
            _evaluated++;
            _errors.Clear();
            var answer = AskAsync(test);
            var clock = Stopwatch.StartNew();
            while (await Task.WhenAny(answer, Task.Delay(250)) != answer)
            {
                if (clock.Elapsed > _timeLimit)
                    return End(test, Outcome.TimeOut, $"no answer in {_timeLimit.TotalSeconds:0} s");
                if (UsesTooMuchMemory())
                    return End(test, Outcome.OutOfMemory, $"more than {MemoryLimit >> 20} MB");
            }
            if (await answer is not { } line)
            {
                _process.WaitForExit();
                var errors = string.Join(" ", _errors);
                return End(test, errors.Contains("Out of memory", StringComparison.OrdinalIgnoreCase) ? Outcome.OutOfMemory : Outcome.Crash, errors);
            }
            var result = JsonSerializer.Deserialize<TestResult>(line)!;
            _ended = result.Outcome == Outcome.OutOfMemory;
            return result;
        }

        private bool UsesTooMuchMemory()
        {
            try
            {
                _process.Refresh();
                return !_process.HasExited && _process.WorkingSet64 > MemoryLimit;
            }
            catch (InvalidOperationException)
            {
                // The process ended between the two questions. Its missing answer says so next.
                return false;
            }
        }

        private async Task<string?> AskAsync(string test)
        {
            try
            {
                await _process.StandardInput.WriteLineAsync(test);
                await _process.StandardInput.FlushAsync();
                return await _process.StandardOutput.ReadLineAsync();
            }
            catch (IOException)
            {
                return null;
            }
        }

        private TestResult End(string test, Outcome outcome, string detail)
        {
            _ended = true;
            return new TestResult(test, outcome, detail);
        }

        public void Dispose()
        {
            if (!_process.HasExited)
                _process.Kill(entireProcessTree: true);
            _process.Dispose();
        }
    }
}
