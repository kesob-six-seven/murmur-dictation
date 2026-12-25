#!/bin/bash
# Builds a universal, ad-hoc signed Murmur.app and zips it. Run on a Mac.
set -euo pipefail
cd "$(dirname "$0")"
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' ../app/Murmur.csproj)
swift build -c release --arch arm64 --arch x86_64
BIN=$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)
APP=dist/Murmur.app
rm -rf dist && mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources" dist/icon.iconset
cp "$BIN/Murmur" "$APP/Contents/MacOS/"
sips -s format png ../app/Murmur.ico --out dist/icon.png >/dev/null
for s in 16 32 128 256 512; do
  sips -z $s $s dist/icon.png --out dist/icon.iconset/icon_${s}x${s}.png >/dev/null
  sips -z $((s*2)) $((s*2)) dist/icon.png --out dist/icon.iconset/icon_${s}x${s}@2x.png >/dev/null
done
iconutil -c icns dist/icon.iconset -o "$APP/Contents/Resources/Murmur.icns"
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleExecutable</key><string>Murmur</string>
  <key>CFBundleIdentifier</key><string>com.kesob.murmur</string>
  <key>CFBundleName</key><string>Murmur</string>
  <key>CFBundleIconFile</key><string>Murmur</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$VERSION</string>
  <key>CFBundleVersion</key><string>$VERSION</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSMicrophoneUsageDescription</key><string>Murmur records your voice only while you dictate or test the microphone.</string>
</dict></plist>
PLIST
codesign --force --sign - "$APP"
codesign --verify --strict "$APP"
cp ../LICENSE "$APP/Contents/Resources/"
codesign --force --sign - "$APP"
(cd dist && ditto -c -k --keepParent Murmur.app Murmur-macOS.zip && shasum -a 256 Murmur-macOS.zip > SHA256SUMS-macOS.txt)


# Disk image with the usual drag-to-Applications layout.
mkdir dist/dmg
ditto "$APP" dist/dmg/Murmur.app
ln -s /Applications dist/dmg/Applications
hdiutil create -volname Murmur -srcfolder dist/dmg -ov -format UDZO dist/Murmur-macOS.dmg
rm -rf dist/dmg
# Check that the image mounts and the app inside still has a valid signature.
hdiutil attach dist/Murmur-macOS.dmg -nobrowse -readonly -mountpoint dist/mnt
codesign --verify --strict dist/mnt/Murmur.app
test -L dist/mnt/Applications
hdiutil detach dist/mnt
(cd dist && shasum -a 256 Murmur-macOS.zip Murmur-macOS.dmg > SHA256SUMS-macOS.txt)
