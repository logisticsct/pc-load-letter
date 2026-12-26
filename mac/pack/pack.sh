#!/bin/bash
# Builds, bundles, seals and zips both Mac versions. Works on Linux and Mac. Usage: pack.sh <work folder> <folder for the zips> <LICENSE> <rcodesign>
set -e
here=$(cd "$(dirname "$0")" && pwd); work=$1; out=$2; license=$3; sign=$4; export AVALONIA_TELEMETRY_OPTOUT=1
mkdir -p "$work"; python3 "$here/icon.py" "$here/../../src/Printer.png" "$work/Printer.icns"
for kind in "osx-arm64 arm64 apple-silicon" "osx-x64 x86_64 intel"; do
  set -- $kind; dir="$work/$3"; app="$dir/PC Load Letter.app"; rm -rf "$dir"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
  dotnet publish "$here/../PCLoadLetterMac.csproj" -r $1 -c Release -o "$app/Contents/MacOS" -v q -nologo
  sed "s/ARCH/$2/" "$here/Info.plist" > "$app/Contents/Info.plist"
  cp "$work/Printer.icns" "$app/Contents/Resources/"
  cp "$here/THIRD-PARTY.txt" "$license" "$app/Contents/Resources/"
  chmod 755 "$app/Contents/MacOS/"*
  "$sign" sign "$app" > "$dir/sign.txt" 2>&1 || { cat "$dir/sign.txt"; exit 1; }
  cp "$here/../README.md" "$here/THIRD-PARTY.txt" "$license" "$dir/"
  zip="$out/PCLoadLetter-1.0.2c-mac-$3.zip"; rm -f "$zip"
  (cd "$dir" && zip -qry "$zip" "PC Load Letter.app" README.md THIRD-PARTY.txt LICENSE)
done
rm -rf "$here/../bin" "$here/../obj"
