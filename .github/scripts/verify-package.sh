#!/usr/bin/env bash
#
# Checks what the release packed: one pre-release PdfPinata.Html with its symbols, built from the
# commit that is checked out, that holds exactly the files below and depends on exactly the packages
# below. A file that is not listed here, such as a font of the tests, fails.
#
# Usage: verify-package.sh <folder that dotnet pack wrote to>

set -euo pipefail
shopt -s nullglob

folder=$(cd "$1" && pwd)
cd "$(dirname "$0")/../.."
status=0
problem() { echo "::error::$1" >&2; status=1; }

packages=("$folder"/*.nupkg)
symbols=("$folder"/*.snupkg)
if [[ ${#packages[@]} -ne 1 || ${#symbols[@]} -ne 1 ]]; then
  problem "Expected one package and its symbols in $folder, and found ${#packages[@]} and ${#symbols[@]}."
  exit 1
fi
version=$(basename "${packages[0]}" .nupkg)
version=${version#PdfPinata.Html.}
[[ "$version" == *-* ]] || problem "$version is not a pre-release version. This commit has a release tag."
[[ "$(basename "${symbols[0]}")" == "PdfPinata.Html.$version.snupkg" ]] || problem "The symbols are $(basename "${symbols[0]}"), and the package is $version."

compare() { # <what> <expected> <found>
  diff --strip-trailing-cr <(LC_ALL=C sort <<<"$2") <(LC_ALL=C sort <<<"$3") >&2 ||
    problem "$1 not as expected. Above, < is missing and > should not be there."
}

files="LICENSE.md
PdfPinata.Html.nuspec
README.md
THIRD-PARTY-NOTICES.md
[Content_Types].xml
_rels/.rels
icon.png
lib/net10.0/PdfPinata.Html.dll
lib/net10.0/PdfPinata.Html.xml
lib/net11.0/PdfPinata.Html.dll
lib/net11.0/PdfPinata.Html.xml
notices/PeachBrackets/FTL.TXT
notices/PeachBrackets/LICENSE
notices/PeachBrackets/THIRD-PARTY-LICENSES.md
notices/PeachDrawing.Core/THIRD-PARTY-LICENSES.md
notices/PeachDrawing.Svg/THIRD-PARTY-LICENSES.md
notices/PeachDrawing.Text.Data/THIRD-PARTY-LICENSES.md
notices/PeachDrawing.Text/FTL.TXT
notices/PeachDrawing.Text/THIRD-PARTY-LICENSES.md
notices/PeachDrawing/THIRD-PARTY-LICENSES.md
notices/PeachImage/LICENSE
notices/PeachImage/THIRD-PARTY-LICENSES.md"
compare "The files of the package are" "$files" "$(unzip -Z1 "${packages[0]}" | grep -v '^package/services/metadata/')"
compare "The symbols are" $'lib/net10.0/PdfPinata.Html.pdb\nlib/net11.0/PdfPinata.Html.pdb' \
  "$(unzip -Z1 "${symbols[0]}" | grep '^lib/')"

property() { dotnet msbuild src/PdfPinata.Html "-getProperty:$1" | tr -d '[:space:]'; }
pdfpinata=$(property PdfPinataVersion)
engine=$(property PeachEngineVersion)
dependencies=
for framework in net10.0 net11.0; do
  dependencies+="$framework PdfPinata [$pdfpinata] Build,Analyzers"$'\n'
  for id in PeachBrackets PeachDrawing PeachDrawing.Core PeachDrawing.Svg PeachDrawing.Text PeachDrawing.Text.Data; do
    dependencies+="$framework $id $engine Compile,Build,Analyzers"$'\n'
  done
done
nuspec=$(unzip -p "${packages[0]}" PdfPinata.Html.nuspec)
compare "The dependencies are" "${dependencies%$'\n'}" \
  "$(awk -F'"' '/<group /{framework=$2} /<dependency /{print framework, $2, $4, $6}' <<<"$nuspec")"

for line in "<version>$version</version>" '<license type="expression">MIT</license>' '<readme>README.md</readme>' '<icon>icon.png</icon>' \
  '<repository type="git" url="https://github.com/PinataLabs/PdfPinata.Html" ' " commit=\"$(git rev-parse HEAD)\" />"; do
  grep -qF "$line" <<<"$nuspec" || problem "The nuspec does not have $line"
done

if unzip -p "${packages[0]}" README.md | grep -q 'not on NuGet yet'; then
  problem "The README says that the preview is not on NuGet yet. Take that paragraph out before you release."
fi

if [[ $status -ne 0 ]]; then
  echo "$nuspec" >&2
  exit 1
fi
echo "PdfPinata.Html $version has the files, the dependencies and the metadata it should have."
