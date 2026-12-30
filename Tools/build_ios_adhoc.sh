#!/usr/bin/env bash
# Builds an .ipa from Unity's exported Xcode project, signed with a given provisioning profile.
# An Ad Hoc profile makes an .ipa for registered devices. An App Store profile makes one for TestFlight.
#
# Usage: build_ios_adhoc.sh <profile.mobileprovision> <xcode-project> <output-dir> [version] [build-number] [external]
#   profile.mobileprovision  the Ad Hoc or App Store provisioning profile to sign with.
#   xcode-project            Unity's iOS export folder (the one holding Unity-iPhone.xcodeproj),
#                            or the Unity-iPhone.xcodeproj itself.
#   output-dir               where the .ipa is written (created if missing).
#   version, build-number    TestFlight only, e.g. 1.0.0 and 12. App Store Connect refuses a build number
#                            that this version already used.
#   external                 TestFlight only: type "external" to allow external testers. Without it the build
#                            is for internal testers only.
# Any argument left out is asked for when the script runs. Paths may be relative, absolute or start with ~.
#
# The bundle ID, team and profile are taken from the .mobileprovision, so the app is re-identified as
# whatever app the profile was made for (Unity's own settings are not changed). Only devices listed in
# an Ad Hoc profile can install the result. An existing .ipa with the same name in output-dir is replaced.
#
# A TestFlight .ipa is named <app>-TestFlight.ipa. By default it is marked for internal testing only, so it
# cannot be given to external testers or submitted to the App Store. An external build can do both.
# This script never uploads it.
#
# How to run:
#   1. One time only: import the signing certificate into the login keychain.
#        open path/to/Certificates.p12
#      Keychain Access asks for the .p12 password; keep the keychain set to "login".
#   2. Export the iOS build from Unity (Build Settings > iOS > Build) to any folder.
#   3. Run:
#        Tools/build_ios_adhoc.sh path/to/Profile.mobileprovision path/to/UnityExport path/to/output-folder
#      or just  Tools/build_ios_adhoc.sh  and answer the prompts (you can drag files/folders into Terminal).
#      It takes a few minutes and ends with "Done: path/to/output-folder/<app>.ipa".
#      If macOS asks for your Mac login password so codesign can use the key, choose "Always Allow".
#   4. Open the result:  open path/to/output-folder
#
# Troubleshooting:
#   "Signing certificate ... is not in the keychain" -> the .p12 import failed; repeat step 1.
#   "archive failed" / "export failed" -> the errors are printed and the full log is saved as
#   <output-folder>/archive-failed.log (or export-failed.log). "No space left on device" means the
#   drive is full. Otherwise open Unity-iPhone.xcodeproj in Xcode and press Cmd+B for more detail.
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

profile="$(arg_or_ask "${1:-}" "Provisioning profile (.mobileprovision)")"
proj_dir="$(arg_or_ask "${2:-}" "Unity iOS export folder (contains Unity-iPhone.xcodeproj)")"
out_dir="$(arg_or_ask "${3:-}" "Output folder for the .ipa")"

[[ -f "$profile" ]] || { echo "Profile not found: $profile" >&2; exit 1; }
[[ "$proj_dir" == *.xcodeproj ]] && proj_dir="$(dirname "$proj_dir")"
pbxproj="$proj_dir/Unity-iPhone.xcodeproj/project.pbxproj"
[[ -f "$pbxproj" ]] || { echo "No Unity-iPhone.xcodeproj in $proj_dir - export the iOS build from Unity first." >&2; exit 1; }
proj_dir="$(cd "$proj_dir" && pwd)"   # absolute: Unity's build scripts run from other folders
pbxproj="$proj_dir/Unity-iPhone.xcodeproj/project.pbxproj"

# Temporary build files go next to the export (same drive as the project), not on the system disk.
work="$(mktemp -d "$(dirname "$proj_dir")/.ios-adhoc-build.XXXXXX" 2>/dev/null || mktemp -d)"
trap 'rm -rf "$work"' EXIT
free_gb=$(( $(df -Pk "$work" | awk 'NR==2{print $4}') / 1024 / 1024 ))
(( free_gb >= 10 )) || echo "Warning: only ${free_gb} GB free on the build drive; the archive may fail. Free up space if it does." >&2

# Run xcodebuild quietly; on failure show the errors, keep the full log in the output folder, and stop.
run_xcodebuild() {
  local step="$1"; shift
  local log="$work/$step.log"
  if ! xcodebuild "$@" > "$log" 2>&1; then
    echo "$step failed:" >&2
    grep -E "error:|\*\* .*FAILED|No space left|ENOSPC" "$log" | tail -20 >&2 || true
    mkdir -p "$out_dir"; cp "$log" "$out_dir/$step-failed.log"
    echo "Full log: $(cd "$out_dir" && pwd)/$step-failed.log" >&2
    exit 1
  fi
}

