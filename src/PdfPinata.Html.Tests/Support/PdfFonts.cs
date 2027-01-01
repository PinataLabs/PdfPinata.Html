using AwesomeAssertions;
using PdfPinata.Pdf;
using PdfPinata.Pdf.Advanced;
using PdfPinata.Pdf.IO;

namespace PdfPinata.Html.Tests.Support;

internal static class PdfFonts
{
    /// <summary>The names of every font in the file, without the prefix of a subset. Each has to be embedded.</summary>
    public static IReadOnlyList<string> In(byte[] pdf)
    {
        using var file = new MemoryStream(pdf);
        var document = PdfReader.Open(file, PdfDocumentOpenMode.Import);
        var dictionaries = document.Internals.GetAllObjects().OfType<PdfDictionary>().ToList();

        var descriptors = dictionaries.Where(dictionary => dictionary.Elements.GetName("/Type") == "/FontDescriptor").ToList();
        descriptors.Should().AllSatisfy(descriptor =>
            (descriptor.Elements.ContainsKey("/FontFile2") || descriptor.Elements.ContainsKey("/FontFile3")).Should().BeTrue());
        var fonts = dictionaries.Where(dictionary => dictionary.Elements.GetName("/Type") == "/Font").ToList();
        // A composite font is a Type0 font and its one descendant, and the descendant has the descriptor.
        fonts.Count(font => font.Elements.GetName("/Subtype") != "/Type0").Should().Be(descriptors.Count);

        return fonts.Select(font => Name(font.Elements.GetName("/BaseFont"))).Distinct().Order(StringComparer.Ordinal).ToList();
    }

    private static string Name(string baseFont)
    {
        var name = baseFont.TrimStart('/');
        return name.IndexOf('+') is var plus and >= 0 ? name[(plus + 1)..] : name;
    }
}
