# Release a preview

The [Pre-release workflow](../.github/workflows/release-prerelease.yml) builds, tests, packs, checks and publishes `PdfPinata.Html`. You start it by hand. It publishes pre-releases only, and there is no workflow for a stable version yet.

## Where PdfPinata comes from

Development and CI build PdfPinata from the submodule. A package cannot depend on a submodule, so a release uses a PdfPinata package. `PdfPinataVersion` in `Directory.Build.props` names it, and nothing else does. The released package depends on exactly that version.

The workflow first runs `.github/scripts/check-pdfpinata.sh`, which stops the release in one of these cases:

- `PdfPinataVersion` is not set.
- That version is not on NuGet.
- That version was built from a commit that does not hold the commit the submodule is pinned to. The package says which commit it was built from.

A package from a later commit than the pinned one passes, with a warning. PdfPinata's own workflow publishes the newest commit of a branch, which is often later. The history of a later commit holds the pinned one, and the release builds with the package, runs the tests of the solution with it, and publishes a native program with it. It does not test the package in a browser. CI does that, with the submodule only. So it is better to move the submodule to the same commit first.

## Once

1. In [the settings of this repository](https://github.com/PinataLabs/PdfPinata.Html/settings/environments), add an environment named `nuget`. Under **Deployment branches and tags**, choose **Selected branches and tags** and add `main`. Without this rule, a branch can change the workflow and publish.
2. Sign in to nuget.org, select your user name, and select **Trusted Publishing**.
3. Add a policy with these values:

   | Field | Value |
   | --- | --- |
   | Policy owner | The account that owns the PdfPinata packages, `jafin` |
   | Repository Owner | `PinataLabs` |
   | Repository | `PdfPinata.Html` |
   | Workflow File | `release-prerelease.yml` |
   | Environment | `nuget` |

   If the form asks for scopes, allow new packages and new versions, for `PdfPinata.Html`. The policy of the PdfPinata repository does not cover this one.

## When there is no PdfPinata package that fits

Do this before the first release, and each time the submodule has moved to a commit that the package does not hold.

1. Make sure that PdfPinata's `main` holds the pinned commit. This command prints `yes` if it does:

   ```sh
   git -C external/PdfPinata fetch origin main
   git -C external/PdfPinata merge-base --is-ancestor "$(git rev-parse HEAD:external/PdfPinata)" FETCH_HEAD && echo yes
   ```

2. In the PdfPinata repository, run [its Pre-release workflow](https://github.com/PinataLabs/PdfPinata/actions/workflows/release-prerelease.yml) on `main`. **It publishes unless you select the dry run.** It publishes all the PdfPinata packages, with one version.
3. Read the version in the step **Show package versions**. It looks like `0.7.1-alpha.16`.
4. In this repository, set `PdfPinataVersion` in `Directory.Build.props` to that version. Before the first release, also take the paragraph that says the preview is not on NuGet yet out of the README, because the package holds the README. `verify-package.sh` stops the release if it is there. Merge the change to `main`.

## Each time

1. Run the [Pre-release workflow](https://github.com/PinataLabs/PdfPinata.Html/actions/workflows/release-prerelease.yml) on `main`. A dry run is the default.
2. If you want to see the package, download `prerelease-package` from the run.
3. Run the workflow on `main` again, and clear the box for the dry run. It repeats each check and then publishes.
4. When nuget.org shows the version, install it in an empty project with `dotnet add package PdfPinata.Html --prerelease`.

The version counts the commits, as in `0.1.0-alpha.12`. So a second run on the same commit has the same version, and publishes nothing new. NuGet never takes a version twice, and a published version can be hidden but not deleted.

## Try it on your machine

In Git Bash or on Linux, with Ghostscript and the GitHub CLI, commit your work and run:

```sh
export UsePdfPinataPackage=true MinVerDefaultPreReleaseIdentifiers=alpha
bash .github/scripts/check-pdfpinata.sh
dotnet build src/PdfPinata.Html.slnx -c Release
dotnet test --solution src/PdfPinata.Html.slnx -c Release --no-build
dotnet pack src/PdfPinata.Html -c Release --no-build -o artifacts/package
bash .github/scripts/verify-package.sh artifacts/package
bash .github/scripts/try-package.sh artifacts/package
```

`artifacts/package` has to be empty before you pack. To use a PdfPinata package that is not on NuGet, put it in a folder. Give that folder to `check-pdfpinata.sh`, and as the second argument to `try-package.sh`, and set `RestoreAdditionalProjectSources` to its full path. Set `NUGET_PACKAGES` to an empty folder too, or your own package cache keeps the unpublished version.
