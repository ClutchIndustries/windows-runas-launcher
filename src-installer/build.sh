#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

if [[ $# != 1 || ! $1 =~ ^v(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,4})$ ]] ||
   (( BASH_REMATCH[1] > 255 || BASH_REMATCH[2] > 255 || BASH_REMATCH[3] > 65534 )); then
    echo "Expected vN.N.N with no leading zeros and a valid Windows Installer version."
    exit 1
fi

version=${1#v}
dotnet publish src/WindowsRunAsLauncher.csproj -c Release --self-contained true -o publish \
    -p:Version="$version" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
    -p:EnableCompressionInSingleFile=true
wixl ${WIXL_EXTDIR:+--extdir "$WIXL_EXTDIR"} --ext ui -a x64 -D Version="$version" \
    -o "publish/WindowsRunAsLauncher-$1-win-x64.msi" src-installer/Launcher.wxs
