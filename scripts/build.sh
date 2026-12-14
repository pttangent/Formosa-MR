#!/usr/bin/env bash
# Builds Quest APK to Builds/formosa-vr.apk  (BuildQuest.Build)
source "$(dirname "$0")/unity-env.sh"
run_unity build -buildTarget Android -executeMethod BuildQuest.Build -quit
ls -lh "$ROOT/Builds/"*.apk
