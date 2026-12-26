#!/bin/bash
# Installs the application from a disk image, opens a package with it and checks that it works. It is used by GitHub Actions.
#
# usage: bash tools/macos/smoke-test.sh <image.dmg> <package.siq> [screenshot folder]
set -euo pipefail

image="$1"
package="$2"
screenshots="${3:-.}"
volume=$(mktemp -d)
folder=$(mktemp -d)

# The settings and logs of the installed application are not used
export SIQUESTER_DATA_DIR="$folder/data"
log="$SIQUESTER_DATA_DIR/Logs"

# Shows which file was checked: a published image must have the same checksum
shasum -a 256 "$image"

hdiutil verify -quiet "$image"
hdiutil attach -quiet -nobrowse -readonly -mountpoint "$volume" "$image"
cp -R "$volume/SIQuester.app" "$folder/"
hdiutil detach -quiet "$volume" || { sleep 5; hdiutil detach -quiet -force "$volume"; }

app="$folder/SIQuester.app"
codesign --verify --deep --strict --verbose=2 "$app"
plutil -lint "$app/Contents/Info.plist"

cp "$package" "$folder/smoke-test.siq"
open -n --env "SIQUESTER_DATA_DIR=$SIQUESTER_DATA_DIR" -a "$app" "$folder/smoke-test.siq"
sleep 20

mkdir -p "$screenshots"
screencapture -x "$screenshots/screen-$(uname -m).png" || echo "Screenshot is not available"

result=0
pgrep -f "$app/Contents/MacOS/SIQuester" > /dev/null || { echo "The application is not running" >&2; result=1; }

echo "Application log:"
cat "$log"/*.log || true

# This line is written when the package passed by "open" has been loaded
grep -qhE 'Document has been successfully opened\. Path: .*smoke-test\.siq' "$log"/*.log || { echo "The package has not been opened" >&2; result=1; }

# Dictionaries belong to the system. Without them the application works, but it does not check spelling
grep -hoE 'Spelling: .+' "$log"/*.log || echo "::warning::Spell checking does not work, see the log above"

if grep -hE '\|(Error|Critical|Fatal)\|' "$log"/*.log; then
    echo "There are errors in the log" >&2
    result=1
fi

if [ $result -ne 0 ]; then
    find "$HOME/Library/Logs/DiagnosticReports" -name 'SIQuester*' -exec tail -n 100 {} + 2>/dev/null || true
else
    echo "The application works"
fi

pkill -f "$app/Contents/MacOS/SIQuester" || true
exit $result
