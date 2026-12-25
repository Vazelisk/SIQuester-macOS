#!/bin/bash
# Builds SIQuester.app and SIQuester.dmg on a Mac with standard Apple tools.
#
# usage: bash tools/macos/build.sh [arm64|x64] [output folder]
#   By default the application is built for this Mac, the result is placed in the "dist" folder.
#
# Requirements: .NET 10 SDK (https://dotnet.microsoft.com/download). Xcode is not needed.
# Set CODESIGN_IDENTITY to sign with your own "Developer ID Application" certificate. To remove the warning at the first launch,
# the application must also be notarized by Apple: this requires the hardened runtime and entitlements for .NET.
set -euo pipefail

cd "$(dirname "$0")/../.."

case "${1:-$(uname -m)}" in
    arm64) runtime=osx-arm64; architecture=arm64; title=Apple-Silicon ;;
    x64 | x86_64) runtime=osx-x64; architecture=x86_64; title=Intel ;;
    *) echo "Unknown architecture: $1" >&2; exit 1 ;;
esac

output="${2:-dist}"
identity="${CODESIGN_IDENTITY:--}"
version=$(sed -n 's:.*<SIQuesterAvaloniaVersion>\(.*\)</SIQuesterAvaloniaVersion>.*:\1:p' Directory.Build.props)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

echo "Building SIQuester $version for $architecture..."
dotnet publish src/SIQuester/SIQuester.Avalonia/SIQuester.Avalonia.csproj \
    --configuration Release --runtime "$runtime" --self-contained true \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -p:DebugType=none -p:DebugSymbols=false \
    --output "$work/publish" --verbosity quiet --nologo

# Only code is allowed in the MacOS folder. Everything else is located in Resources, the application looks for it there
contents="$work/image/SIQuester.app/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources"
mv "$work/publish/SIQuester" "$contents/MacOS/"
chmod 755 "$contents/MacOS/SIQuester"

for library in "$work"/publish/*.dylib; do
    name=$(basename "$library")

    # Without developer tools macOS would offer to install them. Universal libraries work too, but they are bigger
    if xcode-select -p > /dev/null 2>&1; then
        lipo "$library" -thin "$architecture" -output "$contents/MacOS/$name" 2>/dev/null || cp "$library" "$contents/MacOS/$name"
    else
        cp "$library" "$contents/MacOS/$name"
    fi

    rm "$library"
done

rm -f "$work"/publish/*.xml # Code documentation
cp -R "$work/publish/" "$contents/Resources/"
cp tools/macos/icons/AppIcon.icns tools/macos/icons/Document.icns "$contents/Resources/"
cp -R tools/macos/ru.lproj tools/macos/en.lproj "$contents/Resources/"
printf 'APPL????' > "$contents/PkgInfo"

cp tools/macos/Info.plist "$contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $version" -c "Set :CFBundleVersion $version" "$contents/Info.plist"

codesign --force --sign "$identity" "$contents"/MacOS/*.dylib
codesign --force --sign "$identity" "$work/image/SIQuester.app"
codesign --verify --deep --strict "$work/image/SIQuester.app"

cp tools/macos/README.txt "$work/image/"
ln -s /Applications "$work/image/Applications"

# The image itself is not signed on purpose: macOS opens an unsigned image, but refuses a signed one which has not been notarized
mkdir -p "$output"
image="$output/SIQuester-$version-$title.dmg"
sync

# macOS can still be checking the new files: "hdiutil: create failed - Resource busy"
for attempt in 1 2 3 4 5; do
    if hdiutil create -volname SIQuester -srcfolder "$work/image" -format UDZO -ov -quiet "$image"; then
        break
    elif [ "$attempt" -eq 5 ]; then
        echo "The disk image has not been created" >&2
        exit 1
    fi

    sleep $((attempt * 5))
done

echo "Created: $image"
