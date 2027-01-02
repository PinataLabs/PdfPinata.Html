using System.Runtime.InteropServices;

namespace PdfPinata.Html.Tests.Support;

internal static unsafe partial class Pdfium
{
    private const string Library = "pdfium";
    private const int DrawAnnotations = 0x01;

    // PDFium keeps state for the whole process and is not safe to call from two threads, and the tests run in parallel.
    private static readonly Lock Gate = new();
    private static bool _started;

    public static int PageCount(byte[] pdf) => Open(pdf, FPDF_GetPageCount);

    public static IReadOnlyList<PageImage> Render(byte[] pdf, double dpi, int mostPages = int.MaxValue) => Open(pdf, document =>
    {
        var pages = new List<PageImage>();
        for (var index = 0; index < Math.Min(FPDF_GetPageCount(document), mostPages); index++)
        {
            var page = FPDF_LoadPage(document, index);
            var width = (int)Math.Ceiling(FPDF_GetPageWidthF(page) * dpi / 72);
            var height = (int)Math.Ceiling(FPDF_GetPageHeightF(page) * dpi / 72);
            var bitmap = FPDFBitmap_Create(width, height, 0);
            FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
            FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, 0, DrawAnnotations);

            var rgb = new byte[width * height * 3];
            var stride = FPDFBitmap_GetStride(bitmap);
            var rows = new ReadOnlySpan<byte>((void*)FPDFBitmap_GetBuffer(bitmap), stride * height);
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var bgrx = rows.Slice(y * stride + x * 4, 3);
                    (rgb[(y * width + x) * 3], rgb[(y * width + x) * 3 + 1], rgb[(y * width + x) * 3 + 2]) = (bgrx[2], bgrx[1], bgrx[0]);
                }
            pages.Add(new PageImage(width, height, rgb));
            FPDFBitmap_Destroy(bitmap);
            FPDF_ClosePage(page);
        }
        return pages;
    });

    public static IReadOnlyList<string> Text(byte[] pdf) => Open(pdf, document =>
    {
        var pages = new List<string>();
        for (var index = 0; index < FPDF_GetPageCount(document); index++)
        {
            var page = FPDF_LoadPage(document, index);
            var text = FPDFText_LoadPage(page);
            var buffer = new char[FPDFText_CountChars(text) + 1];
            fixed (char* chars = buffer)
            {
                var written = FPDFText_GetText(text, 0, buffer.Length - 1, chars);
                pages.Add(new string(chars, 0, Math.Max(written - 1, 0)));
            }
            FPDFText_ClosePage(text);
            FPDF_ClosePage(page);
        }
        return pages;
    });

    /// <summary>An entry of the document information, such as the Title that a viewer shows.</summary>
    public static string Meta(byte[] pdf, string key) => Open(pdf, document =>
    {
        // The length is in bytes, of UTF-16 with a terminator.
        var buffer = new char[(int)FPDF_GetMetaText(document, key, null, 0) / 2];
        fixed (char* chars = buffer)
            FPDF_GetMetaText(document, key, chars, (uint)buffer.Length * 2);
        return new string(buffer, 0, Math.Max(buffer.Length - 1, 0));
    });

    private static T Open<T>(byte[] pdf, Func<nint, T> read)
    {
        lock (Gate)
        {
            if (!_started)
            {
                FPDF_InitLibrary();
                _started = true;
            }
            // PDFium reads from the buffer for as long as the document is open.
            fixed (byte* data = pdf)
            {
                var document = FPDF_LoadMemDocument(data, pdf.Length, null);
                if (document == 0)
                    throw new InvalidDataException($"PDFium cannot open the document: error {FPDF_GetLastError()}.");
                try
                {
                    return read(document);
                }
                finally
                {
                    FPDF_CloseDocument(document);
                }
            }
        }
    }

    [LibraryImport(Library)] private static partial void FPDF_InitLibrary();
    [LibraryImport(Library)] private static partial nint FPDF_LoadMemDocument(byte* data, int size, byte* password);
    [LibraryImport(Library)] private static partial uint FPDF_GetLastError();
    [LibraryImport(Library)] private static partial void FPDF_CloseDocument(nint document);
    [LibraryImport(Library)] private static partial int FPDF_GetPageCount(nint document);
    [LibraryImport(Library)] private static partial nint FPDF_LoadPage(nint document, int index);
    [LibraryImport(Library)] private static partial void FPDF_ClosePage(nint page);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] private static partial uint FPDF_GetMetaText(nint document, string tag, char* buffer, uint length);
    [LibraryImport(Library)] private static partial float FPDF_GetPageWidthF(nint page);
    [LibraryImport(Library)] private static partial float FPDF_GetPageHeightF(nint page);
    [LibraryImport(Library)] private static partial nint FPDFBitmap_Create(int width, int height, int alpha);
    [LibraryImport(Library)] private static partial int FPDFBitmap_FillRect(nint bitmap, int left, int top, int width, int height, uint color);
    [LibraryImport(Library)] private static partial nint FPDFBitmap_GetBuffer(nint bitmap);
    [LibraryImport(Library)] private static partial int FPDFBitmap_GetStride(nint bitmap);
    [LibraryImport(Library)] private static partial void FPDFBitmap_Destroy(nint bitmap);
    [LibraryImport(Library)] private static partial void FPDF_RenderPageBitmap(nint bitmap, nint page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);
    [LibraryImport(Library)] private static partial nint FPDFText_LoadPage(nint page);
    [LibraryImport(Library)] private static partial void FPDFText_ClosePage(nint textPage);
    [LibraryImport(Library)] private static partial int FPDFText_CountChars(nint textPage);
    [LibraryImport(Library)] private static partial int FPDFText_GetText(nint textPage, int start, int count, char* result);
}
