set -u
repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
[ -f "$repo/local.env" ] || { echo "Copy $repo/local.env.example to $repo/local.env and fill it in." >&2; exit 1; }
. "$repo/local.env"
H=$repo/MHSelfTest; R=$WORK/mh-selftest; C=${COPIES:?set COPIES in local.env}; TAG=t4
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
ab old-1.1.0.0 $C/old-1.1.0.0 ba1b87f0-ff88-4f0f-a950-d29ce1af6345 11eos "Wobbly Life_EOS.exe"
ab old-1.1.0.0 $C/old-1.1.0.0 ba1b87f0-ff88-4f0f-a950-d29ce1af6345 11steam "Wobbly Life.exe"
ab old-1.0.0.3 $C/old-1.0.0.3 ef99c8a5-b403-4ab4-a89f-170accfe5911 10steam "Wobbly Life.exe"
one old-0.9.6.5 $C/old-0.9.6.5 1a95cd2c-ceb0-48c0-a939-5fc20588f38f "off-09-$TAG" off "Wobbly Life.exe"
echo "=== done $(date +%H:%M:%S)"
