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
- The renderer reads no file and makes no network request, unless you let it. See [Images, style sheets and fonts that the HTML refers to](#images-style-sheets-and-fonts-that-the-html-refers-to).
- Linear and radial gradients, opacity, blend modes, masks, and the `brightness`, `contrast` and `invert` filters are written as shapes and text, so they stay sharp at any size.
- A blur, a soft shadow, the other filters, and a conic gradient are drawn as pictures. `HtmlRenderOptions.EffectResolution` sets their resolution, and the default is 150 pixels per inch. The text under a filter can still be selected and searched.
- A background cut to the shape of its text (`background-clip: text`) is drawn as shapes, and its text can be selected and searched. Where the font has no outlines, the whole background is painted.
- An SVG `<pattern>` fill is not drawn yet, and `mix-blend-mode: plus-lighter` paints as normal. A mask does not hide a child that has an opacity or a filter of its own.
- A link in the HTML is drawn as text, and is not yet a link in the PDF.
- Arabic and Devanagari are not fully supported. The page looks right, but some words do not copy or search correctly. See difference 19 of [the comparison with a browser](docs/browser-comparison.md#ours).
- A variable font is drawn at its default weight and width. Add a font file for each weight the HTML uses.
- A call that fails or is cancelled leaves the document with the pages it had before.

## Fonts

A document looks the same on every machine, because the renderer uses only the fonts you give it and the fonts the HTML carries.

- Add each font file to `HtmlRenderOptions.Fonts` as bytes. The HTML names it by the family the file gives itself, and the renderer matches weight and style as CSS does. Add a file for each weight and style that the HTML uses.
- The HTML can carry fonts in `@font-face` rules as `data:` URIs, or refer to font files that your resource loader gives.
- Text that names no font, or only families that are not there, takes `HtmlRenderOptions.FallbackFamily`. Without one, it takes the family of the first font you added. This includes `serif`, `sans-serif`, `monospace`, and page headers and footers.
- `result.MissingFontFamilies` lists the families that the HTML names for its text and that were not there. It may not list a family that only an SVG drawing names. For page headers and footers, it reads only the `<style>` elements, and it can list a family of an `@page` rule that no page uses.
- A character that no font has is drawn as the missing-glyph box of the font. Formulas in MathML need a math font.
- To use the fonts of the machine too, set `HtmlRenderOptions.UseSystemFonts`. The default family is then the one of the platform, and `local()` in `@font-face` finds installed fonts. Not every installed font can be embedded, and the call fails if it cannot embed one.
- With no font at all, the call fails and the message says what to do. This is so even if the HTML has no text.

## Images, style sheets and fonts that the HTML refers to

The HTML can always use what it carries in `data:` URIs. For everything else, set `HtmlRenderOptions.ResourceLoader`. The renderer asks it for each address, and it gives the content or refuses. Without a loader, the renderer refuses everything.

```csharp
var options = new HtmlRenderOptions
{
	BaseAddress = new Uri("https://example.com/invoices/"),
	ResourceLoader = async (address, cancellationToken) =>
		address.AbsoluteUri == "https://example.com/invoices/logo.png"
			? new HtmlResource(await File.ReadAllBytesAsync("logo.png", cancellationToken))
			: HtmlResource.Refused,
};
```

- The address is absolute. A relative reference starts from the `<base>` of the HTML, or from `BaseAddress`. Where there is neither, the loader is not asked, and the reference counts as missing.
- The HTML chooses the addresses. If you did not write the HTML, compare each address with a list of what you allow. Do not fetch whatever is asked for: an address can name a file, or a server that only your network can reach. Check the address again after each redirect.
- Give the content type where the address does not end in `.css` or `.svg` and the content is a style sheet or an SVG image.
- A refused or missing resource does not stop the document. `result.RefusedResources` and `result.MissingResources` list them. An image that cannot be decoded is listed as missing.
- An exception from the loader ends the call, and the caller gets that exception.

## Limits

A call that passes a limit throws `HtmlRenderLimitException`. Its `Limit` property names the option.

| Option | Default | What it limits |
| --- | --- | --- |
| `TimeLimit` | 30 seconds | The time of one call. `Timeout.InfiniteTimeSpan` is no limit. |
| `PageLimit` | 1000 | The pages that the HTML makes. |
| `ImagePixelLimit` | 50 million | The pixels of one image. The renderer reads the size before it decodes the image. |
| `TotalImagePixelLimit` | 100 million | The pixels of all images, and of the pictures that effects are drawn as, in one call. Nine photos of 12 megapixels pass it. |

**The limits do not make it safe to render HTML from people you do not trust in your own process.** Render it in a separate process that has a memory limit, and end that process when a call passes its time limit. The limits leave these open:

- **Memory.** No limit bounds the memory of a call. A few lines of CSS can use all of it.
- **Work after the call has ended.** A call that passes `TimeLimit`, or that you cancel, ends at once while it prepares the pages. The layout engine cannot be interrupted, so its thread works on in the background, without your document. With some HTML it does so for minutes, and it uses a processor and more and more memory all that time. Such calls pile up.
- **Memory that stays.** The engine keeps each length that it reads from CSS for as long as the process lives. HTML with many different lengths makes the process larger with each call.

What else to know:

- The default `TimeLimit` is for documents of tens of pages. On a fast desktop machine a plain table of 100 pages takes about 10 seconds and one of 300 pages about 40, so give a long report a higher limit.
- While the pages go into your document, a call that passes `TimeLimit` or that you cancel ends when the engine next asks for text, a shape or an image.
- To make this safe, each call works on its own thread and draws the pages twice, the first time on a document of its own. To draw them once, set `TimeLimit` to `Timeout.InfiniteTimeSpan` and give no cancellation token.
- The thread of a call reserves 256 MB of address space for its stack. It uses memory only as deep as the HTML nests, which is about 2 MB for an ordinary document. A 32-bit process, or one with a limit on its address space, has room for few calls at once, and a call that cannot start its thread throws `OutOfMemoryException`.
- HTML or CSS that is nested too deeply gives an `InvalidOperationException`. It does not overflow the stack, whatever the stack size of your thread. The check is an estimate: it takes every bracket in the CSS of a call as one level more. So it also refuses very large CSS in which nothing nests deeply: six copies of the Bootstrap style sheet, 1.7 MB in all, render, and seven do not.
- In a browser a call has no thread of its own, and the limits act differently. See the next section.

## Trimmed, native and Blazor WebAssembly apps

The library works in an app published trimmed or as native code (`PublishTrimmed`, `PublishAot`), and in a browser in a Blazor WebAssembly app. It gives no trim or AOT warning in any of them, and nor do PdfPinata and the engine. Blazor's own assemblies give some, which the Blazor SDK hides.

- A browser has no fonts to use, so give the renderer fonts as bytes. `UseSystemFonts` finds nothing there.
- A browser cannot read WOFF2 fonts, because .NET has no Brotli decoder there. A WOFF2 font in `HtmlRenderOptions.Fonts` makes the call fail. A WOFF2 font in `@font-face` is skipped without a message, and the text is set in another font. Use TTF, OTF or WOFF.
- .NET runs on one thread in a browser, so the page does not respond while a document is rendered. The call works on that thread and draws the pages once. It compares the time with `TimeLimit` each time the engine asks for something, so it can end seconds late. You cannot cancel it while it works, except while it waits for your loader. Deeply nested HTML can overflow the stack there.
- In Blazor the library adds 5.1 MB to the download, compressed with Brotli: the published files of a small app go from 3.1 MB to 8.1 MB. The engine is 3.8 MB of that, and PdfPinata with its typography assemblies 0.5 MB. Fonts come on top.

That size is from .NET 10 without the `wasm-tools` workload. To measure it again, in PowerShell:

```powershell
Remove-Item artifacts/with, artifacts/without -Recurse -Force -ErrorAction Ignore
dotnet publish src/SmokeTests/Blazor --artifacts-path artifacts/with
dotnet publish src/SmokeTests/Blazor --artifacts-path artifacts/without -p:WithLibrary=false
foreach ($app in 'with', 'without') {
	(Get-ChildItem artifacts/$app/publish -Recurse -Filter *.br | Measure-Object Length -Sum).Sum
}
```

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

The programs in `src/SmokeTests` are not in the solution. CI publishes them trimmed, as native code and for the browser, has each render one document, and checks the PDF. To do the same for the trimmed program:

```sh
dotnet publish src/SmokeTests/Console -o artifacts/console
artifacts/console/Console artifacts/trimmed.pdf
dotnet run --project src/SmokeTests/Check -- artifacts/trimmed.pdf
```

Add `-p:Native=true` to the publish for native code, which needs the [native toolchain](https://learn.microsoft.com/dotnet/core/deploying/native-aot/#prerequisites). `.github/workflows/smoke-tests.yml` has the commands for the browser.

To compare the package with a browser, run the command below. It needs Microsoft Edge, Chrome or Chromium, and it is not part of the tests. [The comparison](docs/browser-comparison.md) says what it writes and what it found.

```sh
dotnet run --project src/PdfPinata.Html.BrowserComparison -c Release
```

If you cloned without `--recurse-submodules`, run `git submodule update --init` before you build.

## Web-platform-tests

`src/PdfPinata.Html.Wpt` runs the print part of the [web-platform-tests](https://github.com/web-platform-tests/wpt) against the PDF. A test passes if its page looks like the page of its reference, pixel for pixel. A colour may differ by one level of 256. CI runs every tenth test on a pull request, and all of them each Monday.

```sh
dotnet build src/PdfPinata.Html.Wpt -c Release
dotnet run --project src/PdfPinata.Html.Wpt -c Release --no-build -- fetch
dotnet run --project src/PdfPinata.Html.Wpt -c Release --no-build -- run
```

- `fetch` gets the files of one commit into `artifacts/wpt`, which git ignores. `tests.json` names the commit and the directories.
- `run` takes about three minutes with 8 processes. `run --every 10` is the part that a pull request runs.
- `run` fails if a directory passes fewer tests than `record.json` says. It also fails if the record has a directory pass over 2% fewer than the layout engine does when it draws the tests itself, with no reason in `shortfall`, or if it has no count of the engine.
- `STOPPED` means that the run is not complete: a test crashed, hung or used too much memory, or the files are not those of the commit. It is never a pass.
- `raise` runs all the tests and writes the new passes to `record.json`. It refuses a lower count. To take a test out, delete its line from `record.json`, and say why in the pull request.
- `run --only <part of a path> --pictures <folder>` runs a few tests and keeps their pages as PNG files.

A test gets its files through `HtmlRenderOptions.ResourceLoader`, from the fetched commit and from nowhere else. The runner adds one rule to each page, in a layer that every rule of the test overrides: `html { font-size: 16px }`. The tests count on that size, and the engine sets print in 11 points.

In the table that `run` prints, `engine` is what the engine passes when it draws a screen itself, and `engine print` is what it passes when it draws the same pages as the package. Both get the fonts that the package gets: Liberation Sans and Ahem. A test in `blank` shows nothing. A test in `no glyph` draws the box for a missing glyph, so its pictures say nothing. Most have a character that no font of the run has. Some have a font of their own that the package does not read, and the `shortfall` of their directory says so. Neither is a pass, for the package or for the engine. There is no JavaScript, so a test in `needs script` is not run.

Before you take a new version of the engine, run all the tests with it. Then run `raise`, `raise --with engine` and `raise --with engine-print`.

The web-platform-tests have a [3-clause BSD licence](https://github.com/web-platform-tests/wpt/blob/master/LICENSE.md). None of their files is in this repository.

## Licence

[MIT](LICENSE.md)
