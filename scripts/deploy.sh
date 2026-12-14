#!/usr/bin/env bash
# Installs the APK on a connected Quest via adb and launches it
source "$(dirname "$0")/unity-env.sh"
APK="${1:-$ROOT/Builds/formosa-vr.apk}"
adb devices | grep -w device >/dev/null || { echo "No Quest connected (adb devices)" >&2; exit 1; }
adb install -r "$APK"
AAPT=$(ls -d "$(dirname "$UNITY")"/../../../PlaybackEngines/AndroidPlayer/SDK/build-tools/*/aapt2 | tail -1)
PKG=$("$AAPT" dump badging "$APK" | sed -n "s/^package: name='\([^']*\)'.*/\1/p")
adb shell monkey -p "$PKG" -c android.intent.category.LAUNCHER 1
