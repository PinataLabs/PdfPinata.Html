# PdfPinata.Html

Turns HTML and CSS into PDF pages with [PdfPinata](https://github.com/PinataLabs/PdfPinata), from .NET, with no browser.

**Nothing is released yet.** The first version is being built.

- It is for documents you write: invoices, reports and statements. Arbitrary web pages are not the aim.
- Print media comes first. Screen media and JavaScript come later.
- It needs .NET 10 or later.
- [PeachBrackets](https://github.com/jhaygood86/PeachPDF) does the parsing, style and layout. PdfPinata writes the PDF.

The plan is in [PdfPinata issue 698](https://github.com/PinataLabs/PdfPinata/issues/698), and the design in the [proposal](https://github.com/PinataLabs/PdfPinata/blob/main/docs/specs/html-rendering-engine.md).

## Render HTML

Nothing is on NuGet yet, so reference `src/PdfPinata.Html/PdfPinata.Html.csproj` from a clone.

```csharp
using PdfPinata.Html;
using PdfPinata.Pdf;

var options = new HtmlRenderOptions();
options.Fonts.Add(File.ReadAllBytes("LiberationSans-Regular.ttf"));
var renderer = new HtmlDocumentRenderer(options);

var document = new PdfDocument();
var result = await renderer.RenderAsync(
	"<h1 style=\"font-family: 'Liberation Sans'\">Hello</h1>", document);
document.Save("hello.pdf");
```

`RenderAsync` adds the pages to the end of the document, which can already have pages, and `result.PageCount` says how many it added.

- Make one renderer and keep it. The renderer reads its fonts once, and several threads can call `RenderAsync` at the same time, each with its own document.
- An `@page` rule in the HTML sets the page size and the margins. Where the HTML has no such rule, `HtmlRenderOptions.PageSize` and `HtmlRenderOptions.Margins` apply. The defaults are A4 and 20 points.
- The HTML can load images and fonts from `data:` URIs only. The renderer reads no file and makes no network request.
- Linear and radial gradients, opacity, blend modes, masks, and the `brightness`, `contrast` and `invert` filters are written as shapes and text, so they stay sharp at any size.
- A blur, a soft shadow, the other filters, and a conic gradient are drawn as pictures. `HtmlRenderOptions.EffectResolution` sets their resolution, and the default is 150 pixels per inch. The text under a filter can still be selected and searched.
- A background cut to the shape of its text (`background-clip: text`) is drawn as shapes, and its text can be selected and searched. Where the font has no outlines, the whole background is painted.
- An SVG `<pattern>` fill is not drawn yet, and `mix-blend-mode: plus-lighter` paints as normal. A mask does not hide a child that has an opacity or a filter of its own.
- A link in the HTML is drawn as text, and is not yet a link in the PDF.
- A variable font is drawn at its default weight and width. Add a font file for each weight the HTML uses.
- A call that fails or is cancelled leaves the document with the pages it had before.

## Fonts

A document looks the same on every machine, because the renderer uses only the fonts you give it and the fonts the HTML carries.

- Add each font file to `HtmlRenderOptions.Fonts` as bytes. The HTML names it by the family the file gives itself, and the renderer matches weight and style as CSS does. Add a file for each weight and style that the HTML uses.
- The HTML can carry fonts in `@font-face` rules as `data:` URIs.
- Text that names no font, or only families that are not there, takes `HtmlRenderOptions.FallbackFamily`. Without one, it takes the family of the first font you added. This includes `serif`, `sans-serif`, `monospace`, and page headers and footers.
- `result.MissingFontFamilies` lists the families that the HTML names for its text and that were not there. It may not list a family that only an SVG drawing names. For page headers and footers, it reads only the `<style>` elements, and it can list a family of an `@page` rule that no page uses.
- A character that no font has is drawn as the missing-glyph box of the font. Formulas in MathML need a math font.
- To use the fonts of the machine too, set `HtmlRenderOptions.UseSystemFonts`. The default family is then the one of the platform, and `local()` in `@font-face` finds installed fonts. Not every installed font can be embedded, and the call fails if it cannot embed one.
- With no font at all, the call fails and the message says what to do. This is so even if the HTML has no text.

## Faults of the layout engine

These faults are in PeachBrackets 0.10.2. [The comparison with a browser](docs/browser-comparison.md) lists more of them, with small examples.

- **Do not use `vertical-align: middle` on a tall `inline-block`.** The box covers the line above it. Put the box and its text in a flex row:

  ```html
  <!-- The box covers the line above it. -->
  <p><span style="display: inline-block; vertical-align: middle; width: 80pt; height: 80pt"></span> Text</p>

  <!-- The box stays below the line above it. -->
  <div style="display: flex; align-items: center; gap: 6pt">
    <span style="width: 80pt; height: 80pt"></span><span>Text</span>
  </div>
  ```

- **The number of a footnote can be missing from the text.** This occurs if a picture or a box after the footnote does not fit on the page and moves to the next page. Put `break-before: page` on what moves.
- **A table with `border-collapse: collapse` and a `<thead>` loses its vertical lines on each page but the last.** Use `border-collapse: separate` with `border-spacing: 0`, and give each cell only a right and a bottom border.
- **A table in right-to-left text with `border-collapse: collapse` loses the lines under its rows.** Use `border-collapse: separate` with `border-spacing: 0`.
- **`border-radius` on an `<img>` does nothing.** Put the image in a box with the radius and `overflow: hidden`.
- **`padding: 0` does not remove the indent of a list.** Set `margin: 0` too.

## Build and test

PdfPinata is a git submodule at `external/PdfPinata`, and the build compiles it from source.

To build, you need the .NET SDK that `global.json` names. To run the tests, you also need .NET 10, and Ghostscript on the `PATH` as `gs`, or as `gswin64c` on Windows. Without Ghostscript the comparison tests fail.

```sh
git clone --recurse-submodules https://github.com/PinataLabs/PdfPinata.Html.git
cd PdfPinata.Html
dotnet build src/PdfPinata.Html.slnx
dotnet test --solution src/PdfPinata.Html.slnx
```

To compare the package with a browser, run the command below. It needs Microsoft Edge, Chrome or Chromium, and it is not part of the tests. [The comparison](docs/browser-comparison.md) says what it writes and what it found.

```sh
dotnet run --project src/PdfPinata.Html.BrowserComparison -c Release
```

If you cloned without `--recurse-submodules`, run `git submodule update --init` before you build.

## Licence

[MIT](LICENSE.md)
