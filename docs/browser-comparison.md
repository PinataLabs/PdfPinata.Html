# Comparison with a browser

This compares ten documents page by page. Microsoft Edge and this package print each one from the same HTML and the same font files. PeachPDF has the same layout engine as this package, PeachBrackets, so a comparison with PeachPDF cannot show a layout fault. This one can.

## Run it again

```sh
dotnet run --project src/PdfPinata.Html.BrowserComparison -c Release
```

It takes 20 to 60 seconds, and up to four browsers run at once. It writes to `artifacts/browser-comparison`, which git ignores:

- `report.md` has the tables, the fonts of each PDF, and the words that only one of the two pages has.
- `<document>-<page>.png` shows the page four times: the browser, the package, PeachPDF, and the pixels that differ between the first two, in red.
- `<document>-browser.pdf`, `-package.pdf` and `-peachpdf.pdf` are the files.

It looks for Edge, Chrome or Chromium. To use another one, add `-- --browser <path>`. To compare your own HTML, add `-- <file.html>`. The HTML needs a `<head>`. It must name a test font or a font of its own, because the browser and the package share no other font. A page with no `@page` rule is A4 with margins of 40 points in both. The browser runs without a window, in a temporary profile that the command deletes.

The command reports, and fails only when it cannot do the work, for example when there is no browser. It is not one of the tests. CI builds it and does not run it.

## Result

These results are from Edge 159.0.4402.78 and engine 0.10.2, on 1 January 2027. Each of the ten documents has the same number of pages in both.

"Differs" is the share of the pixels of a page that differ visibly, by more than 32 of 255, in PDFium at 108 dpi.

| Document | Pages | Differs, each page | Differences, by number below |
|---|---|---|---|
| 01 invoice | 1 | 3.93% | 14, 15, 16 |
| 02 invoice, 140 rows | 5 | 10.79%, 11.65%, 11.86%, 11.99%, 6.39% | 14, 15 |
| 03 invoice, Arabic | 1 | 2.34% | 9, 10, 14, 15, 19 |
| 04 credit note | 1 | 2.89% | 8, 14, 15 |
| 05 bank statement | 3 | 6.25%, 6.61%, 4.79% | 11, 14, 15 |
| 06 investment statement | 1 | 0.77% | 14, 15 |
| 07 quarterly report | 3 | 0.14%, 19.83%, 11.95% | 5, 13, 15 |
| 08 sustainability report | 2 | 12.15%, 4.74% | 1, 2, 4, 12, 15, 17 |
| 09 budget, landscape | 3 | 16.52%, 17.29%, 3.84% | 3, 14, 15 |
| 10 audit report | 6 | 1.19%, 7.30%, 7.40%, 7.35%, 7.36%, 7.40% | 6, 7, 11, 14, 15, 18 |

The percentages are high because a letter that moves by less than one point differs in most of its pixels. So they do not measure quality. Use them to see what changes from one run to the next, and use the images to see what is wrong.

## The differences

The names in code style are small documents in [`src/PdfPinata.Html.BrowserComparison/Cases`](../src/PdfPinata.Html.BrowserComparison/Cases). The command prints them too. A difference is a fault of the engine only if its small document shows it in PeachPDF too, and not in Edge.

### Faults of the engine

