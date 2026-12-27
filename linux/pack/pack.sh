#!/bin/bash
# Builds and packs the Linux version. Usage: pack.sh <work folder> <folder for the tar.gz> <LICENSE>
set -e
here=$(cd "$(dirname "$0")" && pwd); work=$1; out=$2; license=$3; export AVALONIA_TELEMETRY_OPTOUT=1
dir="$work/PCLoadLetter"; mkdir -p "$work"; rm -rf "${dir:?}"
dotnet publish "$here/../PCLoadLetterLinux.csproj" -r linux-x64 -c Release -o "$dir" -v q -nologo
cp "$here/../README.md" "$here/THIRD-PARTY.txt" "$license" "$dir/"
chmod 644 "$dir"/*; chmod 755 "$dir" "$dir/PCLoadLetter"
tar -C "$work" --owner=0 --group=0 -czf "$out/PCLoadLetter-1.0.2c-linux-x64.tar.gz" PCLoadLetter
rm -rf "$here/../bin" "$here/../obj"
