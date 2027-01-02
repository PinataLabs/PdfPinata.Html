using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace PdfPinata.Html.Tests.Support;

internal static partial class Ghostscript
{
    private static readonly string Program = OperatingSystem.IsWindows() ? "gswin64c" : "gs";

    public static IReadOnlyList<PageImage> Render(byte[] pdf, int dpi) =>
        Run(pdf, "page-%04d.ppm", ["-sDEVICE=ppmraw", $"-r{dpi}", "-dTextAlphaBits=4", "-dGraphicsAlphaBits=4"],
            folder => Directory.GetFiles(folder, "page-*.ppm").Order(StringComparer.Ordinal).Select(ReadPpm).ToArray());

    /// <summary>
    /// The text of each page, in the order the page writes it. Left to itself Ghostscript puts the
    /// text where it is on the page, whatever order it is written in. Here it lists the pieces of
    /// text as it meets them.
    /// </summary>
    public static IReadOnlyList<string> TextAsWritten(byte[] pdf) => Run(pdf, "text.xml", ["-sDEVICE=txtwrite", "-dTextFormat=0"], folder =>
    {
        var pages = new List<string>();
        var text = new StringBuilder();
        (double X, double Y) end = (double.NaN, double.NaN);
        foreach (var line in File.ReadLines(Path.Combine(folder, "text.xml"), Encoding.UTF8))
        {
            if (line.StartsWith("</page>", StringComparison.Ordinal))
            {
                pages.Add(text.ToString());
                text.Clear();
            }
            else if (Piece().Match(line) is { Success: true } piece)
            {
                var ends = piece.Groups[1].Value.Split(' ').Select(part => double.Parse(part, CultureInfo.InvariantCulture)).ToArray();
                var goesOn = ends[1] == end.Y && Math.Abs(ends[0] - end.X) <= 1;
                if (!goesOn)
                    text.Append('\n');
                end = (ends[2], ends[3]);
            }
            else if (Character().Match(line) is { Success: true } character)
            {
                // Each half of a surrogate pair has a reference of its own, which HtmlDecode leaves as it is.
                text.Append(SurrogateHalf().Replace(WebUtility.HtmlDecode(character.Groups[1].Value),
                    half => ((char)int.Parse(half.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString()));
            }
        }
        return pages;
    });

    private static T Run<T>(byte[] pdf, string outputName, string[] arguments, Func<string, T> read)
    {
        var folder = Directory.CreateTempSubdirectory("pdfpinata-html-gs-").FullName;
        try
        {
            var input = Path.Combine(folder, "in.pdf");
            File.WriteAllBytes(input, pdf);
            var start = new ProcessStartInfo(Program)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "-q", "-dNOPAUSE", "-dBATCH", "-dSAFER" },
            };
            foreach (var argument in (string[])[.. arguments, "-sOutputFile=" + Path.Combine(folder, outputName), input])
                start.ArgumentList.Add(argument);
            using var process = Start(start);
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Ghostscript ended with code {process.ExitCode}: {output.Result} {errors}");
            return read(folder);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [GeneratedRegex("&#x(d[89a-f][0-9a-f]{2});")]
    private static partial Regex SurrogateHalf();

    [GeneratedRegex("<span bbox=\"([^\"]*)\"")]
    private static partial Regex Piece();

    [GeneratedRegex("<char [^>]*c=\"(.*)\"/>")]
    private static partial Regex Character();

    private static Process Start(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start)!;
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException($"Ghostscript ('{Program}') is not on the PATH. These tests compare pages in it, so install it.", e);
        }
    }

    private static PageImage ReadPpm(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var at = 0;
        string Token()
        {
            // Ghostscript writes a comment line into the header, which a token may not start in.
            while (char.IsWhiteSpace((char)bytes[at]) || bytes[at] == '#')
                at = bytes[at] == '#' ? Array.IndexOf(bytes, (byte)'\n', at) : at + 1;
            var from = at;
            while (!char.IsWhiteSpace((char)bytes[at]))
                at++;
            return Encoding.ASCII.GetString(bytes, from, at - from);
        }

        if (Token() != "P6")
            throw new InvalidDataException($"{path} is not a binary PPM file.");
        var (width, height, _) = (int.Parse(Token()), int.Parse(Token()), Token());
        return new PageImage(width, height, bytes[(at + 1)..]);
    }
}
