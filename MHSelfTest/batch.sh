#!/usr/bin/env bash
# The Multiple Houses matrix: Run A, then Run B on Run A's saves, per build and exe; Run S (Space) once per build;
# 0.9.6.5 checks the switch-off.
# Usage: batch.sh <tag> [12 11 10 09]: all builds, or only the ones named. Stops nothing on failure; read the summary.
set -u
TAG=$1; shift
PARTS=" ${*:-12 11 10 09} "
want() { case "$PARTS" in *" $1 "*) return 0;; esac; return 1; }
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
  SEED=$seed "$H/run.sh" "$1" "$2" "$3" "$4" "$5" "$6" 2>&1 | grep -E "RESULT|run [ABS] ends|FAIL|REAL STEAM|unchanged|watchdog|not starting|incomplete|exists|exited|Switched off|moved out|no RESULT PASS"
  echo "--- $4: exit ${PIPESTATUS[0]}"
}
ab() { # name dir id label exe
  one "$1" "$2" "$3" "a-$4-$TAG" a "$5"
  [ -f "$R/runs/a-$4-$TAG/saves-after.tar.gz" ] && one "$1" "$2" "$3" "b-$4-$TAG" b "$5" "$R/runs/a-$4-$TAG/saves-after.tar.gz"
}
s() { one "$1" "$2" "$3" "s-$4-$TAG" space "$5"; }   # the trip to Space: one exe per build (same scene data)
# SEED_12EOS=<tarball>: Run A on 1.2 Crossplay already passed; run only its Run B, on those saves.
if want 12; then
  if [ -n "${SEED_12EOS:-}" ]; then one cwan-test "$T" 3ea84ebb-3cd7-4b1d-9b72-4e3ec91f0d94 "b-12eos-$TAG" b "Wobbly Life_EOS.exe" "$SEED_12EOS"
  else ab cwan-test "$T" 3ea84ebb-3cd7-4b1d-9b72-4e3ec91f0d94 12eos "Wobbly Life_EOS.exe"; fi
  ab cwan-test "$T" 3ea84ebb-3cd7-4b1d-9b72-4e3ec91f0d94 12steam "Wobbly Life.exe"
  s cwan-test "$T" 3ea84ebb-3cd7-4b1d-9b72-4e3ec91f0d94 12eos "Wobbly Life_EOS.exe"
fi
if want 11; then
  ab old-1.1.0.0 $C/old-1.1.0.0 ba1b87f0-ff88-4f0f-a950-d29ce1af6345 11eos "Wobbly Life_EOS.exe"
  ab old-1.1.0.0 $C/old-1.1.0.0 ba1b87f0-ff88-4f0f-a950-d29ce1af6345 11steam "Wobbly Life.exe"
  s old-1.1.0.0 $C/old-1.1.0.0 ba1b87f0-ff88-4f0f-a950-d29ce1af6345 11eos "Wobbly Life_EOS.exe"
fi
if want 10; then
  ab old-1.0.0.3 $C/old-1.0.0.3 ef99c8a5-b403-4ab4-a89f-170accfe5911 10steam "Wobbly Life.exe"
  s old-1.0.0.3 $C/old-1.0.0.3 ef99c8a5-b403-4ab4-a89f-170accfe5911 10steam "Wobbly Life.exe"
fi
want 09 && one old-0.9.6.5 $C/old-0.9.6.5 1a95cd2c-ceb0-48c0-a939-5fc20588f38f "off-09-$TAG" off "Wobbly Life.exe"
echo "=== done $(date +%H:%M:%S)"
