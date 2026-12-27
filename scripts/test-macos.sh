#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p .build
TMP=$(mktemp -d "$PWD/.build/tests.XXXXXX")
trap 'rm -rf "$TMP"' EXIT
SOURCES=()
for source in src/macos/*.swift; do
    if [[ "$source" != src/macos/main.swift ]]; then SOURCES+=("$source"); fi
done
cat > "$TMP/AppVersion.swift" <<SWIFT
enum AppVersion {
    static let version = "$(plutil -extract version raw version.json)"
    static let build = "$(plutil -extract build raw version.json)"
    static let bundleIdentifier = "$(plutil -extract bundleIdentifier raw version.json)"
}
SWIFT
swiftc -swift-version 5 -target arm64-apple-macosx13.0 "${SOURCES[@]}" "$TMP/AppVersion.swift" tests/macos/QuotaTests.swift -o "$TMP/check"
"$TMP/check"