# Read the profile.
security cms -D -i "$profile" > "$work/profile.plist"
pb() { /usr/libexec/PlistBuddy -c "Print :$1" "$work/profile.plist"; }
uuid="$(pb UUID)"; name="$(pb Name)"; team="$(pb TeamIdentifier:0)"
app_id="$(pb Entitlements:application-identifier)"; bundle_id="${app_id#"$team".}"
# Only Ad Hoc and development profiles list devices.
if pb ProvisionedDevices >/dev/null 2>&1; then
  kind="Ad Hoc"; method="release-testing"; suffix=""
elif pb ProvisionsAllDevices >/dev/null 2>&1; then
  echo "This is an Enterprise profile. Use an Ad Hoc or App Store profile." >&2; exit 1
else
  kind="TestFlight"; method="app-store-connect"; suffix="-TestFlight"
fi
echo "Profile: $name  type=$kind  team=$team  bundle=$bundle_id  uuid=$uuid"

if [[ "$kind" == TestFlight ]]; then
  if grep -q '^player-connection-debug=1' "$proj_dir/Data/boot.config"; then
    echo "This export is a Unity development build. Turn off Development Build and export again." >&2; exit 1
  fi
  version="$(arg_or_ask "${4:-}" "Version (e.g. 1.0.0)")"
  build="$(arg_or_ask "${5:-}" "Build number (e.g. 12)")"
  audience="${6:-internal}"
  [[ "$audience" == internal || "$audience" == external ]] || { echo "Unknown option: $audience (use external or leave it out)" >&2; exit 1; }
  [[ "$version" =~ ^[0-9]+(\.[0-9]+){0,2}$ ]] || { echo "Invalid version: $version" >&2; exit 1; }
  [[ "$build" =~ ^[0-9]+(\.[0-9]+){0,2}$ ]] || { echo "Invalid build number: $build" >&2; exit 1; }
fi

# The profile's certificate must be in the keychain with its private key.
pb DeveloperCertificates:0 > "$work/cert.der"
sha1="$(openssl x509 -inform der -in "$work/cert.der" -noout -fingerprint -sha1 | cut -d= -f2 | tr -d :)"
if ! security find-identity -v -p codesigning | grep -q "$sha1"; then
  echo "Signing certificate for this profile is not in the keychain. Double-click the .p12 to import it, then re-run." >&2
  exit 1
fi

# Install the profile where Xcode looks for it.
# (Xcode 16+ only reads UserData; it migrates and warns about copies in ~/Library/MobileDevice.)
d="$HOME/Library/Developer/Xcode/UserData/Provisioning Profiles"
mkdir -p "$d"; cp "$profile" "$d/$uuid.mobileprovision"

# Point the app target (only it has PROVISIONING_PROFILE_APP) at this bundle ID and profile.
sed -i '' -E \
  -e "s/(PRODUCT_BUNDLE_IDENTIFIER = )com\.accelbyte\.[A-Za-z0-9.-]+;/\1$bundle_id;/" \
  -e "s/(PROVISIONING_PROFILE_APP = )[^;]*;/\1\"$uuid\";/" \
  "$pbxproj"

if [[ "$kind" == TestFlight ]]; then
  /usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $version" -c "Set :CFBundleVersion $build" "$proj_dir/Info.plist"
fi

archive="$work/App.xcarchive"
echo "Archiving (this takes a few minutes)..."
run_xcodebuild archive archive \
  -project "$proj_dir/Unity-iPhone.xcodeproj" -scheme Unity-iPhone -configuration Release \
  -destination 'generic/platform=iOS' -archivePath "$archive" -derivedDataPath "$work/dd" \
  DEVELOPMENT_TEAM="$team" CODE_SIGN_STYLE=Manual CODE_SIGN_IDENTITY="$sha1"

cat > "$work/ExportOptions.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>method</key><string>$method</string>
  <key>signingStyle</key><string>manual</string>
  <key>teamID</key><string>$team</string>
  <key>signingCertificate</key><string>$sha1</string>
  <key>provisioningProfiles</key><dict><key>$bundle_id</key><string>$uuid</string></dict>
  <key>thinning</key><string>&lt;none&gt;</string>
</dict></plist>
EOF
if [[ "$kind" == TestFlight ]]; then
  internal_only=true; [[ "$audience" == external ]] && internal_only=false
  echo "TestFlight testers: $audience"
  /usr/libexec/PlistBuddy -c "Delete :thinning" -c "Add :testFlightInternalTestingOnly bool $internal_only" \
    -c "Add :manageAppVersionAndBuildNumber bool false" "$work/ExportOptions.plist"
fi

echo "Exporting .ipa..."
run_xcodebuild export -exportArchive -archivePath "$archive" -exportPath "$work/export" \
  -exportOptionsPlist "$work/ExportOptions.plist"
ipa="$(ls "$work"/export/*.ipa 2>/dev/null | head -1)"
[[ -n "$ipa" ]] || { echo "Export reported success but produced no .ipa." >&2; exit 1; }
mkdir -p "$out_dir"
out="$out_dir/$(basename "$ipa" .ipa)$suffix.ipa"
mv -f "$ipa" "$out"
echo "Done: $(cd "$out_dir" && pwd)/$(basename "$out")"
