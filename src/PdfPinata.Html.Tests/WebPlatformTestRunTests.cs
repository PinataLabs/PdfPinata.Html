using System.Text.Json.Nodes;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

public class WebPlatformTestRunTests
{
    private const string Green = "<div style='width: 100px; height: 100px; background: green'></div>";
    private const string Red = "<div style='width: 100px; height: 100px; background: red'></div>";
    private const string NewPage = "<div style='break-before: page'></div>";

    private static string Test(string body, string links = "<link rel='match' href='green-ref.html'>") => $"<!DOCTYPE html>{links}<body style='margin: 0'>{body}";

    private static string Frame(string page) => $"<iframe src='{page}' style='border: 0; width: 200px; height: 200px'></iframe>";

    private static WptFixture Passing() => new(("css/a/pass.html", Test(Green)), ("css/a/green-ref.html", Test(Green, "")));

    private static WptFixture Raised()
    {
        var fixture = Passing();
        fixture.Run("fetch").Code.Should().Be(0);
        fixture.Run("raise").Code.Should().Be(0);
        fixture.EditRecord(record => record["directories"]!["css/a"]!["engine"] = 1);
        return fixture;
    }

    [Test]
    public void A_test_passes_only_where_the_pages_show_that_it_does()
    {
        (string Name, string Outcome, string Content)[] tests =
        [
            ("match.html", "Pass", Test(Green)),
            ("no-match.html", "Fail", Test(Red)),
            ("second-match.html", "Pass", Test(Green, "<link rel='match' href='red-ref.html'><link rel='match' href='green-ref.html'>")),
            ("mismatch.html", "Pass", Test(Green, "<link rel='mismatch' href='red-ref.html'>")),
            ("no-mismatch.html", "Fail", Test(Green, "<link rel='mismatch' href='green-ref.html'>")),
            ("claims-red-ref.html", "Fail", Test(Green, "<link rel='match' href='red-ref.html'>")),
            ("match-of-a-reference.html", "Fail", Test(Green, "<link rel='match' href='claims-red-ref.html'>")),
            ("mismatch-of-a-reference.html", "Fail", Test(Green, "<link rel='match' href='no-mismatch.html'>")),
            ("script-in-a-comment.html", "Pass", Test(Green + "<!-- <script></script> -->")),
            ("fuzzy.html", "Pass", Test(Green, "<link rel='match' href='red-ref.html'><meta name='fuzzy' content='maxDifference=0-255;totalPixels=0-10000'>")),
            ("fuzzy-short.html", "Fail", Test(Green, "<link rel='match' href='red-ref.html'><meta name='fuzzy' content='red-ref.html:0-255;0-9999'>")),
            ("blank.html", "Blank", Test("", "<link rel='match' href='blank-ref.html'>")),
            ("same-failure.html", "Fail", Test("", "<link rel='match' href='gone-ref.html'>")),
            ("no-glyph.html", "NoGlyph", Test("&#x4e2d;", "<link rel='match' href='other-no-glyph-ref.html'>")),
            ("two-pages-print.html", "Fail", Test(Green + NewPage + Red)),
            ("first-page-print.html", "Pass", Test(Green + NewPage + Red, "<link rel='match' href='green-ref.html'><meta name='reftest-pages' content='1'>")),
            ("later-pages-print.html", "Pass", Test(Red + NewPage + Green, "<link rel='match' href='green-ref.html'><meta name='reftest-pages' content='2-'>")),
            ("linked.html", "Pass", Test("<div></div>", "<link rel='stylesheet' href='support/green.css'><link rel='match' href='green-ref.html'>")),
            ("xhtml.xht", "Pass", $"""<?xml version="1.0"?><html xmlns="http://www.w3.org/1999/xhtml"><head><title/><link rel="match" href="green-ref.html"/></head><body style="margin: 0">{Green}</body></html>"""),
            ("xhtml-frame.html", "Pass", Test(Frame("support/green.xht"), "<link rel='match' href='frame-ref.html'>")),
            ("outside-the-checkout.html", "Fail", Test("<div></div>", "<link rel='stylesheet' href='..%2f..%2f..%2foutside.css'><link rel='match' href='green-ref.html'>")),
            ("in-the-folder-of-git.html", "Fail", Test("<div></div>", "<link rel='stylesheet' href='/.git/green.css'><link rel='match' href='green-ref.html'>")),
        ];
        using var fixture = new WptFixture([.. tests.Select(test => ("css/a/" + test.Name, test.Content)),
            ("css/a/green-ref.html", Test(Green, "")), ("css/a/red-ref.html", Test(Red, "")), ("css/a/blank-ref.html", Test("", "")),
            ("css/a/other-no-glyph-ref.html", Test("&#x4e2e;", "")),
            ("css/a/support/green.css", "@import 'size.css'; div { background: url(green.svg) }"), ("css/a/support/size.css", "div { width: 100px; height: 100px }"),
            ("css/a/support/green.svg", "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'><rect width='100' height='100' fill='green'/></svg>"),
            ("css/a/frame-ref.html", Test(Frame("support/green.html"), "")), ("css/a/support/green.html", Test(Green, "")),
            ("css/a/support/green.xht", $"""<?xml version="1.0"?><html xmlns="http://www.w3.org/1999/xhtml"><head><title/></head><body style="margin: 0">{Green}</body></html>"""),
            ("css/a/script.html", Test(Green + "<script></script>"))]);
        fixture.Run("fetch").Code.Should().Be(0);
        const string greenBox = "div { width: 100px; height: 100px; background: green }";
        File.WriteAllText(Path.Combine(fixture.Checkout, "..", "outside.css"), greenBox);
        File.WriteAllText(Path.Combine(fixture.Checkout, ".git", "green.css"), greenBox);

        var (code, output) = fixture.Run("run", "--only", "css/a/");

        code.Should().Be(0);
        foreach (var (name, outcome, _) in tests)
            output.Should().Contain($"{outcome} css/a/{name} ");
        output.Should().NotContain("script.html").And.Contain($"{tests.Length} tests in");
    }

