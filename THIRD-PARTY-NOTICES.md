# Third-party notices

The `PdfPinata.Html` package holds the code of this repository, under the [MIT licence](https://github.com/PinataLabs/PdfPinata.Html/blob/main/LICENSE.md), and these notices. It holds no code and no data of the packages below. NuGet installs them beside it, and your program ships with them.

If you give your program to others, its documentation has to say these two things:

> Portions of this software are copyright © 1996-2026 The FreeType Project (https://freetype.org). All rights reserved. This software is based in part on the work of the FreeType Team.

> This software is based in part on the work of the Independent JPEG Group.

The first is for the code that PeachDrawing.Text takes from FreeType, and the second for PeachImage. Most of the other licences ask you to pass on their notices, so give this file and the `notices` folder of this package with your program, and the notices files that [the other packages hold](https://github.com/PinataLabs/PdfPinata.Html/blob/main/THIRD-PARTY-NOTICES.md#where-the-notices-are).

| Package | Version | Licence | What it is for |
| --- | --- | --- | --- |
| PeachBrackets | 0.10.2 | BSD-3-Clause | Parses HTML and CSS, and lays the pages out |
| PeachDrawing | 0.10.2 | BSD-3-Clause | Draws the effects that are pictures in the PDF |
| PeachDrawing.Core | 0.10.2 | BSD-3-Clause | The canvas that the engine draws on |
| PeachDrawing.Svg | 0.10.2 | BSD-3-Clause | Writes SVG |
| PeachDrawing.Text | 0.10.2 | BSD-3-Clause | Reads fonts and shapes text |
| PeachDrawing.Text.Data | 0.10.2 | BSD-3-Clause | Unicode tables, word lists and hyphenation patterns |
| PeachImage | 0.8.1 | MIT | Reads images |
| MimeKit.Core | 5.0.0 | MIT | Used by PeachBrackets |
| System.IO.Hashing | 11.0.0 | MIT | Used by PeachImage |
| PdfPinata | the one this package depends on | MIT | Writes the PDF |
| PinataLabs.Typography | 1.0.0 | Apache-2.0 | Used by PdfPinata |
| PinataLabs.Typography.Unicode | 1.0.0 | Apache-2.0 AND BSD-3-Clause | Used by PdfPinata |
| SharpZipLib | 1.4.2 | MIT | Used by PdfPinata |

## Where the notices are

The code and the data that these packages take from others have licences of their own. The `notices` folder of the `PdfPinata.Html` package has a folder for each package of the engine:

- `PeachBrackets` also has the BSD licence that the six PeachBrackets and PeachDrawing packages share. Its notices name HtmlRenderer, ExCSS, FreeType and the entity names of the W3C.
- `PeachDrawing` names the noise function of the W3C.
- `PeachDrawing.Core` names the barcode code of FreePDF, which continues PDFsharp.
- `PeachDrawing.Svg` has no code of others, and its notice says so.
- `PeachDrawing.Text` names PDFsharp, FreeType, HarfBuzz and fontTools. `FTL.TXT`, here and in `PeachBrackets`, is the FreeType licence.
- `PeachDrawing.Text.Data` has the Unicode licence, the licences of the Lao and Burmese word lists, and the licences of the hyphenation patterns of 73 languages. Those are MIT, the LaTeX Project Public License, BSD-style, or free to copy. None is GPL or LGPL.
- `PeachImage` has the MIT licence of PeachImage, and its notices for libjpeg-turbo, libaom, Unicolour, libjxl, OpenJPEG and libwebp. The PeachImage package does not hold them. They are from [its repository](https://github.com/jhaygood86/PeachImage/tree/916addfbdc47cd900721f81d7ecbf578d9f4c60a), at the commit of version 0.8.1.

PdfPinata, PinataLabs.Typography, PinataLabs.Typography.Unicode and System.IO.Hashing have a notices file in their own packages. The two PinataLabs.Typography packages do not hold the text of [the Apache licence](https://www.apache.org/licenses/LICENSE-2.0.txt), which asks you to give a copy of it with your program. MimeKit.Core, SharpZipLib and System.IO.Hashing have the MIT licence below, with these copyright lines:

- MimeKit.Core: Copyright (C) 2012-2026 .NET Foundation and Contributors
- SharpZipLib: Copyright © 2000-2018 SharpZipLib Contributors
- System.IO.Hashing: Copyright (c) .NET Foundation and Contributors

```
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```
