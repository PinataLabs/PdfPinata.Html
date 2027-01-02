# Guide

How to render HTML, and what each option does. [The README](../README.md) has a complete program, and a list of what the package does not do yet.

## Render HTML

`RenderAsync` adds the pages to the end of the document, which can already have pages, and `result.PageCount` says how many it added.

- Make one renderer and keep it. The renderer reads its fonts once, and several threads can call `RenderAsync` at the same time, each with its own document.
- An `@page` rule in the HTML sets the page size and the margins. Where the HTML has no such rule, `HtmlRenderOptions.PageSize` and `HtmlRenderOptions.Margins` apply. The defaults are A4 and 20 points.
- The renderer reads no file and makes no network request, unless you let it. See [Images, style sheets and fonts that the HTML refers to](#images-style-sheets-and-fonts-that-the-html-refers-to).
- Linear and radial gradients, opacity, blend modes, masks, and the `brightness`, `contrast` and `invert` filters are written as shapes and text, so they stay sharp at any size.
- A blur, a soft shadow, the other filters, and a conic gradient are drawn as pictures. `HtmlRenderOptions.EffectResolution` sets their resolution, and the default is 150 pixels per inch. The text under a filter can still be selected and searched.
- A repeating linear or radial gradient with very short repeats is drawn in their average colour, because PDF readers cannot show so many. Stripes of two colours down an A4 page need to repeat every 3 pixels or more.
- A background cut to the shape of its text (`background-clip: text`) is drawn as shapes, and its text can be selected and searched. Where the font has no outlines, the whole background is painted.
- An SVG `<pattern>` fill is not drawn yet, and `mix-blend-mode: plus-lighter` paints as normal. A mask does not hide a child that has an opacity or a filter of its own.
- Text that you copy or extract from a page reads in the order of the HTML. The footnotes of the page come after its other text, and its page headers and footers come last.
- Some text still reads in the order in which the page is painted, which can put a table before the text around it. This is text that something painted later touches or covers. Examples are the text of a table cell whose border touches the letters, the text of a table in a rotated box, and text under a positioned box. Text in an SVG drawing, in an `iframe`, and in vertical lines reads after the text that is painted before it. A PDF reader can also change the order. PDFium, which Chrome uses, gives the text of one line from left to right.
- A link in the HTML is drawn as text, and is not yet a link in the PDF.
- A variable font is drawn at its default weight and width. Add a font file for each weight the HTML uses.
- HTML that cannot be rendered gives an `InvalidOperationException`, whose message says why. Where the layout engine fails on the HTML, the inner exception is that of the engine.
- A call that fails or is cancelled leaves the document with the pages it had before.
- A length or a transform that works out to infinity or to no number, as `calc(1px / 0)` does, does not end the call. An infinite one is taken as a very large one, and one that is no number as 0.

## Title, language and other properties

A call that succeeds copies what the HTML says about itself to the document. There is no option for it.

| HTML | PDF |
| --- | --- |
| `<title>` | `document.Info.Title` |
| `<html lang>` | `document.Language` |
| `<meta name="author">` | `document.Info.Author` |
| `<meta name="subject">`, or else `<meta name="description">` | `document.Info.Subject` |
| `<meta name="keywords">` | `document.Info.Keywords` |

- The call fills in only what is empty. A value that you set before the call stays.
- Where you add several HTML documents to one `PdfDocument`, the first that has a value gives it. Each value is decided by itself.
- Where the HTML has an element more than once, the first that is not blank counts.
- Nothing is guessed. Where the HTML does not say, or the value is blank, the value stays as it was. A heading does not become the title, and nor does the `<title>` of an SVG drawing. What is in a `<template>` or in the page of a frame does not count.
- Where the HTML gives the title, the call also sets `document.ViewerPreferences.DisplayDocTitle`, so that a viewer shows the title in place of the file name. If you have set it to `false`, it stays `false`.
- In the title, each run of spaces and line breaks is one space, as in a browser. The other values are copied as they are, without the spaces around them. The language is not checked: write a language tag, such as `en-GB`.

## Fonts

A document looks the same on every machine, because the renderer uses only the fonts you give it and the fonts the HTML carries.

- Add each font file to `HtmlRenderOptions.Fonts` as bytes. The HTML names it by the family the file gives itself, and the renderer matches weight and style as CSS does. Add a file for each weight and style that the HTML uses.
- The HTML can carry fonts in `@font-face` rules as `data:` URIs, or refer to font files that your resource loader gives.
- Text that names no font, or only families that are not there, takes `HtmlRenderOptions.FallbackFamily`. Without one, it takes the family of the first font you added. This includes `serif`, `sans-serif`, `monospace`, and page headers and footers.
- `result.MissingFontFamilies` lists the families that the HTML names for its text and that were not there. It includes those of SVG text and of page headers and footers, and it leaves out a family that no text asks for.
- SVG text does not take the font of the HTML around it. Name one for it, as in `svg { font-family: 'My Font' }`.
- A page header or footer cannot take its font from `var()`. If this changes its font, `result.MissingFontFamilies` lists the `var()` too, as in `var(--brand)`. Write the family itself in the `@page` rule.
- A page header or footer cannot take its font size from `var()` either. Its text is then 11 points high, and so is the text of every other header that has a font size of 0. Write the size itself in the `@page` rule.
- `result.MissingFontFamilies` can hold a name too many in two cases. One is an `@page` rule with a `var()` that no page uses. The other is the default font of the platform, such as Segoe UI on Windows, if only an unused rule names it and the HTML has a frame, a container query or an SVG image.
- `result.UnreadableFontFamilies` lists the families of the `@font-face` rules whose font could not be read, because the file is damaged, is in a format that the renderer does not read, or has colour glyphs that are too much to draw. The text is then set in another font. A rule is not listed if another of its sources could be read.
- To find out why a font was not used, look at the lists in this order. A font file that your loader refused or did not have is in `result.RefusedResources` or `result.MissingResources`, by its address. A file that came and could not be read is in `result.UnreadableFontFamilies`. In both cases the family is in `result.MissingFontFamilies` too, if text asks for it and it has no other font. A family that is only in `result.MissingFontFamilies` has no font in the options, nor in an `@font-face` rule with a font that the renderer can use.
- `result.FontsWithUndrawnGlyphs` is about fonts that were used. It lists the [colour fonts](#colour-fonts-and-emoji) that had nothing to draw for some character, so that its place on the page is empty.
- A character that no font has is drawn as the missing-glyph box of the font. Formulas in MathML need a math font.
- To use the fonts of the machine too, set `HtmlRenderOptions.UseSystemFonts`. The default family is then the one of the platform, and `local()` in `@font-face` finds installed fonts. Not every installed font can be embedded, and the call fails if it cannot embed one.
- With no font at all, the call fails and the message says what to do. This is so even if the HTML has no text.

## Colour fonts and emoji

The renderer draws the glyphs of a colour font in their colours, and their characters can be selected, searched and copied. Chrome on Linux, and probably on macOS, [leaves an emoji with a skin tone out](layout-faults.md#faults-and-gaps-of-the-package) of what it copies. Give it the font, as any other: it has no emoji font of its own. Name it after the font of the text, as in `font-family: 'Liberation Sans', 'Noto Color Emoji'`. A character that both fonts have, such as a digit or ©, then comes from the first.

These are drawn:

- Layers of outlines in the colours of a palette (`COLR` version 0 with `CPAL`), as in Segoe UI Emoji. `font-palette` and `@font-palette-values` choose the palette and change its colours.
- Gradients, transforms and composition (`COLR` version 1). Two paints are only approximated: the composition `plus`, and a repeating radial gradient whose two circles do not share a centre.
- Pictures (`sbix`, and `CBDT`, as in Noto Color Emoji).
- SVG drawings in the font.

These are drawn in the colour of the text instead, if the glyph has an outline:

- `COLR` in a font whose outlines are CFF, as many OTF files are.
- An SVG drawing that has a `<text>` or `<marker>` element or another SVG drawing in it, and an SVG drawing or a picture that cannot be read.
- A glyph that is too much to draw. See the end of this section.

If a font has nothing to draw for a character, the place of the character stays empty. Then `result.FontsWithUndrawnGlyphs` has the full name of the font.

What else to know:

- A colour glyph is not made bold or italic where the font has no such face.
- A glyph is as opaque as the colour of its text, as in a browser, so `color: transparent` hides it.
- A `text-shadow` of a colour glyph has the colours of the glyph. In a browser it has the colour of the shadow.
- With `background-clip: text`, an emoji that has no outline makes the background fill the whole box. Put the emoji outside that element.
- The font itself is not embedded for the glyphs that are drawn, only a small stand-in that carries their characters. Each different colour glyph adds what it takes to draw it: a few kilobytes for a picture or for a glyph of Noto Color Emoji, and about 60 kB for one of Segoe UI Emoji, which has many gradients. So a page with 175 different emoji of Segoe UI Emoji makes a file of 10 MB. A glyph that is used again at the same size and in the same colour adds very little.
- To make a file with many such glyphs smaller, set `document.Options.CrossReferenceFormat = PdfCrossReferenceFormat.Stream` before you save it. The 10 MB become 3.6 MB. A reader needs PDF 1.5 for it, which is from 2003.
- A font can ask for more than there is time or memory to draw, so each glyph is counted first. No emoji font that we tried comes near what is allowed.
  - A font of an `@font-face` rule with such a glyph, or with a picture of more than a million pixels, is not used. `result.UnreadableFontFamilies` lists its family.
  - An SVG drawing that is too much, in any font, is drawn in the colour of the text. So is a glyph of the fonts in the options and of the machine, but only on the page itself: pictures of effects, such as a blurred shadow, are not checked for them. Give the renderer only fonts that you trust.
  - If the colour glyphs of a call are too much together, the call ends with an `InvalidOperationException`. There is no option for this limit, and so it is no `HtmlRenderLimitException`. Every glyph of Segoe UI Emoji in three sizes passes it.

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
- An SVG drawing that is used as an image, in an `<img>`, a background or an `<image>` of another drawing, loads nothing, as in a browser. It shows only the images that it carries in `data:` URIs. The loader is not asked for the others, and the result does not list them. To load them, put the drawing in an `<object>`, an `<embed>` or a frame, or write the `<svg>` in the HTML. If the HTML uses one drawing both as an image and in an `<object>`, an `<embed>` or a frame, the image can have them too.
- A frame shows the page that your loader gives, or an image in its own size, as a browser does. For a font, a PDF or any other file that is not text, the frame stays empty and the address is listed as missing. A frame whose image is in a `data:` URI also stays empty.
- A photograph is turned as its EXIF data says, as in a browser. To show it as it is stored, set `image-orientation: none`. The layout engine does not turn a photograph in an `<image>` of an SVG drawing, and a browser does.
- A refused or missing resource does not stop the document. `result.RefusedResources` and `result.MissingResources` list them. An image that cannot be decoded is listed as missing.
- An exception from the loader ends the call, and the caller gets that exception.

## Limits

A call that passes a limit throws `HtmlRenderLimitException`. Its `Limit` property names the option.

| Option | Default | What it limits |
| --- | --- | --- |
| `TimeLimit` | 30 seconds | The time of one call. `Timeout.InfiniteTimeSpan` is no limit. |
| `PageLimit` | 1000 | The pages that the HTML makes. |
| `LeftBehindLimit` | 16 | The stopped calls that still work in the background, of the whole process. Once there are that many, a new call is refused. |
| `ImagePixelLimit` | 50 million | The pixels of one image. The renderer reads the size before it decodes the image. |
| `TotalImagePixelLimit` | 100 million | The pixels of all images, and of the pictures that effects are drawn as, in one call. Nine photos of 12 megapixels pass it. |

**The limits do not make it safe to render HTML from people you do not trust in your own process.** Render it in a separate process that has a memory limit, and end that process when a call passes its time limit. The limits leave these open:

- **Memory.** No limit bounds the memory of a call. A few lines of CSS or one table can use all of it. One element gives a table 1,000 columns at most, as HTML says, but a table can have many such elements. With `border-collapse: collapse` each column of each row takes about 100 bytes, so 5 kB of HTML can take 4 GB. Without it, 1 MB of `<col span="1000">` takes 6.5 GB. A JPEG XL image of 100 bytes can take 17 GB for a moment, if its colour profile claims to have that much in it. The library takes such a profile out of every other kind of image.
- **Work after the call has ended.** A call that passes `TimeLimit`, or that you cancel, ends at once while it prepares the pages. The layout engine cannot be interrupted, so its thread works on in the background, without your document, until the engine next asks the library for something. In layout that is mostly within a second or two. But some CSS, some SVG and some tables keep the engine busy for minutes without a question, and use a processor and more and more memory all that time. On Windows such a thread has the lowest priority, so it takes little from your other work.
- **Refused calls.** Where 16 stopped calls still work 5 seconds after they were stopped, `LeftBehindLimit` refuses new calls, also those with good HTML, until some of them end. So hostile HTML can stop the rendering for everybody in your process. Calls that have not been stopped never count, so a server can render as many documents at once as it likes.
- **Memory that stays.** The engine keeps each length that it reads from CSS for as long as the process lives. HTML with many different lengths makes the process larger with each call.

What else to know:

- The default `TimeLimit` is for documents of tens of pages. On a fast desktop machine a plain table of 100 pages takes about 10 seconds and one of 300 pages about 40, so give a long report a higher limit.
- While the pages go into your document, a call that passes `TimeLimit` or that you cancel ends when the engine next asks for text, a shape or an image, and you wait for it until then.
- To make this safe, each call works on its own thread and draws the pages twice, the first time on a document of its own. To draw them once, set `TimeLimit` to `Timeout.InfiniteTimeSpan` and give no cancellation token.
- The thread of a call reserves 256 MB of address space for its stack. It uses memory only as deep as the HTML nests, which is about 2 MB for an ordinary document. A 32-bit process, or one with a limit on its address space, has room for few calls at once, and a call that cannot start its thread throws `OutOfMemoryException`.
- A background that repeats more than 64 times is one pattern in the PDF, so a small image that fills a page makes a small file. It still counts towards `TotalImagePixelLimit`, because the engine and the reader step through its tiles: an A4 page filled with an image of one pixel counts as 255,000 pixels.
- HTML or CSS that is nested too deeply gives an `InvalidOperationException`. It does not overflow the stack, whatever the stack size of your thread. The check is an estimate: it takes every bracket in the CSS of a call as one level more. So it also refuses very large CSS in which nothing nests deeply: six copies of the Bootstrap style sheet, 1.7 MB in all, render, and seven do not.
- Wavy lines longer than 5 m that have over a million waves together give an `InvalidOperationException`.
- In a browser a call has no thread of its own, and the limits act differently. See the next section.

## Trimmed, native and Blazor WebAssembly apps

The library works in an app published trimmed or as native code (`PublishTrimmed`, `PublishAot`), and in a browser in a Blazor WebAssembly app. It gives no trim or AOT warning in any of them, and nor do PdfPinata and the engine. Blazor's own assemblies give some, which the Blazor SDK hides.

- A browser has no fonts to use, so give the renderer fonts as bytes. `UseSystemFonts` finds nothing there.
- A browser cannot read WOFF2 fonts, because .NET has no Brotli decoder there. A WOFF2 font in `HtmlRenderOptions.Fonts` gives an `ArgumentException` that says so. A WOFF2 font in `@font-face` is skipped, and `result.UnreadableFontFamilies` lists it. Use TTF, OTF or WOFF.
- The library does not bring a Brotli decoder of its own. Of the two managed decoders that we tried, BrotliSharpLib 0.3.3 reads WOFF2 in a browser. It adds 0.3 MB to the download, gives a trim warning, and has had no release since 2019. ManagedCompressions.Brotli 0.6.0 adds only 0.05 MB, but does not run in a browser. Every app would pay for the decoder, and a font can be converted to WOFF once.
- .NET runs on one thread in a browser, so the page does not respond while a document is rendered. The call works on that thread and draws the pages once. It compares the time with `TimeLimit` each time the engine asks for something, so it can end seconds late. You cannot cancel it while it works, except while it waits for your loader. Deeply nested HTML can overflow the stack there.
- In Blazor the library adds 5.1 MB to the download, compressed with Brotli: the published files of a small app go from 3.1 MB to 8.3 MB. The engine is 3.8 MB of that, and PdfPinata with its typography assemblies 0.5 MB. Fonts come on top.

That size is from .NET 10 without the `wasm-tools` workload. To measure it again, in PowerShell:

```powershell
Remove-Item artifacts/with, artifacts/without -Recurse -Force -ErrorAction Ignore
dotnet publish src/SmokeTests/Blazor --artifacts-path artifacts/with
dotnet publish src/SmokeTests/Blazor --artifacts-path artifacts/without -p:WithLibrary=false
foreach ($app in 'with', 'without') {
	(Get-ChildItem artifacts/$app/publish -Recurse -Filter *.br | Measure-Object Length -Sum).Sum
}
```