    [Test]
    public void A_run_that_keeps_its_passes_is_complete()
    {
        using var fixture = Raised();

        var (code, output) = fixture.Run("run");

        code.Should().Be(0);
        output.Should().Contain("COMPLETE");
    }

    [Test]
    public void A_lower_count_fails_names_the_test_and_cannot_be_recorded()
    {
        using var failing = new WptFixture(("css/a/fail.html", Test(Red)), ("css/a/green-ref.html", Test(Green, "")));
        failing.Run("fetch").Code.Should().Be(0);
        failing.Run("raise").Code.Should().Be(0);
        failing.EditRecord(record => record["directories"]!["css/a"]!["passing"] = new JsonArray("css/a/fail.html"));

        var (code, output) = failing.Run("run");
        var raise = failing.Run("raise");

        code.Should().Be(1);
        output.Should().Contain("LOWER. css/a passes 0 tests, and the record has 1.").And.Contain("lost css/a/fail.html").And.NotContain("COMPLETE");
        raise.Code.Should().Be(1);
        raise.Output.Should().Contain("Nothing is written");
    }

    [Test]
    public void A_shortfall_of_more_than_two_percent_has_to_be_explained()
    {
        using var fixture = Raised();
        fixture.EditRecord(record => record["directories"]!["css/a"]!["engine"] = 2);
        var unexplained = fixture.Run("run");
        var part = fixture.Run("run", "--every", "10");
        fixture.EditRecord(record => record["directories"]!["css/a"]!["shortfall"] = "A reason.");

        unexplained.Code.Should().Be(1);
        unexplained.Output.Should().Contain("UNEXPLAINED. css/a");
        part.Code.Should().Be(1);
        part.Output.Should().Contain("UNEXPLAINED. css/a");
        fixture.Run("run").Code.Should().Be(0);
    }

