#!/usr/bin/env bash
# Builds Unity's iOS Simulator export into a .app and zips it for sharing. No Apple account,
# certificate or provisioning profile is needed (the app is ad-hoc signed, which the Simulator accepts).
#
# Usage: build_ios_simulator.sh <unity-sim-export> <output-dir>
#   unity-sim-export  Unity's iOS export folder built with Target SDK = Simulator SDK
#                     (the folder holding Unity-iPhone.xcodeproj), or the Unity-iPhone.xcodeproj itself.
#   output-dir        where <App>-Simulator.zip is written (created if missing).
# Any argument left out is asked for when the script runs. Paths may be relative, absolute or start with ~.
#
# How to run:
#   1. In Unity: Player Settings > iOS > Other Settings
#        Target SDK = Simulator SDK, Simulator Architecture = Universal (runs on Apple Silicon and Intel).
#      Export to its own folder (e.g. Builds/iOS-Sim) so it doesn't overwrite the device export.
#      Switch Target SDK back to Device SDK before making a device/.ipa build.
#   2. Run:
#        Tools/build_ios_simulator.sh path/to/UnitySimExport path/to/output-folder
#      or just  Tools/build_ios_simulator.sh  and answer the prompts (you can drag folders into Terminal).
#      It ends with "Done: path/to/output-folder/<App>-Simulator.zip".
#
# Running the zip (any Mac with Xcode installed):
#   - Unzip it, open the Simulator app (open -a Simulator), and drag the .app onto the simulated iPhone.
#   - Or from Terminal, with a simulator booted:
#        xcrun simctl install booted path/to/<App>.app
#        xcrun simctl launch booted <bundle id printed by this script>
#
# Troubleshooting:
#   "is a Device SDK export" -> re-export from Unity with Target SDK = Simulator SDK (step 1).
#   "Build failed" -> the errors are printed and the full log is saved as <output-folder>/build-failed.log.
#   "No space left on device" means the drive is full. Otherwise open Unity-iPhone.xcodeproj in Xcode,
#   pick a simulator and press Cmd+B. A plugin without simulator support can also cause this.
# Temporary build files are kept next to the export folder (removed when the script ends), so the
# build uses space on the project's drive rather than the Mac's system disk.
set -euo pipefail

# Use argument $1 if given, otherwise prompt. Expands a leading ~ and strips quotes added by drag-and-drop.
arg_or_ask() {
  local value="$1" prompt="$2"
  if [[ -z "$value" ]]; then
    read -r -p "$prompt: " value
    [[ -n "$value" ]] || { echo "Nothing entered for: $prompt" >&2; exit 1; }
  fi
  value="${value%"${value##*[![:space:]]}"}"; value="${value#[\'\"]}"; value="${value%[\'\"]}"
  printf '%s' "${value/#\~/$HOME}"
}

proj_dir="$(arg_or_ask "${1:-}" "Unity iOS Simulator export folder (contains Unity-iPhone.xcodeproj)")"
out_dir="$(arg_or_ask "${2:-}" "Output folder for the zipped .app")"

[[ "$proj_dir" == *.xcodeproj ]] && proj_dir="$(dirname "$proj_dir")"
pbxproj="$proj_dir/Unity-iPhone.xcodeproj/project.pbxproj"
[[ -f "$pbxproj" ]] || { echo "No Unity-iPhone.xcodeproj in $proj_dir - export the iOS build from Unity first." >&2; exit 1; }
proj_dir="$(cd "$proj_dir" && pwd)"   # absolute: Unity's build scripts run from other folders
pbxproj="$proj_dir/Unity-iPhone.xcodeproj/project.pbxproj"
if grep -q "SUPPORTED_PLATFORMS = iphoneos;" "$pbxproj"; then
  echo "$proj_dir is a Device SDK export. In Unity set Player Settings > iOS > Target SDK = Simulator SDK, export again, and use that folder." >&2
  exit 1
fi

# Temporary build files go next to the export (same drive as the project), not on the system disk.
work="$(mktemp -d "$(dirname "$proj_dir")/.ios-sim-build.XXXXXX" 2>/dev/null || mktemp -d)"
trap 'rm -rf "$work"' EXIT
free_gb=$(( $(df -Pk "$work" | awk 'NR==2{print $4}') / 1024 / 1024 ))
(( free_gb >= 10 )) || echo "Warning: only ${free_gb} GB free on the build drive; the build may fail. Free up space if it does." >&2

echo "Building for the iOS Simulator (this takes a few minutes)..."
log="$work/build.log"
if ! xcodebuild build \
  -project "$proj_dir/Unity-iPhone.xcodeproj" -scheme Unity-iPhone -configuration Release \
  -sdk iphonesimulator -destination 'generic/platform=iOS Simulator' -derivedDataPath "$work/dd" \
  CODE_SIGN_STYLE=Manual CODE_SIGN_IDENTITY=- DEVELOPMENT_TEAM= > "$log" 2>&1; then
  echo "Build failed:" >&2
  grep -E "error:|\*\* .*FAILED|No space left|ENOSPC" "$log" | tail -20 >&2 || true
  mkdir -p "$out_dir"; cp "$log" "$out_dir/build-failed.log"
  echo "Full log: $(cd "$out_dir" && pwd)/build-failed.log" >&2
  exit 1
fi

app="$(ls -d "$work"/dd/Build/Products/Release-iphonesimulator/*.app 2>/dev/null | head -1)"
[[ -n "$app" && -f "$app/Info.plist" ]] || { echo "Build reported success but produced no complete .app." >&2; exit 1; }

name="$(basename "$app" .app)"
bundle_id="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$app/Info.plist")"
mkdir -p "$out_dir"
zip_path="$out_dir/$name-Simulator.zip"
rm -f "$zip_path"
ditto -c -k --keepParent "$app" "$zip_path"
echo "Done: $(cd "$out_dir" && pwd)/$(basename "$zip_path")"
echo "Bundle ID: $bundle_id   (archs: $(lipo -archs "$app/$name" 2>/dev/null || echo unknown))"
