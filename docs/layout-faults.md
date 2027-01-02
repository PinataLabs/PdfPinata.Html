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
- **`var()` does nothing in an `@page` rule.** A page header with `font-family: var(--brand)` takes the fallback font, and one with `font-size: var(--size)` is 11 points high. Write the value itself.
- **SVG text does not find a font whose name has a comma, or has a word that is not a CSS identifier,** such as `3of9 Barcode`. If an attribute names it, nothing is reported. Use an `@font-face` rule to give the font a plain name.
- **Page headers can take a font of another header's list.** This occurs if their lists all start with the default font of the platform (Segoe UI on Windows), and that font is not there. All then take the font that is next in the first list. Do not start the list with that font.
- **A `conic-gradient()` that starts to fade after 0 has its last colour before that.** In `conic-gradient(red 25%, blue 75%)` the first quarter is blue. Write the 0 too: `conic-gradient(red 0 25%, blue 75%)`. A gradient with a hard edge there, such as `conic-gradient(red 25%, blue 0)`, is right, unless it also has a `from` angle.
- **A repeating linear or radial gradient whose last two stops are at the same place loses the colours before them.** `repeating-linear-gradient(red, blue 20px, red 20px)` is all red. Leave the last stop out, because the next repeat starts with that colour: `repeating-linear-gradient(red, blue 20px)`.
- **A `repeating-radial-gradient()` can repeat at the wrong length outside its radius.** This occurs if its first stop is not at the middle and its radius is too small to show where two repeats start. Give it a larger radius, with its stops as lengths and not percentages. The rings stay the same:

  ```css
  /* The repeat is 16pt, and only the one at 6pt starts inside the radius. */
  background: repeating-radial-gradient(circle 20pt at left, #f00 6pt 14pt, #00f 14pt 22pt);

  /* These start at 6pt, 22pt, 38pt and so on. */
  background: repeating-radial-gradient(circle 100pt at left, #f00 6pt 14pt, #00f 14pt 22pt);
  ```

- **An SVG `radialGradient` with `spreadMethod="repeat"` or `"reflect"` has its rings in the wrong places if `fx` or `fy` is not at the centre.** Write enough rings into one circle, and leave out `spreadMethod`. For two rings, double `r`, move the centre twice as far from the focus, and halve the offsets of the stops. For `"reflect"`, write the second ring backwards:

  ```html
  <!-- The second ring is in the wrong place. -->
  <radialGradient id="a" gradientUnits="userSpaceOnUse" cx="50" cy="25" r="30" fx="30" spreadMethod="repeat">
    <stop offset="0" stop-color="red"/><stop offset="1" stop-color="blue"/>
  </radialGradient>

  <!-- Both rings are right. -->
  <radialGradient id="b" gradientUnits="userSpaceOnUse" cx="70" cy="25" r="60" fx="30">
    <stop offset="0" stop-color="red"/><stop offset=".5" stop-color="blue"/>
    <stop offset=".5" stop-color="red"/><stop offset="1" stop-color="blue"/>
  </radialGradient>
  ```

The package cannot correct these four. The engine writes the repeats out before the package gets the gradient, and it gives the same list for gradients that a browser draws differently.

## Faults and gaps of the package

Where one has an issue, it says more.

- A `text-shadow` with no blur is written as text, so the words under it can be copied twice. Give the shadow a blur, such as `2pt`, to avoid it.
- The `text-shadow` of a colour glyph, such as an emoji, has the colours of the glyph and not the colour of the shadow.
- With `background-clip: text`, the background fills the whole box if a word of the text has no outline, as the emoji of Noto Color Emoji have none. To avoid it, put the emoji outside that element.
- An emoji made of several joined ones, such as a family, can copy with its parts in another order. Chrome's PDF viewer has the order right.
- On Linux, and probably on macOS, Chrome's PDF viewer (PDFium) leaves an emoji out of the text that you copy or search if the font draws several characters as one glyph, as it does for a skin tone. The emoji is written in the PDF as the standard says, and other readers, and Chrome on Windows, find it.
- With a wide `letter-spacing`, a word can copy with spaces in it if one of its letters is drawn as several glyphs or has a mark after it. This is so for most Arabic and Devanagari words, and for Hebrew with vowel points. In Chrome, a word of two letters that the font sets closer together, such as We, can copy with a space too, and so can a word with an invisible character, such as a left-to-right mark. Other text is copied as it was written. A mark that is a character of its own also stands away from its letter, by the space.
- In right-to-left text, Chrome's PDF viewer copies an emoji, and any other character outside the basic multilingual plane, as two broken characters.
- The limits do not stop all that hostile HTML can do ([issue 19](https://github.com/PinataLabs/PdfPinata.Html/issues/19)). See [Limits](guide.md#limits).
