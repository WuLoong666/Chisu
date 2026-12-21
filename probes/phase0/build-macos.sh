#!/bin/bash
set -euo pipefail

probe_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$probe_dir"

if [[ "$(uname -sm)" != "Darwin arm64" ]]; then
    echo "请在 Apple Silicon Mac 原生终端上构建此样机。" >&2
    exit 1
fi

if [[ -f frontend/package-lock.json ]]; then
    npm --prefix frontend ci
else
    npm --prefix frontend install
fi
npm --prefix frontend run build

mkdir -p artifacts
staging_dir="$(mktemp -d "$probe_dir/artifacts/.build.XXXXXX")"
trap 'rm -rf "$staging_dir"' EXIT
bundle="$staging_dir/Chisu Phase 0.app"

mkdir -p "$bundle/Contents/MacOS" "$bundle/Contents/Resources/reader"
plutil -lint Info.plist
cp Info.plist "$bundle/Contents/Info.plist"
cp host/Sample.md "$bundle/Contents/Resources/Sample.md"
ditto frontend/dist "$bundle/Contents/Resources/reader"
dotnet publish host/Chisu.Phase0.csproj \
    -c Release -r osx-arm64 --self-contained true \
    -p:PublishSingleFile=true -p:DebugType=None \
    -o "$bundle/Contents/MacOS"

while IFS= read -r -d '' library; do
    codesign --force --sign - "$library"
done < <(find "$bundle/Contents/MacOS" -type f -name '*.dylib' -print0)
codesign --force --sign - "$bundle"
codesign --verify --deep --strict "$bundle"

destination="$probe_dir/artifacts/Chisu Phase 0.app"
if [[ -d "$destination" ]]; then
    mv "$destination" "$staging_dir/previous.app"
fi
if ! mv "$bundle" "$destination"; then
    if [[ -d "$staging_dir/previous.app" ]]; then
        mv "$staging_dir/previous.app" "$destination"
    fi
    exit 1
fi
echo "$destination"
