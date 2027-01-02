# PdfPinata.Html

Turns HTML and CSS into PDF pages with [PdfPinata](https://github.com/PinataLabs/PdfPinata), from .NET, with no browser.

**This is a preview.** You can use it for an invoice, a report or a statement. The API can change from one preview to the next.

- It is for documents you write: invoices, reports and statements. Arbitrary web pages are not the aim.
- It lays out for print. Screen media and JavaScript come later.
- It needs .NET 10 or later.
- [PeachBrackets](https://github.com/jhaygood86/PeachPDF) does the parsing, style and layout. PdfPinata writes the PDF.

The plan is in [PdfPinata issue 698](https://github.com/PinataLabs/PdfPinata/issues/698), and the design in the [proposal](https://github.com/PinataLabs/PdfPinata/blob/main/docs/specs/html-rendering-engine.md).

## Install

```sh
dotnet add package PdfPinata.Html --prerelease
```

**The preview is not on NuGet yet**, so this command finds nothing. Until it is, [build it from a clone](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/building.md).

The package depends on one exact version of PdfPinata. If your project references PdfPinata too, use that version.

## Make an invoice

The renderer uses the fonts you give it, as bytes, and not those of the machine. This program reads two files of [Liberation Sans](https://github.com/liberationfonts/liberation-fonts/releases) from a folder named `fonts`. Use any TTF, OTF, WOFF or WOFF2 file, and name its family in the CSS.

```csharp
using System.Globalization;
using System.Net;
using PdfPinata.Html;
using PdfPinata.Pdf;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
(string Item, int Quantity, decimal Price)[] lines = [("Nuts & bolts", 6, 128.71m), ("Installation", 11, 263.18m)];
var net = lines.Sum(line => line.Quantity * line.Price);
var vat = decimal.Round(net * 0.2m, 2);
var rows = string.Concat(lines.Select(line =>
    $"<tr><td>{WebUtility.HtmlEncode(line.Item)}</td><td>{line.Quantity}</td><td>{line.Price:N2}</td><td>{line.Quantity * line.Price:N2}</td></tr>"));

var html = $$"""
    <!DOCTYPE html>
    <html lang="en">
    <head>
    <style>
      @page { size: A4; margin: 20mm; @bottom-right { content: 'Page ' counter(page) ' of ' counter(pages); } }
      body { font: 10pt/1.4 'Liberation Sans'; }
      .top { display: flex; justify-content: space-between; margin-bottom: 20pt; }
      table { width: 100%; border-collapse: collapse; }
      th { background: #125c8c; color: #fff; }
      th, td { padding: 5pt; border-bottom: 0.5pt solid #ccc; text-align: right; }
      th:first-child, td:first-child { text-align: left; }
      .total { font-weight: bold; }
    </style>
    </head>
    <body>
      <div class="top">
        <div><b>Northwind Fixtures Ltd</b><br>1 Example Street</div>
        <div><h1>Invoice INV-1001</h1>Due 4 February 2027</div>
      </div>
      <table>
        <thead><tr><th>Item</th><th>Quantity</th><th>Price</th><th>Amount</th></tr></thead>
        <tbody>
          {{rows}}
          <tr><td colspan="3">VAT 20%</td><td>{{vat:N2}}</td></tr>
          <tr class="total"><td colspan="3">Total £</td><td>{{net + vat:N2}}</td></tr>
        </tbody>
      </table>
    </body>
    </html>
    """;

var options = new HtmlRenderOptions();
options.Fonts.Add(File.ReadAllBytes("fonts/LiberationSans-Regular.ttf"));
options.Fonts.Add(File.ReadAllBytes("fonts/LiberationSans-Bold.ttf"));
var renderer = new HtmlDocumentRenderer(options);

var document = new PdfDocument();
var result = await renderer.RenderAsync(html, document);
document.Save("invoice.pdf");
Console.WriteLine($"Pages: {result.PageCount}. Missing fonts: {result.MissingFontFamilies.Count}.");
```

Encode every value that you put into HTML, as `WebUtility.HtmlEncode` does here.

The PDF gets its title, language, author, subject and keywords from the HTML, where the HTML has them and you have not set them. [The guide](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/guide.md#title-language-and-other-properties) says which element gives which.

[The guide](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/guide.md) has the rest: fonts, images and style sheets, limits, and trimmed, native and Blazor WebAssembly apps.

## What it does not do yet

- **Tagged PDF.** The PDF has no structure for screen readers.
- **PDF/A.** The package does not make archive files.
- **Form fields.** The controls of an HTML form are drawn. Nobody can fill them in.
- **Links and outline.** A link is drawn as text and cannot be clicked. Headings make no bookmarks.
- **Some colour glyphs.** Emoji and other colour glyphs are drawn in colour, from a font you give. A `COLR` glyph of a font with CFF outlines, and an SVG glyph with text in it, come out in the colour of the text, or not at all. [The guide](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/guide.md#colour-fonts-and-emoji) has the whole list.
- **Screen media.** `@media print` rules apply, and `@media screen` rules do not.
- **JavaScript.** Scripts do not run.
- **Arabic and Devanagari.** They are not fully supported. The page looks right, but some words do not copy or search correctly. See difference 19 of [the comparison with a browser](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/browser-comparison.md#ours). Of the other right-to-left scripts, only a line of Hebrew is tested. In all right-to-left text, a table with `border-collapse: collapse` loses the lines under its rows.

Some CSS comes out wrong. [Known faults](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/layout-faults.md) lists the worst of it and how to avoid it, and [the comparison with a browser](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/browser-comparison.md) has all that ten documents showed.

## HTML from people you do not trust

**Render it in a process of its own, with a memory limit, and end that process when a call passes its time limit.** The limits of the package do not make it safe in your own process. HTML of a few lines can use all the memory. [Limits](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/guide.md#limits) says what they stop and what they leave open.

The renderer reads no file and makes no network request, unless you give it a loader that does.

## More

- [Guide](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/guide.md)
- [Known faults](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/layout-faults.md)
- [Comparison with a browser](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/browser-comparison.md)
- [Build and test](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/building.md)
- [Release a preview](https://github.com/PinataLabs/PdfPinata.Html/blob/main/docs/releasing.md)

## Licence

[MIT](https://github.com/PinataLabs/PdfPinata.Html/blob/main/LICENSE.md). The layout engine and what it uses have licences of their own, which ask something of you when you give your program to others. [The notices](https://github.com/PinataLabs/PdfPinata.Html/blob/main/THIRD-PARTY-NOTICES.md) say what.
