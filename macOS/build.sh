#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
base="$PWD/dist"
mkdir -p "$base"
stage="$(mktemp -d "$base/mac-build.XXXXXX")"
trap 'rm -rf "$stage"' EXIT
app="$stage/BlackCatFishCursor.app"
bin="$app/Contents/MacOS/BlackCatFishCursor"
res="$app/Contents/Resources"
mkdir -p "$res" "$app/Contents/MacOS" "$stage/BlackCat.iconset"
cp macOS/Info.plist "$app/Contents/"
plutil -lint "$app/Contents/Info.plist"
cp macOS/Art/*.png "$res/"
cp assets/sprites/{hand.png,hand_click.png,dried_fish.png,fish_bone.png,manifest.json} "$res/"
for side in 16 32 128 256 512; do
    sips -z "$side" "$side" macOS/Art/app.png --out "$stage/BlackCat.iconset/icon_${side}x${side}.png" >/dev/null
    if [ "$side" -lt 512 ]; then
        sips -z "$((side*2))" "$((side*2))" macOS/Art/app.png --out "$stage/BlackCat.iconset/icon_${side}x${side}@2x.png" >/dev/null
    fi
done
iconutil -c icns "$stage/BlackCat.iconset" -o "$res/BlackCat.icns"
for arch in arm64 x86_64; do
    xcrun swiftc -swift-version 5 -O -target "$arch-apple-macosx13.0" -sdk "$(xcrun --sdk macosx --show-sdk-path)" macOS/*.swift -o "$stage/$arch"
done
lipo -create "$stage/arm64" "$stage/x86_64" -output "$bin"
chmod +x "$bin"
lipo "$bin" -verify_arch arm64 x86_64
codesign --force --sign - --timestamp=none "$app"
codesign --verify --strict --verbose=2 "$app"
CAT_PROOF="$base/Mac-preview.png" "$bin" --test
if [ "${1:-}" = "--smoke" ]; then
    "$bin" --smoke | tee "$stage/smoke.log"
    grep -q "idle and pause OK" "$stage/smoke.log"
fi
ditto -c -k --sequesterRsrc --keepParent "$app" "$base/BlackCatFishCursor-macOS.zip"
ditto -x -k "$base/BlackCatFishCursor-macOS.zip" "$stage/check"
codesign --verify --strict "$stage/check/BlackCatFishCursor.app"
test -x "$stage/check/BlackCatFishCursor.app/Contents/MacOS/BlackCatFishCursor"
cd "$base"
shasum -a 256 BlackCatFishCursor-macOS.zip | tee SHA256-macOS.txt
