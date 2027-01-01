# Known faults

What comes out wrong today, and how to avoid it. [The README](../README.md) lists the features that are missing.

## Faults of the layout engine

These faults are in PeachBrackets 0.10.2. [The comparison with a browser](browser-comparison.md) lists more of them, with small examples.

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
- **An image whose style sets `background` can be drawn up to one point away from its box.** `background-image` and the other background properties can do this too, but not `background-color`. Set only `background-color`, or put the background on a box around the image.
- **`border-radius` on an `<img>` does nothing.** Put the image in a box with the radius and `overflow: hidden`.
- **`padding: 0` does not remove the indent of a list.** Set `margin: 0` too.
- **SVG text does not take the font of the HTML around it.** It takes the fallback font, and nothing is reported, because the SVG names no font. Name a font for it: `svg { font-family: 'My Font' }`.
- **`var()` does nothing in an `@page` rule.** A page header with `font-family: var(--brand)` takes the fallback font. Write the value itself.
- **SVG text does not find a font whose name has a comma, or has a word that is not a CSS identifier,** such as `3of9 Barcode`. If an attribute names it, nothing is reported. Use an `@font-face` rule to give the font a plain name.
- **Page headers can take a font of another header's list.** This occurs if their lists all start with the default font of the platform (Segoe UI on Windows), and that font is not there. All then take the font that is next in the first list. Do not start the list with that font.

## Faults and gaps of the package

Each has an issue, which says more.

- Text that you copy or extract follows the order in which the page is painted. So a table or a list can come before the text around it ([issue 10](https://github.com/PinataLabs/PdfPinata.Html/issues/10)).
- A repeating radial gradient whose last stop is inside its radius repeats at the wrong length ([issue 17](https://github.com/PinataLabs/PdfPinata.Html/issues/17)).
- The glyphs of a colour font are not drawn, and nothing says so ([issue 22](https://github.com/PinataLabs/PdfPinata.Html/issues/22)).
- A small background image that repeats over a page can pass `TotalImagePixelLimit`, and the call fails. Each tile counts as at least 256 pixels. Use `background-color` for a plain colour, or a larger image ([issue 24](https://github.com/PinataLabs/PdfPinata.Html/issues/24)).
- A frame whose address is an image that your loader gives shows the bytes of the image as text. Use `<img>` ([issue 25](https://github.com/PinataLabs/PdfPinata.Html/issues/25)).
- An SVG image loads the images that it names, through your loader. A browser does not load them ([issue 26](https://github.com/PinataLabs/PdfPinata.Html/issues/26)).
- The limits do not stop all that hostile HTML can do ([issue 19](https://github.com/PinataLabs/PdfPinata.Html/issues/19)). See [Limits](guide.md#limits).
