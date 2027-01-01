using System.Diagnostics;
using System.Text.Json;

namespace PdfPinata.Html.Wpt;

/// <summary>A process that evaluates the tests it is given on its input, one line each, and answers each with one line.</summary>
internal static class Worker
{
    // The stack a thread has by default differs between Windows and Linux, and so would the depth of elements that ends the process.
    private const int StackSize = 16 * 1024 * 1024;

    public static readonly string[] Renderers = ["pinata", "engine", "engine-print", "faults"];

    public static int Run(string folder, string renderer, string? pictures)
    {
        var answers = Console.Out;
        Console.SetOut(Console.Error);
        // A build of the solution leaves PdfPinata in Debug, where a failed assertion ends the process and Release goes on.
        Trace.Listeners.Clear();
        var checkout = new Checkout(folder);
        IPageRenderer draw = renderer switch
        {
            "pinata" => new PinataRenderer(checkout),
            "engine" => new EngineRenderer(checkout, asPrint: false),
            "engine-print" => new EngineRenderer(checkout, asPrint: true),
            "faults" => new FaultyRenderer(),
            _ => throw new ArgumentException($"There is no renderer '{renderer}'."),
        };
        var evaluator = new Evaluator(checkout, pictures is null ? draw : new PictureFolder(draw, pictures));

        // This thread goes on reading, so that the end of the run ends a test that hangs too.
        while (Console.In.ReadLine() is { } path)
        {
            new Thread(() =>
            {
                TestResult result;
                try
                {
                    result = evaluator.EvaluateAsync(path).GetAwaiter().GetResult();
                }
                catch (OutOfMemoryException)
                {
                    result = new TestResult(path, Outcome.OutOfMemory);
                }
                answers.WriteLine(JsonSerializer.Serialize(result));
                answers.Flush();
            }, StackSize).Start();
        }
        Environment.Exit(0);
        return 0;
    }
}
