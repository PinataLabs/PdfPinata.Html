# Build and test

PdfPinata is a git submodule at `external/PdfPinata`, and the build compiles it from source. Only a release takes it from a package, as [Release a preview](releasing.md) says.

To use the library from a clone in your own program, reference `src/PdfPinata.Html/PdfPinata.Html.csproj`.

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

To compare the package with a browser, run the command below. It needs Microsoft Edge, Chrome or Chromium, and it is not part of the tests. [The comparison](browser-comparison.md) says what it writes and what it found.

```sh
dotnet run --project src/PdfPinata.Html.BrowserComparison -c Release
```

If you cloned without `--recurse-submodules`, run `git submodule update --init` before you build.

The invoice in the README is `src/Examples/Invoice/Program.cs`. If you change one, change the other, or a test fails.

The layout engine is private to the library. A project here that uses the engine has to reference its packages itself, with `$(PeachEngineVersion)`.

When you change `PeachEngineVersion`, a test says which rows of `THIRD-PARTY-NOTICES.md` are out of date. The package takes the engine's notices from the engine's packages. The PeachImage package has none, so copy `LICENSE` and `THIRD-PARTY-LICENSES.md` from its repository to `notices/PeachImage`, at the commit that its nuspec names.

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
