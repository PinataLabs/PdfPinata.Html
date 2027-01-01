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
