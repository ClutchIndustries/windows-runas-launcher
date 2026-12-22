#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"

if [[ $# -lt 1 || ! $1 =~ ^v(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,4})$ ]] ||
   (( BASH_REMATCH[1] > 255 || BASH_REMATCH[2] > 255 || BASH_REMATCH[3] > 65534 )); then
    echo "Expected vN.N.N with no leading zeros and a valid Windows Installer version."
    exit 1
fi

version=${1#v}
stage=${2-all}
if [[ $# -gt 2 || ! $stage =~ ^(all|publish|package)$ ]]; then
    echo "Usage: bash build.sh vN.N.N [publish|package]" >&2
    exit 1
fi

# CI signs the published executable before packaging. Rebuilding would replace it.
if [[ $stage != package ]]; then
    dotnet publish src/WindowsRunAsLauncher.csproj -c Release --self-contained true -o publish \
        -p:Version="$version" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
        -p:EnableCompressionInSingleFile=true
fi
if [[ $stage != publish ]]; then
    wixl ${WIXL_EXTDIR:+--extdir "$WIXL_EXTDIR"} --ext ui -a x64 -D Version="$version" \
        -o "publish/WindowsRunAsLauncher-$1-win-x64.msi" src-installer/Launcher.wxs
fi
