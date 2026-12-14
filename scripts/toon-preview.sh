#!/usr/bin/env bash
# Requires a graphics device. Leave -nographics off for actual URP rendering.
source "$(dirname "$0")/unity-env.sh"
"$UNITY" -batchmode -projectPath "$ROOT" -logFile "$ROOT/Logs/ci/toon.log" -executeMethod ToonPreview.Render -quit
echo "Rendered previews in Logs/ci/toon/"
