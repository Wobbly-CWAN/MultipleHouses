#!/usr/bin/env bash
# The Multiple Houses matrix: Run A, then Run B on Run A's saves, per build and exe; 0.9.6.5 checks the switch-off.
# Usage: batch.sh <tag>. Stops nothing on failure; read the summary at the end.
set -u
TAG=$1
repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
[ -f "$repo/local.env" ] || { echo "Copy $repo/local.env.example to $repo/local.env and fill it in." >&2; exit 1; }
. "$repo/local.env"
H=$repo/MHSelfTest
R=$WORK/mh-selftest
C=${COPIES:?set COPIES in local.env}
T=${CWAN_TEST_COPY:?set CWAN_TEST_COPY in local.env}
one() { # name dir id label mode exe [seed]
  local seed=${7:-}
  echo "=== $4 ($5, $6) $(date +%H:%M:%S)"
  SEED=$seed "$H/run.sh" "$1" "$2" "$3" "$4" "$5" "$6" 2>&1 | grep -E "RESULT|run A ends|run B ends|FAIL|REAL STEAM|unchanged|watchdog|not starting|incomplete|exists|exited|Switched off"
}
ab() { # name dir id label exe
  one "$1" "$2" "$3" "a-$4-$TAG" a "$5"
  [ -f "$R/runs/a-$4-$TAG/saves-after.tar.gz" ] && one "$1" "$2" "$3" "b-$4-$TAG" b "$5" "$R/runs/a-$4-$TAG/saves-after.tar.gz"
}
# SEED_12EOS=<tarball>: Run A on 1.2 Crossplay already passed; run only its Run B, on those saves.
if [ -n "${SEED_12EOS:-}" ]; then one cwan-test "$T" 3ea84ebb-3cd7-4b1d-9b72-4e3ec91f0d94 "b-12eos-$TAG" b "Wobbly Life_EOS.exe" "$SEED_12EOS"
else ab cwan-test "$T" 3ea84ebb-3cd7-4b1d-9b72-4e3ec91f0d94 12eos "Wobbly Life_EOS.exe"; fi
ab cwan-test "$T" 3ea84ebb-3cd7-4b1d-9b72-4e3ec91f0d94 12steam "Wobbly Life.exe"
ab old-1.1.0.0 $C/old-1.1.0.0 ba1b87f0-ff88-4f0f-a950-d29ce1af6345 11eos "Wobbly Life_EOS.exe"
ab old-1.1.0.0 $C/old-1.1.0.0 ba1b87f0-ff88-4f0f-a950-d29ce1af6345 11steam "Wobbly Life.exe"
ab old-1.0.0.3 $C/old-1.0.0.3 ef99c8a5-b403-4ab4-a89f-170accfe5911 10steam "Wobbly Life.exe"
one old-0.9.6.5 $C/old-0.9.6.5 1a95cd2c-ceb0-48c0-a939-5fc20588f38f "off-09-$TAG" off "Wobbly Life.exe"
echo "=== done $(date +%H:%M:%S)"
