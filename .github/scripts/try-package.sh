#!/usr/bin/env bash
#
# Uses the packed PdfPinata.Html as a stranger would: a new console program, outside this repository
# and with an empty package cache, installs it, runs the invoice of the README on each framework, and
# has Ghostscript read the PDF. Then it checks that the program cannot compile against the engine.
#
# Usage: try-package.sh <folder with the package> [<folder with a PdfPinata package>]
#
#   The second folder gives a PdfPinata that is not on nuget.org. Every other package is from there.
#
# The program stays in a temporary folder, which the script names, so that you can look at it.

set -euo pipefail

fail() { echo "::error::$1" >&2; exit 1; }

root=$(cd "$(dirname "$0")/../.." && pwd)
work=$(mktemp -d)
echo "The program is in $work."

mkdir "$work/feed" "$work/fonts"
cp "$1"/PdfPinata.Html.*.nupkg "$work/feed"
own='<package pattern="PdfPinata.Html" />'
if [[ $# -gt 1 ]]; then
  cp "$2"/PdfPinata.[0-9]*.nupkg "$work/feed"
  own+='<package pattern="PdfPinata" />'
fi
version=$(basename "$work"/feed/PdfPinata.Html.*.nupkg .nupkg)
version=${version#PdfPinata.Html.}
cp "$root/src/Examples/Invoice/Program.cs" "$work"
cp "$root"/external/PdfPinata/src/PdfPinata.Test/Assets/Fonts/LiberationSans-{Regular,Bold}.ttf "$work/fonts"

cd "$work"
export NUGET_PACKAGES="$work/packages"
cat > nuget.config <<XML
<configuration>
  <packageSources>
    <clear />
    <add key="feed" value="feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <fallbackPackageFolders><clear /></fallbackPackageFolders>
  <packageSourceMapping>
    <clear />
    <packageSource key="feed">$own</packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
XML
cat > Consumer.csproj <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFrameworks>net10.0;net11.0</TargetFrameworks>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="PdfPinata.Html" Version="[$version]" />
  </ItemGroup>
</Project>
XML

dotnet build --nologo -v quiet
ghostscript=$(command -v gs || command -v gswin64c) || fail "Ghostscript is not on the PATH."
for framework in net10.0 net11.0; do
  dotnet "bin/Debug/$framework/Consumer.dll"
  mv invoice.pdf "invoice-$framework.pdf"
  text=$("$ghostscript" -q -dNOPAUSE -dBATCH -dSAFER -sDEVICE=txtwrite -sOutputFile=- "invoice-$framework.pdf")
  for words in "Invoice INV-1001" "Nuts & bolts" "2,894.98" "4,400.69" "Page 1 of 1"; do
    grep -qF "$words" <<<"$text" || fail "On $framework, Ghostscript does not find '$words' in the invoice: $text"
  done
  echo "$framework: Ghostscript reads the invoice back from a PDF of $(wc -c < "invoice-$framework.pdf") bytes."
done

namespaces=(PeachBrackets PeachDrawing PeachImage MimeKit)
printf 'using %s;\n' "${namespaces[@]}" > Engine.cs
if output=$(dotnet build --no-restore --nologo 2>&1); then
  fail "A program that uses the package can compile against the engine."
fi
for name in "${namespaces[@]}"; do
  grep -q "error CS0246: .*'$name'" <<<"$output" || fail "The build did not say that $name cannot be found: $output"
done
echo "The program cannot compile against ${namespaces[*]}."
