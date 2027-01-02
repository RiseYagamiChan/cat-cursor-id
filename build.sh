#!/bin/zsh
# Builds "Meow Cursor.app", zips it for download, and installs it in ~/Applications (skip with --no-install).
set -euo pipefail
cd "$(dirname "$0")"
APP="build/Meow Cursor.app"
rm -rf build
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources" build/Meow.iconset
# One app for Apple Silicon and Intel, macOS 14 and later.
pids=()
for arch in arm64 x86_64; do
  swiftc -O -wmo -target $arch-apple-macos14.0 -o build/MeowCursor-$arch Sources/*.swift & pids+=($!)
done
for p in $pids; do wait $p; done
lipo -create build/MeowCursor-arm64 build/MeowCursor-x86_64 -output "$APP/Contents/MacOS/MeowCursor"

for s in 16 32 128 256 512; do
  "$APP/Contents/MacOS/MeowCursor" --icon $s build/Meow.iconset/icon_${s}x${s}.png &
  "$APP/Contents/MacOS/MeowCursor" --icon $((s*2)) build/Meow.iconset/icon_${s}x${s}@2x.png &
done
wait
iconutil -c icns -o "$APP/Contents/Resources/Meow.icns" build/Meow.iconset

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>Meow Cursor</string>
    <key>CFBundleDisplayName</key><string>Meow Cursor</string>
    <key>CFBundleIdentifier</key><string>local.catcursor</string>
    <key>CFBundleExecutable</key><string>MeowCursor</string>
    <key>CFBundleIconFile</key><string>Meow</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>1.7.6</string>
    <key>CFBundleVersion</key><string>7</string>
    <key>LSMinimumSystemVersion</key><string>14.0</string>
    <key>CFBundleDevelopmentRegion</key><string>en</string>
    <key>CFBundleLocalizations</key><array>$(for f in Languages/*.json; do echo -n "<string>$(basename $f .json)</string>"; done)</array>
    <key>LSUIElement</key><true/>
    <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST
cp -R Sounds Languages "$APP/Contents/Resources/"; rm -f "$APP"/Contents/Resources/Languages/*.{py,md}(N)
codesign --force --deep --sign - -r='designated => identifier "local.catcursor"' "$APP"
ditto -c -k --keepParent "$APP" build/Meow-Cursor.zip
[[ "${1:-}" == "--no-install" ]] && { echo "Built: build/Meow-Cursor.zip"; exit 0; }
mkdir -p ~/Applications
pkill -x MeowCursor 2>/dev/null || true
rm -rf ~/Applications/"Meow Cursor.app"
cp -R "$APP" ~/Applications/
echo "Installed: ~/Applications/Meow Cursor.app"
