# Comparison with a browser

Ten documents, printed by Microsoft Edge and by this package from the same HTML and the same font files, and compared page by page. PeachPDF has the same layout engine as this package, PeachBrackets, so a comparison with PeachPDF cannot show a layout fault. This one can.

## Run it again

```sh
dotnet run --project src/PdfPinata.Html.BrowserComparison -c Release
```

It takes about 20 seconds, and up to four browsers run at once. It writes to `artifacts/browser-comparison`, which git ignores:

- `report.md` has the tables, the fonts of each PDF, and the words that only one of the two pages has.
- `<document>-<page>.png` shows the page four times: the browser, the package, PeachPDF, and the pixels that differ between the first two, in red.
- `<document>-browser.pdf`, `-package.pdf` and `-peachpdf.pdf` are the files.

It looks for Edge, Chrome or Chromium. To use another one, add `-- --browser <path>`. To compare your own HTML, add `-- <file.html>`. The HTML needs a `<head>`, and can name only the test fonts and fonts of its own. The browser runs without a window, in a temporary profile.

The command reports, and fails only when it cannot do the work, for example when there is no browser. It is not one of the tests. CI builds it and does not run it.

## Result

Edge 159.0.4402.78 and engine 0.10.2, on 1 January 2027. All ten documents have as many pages in both.

"Differs" is the share of the pixels of a page that differ visibly, by more than 32 of 255, in PDFium at 108 dpi.

| Document | Pages | Differs, each page | Differences, by number below |
|---|---|---|---|
| 01 invoice | 1 | 3.93% | 14, 15, 16 |
| 02 invoice, 140 rows | 5 | 10.79%, 11.65%, 11.86%, 11.99%, 6.39% | 14, 15 |
| 03 invoice, Arabic | 1 | 2.34% | 10, 14, 15, 19 |
| 04 credit note | 1 | 2.89% | 9, 14, 15 |
| 05 bank statement | 3 | 6.25%, 6.61%, 4.79% | 11, 14, 15 |
| 06 investment statement | 1 | 0.77% | 14, 15 |
| 07 quarterly report | 3 | 0.14%, 19.88%, 11.95% | 6, 13, 15 |
| 08 sustainability report | 2 | 12.19%, 4.74% | 1, 2, 3, 5, 12, 15, 17 |
| 09 budget, landscape | 3 | 16.52%, 17.29%, 3.84% | 4, 14, 15 |
| 10 audit report | 6 | 1.19%, 7.30%, 7.40%, 7.35%, 7.36%, 7.40% | 7, 8, 11, 14, 15, 18 |

The percentages are high because a letter that moves by less than one point differs in most of its pixels. So they do not measure quality. Use them to see what changes from one run to the next, and use the images to see what is wrong.

## The differences

The names in code style are small documents in [`src/PdfPinata.Html.BrowserComparison/Cases`](../src/PdfPinata.Html.BrowserComparison/Cases). The command prints them too. PeachPDF shows each fault of the engine in the same way.

### Faults of the engine

We have not reported these to PeachPDF yet. Each small document is ready to go with a report.