    [Test]
    public void A_directory_that_the_engine_was_not_run_on_fails()
    {
        using var fixture = Passing();
        fixture.Run("fetch").Code.Should().Be(0);
        fixture.Run("raise").Code.Should().Be(0);

        var notCompared = fixture.Run("run");
        fixture.Run("raise", "--with", "engine").Code.Should().Be(0);

        notCompared.Code.Should().Be(1);
        notCompared.Output.Should().Contain("NOT COMPARED. The record has no count of the engine for css/a.").And.NotContain("COMPLETE");
        fixture.Run("run").Code.Should().Be(0);
    }

    [Test]
    [Arguments("--every", "0")]
    [Arguments("--every", "ten")]
    [Arguments("--time-limit", "-1")]
    [Arguments("--with", "engin")]
    public void A_wrong_option_is_refused_before_anything_runs(string option, string value)
    {
        using var fixture = Passing();

        var (code, output) = fixture.Run("run", option, value);

        code.Should().Be(3);
        output.Should().Contain("Ends with 0 where no count is lower");
    }

    [Test]
    [Arguments("crash", "Crash")]
    [Arguments("hang", "TimeOut")]
    [Arguments("memory", "OutOfMemory")]
    public void A_test_that_ends_its_process_stops_the_run_but_not_the_other_tests(string fault, string outcome)
    {
        using var fixture = new WptFixture(($"css/a/{fault}.html", Test(Green)), ("css/a/one.html", Test(Green)), ("css/a/two.html", Test(Green)), ("css/a/green-ref.html", Test(Green, "")));
        fixture.Run("fetch").Code.Should().Be(0);
        fixture.Run("raise").Code.Should().Be(0);

        var (code, output) = fixture.Run("run", "--with", "faults", "--time-limit", "10", "--results", Path.Combine(fixture.Checkout, ".git", "results"));

        code.Should().Be(2);
        output.Should().Contain("STOPPED").And.Contain($"{outcome} css/a/{fault}.html").And.NotContain("COMPLETE");
        File.ReadAllLines(Path.Combine(fixture.Checkout, ".git", "results")).Should().HaveCount(3).And.Contain("css/a/one.html\tPass\t").And.Contain("css/a/two.html\tPass\t");
    }

    [Test]
    public void Fewer_tests_than_the_record_expects_stop_the_run()
    {
        using var fixture = Raised();
        fixture.EditRecord(record => record["directories"]!["css/a"]!["tests"] = 2);

        var (code, output) = fixture.Run("run");

        code.Should().Be(2);
        output.Should().Contain("STOPPED").And.Contain("css/a has 1 tests, and the record expects 2.");
    }

    [Test]
    public void A_directory_that_is_missing_stops_the_run()
    {
        using var fixture = Raised();
        fixture.WriteTests(fixture.Commit, "css/a", "css/b");
        fixture.Run("run").Should().Match<(int Code, string Output)>(run => run.Code == 2 && run.Output.Contains("The directory css/b is not in"));
        fixture.WriteTests(fixture.Commit);
        fixture.Run("run").Should().Match<(int Code, string Output)>(run => run.Code == 2 && run.Output.Contains("css/a is in the record"));
    }

    [Test]
    public void Files_that_are_not_those_of_the_commit_stop_the_run()
    {
        using var fixture = Raised();
        var file = Path.Combine(fixture.Checkout, "css", "a", "pass.html");
        File.AppendAllText(file, "changed");
        fixture.Run("run").Should().Match<(int Code, string Output)>(run => run.Code == 2 && run.Output.Contains("is not what commit"));
        fixture.Run("fetch").Code.Should().Be(0);
        fixture.Run("run").Code.Should().Be(0);

        var added = Path.Combine(fixture.Checkout, "css", "a", "added.css");
        File.WriteAllText(added, "");
        fixture.Run("run").Should().Match<(int Code, string Output)>(run => run.Code == 2 && run.Output.Contains("is not what commit"));
        File.Delete(added);

        fixture.WriteTests(new string('0', 40), "css/a");
        fixture.Run("fetch").Should().Match<(int Code, string Output)>(run => run.Code == 2 && run.Output.Contains("STOPPED"));
        fixture.Run("run").Should().Match<(int Code, string Output)>(run => run.Code == 2 && run.Output.Contains("STOPPED"));
    }
}
