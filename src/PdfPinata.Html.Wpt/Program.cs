using PdfPinata.Html.Wpt;

const string Usage = """
    Runs web-platform-tests against the PDF that PdfPinata.Html writes. Start it at the root of the repository.

      fetch                 Fetches the tests that tests.json names.
      run                   Runs them, and fails where a directory passes fewer than record.json says.
      raise                 Runs them all, and writes the new passes to record.json. It refuses a lower count.

      --every <n>           Runs every nth test of each directory. The default is 1.
      --only <text>         Runs the tests with the text in their path, and compares with no record.
      --with <renderer>     pinata, the default; engine, the engine's own pictures of a screen; or
                            engine-print, its pictures of the pages that pinata is given.
      --workers <n>         The processes to run at a time. The default is the number of cores, up to 8.
      --time-limit <s>      The seconds a test may take. The default is 60.
      --results <file>      Writes what each test did to a file.
      --pictures <folder>   Keeps each page that was compared, as a PNG file.
      --checkout <folder>   Where the tests are. The default is artifacts/wpt.
      --tests <file>        The default is src/PdfPinata.Html.Wpt/tests.json.
      --record <file>       The default is src/PdfPinata.Html.Wpt/record.json.

    Ends with 0 where no count is lower, 1 where one is, 2 where the run stopped, and 3 where the command is wrong.
    """;

string[] names = ["every", "only", "with", "workers", "time-limit", "results", "pictures", "checkout", "tests", "record"];
var given = args.Skip(1).Chunk(2).ToArray();
if (args.Length == 0 || args[0] is not ("fetch" or "run" or "raise" or "worker")
    || given.Any(pair => pair.Length != 2 || !pair[0].StartsWith("--", StringComparison.Ordinal) || !names.Contains(pair[0][2..])))
{
    Console.Error.WriteLine(Usage);
    return 3;
}
var options = given.ToDictionary(pair => pair[0][2..], pair => pair[1]);
string Option(string name, string otherwise) => options.GetValueOrDefault(name, otherwise);

var checkout = Option("checkout", "artifacts/wpt");
var renderer = Option("with", "pinata");
if (args[0] == "worker")
    return Worker.Run(checkout, renderer, options.GetValueOrDefault("pictures"));

try
{
    var set = TestSet.Read(Option("tests", "src/PdfPinata.Html.Wpt/tests.json"));
    if (args[0] == "fetch")
    {
        Checkout.Fetch(set, checkout);
        return 0;
    }
    var pool = new PoolOptions(checkout, renderer, options.GetValueOrDefault("pictures"), int.Parse(Option("workers", $"{Math.Min(Environment.ProcessorCount, 8)}")),
        TimeSpan.FromSeconds(double.Parse(Option("time-limit", "60"))));
    var run = new TestRun(set, pool, Option("record", "src/PdfPinata.Html.Wpt/record.json"), int.Parse(Option("every", "1")),
        options.GetValueOrDefault("only"), options.GetValueOrDefault("results"));
    return args[0] == "run" ? await run.CheckAsync() : await run.RaiseAsync();
}
catch (StoppedException e)
{
    Console.WriteLine($"STOPPED, so this run says nothing about the passes. {e.Message}");
    return 2;
}
