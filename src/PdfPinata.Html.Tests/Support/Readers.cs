namespace PdfPinata.Html.Tests.Support;

/// <summary>The two programs the tests draw a PDF file with, by the names a test is given them under.</summary>
internal static class Readers
{
    public const string Pdfium = "PDFium", Ghostscript = "Ghostscript";

    public static IReadOnlyList<PageImage> Render(string reader, byte[] pdf, int dpi) => reader switch
    {
        Pdfium => Support.Pdfium.Render(pdf, dpi),
        Ghostscript => Support.Ghostscript.Render(pdf, dpi),
        _ => throw new ArgumentOutOfRangeException(nameof(reader), reader, "There is no such reader."),
    };
}