1. **A tall box with `vertical-align: middle` covers the line above it.** In 08 the pie covers its heading. The line gets the right height, but its content is placed too high in it. `vertical-align-middle` is the smallest case. `top` and a length such as `-27pt` are placed correctly. The cause in the engine is not known. *To avoid it, use a flex row:* `vertical-align-middle-avoided`.
2. **The number of a footnote is missing from the text.** In 08. See [the explanation](#the-missing-footnote-number). `footnote-number-missing`. *To avoid it, force the page break:* `footnote-number-missing-avoided`.
3. **The number of a footnote is not raised.** It is as large as the text, and on the same line: "did1". The engine's style asks for the superscript figures of the font (`font-variant-position: super`). Liberation Sans has them for 4 to 9 under that feature, and not for 1, 2 and 3. So the number 4 is raised, and 14 is raised only in part. CSS says to make all the figures of a run from the ordinary ones when one is missing. The engine asks only whether the font has the feature at all (`DerivedStyle.ActualFontVariantPosition`). Edge draws the same plain 1 for `font-variant-position: super`, so the two share this fault. `vertical-align: super` on `::footnote-call` does not raise the number. `footnote-number-not-raised`. *To avoid it:* `::footnote-call { font-variant-position: normal; font-size: 65%; position: relative; top: -4pt }`.
4. **A table that goes on to another page loses its vertical lines.** In 09, on every page but the last. It needs `border-collapse: collapse` and a `<thead>`. A second line can also appear at the foot of the page. That is in the small document and not in the ten. `table-vertical-borders`. *To avoid it, use `border-collapse: separate` and give each cell only a right and a bottom border:* `table-vertical-borders-avoided`.
5. **`border-radius` on an `<img>` does nothing.** The picture in 08 has square corners. `image-border-radius`. *To avoid it, put the image in a box with the radius and `overflow: hidden`.* The same small document shows this.
6. **Columns are not balanced.** In 07 the columns end about 113 points apart, and in the browser they end level. So the chart moves down and the next heading moves to the next page. In `column-balance`, three paragraphs of six lines become 12 and 6 lines, and 9 and 9 in the browser. Lines with no paragraphs are balanced correctly. The cause is not known. No way to avoid it is known.
7. **`padding: 0` does not remove the indent of a list.** The contents list of 10 starts 30 points too far right. The engine's default style indents a list with `margin-left`, where the HTML standard uses `padding-inline-start`. `list-padding`. *To avoid it, set `margin: 0` as well.*
8. **The number of a list item that holds another list is too high.** It is about 1.5 points above its text, in 10. The circle of a nested list is also larger and closer to the text. CSS leaves the size and the distance of a marker open, so that part is not a fault. `list-markers`. The cause is not known.
9. **A shadow is cut off at the left margin of the page and not at the right one.** In 04. Edge cuts it at both. `shadow-at-page-edge`. *To avoid it, keep a box with a shadow away from the edge of the content.*

Three more faults showed in the small documents, and not in the ten:

- **The centre of a radial gradient is ignored if it is a length or 0.** `circle at 0 0` and `circle at 20pt 10pt` are drawn from the centre of the box, and `at left 10pt top 10pt` loses its two lengths. The engine reads only keywords and percentages there, and it takes `0%` for a length too. `radial-gradient-position`. *To avoid it, use `left top`, or percentages other than `0%`.*
- **A mask does not hide a child that has an opacity or a filter of its own.** `mask-opacity`.
- **An inline block with no visible text is cut in two by the end of a page.** The browser moves it whole to the next page. `empty-box-cut`. *To avoid it, put `break-inside: avoid` on the paragraph around it.*

### The engine measures, and the package follows

10. **Simulated bold is wider.** Noto Sans Arabic has no bold here, so the heading of 03 is simulated in both. The engine keeps 2% of the font size more for each character (the trial found this), and the package fills that space. The heading is 5% wider than in Edge.

### Features the browser lacks

11. **Page headers from `string()` and page numbers from `target-counter()`.** The account name at the top of 05, the chapter name at the top of 10, and the page numbers in the contents list of 10. Edge leaves them out. It does draw page headers and footers from fixed text and `counter()`, and those agree.
12. **Footnotes.** Edge ignores `float: footnote` and prints the note in the line.
13. **Hyphens.** Edge does not hyphenate the English text of 07 with `hyphens: auto`, and the engine does. The likely reason is that the new browser profile has no dictionary, because Edge downloads them. We have not checked this.

### Neither is wrong

14. **Edge rounds a border to a whole CSS pixel.** A 0.5pt line becomes 0.75pt, and the 2pt border of the stamp in 04 becomes 1.5pt. So a table row with such a line is 29.39 pixels high in Edge and 29.07 in the package. Edge fits 31 rows on a page of 02, and the package fits 32.
15. **Edge places text and boxes on whole pixels.** Most letters are up to one point away from ours for this reason. A box can move as far.
16. **The default colour of a link** is `#0000ee` in Edge and `#0055bb` in the engine. Set `a { color: … }` to choose.
17. **One line of 08 breaks one word earlier.** The line with the next word needs 280.39 points. The CSS leaves 279.89 beside the picture, so the package is right to break. Edge draws the picture further right, and the word fits.
18. **Dots of a thin line.** Edge draws a dotted line of less than two pixels as squares one pixel apart. The engine draws round dots of the width the CSS gives.

### Ours

19. **Arabic text does not read back.** The page looks right, and the words that come out of the PDF are broken, in 03. PdfPinata can give a glyph only one meaning in a file, and Noto Sans Arabic uses one glyph for the dots of many letters. That is [PdfPinata issue 685](https://github.com/PinataLabs/PdfPinata/issues/685). It is too large to put right here.

No other difference was traced to the package.

### Where the package agrees with Edge and PeachPDF does not

- The last wedge of a conic gradient, which PeachPDF leaves out. `conic-gradient` and 08.
- Gradient stops before 0% and after 100%, which PeachPDF moves to the ends. `gradient-stops`.
- The dots of a 3pt border reach the end of the line. `dotted-border`.

## The missing footnote number

The footnote of 08 is there, with its number 1. The sentence it belongs to shows a gap and no number. The quotation, the italics and the styles around it have no part in this. Taking the document apart one rule and one block at a time leaves one thing that matters: the large picture that does not fit on the first page.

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

The cause is in PeachBrackets 0.10.2. I followed it in its source.

1. After each layout, `HtmlContainerInt.ApplyFootnoteNumber` writes the number again, even if it has not changed. That makes a new word with no position and no size.
2. Most pages were recorded before that, with the old word, so they are right.
3. A box that moves off a recorded page makes the engine record that page again at the end (`FragmentEmitter.Finish`). The new word is then recorded at (0, 0) with a width of 0, so nothing is drawn.

With a build of the engine that leaves the number alone when it has not changed, the number appears in the smallest case and in 08.

To avoid it, force the break before the box that moves, with `break-before: page`.

## What the comparison rests on

- Five of the documents are the ones the tests use. The other five are the trial's ([PdfPinata issue 700](https://github.com/PinataLabs/PdfPinata/issues/700)). Their page headers name Liberation Sans, where the trial's named no font and each renderer chose its own.
- The browser gets the test fonts as `@font-face` rules with the same bytes. The report lists the fonts in each PDF, and both have the same faces for every document.
- All 26 pages were looked at, in both.
- It was run on Windows with Edge only.
