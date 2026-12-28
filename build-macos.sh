#!/bin/bash
set -euo pipefail

project_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$project_dir"

if [[ "$(uname -sm)" != "Darwin arm64" ]]; then
    echo "请在 Apple Silicon Mac 上构建尺素。" >&2
    exit 1
fi

npm --prefix src/frontend ci
npm --prefix src/frontend run build

mkdir -p artifacts
staging_dir="$(mktemp -d "$project_dir/artifacts/.build.XXXXXX")"
trap 'rm -rf "$staging_dir"' EXIT
bundle="$staging_dir/Chisu.app"
resources="$bundle/Contents/Resources"
binaries="$bundle/Contents/MacOS"
mkdir -p "$binaries" "$resources/reader"

plutil -lint src/Chisu.Desktop/Info.plist
cp src/Chisu.Desktop/Info.plist "$bundle/Contents/Info.plist"
cp src/Chisu.Desktop/Chisu.icns "$resources/Chisu.icns"
ditto src/Chisu.Desktop/Samples "$resources/Samples"
ditto src/frontend/dist "$resources/reader"
dotnet publish src/Chisu.Desktop/Chisu.Desktop.csproj \
    -c Release -r osx-arm64 --self-contained true \
    -p:PublishSingleFile=true -p:DebugType=None \
    -o "$binaries"
xcrun clang -Wall -Wextra -fobjc-arc -framework AppKit -framework UniformTypeIdentifiers -dynamiclib \
    src/Chisu.Desktop/MacDocumentEvents.m -o "$binaries/libChisuDocumentEvents.dylib"

while IFS= read -r -d '' library; do
    codesign --force --sign - "$library"
done < <(find "$binaries" -type f -name '*.dylib' -print0)
codesign --force --sign - "$bundle"
codesign --verify --deep --strict "$bundle"

destination="$project_dir/artifacts/Chisu.app"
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
