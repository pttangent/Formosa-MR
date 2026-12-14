#!/usr/bin/env bash
# Shared env: resolves project root and the Unity binary matching ProjectSettings/ProjectVersion.txt
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION=$(awk '/^m_EditorVersion:/ {print $2}' "$ROOT/ProjectSettings/ProjectVersion.txt")
UNITY="/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity"
[ -x "$UNITY" ] || { echo "Unity $VERSION not found at $UNITY (run: unity install $VERSION)" >&2; exit 1; }
mkdir -p "$ROOT/Logs/ci"
# run_unity <logname> [extra args...]  — headless, returns Unity's exit code
run_unity() {
  local name="$1"; shift
  "$UNITY" -batchmode -nographics -projectPath "$ROOT" -logFile "$ROOT/Logs/ci/$name.log" "$@"
}
