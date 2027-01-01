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
- The HTML names a font by its family. Text whose family is not in `HtmlRenderOptions.Fonts` is drawn with a font of the machine.
- The HTML can load images and fonts from `data:` URIs only. The renderer reads no file and makes no network request.
- Gradients, dashed lines, opacity, masks, blend modes, and filters are not drawn yet.
- A link in the HTML is drawn as text, and is not yet a link in the PDF.
- A variable font is drawn at its default weight and width. Add a font file for each weight the HTML uses.
- A call that fails or is cancelled leaves the document with the pages it had before.

## Build and test

PdfPinata is a git submodule at `external/PdfPinata`, and the build compiles it from source.

To build, you need the .NET SDK that `global.json` names. To run the tests, you also need .NET 10, and Ghostscript on the `PATH` as `gs`, or as `gswin64c` on Windows. Without Ghostscript the comparison tests fail.

```sh
git clone --recurse-submodules https://github.com/PinataLabs/PdfPinata.Html.git
cd PdfPinata.Html
dotnet build src/PdfPinata.Html.slnx
dotnet test --solution src/PdfPinata.Html.slnx
```

If you cloned without `--recurse-submodules`, run `git submodule update --init` before you build.

## Licence

[MIT](LICENSE.md)
