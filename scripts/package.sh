#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
./scripts/build-app.sh
VERSION=$(plutil -extract version raw version.json)
BUILD=$(plutil -extract build raw version.json)
STAGING=$(mktemp -d "$PWD/.build/share.XXXXXX")
trap 'rm -rf "$STAGING"' EXIT
mkdir "$STAGING/package"
ditto --norsrc --noextattr "dist/近星点.app" "$STAGING/package/近星点.app"
cp docs/使用说明.md "$STAGING/package/使用说明.md"
NAME="perihel-${VERSION}-build${BUILD}-macOS-Universal.zip"
ditto -c -k --norsrc --noextattr "$STAGING/package" "$STAGING/$NAME"

ditto -x -k "$STAGING/$NAME" "$STAGING/check"
APP="$STAGING/check/近星点.app"
PLIST="$APP/Contents/Info.plist"
BIN="$APP/Contents/MacOS/perihel"
codesign --verify --deep --strict --all-architectures "$APP"
test "$(plutil -extract CFBundleIdentifier raw "$PLIST")" = "$(plutil -extract bundleIdentifier raw version.json)"
test "$(plutil -extract CFBundleShortVersionString raw "$PLIST")" = "$VERSION"
test "$(plutil -extract CFBundleVersion raw "$PLIST")" = "$BUILD"
test "$(plutil -extract LSMinimumSystemVersion raw "$PLIST")" = 13.0
ARCHS=$(lipo -archs "$BIN")
case "$ARCHS" in
    "arm64 x86_64"|"x86_64 arm64") ;;
    *) echo "Expected arm64 and x86_64, got $ARCHS" >&2; exit 1 ;;
esac
cmp LICENSE "$APP/Contents/Resources/LICENSE"
cmp docs/使用说明.md "$STAGING/check/使用说明.md"
ARCH=$(uname -m)
printf 'Verified %s, rendering icons on %s\n' "$ARCHS" "$ARCH"
arch "-$ARCH" "$BIN" --render-icon-levels "$STAGING/icons.png"
test "$(sips -g format "$STAGING/icons.png" | awk '/format:/ {print $2}')" = png

(cd "$STAGING" && shasum -a 256 "$NAME" > "$NAME.sha256" && shasum -a 256 -c "$NAME.sha256")
mv "$STAGING/$NAME" "$STAGING/$NAME.sha256" dist/
printf 'Package: %s\n' "$PWD/dist/$NAME"
