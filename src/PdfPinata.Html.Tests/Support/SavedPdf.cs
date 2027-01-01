using PdfPinata.Pdf;
using PdfPinata.Pdf.IO;

namespace PdfPinata.Html.Tests.Support;

/// <summary>What a saved PDF file holds, read back from its bytes.</summary>
internal static class SavedPdf
{
    /// <summary>The size in pixels of each image of the file. The mask that makes parts of an image clear is not counted as one.</summary>
    public static IReadOnlyList<(int Width, int Height)> Images(byte[] pdf)
    {
        var images = Dictionaries(pdf).Where(dictionary => dictionary.Elements.GetName("/Subtype") == "/Image").ToArray();
        var masks = images.SelectMany(image => new[] { image.Elements.GetObject("/SMask"), image.Elements.GetObject("/Mask") }).ToHashSet();
        return images.Where(image => !masks.Contains(image))
            .Select(image => (image.Elements.GetInteger("/Width"), image.Elements.GetInteger("/Height"))).ToArray();
    }

    /// <summary>The name of each font of the file, without the tag of a subset.</summary>
    public static IReadOnlyList<string> Fonts(byte[] pdf) => Dictionaries(pdf)
        .Select(dictionary => dictionary.Elements.GetName("/BaseFont")).Where(name => name.Length > 0)
        .Select(name => name[(name.IndexOf('+') + 1)..].TrimStart('/')).Distinct().Order(StringComparer.Ordinal).ToArray();

    private static IEnumerable<PdfDictionary> Dictionaries(byte[] pdf)
    {
        using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        return document.Internals.GetAllObjects().OfType<PdfDictionary>().ToArray();
    }
}
