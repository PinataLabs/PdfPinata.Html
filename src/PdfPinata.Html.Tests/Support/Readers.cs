namespace PdfPinata.Html.Tests.Support;

internal static class Readers
{
    public const string Pdfium = "PDFium", Ghostscript = "Ghostscript";

    public static IReadOnlyList<PageImage> Render(string reader, byte[] pdf, int dpi) => reader switch
    {
        Pdfium => Support.Pdfium.Render(pdf, dpi),
        Ghostscript => Support.Ghostscript.Render(pdf, dpi),
        _ => throw new ArgumentOutOfRangeException(nameof(reader), reader, "There is no such reader."),
    };

    /// <summary>The words of each page, in the order the reader takes them from the page.</summary>
    public static IReadOnlyList<string[]> Words(string reader, byte[] pdf) => (reader switch
    {
        Pdfium => Support.Pdfium.Text(pdf),
        Ghostscript => Support.Ghostscript.TextAsWritten(pdf),
        _ => throw new ArgumentOutOfRangeException(nameof(reader), reader, "There is no such reader."),
    }).Select(Renderers.Words).ToArray();
}