These are recorded in [issue 30](https://github.com/PinataLabs/PdfPinata.Html/issues/30).

1. **A tall box with `vertical-align: middle` covers the line above it.** In 08 the pie covers its heading. The line gets the right height, but the engine places its content too high in it. `vertical-align-middle` is the smallest case. The engine places `top` and a length such as `-27pt` correctly. The cause in the engine is not known. *To avoid it, use a flex row:* `vertical-align-middle-avoided`.
2. **The number of a footnote is missing from the text.** It is missing in 08. See [the explanation](#the-missing-footnote-number). `footnote-number-missing`. *To avoid it, force the page break:* `footnote-number-missing-avoided`.
3. **A table that goes on to another page loses its vertical lines.** In 09, on every page but the last. It needs `border-collapse: collapse` and a `<thead>`. A second line can also appear at the foot of the page. That is in the small document and not in the ten. `table-vertical-borders`. *To avoid it, use `border-collapse: separate` and give each cell only a right and a bottom border:* `table-vertical-borders-avoided`.
4. **`border-radius` on an `<img>` does nothing.** The picture in 08 has square corners. `image-border-radius`. *To avoid it, put the image in a box with the radius and `overflow: hidden`.* The same small document shows this.
5. **Columns are not balanced.** In 07 the columns end about 113 points apart, and in the browser they end level. So the chart moves down and the next heading moves to the next page. In `column-balance`, three paragraphs of six lines become 12 and 6 lines, and 9 and 9 in the browser. Lines with no paragraphs are balanced correctly. The cause is not known. No way to avoid it is known.
6. **`padding: 0` does not remove the indent of a list.** The contents list of 10 starts 30 points too far right. The engine's default style indents a list with `margin-left`, where the HTML standard uses `padding-inline-start`. `list-padding`. *To avoid it, set `margin: 0` as well.*
7. **The number of a list item that holds another list is too high.** It is about 1.5 points above its text, in 10. The circle of a nested list is also larger and closer to the text. CSS leaves the size and the distance of a marker open, so that part is not a fault. `list-markers`. The cause is not known.
8. **A shadow is cut off at the left margin of the page and not at the right one.** This shows in 04. Edge cuts it at both. `shadow-at-page-edge`. *To avoid it, keep a box with a shadow away from the edge of the content.*
9. **A table in right-to-left text loses the lines under its rows.** The table of 03 has none. It needs `border-collapse: collapse`. The same table in left-to-right text keeps them. The cause is not known. `rtl-table-borders`. *To avoid it, use `border-collapse: separate` with `border-spacing: 0`.* The same small document shows this.

Five more faults showed in the small documents, and not in the ten:

- **The number of a footnote is not raised.** It is as large as the text, and on the same line, as in "footnote1". In 08 the number is missing, so this shows there only when difference 2 is avoided. The engine's style asks for the superscript figures of the font (`font-variant-position: super`). Liberation Sans has them for 4 to 9 under that feature, and not for 1, 2 and 3. So the number 4 is raised, and 14 is raised only in part. CSS says to make all the figures of a run from the ordinary ones when one is missing. The engine asks only whether the font has the feature at all (`DerivedStyle.ActualFontVariantPosition`). Edge draws the same plain 1 for `font-variant-position: super` in ordinary text, as the second line of the small document shows, so the two share this fault. `footnote-number-not-raised`. `vertical-align: super` on `::footnote-call` does not raise the number. *To avoid it:* `::footnote-call { font-variant-position: normal; font-size: 65%; position: relative; top: -4pt }`. Edge prints no footnotes, so a test shows these two and the small document does not: `EngineFaultTests`.
- **The centre of a radial gradient is ignored if it is a length or 0.** `circle at 0 0` and `circle at 20pt 10pt` are drawn from the centre of the box, and `at left 10pt top 10pt` loses its two lengths. The engine reads only keywords and percentages there, and it takes `0%` for a length too. `radial-gradient-position`. *To avoid it, use `left top`, or percentages other than `0%`.*
- **A mask does not hide a child that has an opacity or a filter of its own.** `mask-opacity`.
- **An image with a `background` of its own is drawn up to one point away from its box.** The engine rounds the place of every image, inline SVG and frame down to a whole point, and does not round the box. PeachPDF has repaired this after engine 0.10.2 ([issue 2562](https://github.com/jhaygood86/PeachPDF/issues/2562)), and that engine is not released yet. Until then the package moves each image back into its box. It finds the box by a clear `background` in its own style sheet, so an image whose style sets `background` or `background-image` stays where the engine puts it. *To avoid it, set `background-color`.* Three more kinds of image stay there too: one that `image-orientation` turns, an SVG image that `object-fit` draws smaller than its box, and one under a blur or another effect that is drawn as pixels. The clear `background` is a second layer, after a layer of `none`. So one `background-image` of the document keeps the origin and the repeat that CSS gives it, and a second one on the same image does not. A test shows this: `EngineFaultTests`.
- **An inline block with no visible text is cut in two by the end of a page.** The browser moves it whole to the next page. `empty-box-cut`. *To avoid it, put `break-inside: avoid` on the paragraph around it.*

Four faults set text in the wrong font. The tests for missing fonts showed them. Edge does not have the first three:

- **SVG text does not take the font of the HTML around it.** In `<body style="font-family: 'Source Code Pro'"><svg><text y="15">text</text></svg>`, the engine asks for the default font of the platform. *To avoid it, name a font in a rule for `svg`.* A test shows this: `EngineFaultTests`.
- **`var()` does nothing in an `@page` rule.** The engine reads `font-family: var(--brand)` there as a family named `var`, and ignores a `font` or a `color` that has a `var()`. *To avoid it, write the value itself.* The package lists the `var()` in `MissingFontFamilies`. A test shows this: `MissingFontTests`.
- **SVG text does not find a family whose name needs its quotes.** The engine removes the quotes and reads the name again. So `"One, Two"` becomes two families, and `"3of9 Barcode"` none. *To avoid it, give the font a plain name in an `@font-face` rule.*
- **Page headers whose lists start with the default font of the platform all take the next font of the first list,** if that font is not there. Edge uses the fonts of the machine, so the case does not occur there. The engine asks its host for this font in the same way for each list, so the package cannot tell them apart. *To avoid it, start the list with another font.* A test shows this: `EngineFaultTests`.

### The engine measures, and the package follows

10. **Simulated bold is wider.** Noto Sans Arabic has no bold here, so the heading of 03 is simulated in both. The trial found that the engine keeps 2% of the font size more for each character. The package fills that space. The heading is 5% wider than in Edge.

### Features the browser lacks

11. **Page headers from `string()` and page numbers from `target-counter()`.** Edge leaves out the account name at the top of 05, the chapter name at the top of 10, and the page numbers in the contents list of 10. It does draw page headers and footers from fixed text and `counter()`, and those agree.
12. **Footnotes.** Edge ignores `float: footnote` and prints the note in the line.
13. **Hyphens, in a new profile.** Edge does not hyphenate the English text of 07 with `hyphens: auto`, and the engine does. Edge keeps its hyphenation dictionaries in the profile, and the new profile of each print has none. With the dictionaries of an installed Edge copied into the temporary profile, the same command line hyphenates 07.

### Neither is wrong

14. **Edge rounds a border to a whole CSS pixel.** A 0.5pt line becomes 0.75pt, and the 2pt border of the stamp in 04 becomes 1.5pt. So a table row with such a line is 29.39 pixels high in Edge and 29.07 in the package. Edge fits 31 rows on a page of 02, and the package fits 32.
15. **Edge places text and boxes on whole pixels.** Most letters are up to one point away from ours for this reason. A box can move as far.
16. **The default colour of a link** is `#0000ee` in Edge and `#0055bb` in the engine. Set `a { color: … }` to choose.
17. **One line of 08 breaks one word earlier.** The line with the next word needs 280.39 points. The CSS leaves 279.89 beside the picture, so the package is right to break. Edge draws the picture further right, and the word fits.
18. **Dots of a thin line.** Edge draws a dotted line of less than two pixels as squares one pixel apart. The engine draws round dots of the width the CSS gives.

### Ours

19. **Arabic and Devanagari text does not all read back.** The page looks right, and some words that come out of the PDF are wrong. Of the 74 words of 03, split at white space, PDFium gives back 39 and Poppler 37. From Edge's PDF they give back 36 and 43.
    - **Wrong letters.** PdfPinata can give a glyph only one meaning in a file, outside a marked cluster. Noto Sans Arabic draws one shape for a letter without dots and for the same letter under its dots. So س can come back as ش, and ص as ض, when the file has the dotted letter first. In Devanagari, ा can come back as ो in the same way, so अधिकारों can come back as अधिकोरों. This is a fault of PdfPinata's ([issue 719](https://github.com/PinataLabs/PdfPinata/issues/719)), and the fix of issue 685 does not cover it.
    - **Order.** In Arabic, PDFium gives the letters of some words backwards, such as السادة. It does so with some words of Edge's PDF too.
    - **Spaces.** In Arabic, Poppler and MuPDF put spaces inside words, and lose some between Arabic and digits. They do the same with Edge's PDF. In Devanagari, PDFium loses the space after some words, such as धर्म.
    - **Vowel marks.** An Arabic word with vowel marks does not come back from PDFium or Poppler, from either PDF.
    - **Ghostscript.** Its text device gives Arabic and Hebrew in the order drawn, from either PDF. So it cannot check them.

    PdfPinata's fix of [issue 685](https://github.com/PinataLabs/PdfPinata/issues/685) is in. A Devanagari vowel sign that is drawn before its letter, as in किताब, now reads back once and in its place in PDFium and Poppler. MuPDF still reads part of some syllables twice, as in क्षत्रिय.

No other difference was traced to the package.

### Where the package agrees with Edge and PeachPDF does not

- The last wedge of a conic gradient, which PeachPDF leaves out. `conic-gradient` and 08.
- Gradient stops before 0% and after 100%, which PeachPDF moves to the ends. `gradient-stops`.
- An image is in its box, to a hundredth of a point, but for the kinds that the fault above names. PeachPDF draws it up to one point up and to the left, as in 07 and 08.
- The dots of a 3pt border reach the end of the line. `dotted-border`.

## The missing footnote number

The footnote of 08 is there, with its number 1. The sentence it belongs to shows a gap and no number. The quotation, the italics and the styles around it have no part in this. Taking the document apart one rule and one block at a time leaves one thing that matters, which is the large picture that does not fit on the first page.

The number is missing when both of these are true:

- the footnote is on a page that is already laid out, and
- the engine then moves a whole box that started on that page to the next page.

The smallest case is a footnote and two boxes, where the second box does not fit:

```html
<p>One<span style="float: footnote">Note.</span> two.</p>
<p><span style="display: inline-block; height: 120pt">A</span></p>
<p><span style="display: inline-block; height: 120pt">B</span></p>
```

A simple footnote shows its number because nothing moves. A page break in the middle of a paragraph, or one that `break-before: page` forces, moves no box that was already placed.

The cause is in PeachBrackets 0.10.2. These steps are read from its code.

1. After each layout, `HtmlContainerInt.ApplyFootnoteNumber` writes the number again, even if it has not changed. That makes a new word with no position and no size.
2. Most pages were recorded before that, with the old word, so they are right.
3. A box that moves off a recorded page makes the engine record that page again at the end (`FragmentEmitter.Finish`). The new word is then recorded at (0, 0) with a width of 0, so the engine draws nothing.

A build of the engine that leaves the number alone when it has not changed showed the number in the smallest case and in 08. That build is not kept in this repository.

To avoid it, force the break before the box that moves, with `break-before: page`.

## What the comparison rests on

- Five of the documents are the ones the tests use. The other five are the trial's ([PdfPinata issue 700](https://github.com/PinataLabs/PdfPinata/issues/700)). Their page headers name Liberation Sans, where the trial's named no font and each renderer chose its own. The running header of 05 and of 10 is set from fixed text, where the trial's took the text of the heading with `content()`. The package prints the same pages either way.
- The browser gets the test fonts as `@font-face` rules with the same bytes. The report lists the fonts in each PDF, and both have the same faces for every document. Each glyph outline in the font files that the two PDFs hold is an outline of the same test font. Edge writes Source Code Pro and the simulated bold of Noto Sans Arabic as Type 3 fonts, which hold no font file to check. Neither font is installed on the machine that ran this, so Edge had them only from the rule.
- We looked at all 26 pages, in both.
- We ran it on Windows with Edge only.
