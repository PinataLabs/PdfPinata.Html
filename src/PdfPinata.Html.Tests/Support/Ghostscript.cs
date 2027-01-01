using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace PdfPinata.Html.Tests.Support;

/// <summary>Ghostscript, run as a program. It has to be installed: a machine without it fails the tests that need it.</summary>
internal static class Ghostscript
{
    private static readonly string Program = OperatingSystem.IsWindows() ? "gswin64c" : "gs";

    /// <summary>Draws every page at the given resolution, with text and shapes smoothed.</summary>
    public static IReadOnlyList<PageImage> Render(byte[] pdf, int dpi)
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
                ArgumentList =
                {
                    "-q", "-dNOPAUSE", "-dBATCH", "-dSAFER", "-sDEVICE=ppmraw", $"-r{dpi}", "-dTextAlphaBits=4", "-dGraphicsAlphaBits=4",
                    "-sOutputFile=" + Path.Combine(folder, "page-%04d.ppm"), input,
                },
            };
            using var process = Start(start);
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Ghostscript ended with code {process.ExitCode}: {output.Result} {errors}");
            return Directory.GetFiles(folder, "page-*.ppm").Order(StringComparer.Ordinal).Select(ReadPpm).ToArray();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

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
