using System.Diagnostics;
using System.Text;

namespace PdfPinata.Html.Tests.Support;

internal static partial class Ghostscript
{
    /// <summary>The text of the file as Ghostscript reads it, with each run of space as one space.</summary>
    public static string Text(byte[] pdf)
    {
        var folder = Directory.CreateTempSubdirectory("pdfpinata-html-gs-").FullName;
        try
        {
            var (input, output) = (Path.Combine(folder, "in.pdf"), Path.Combine(folder, "text.txt"));
            File.WriteAllBytes(input, pdf);
            using var process = Start(new ProcessStartInfo(Program) { ArgumentList = { "-q", "-dNOPAUSE", "-dBATCH", "-dSAFER", "-sDEVICE=txtwrite", "-sOutputFile=" + output, input } });
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Ghostscript ended with code {process.ExitCode}.");
            return string.Join(' ', Decode(File.ReadAllBytes(output)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Ghostscript writes each half of a surrogate pair as UTF-8 of its own, which no decoder of .NET takes.</summary>
    private static string Decode(byte[] bytes)
    {
        var text = new StringBuilder();
        for (var i = 0; i < bytes.Length;)
        {
            var (length, first) = bytes[i] switch
            {
                < 0x80 => (1, bytes[i] & 0x7F),
                < 0xE0 => (2, bytes[i] & 0x1F),
                < 0xF0 => (3, bytes[i] & 0x0F),
                _ => throw new InvalidDataException("Ghostscript wrote a character of four bytes."),
            };
            var unit = first;
            for (var k = 1; k < length; k++)
                unit = unit << 6 | bytes[i + k] & 0x3F;
            text.Append((char)unit);
            i += length;
        }
        return text.ToString();
    }
}
