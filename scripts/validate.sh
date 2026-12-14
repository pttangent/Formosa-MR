#!/usr/bin/env bash
# Compile + scene sanity checks (missing scripts, missing build scenes)
source "$(dirname "$0")/unity-env.sh"
run_unity validate -executeMethod SceneValidator.Validate -quit
echo "OK — log: Logs/ci/validate.log"
