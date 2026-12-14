#!/usr/bin/env bash
# Usage: scripts/test.sh [EditMode|PlayMode]
source "$(dirname "$0")/unity-env.sh"
P="${1:-EditMode}"
set +e
run_unity "test-$P" -runTests -testPlatform "$P" -testResults "$ROOT/Logs/ci/results-$P.xml"
code=$?
set -e
grep -o '<test-run[^>]*>' "$ROOT/Logs/ci/results-$P.xml" 2>/dev/null | grep -oE '(total|passed|failed|skipped)="[0-9]+"' | tr '\n' ' '; echo
exit $code
