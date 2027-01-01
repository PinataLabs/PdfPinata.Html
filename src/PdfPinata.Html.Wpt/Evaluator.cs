using PdfPinata.Html.Tests.Support;

namespace PdfPinata.Html.Wpt;

internal enum Outcome
{
    Pass,
    Fail,

    /// <summary>The pictures are as they should be, and there is nothing on them.</summary>
    Blank,

    /// <summary>A page has the box that stands for any character without a glyph, so what it shows says nothing.</summary>
    NoGlyph,

    Crash,
    TimeOut,
    OutOfMemory,
}

internal sealed record TestResult(string Path, Outcome Outcome, string Detail = "")
{
    /// <summary>Whether the test ended the process that ran it.</summary>
    public bool Stopped => Outcome >= Outcome.Crash;
}

/// <summary>Applies the rules of the web-platform-tests for a test with references.</summary>
internal sealed class Evaluator(Checkout checkout, IPageRenderer renderer)
{
    private const string BlankPage = "about:blank";
    private const int RememberedFiles = 24;

    // A PDF writes a colour in thousandths, which is not always the same one of 256 levels again.
    private const int Rounding = 1;

    private readonly Dictionary<(string, bool), Drawing> _remembered = [];
    private readonly Queue<(string, bool)> _oldest = new();

    public async Task<TestResult> EvaluateAsync(string path)
    {
        try
        {
            var test = Parse(path);
            var drawing = await DrawAsync(path, test.Print);
            var failure = await FailureAsync(test, drawing);
            var references = await Task.WhenAll(test.Links.Select(link => DrawAsync(link.Path, test.Print)));
            var outcome = references.Append(drawing).Any(drawn => drawn.MissesGlyph) ? Outcome.NoGlyph
                : failure is not null ? Outcome.Fail
                : Selected(test, path, drawing).All(IsBlank) ? Outcome.Blank
                : Outcome.Pass;
            return new TestResult(path, outcome, failure ?? "");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return new TestResult(path, Outcome.Fail, $"{e.GetType().Name}: {e.Message}".ReplaceLineEndings(" "));
        }
    }

    /// <summary>Why the test fails: it has to look like one of its matches, and like none of its mismatches.</summary>
    private async Task<string?> FailureAsync(Reftest test, Drawing drawing)
    {
        string? failure = null;
        foreach (var link in test.Links.Where(link => link.Match))
        {
            failure = await DifferenceAsync(test, drawing, link.Path, [test.Path]);
            if (failure is null)
                break;
        }
        if (failure is not null)
            return failure;
        foreach (var link in test.Links.Where(link => !link.Match))
            if (Compare(Selected(test, test.Path, drawing), Selected(test, link.Path, await DrawAsync(link.Path, test.Print)), test.FuzzyFor(link.Path)) is null)
                return $"looks the same as {link.Path}";
        return null;
    }

    private async Task<string?> DifferenceAsync(Reftest owner, Drawing drawing, string reference, string[] before)
    {
        var expected = await DrawAsync(reference, owner.Print);
        if (Compare(Selected(owner, owner.Path, drawing), Selected(owner, reference, expected), owner.FuzzyFor(reference)) is { } difference)
            return $"{difference} from {reference}";

        // A reference can have references of its own, which the test then has to look like too.
        var next = Parse(reference) with { Print = owner.Print };
        string? failure = null;
        foreach (var link in next.Links.Where(link => link.Match && !before.Contains(link.Path)))
        {
            failure = await DifferenceAsync(next, expected, link.Path, [.. before, reference]);
            if (failure is null)
                break;
        }
        return failure;
    }

    private static string? Compare(IReadOnlyList<PageImage> pages, IReadOnlyList<PageImage> expected, Fuzzy allowed)
    {
        if (pages.Count != expected.Count)
            return $"{pages.Count} pages, not {expected.Count},";
        foreach (var (page, other) in pages.Zip(expected))
        {
            if ((page.Width, page.Height) != (other.Width, other.Height))
                return $"{page.Width} x {page.Height}, not {other.Width} x {other.Height},";
            var (most, pixels) = (0, 0);
            for (var i = 0; i < page.Rgb.Length; i += 3)
            {
                var difference = Math.Max(Math.Abs(page.Rgb[i] - other.Rgb[i]),
                    Math.Max(Math.Abs(page.Rgb[i + 1] - other.Rgb[i + 1]), Math.Abs(page.Rgb[i + 2] - other.Rgb[i + 2])));
                if (difference <= Rounding)
                    continue;
                pixels++;
                most = Math.Max(most, difference);
            }
            if (!allowed.Allows(most, pixels))
                return $"{pixels} pixels differ by up to {most}";
        }
        return null;
    }

    private async Task<Drawing> DrawAsync(string path, bool print)
    {
        if (_remembered.TryGetValue((path, print), out var drawing))
            return drawing;
        drawing = path == BlankPage ? new Drawing([NothingDrawn(print)]) : await renderer.RenderAsync(path, print);
        _remembered[(path, print)] = drawing;
        _oldest.Enqueue((path, print));
        if (_oldest.Count > RememberedFiles)
            _remembered.Remove(_oldest.Dequeue());
        return drawing;
    }

    private static IReadOnlyList<PageImage> Selected(Reftest owner, string path, Drawing drawing) =>
        drawing.Pages.Where((_, index) => owner.Wants(path, index + 1)).ToArray();

    private static bool IsBlank(PageImage page) => !page.Rgb.AsSpan().ContainsAnyExcept((byte)255);

    private static PageImage NothingDrawn(bool print)
    {
        var size = print ? PageSizes.Print : PageSizes.Window;
        var (width, height) = ((int)(size.Width / PageSizes.CssPixel), (int)(size.Height / PageSizes.CssPixel));
        var white = new byte[width * height * 3];
        Array.Fill(white, (byte)255);
        return new PageImage(width, height, white);
    }

    private Reftest Parse(string path) =>
        Reftest.Parse(path, path == BlankPage ? "" : checkout.ReadText(path) ?? throw new FileNotFoundException($"{path} is not in the checkout."));
}
