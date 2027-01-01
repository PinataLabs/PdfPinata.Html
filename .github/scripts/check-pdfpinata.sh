#!/usr/bin/env bash
#
# Checks the PdfPinata package that a release depends on: PdfPinataVersion is set, that version is
# on NuGet, and it was built from the commit external/PdfPinata is pinned to, or from a later one.
#
# Usage: check-pdfpinata.sh [<folder>]
#
#   folder  Where to look for PdfPinata.<version>.nupkg instead of on nuget.org.
#
# A later commit passes because PdfPinata's pre-release workflow publishes the head of a branch, and
# because the release runs its tests with the package itself. Later means that the history of the
# commit holds the pinned one, as GitHub's comparison of the two says. An older commit, or one from
# another line, can lack what the library was written against, so it fails.

set -euo pipefail

fail() { echo "::error::$1 See docs/releasing.md." >&2; exit 1; }

folder=${1:+$(cd "$1" && pwd)}
cd "$(dirname "$0")/../.."
pinned=$(git rev-parse HEAD:external/PdfPinata)
version=$(dotnet msbuild src/PdfPinata.Html -getProperty:PdfPinataVersion | tr -d '[:space:]')

[[ -n "$version" ]] || fail "PdfPinataVersion is not set. Publish a PdfPinata pre-release from a commit that holds $pinned, and set PdfPinataVersion in Directory.Build.props to its version."
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]] || fail "PdfPinataVersion is '$version'. Give one version with no brackets, such as 0.7.1-alpha.14."

if [[ -n "$folder" ]]; then
  nuspec=$(unzip -p "$folder/PdfPinata.$version.nupkg" PdfPinata.nuspec) || fail "$folder has no PdfPinata $version."
else
  answer=$(curl -sS --retry 3 -w '\n%{http_code}' "https://api.nuget.org/v3-flatcontainer/pdfpinata/${version,,}/pdfpinata.nuspec") || fail "nuget.org did not answer."
  nuspec=${answer%$'\n'*}
  code=${answer##*$'\n'}
  case "$code" in
    200) ;;
    404) fail "PdfPinata $version is not on NuGet. Publish it, or set PdfPinataVersion to one that is there. A new package takes some minutes to show." ;;
    *) fail "nuget.org answered $code for PdfPinata $version." ;;
  esac
fi

commit=$(grep -oE '<repository [^>]*' <<<"$nuspec" | grep -oE 'commit="[0-9a-f]{40}"' | cut -d'"' -f2) || fail "PdfPinata $version does not say which commit it was built from."

if [[ "$commit" == "$pinned" ]]; then
  echo "PdfPinata $version was built from $pinned, which the submodule is pinned to."
  exit 0
fi

relation=$(gh api "repos/PinataLabs/PdfPinata/compare/$pinned...$commit" --jq .status) || fail "GitHub cannot compare $commit, which PdfPinata $version was built from, with the pinned $pinned."
[[ "$relation" == ahead ]] || fail "PdfPinata $version was built from $commit, which does not hold the pinned $pinned ($relation). Publish one from a commit that does."
echo "::warning::PdfPinata $version was built from $commit, which is later than the pinned $pinned. This release can go on, because its tests run with the package. CI has not tested that commit in a browser. To have CI test it, move the submodule to that commit."
