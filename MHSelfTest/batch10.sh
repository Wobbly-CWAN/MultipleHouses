#!/usr/bin/env bash
# Only 1.0.0.3 (Steam): Run A, then Run B on its saves.
set -u
repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
[ -f "$repo/local.env" ] || { echo "Copy $repo/local.env.example to $repo/local.env and fill it in." >&2; exit 1; }
. "$repo/local.env"
H=$repo/MHSelfTest; R=$WORK/mh-selftest; C=${COPIES:?set COPIES in local.env}; TAG=$1
one() { echo "=== $4 ($5) $(date +%H:%M:%S)"; SEED=${7:-} "$H/run.sh" "$1" "$2" "$3" "$4" "$5" "$6" 2>&1 | grep -E "RESULT|run [ABS] ends|FAIL|REAL STEAM|unchanged|watchdog|not starting|incomplete|exists|exited|Switched off|moved out|no RESULT PASS"; echo "--- $4: exit ${PIPESTATUS[0]}"; }
one old-1.0.0.3 $C/old-1.0.0.3 ef99c8a5-b403-4ab4-a89f-170accfe5911 a-10steam-$TAG a "Wobbly Life.exe"
[ -f "$R/runs/a-10steam-$TAG/saves-after.tar.gz" ] && one old-1.0.0.3 $C/old-1.0.0.3 ef99c8a5-b403-4ab4-a89f-170accfe5911 b-10steam-$TAG b "Wobbly Life.exe" "$R/runs/a-10steam-$TAG/saves-after.tar.gz"
echo "=== done $(date +%H:%M:%S)"
