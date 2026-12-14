#!/usr/bin/env bash
# Usage: scripts/scene.sh [Class.Method]   (default SceneBuilder.Build)
source "$(dirname "$0")/unity-env.sh"
run_unity scene -executeMethod "${1:-SceneBuilder.Build}" -quit
echo "OK — log: Logs/ci/scene.log"
