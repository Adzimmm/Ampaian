#!/bin/sh
# Builds Ampaian for Windows from macOS/Linux:
#   dist/Ampaian-Setup-<ver>.exe   installer (recommended)
#   dist/Ampaian-<ver>-portable.exe single file, no install
# Needs: .NET 10 SDK, Node.js, NSIS (brew install makensis).
set -e
cd "$(dirname "$0")"
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Ampaian.csproj)
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export LC_ALL=en_US.UTF-8 LANG=en_US.UTF-8   # makensis crashes under the C locale

[ -d build/node_modules ] || (cd build && npm install --silent)
rm -rf build/out dist
mkdir -p dist

echo "==> App ($VERSION)"
dotnet publish -c Release -o build/out/app -nologo -v q

echo "==> Portable exe"
dotnet publish -c Release -p:Portable=true -o build/out/portable -nologo -v q
cp build/out/portable/Ampaian.exe "dist/Ampaian-$VERSION-portable.exe"

echo "==> Installer"
(cd installer && makensis -V2 -DVERSION="$VERSION" Ampaian.nsi)

ls -lh dist
