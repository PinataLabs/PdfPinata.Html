using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using PdfPinata.Drawing;
using PeachDrawing.Text;

namespace PdfPinata.Html.Engine;

/// <summary>
/// The fonts a renderer was given: the files, which each call hands to the engine, one PdfPinata
/// face for each file, which every call draws with, and what the caller said about other fonts.
/// Nothing here changes once it is made, so calls share it without a lock.
/// </summary>
internal sealed class FontLibrary
{
    private readonly FrozenDictionary<string, XFontFace> _facesByContentHash;

    private FontLibrary(IReadOnlyList<(string Family, byte[] Data)> files, FrozenDictionary<string, XFontFace> facesByContentHash,
        bool useSystemFonts, string? fallbackFamily)
    {
        Files = files;
        _facesByContentHash = facesByContentHash;
        UseSystemFonts = useSystemFonts;
        FallbackFamily = fallbackFamily;
    }

    /// <summary>Each font with the family its file gives itself.</summary>
    public IReadOnlyList<(string Family, byte[] Data)> Files { get; }

    public bool UseSystemFonts { get; }

    public string? FallbackFamily { get; }

    public bool TryGetFace(Typeface typeface, [MaybeNullWhen(false)] out XFontFace face) =>
        _facesByContentHash.TryGetValue(typeface.ContentHash, out face);

    /// <exception cref="ArgumentException">One of the fonts cannot be read.</exception>
    public static FontLibrary Read(IEnumerable<ReadOnlyMemory<byte>> fonts, bool useSystemFonts, string? fallbackFamily)
    {
        var files = new List<(string, byte[])>();
        var faces = new Dictionary<string, XFontFace>();
        foreach (var font in fonts)
        {
            var file = font.ToArray();
            try
            {
                var (contentHash, face) = ReadFace(file);
                faces[contentHash] = face;
                files.Add((new FontSet().AddData(file).Name, file));
            }
            catch (ArgumentException e)
            {
                throw new ArgumentException(OperatingSystem.IsBrowser() && file.AsSpan().StartsWith("wOF2"u8)
                    ? $"Font {files.Count} of the options is a WOFF2 font, and WOFF2 cannot be read in a browser, because .NET has no Brotli decoder there. Use a TTF, OTF or WOFF file."
                    : $"Font {files.Count} of the options is not a font file that can be read.", "options", e);
            }
        }
        return new FontLibrary(files, faces.ToFrozenDictionary(), useSystemFonts, fallbackFamily);
    }

    /// <summary>
    /// Learns the hash the engine knows a font by, and the font program it keeps for it. The engine
    /// gives no way from a typeface back to its bytes, and a lookup by name finds the wrong font
    /// where two fonts share a name. A set that holds this one font, in a family nothing else is in,
    /// can only answer with it, whatever is installed on the machine.
    /// </summary>
    /// <exception cref="ArgumentException">The engine or PdfPinata cannot read the font.</exception>
    public static (string ContentHash, XFontFace Face) ReadFace(byte[] file)
    {
        try
        {
            return Probe(file);
        }
        // A font that is damaged can fail anywhere in the engine, for example with a NullReferenceException.
        catch (Exception e) when (e is not (ArgumentException or OutOfMemoryException))
        {
            throw new ArgumentException("The engine cannot read the font.", nameof(file), e);
        }
    }

    private static (string ContentHash, XFontFace Face) Probe(byte[] file)
    {
        var set = new FontSet();
        var family = set.AddData(file, new AddOptions { FamilyName = "pdfpinata-html-probe" });
        var anyFace = TypefaceQuery.From(400, 100, false, null, null, null);
        if (!family.TryMatch(in anyFace, out var match))
            throw new ArgumentException("The engine has no face for the font.");

        // The engine stores a WOFF file or one face of a collection as a plain font program, which is what PdfPinata reads.
        var program = set.TryGetFontData(match.Typeface.FullName, out var stored) ? stored.ToArray() : file;
        return (match.Typeface.ContentHash, XFontFace.FromBytes(program));
    }
}
