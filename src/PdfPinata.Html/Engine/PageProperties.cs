using PdfPinata.Pdf;
using PeachBrackets.Dom;

namespace PdfPinata.Html.Engine;

/// <summary>
/// What a page says about itself: its title, language, author, subject and keywords. The first of each
/// that is not blank counts.
/// </summary>
/// <remarks>
/// The engine reads these too, but it also takes them from a template and takes the title of an SVG
/// drawing for the title of the page.
/// </remarks>
internal sealed class PageProperties
{
    private string? _title, _language, _author, _subject, _description, _keywords;

    /// <summary>
    /// Takes what one element says, without the <paramref name="mark"/> that was put into the text of the
    /// page. The elements have to come from the last of the page to the first.
    /// </summary>
    public void Note(Element element, string mark)
    {
        if (element.NamespaceURI != "http://www.w3.org/1999/xhtml")
            return;
        switch (element.LocalName)
        {
            case "html":
                Take(ref _language, element.GetAttribute("lang"));
                break;
            case "title":
                Take(ref _title, string.Join(' ', (element.TextContent ?? "").Split([' ', '\t', '\n', '\f', '\r'], StringSplitOptions.RemoveEmptyEntries)));
                break;
            case "meta":
                var content = element.GetAttribute("content");
                switch (element.GetAttribute("name")?.ToLowerInvariant())
                {
                    case "author":
                        Take(ref _author, content);
                        break;
                    case "subject":
                        Take(ref _subject, content);
                        break;
                    case "description":
                        Take(ref _description, content);
                        break;
                    case "keywords":
                        Take(ref _keywords, content);
                        break;
                }
                break;
        }

        void Take(ref string? value, string? found)
        {
            if (!string.IsNullOrWhiteSpace(found))
                value = found.Replace(mark, "", StringComparison.Ordinal).Trim();
        }
    }

    /// <summary>Copies to the document what it does not say yet.</summary>
    public void CopyTo(PdfDocument document)
    {
        var info = document.Info.Elements;
        var catalog = document.Internals.Catalog.Elements;
        if (Fill(info, "/Title", _title)
            && (IsMissing(catalog, "/ViewerPreferences") || catalog.GetDictionary("/ViewerPreferences") is { } preferences && IsMissing(preferences.Elements, "/DisplayDocTitle")))
            document.ViewerPreferences.DisplayDocTitle = true;
        Fill(info, "/Author", _author);
        Fill(info, "/Subject", _subject ?? _description);
        Fill(info, "/Keywords", _keywords);
        Fill(catalog, "/Lang", _language);
    }

    // Not through PdfPinata's own properties, which throw on an entry of an opened file that has the wrong type.
    private static bool Fill(PdfDictionary.DictionaryElements entries, string key, string? value)
    {
        if (value is null || !IsMissing(entries, key) && !(entries.TryGetString(key, out var old) && old.Length == 0))
            return false;
        entries.SetString(key, value);
        return true;
    }

    private static bool IsMissing(PdfDictionary.DictionaryElements entries, string key) => entries[key] is null or PdfNull;
}
