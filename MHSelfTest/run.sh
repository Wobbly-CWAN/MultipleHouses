#!/usr/bin/env bash
# One MHSelfTest run on a CWAN copy (Multiple Houses). Never touches the game files; plugins and config go back afterwards.
# Settings (Steam library, toolkit DLL, CWAN client, output folder) come from local.env at the repo root.
# Usage: MHSelfTest/run.sh <cwan instance name> <copy dir> <instance id> <label> <mode> [exe, default "Wobbly Life_EOS.exe"]
#   Modes: a (with the mod), b (mod removed, on run A's saves via SEED), space (the trip to Space), shots (README pictures),
#   off (a game version the mod must switch itself off on), probe (no mod). All but probe and b install the mod.
# Build first: dotnet build MultipleHouses/MultipleHouses.csproj -c Release, and MHSelfTest the same way (WobblyCWAN.Sdk:
# net472 is Steam). The laptop and Game Pass runs go through ModdingToolkit/tools/selftest/run (--section Test --result-tag mhtest).
# Exits 1 unless the log has "RESULT PASS" and the real Steam saves are unchanged. Whatever happens (a failure, Ctrl+C),
# the exit trap ends this copy's game and puts back its plugins, config, toolkit, GUIConfig.json and saves.
# For the run, every plugin folder but ModdingToolkit is moved out (another mod's self-test would load the same slot).
#   SEED=<tarball> starts from that save archive (made by this script: it holds <instance id>/...) instead of pristine.
# Saves: before and after the run the copy's saves are backed up with a timestamp; then the pristine snapshot
# ($WORK/backups/saves-<name>.pristine.tar.gz) or the seed is put in, and pristine goes back at the end.
# The real Steam saves are backed up and compared: with no toolkit there's no redirect and the game writes them.
set -euo pipefail
NAME=$1; COPY=$2; ID=$3; LABEL=$4; MODE=$5; EXE=${6:-Wobbly Life_EOS.exe}
repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
[ -f "$repo/local.env" ] || { echo "Copy $repo/local.env.example to $repo/local.env and fill it in." >&2; exit 1; }
. "$repo/local.env"
HERE=$repo/MHSelfTest
BK=$WORK/backups
RUN=$WORK/mh-selftest/runs/$LABEL
PFX="$STEAM_LIBRARY/steamapps/compatdata/1211020/pfx/drive_c/users/steamuser/AppData/LocalLow/RubberBandGames/Wobbly Life/CWAN"
MODDLL=${MODDLL:-$repo/MultipleHouses/bin/Release/net472/MultipleHouses.dll}   # MODDLL=<dll>: test another build (a release zip's)
TEST=$HERE/bin/Release/net472/MHSelfTest.dll
TK=${TK:?set TK in local.env: the ModdingToolkit.dll to deploy}
PL="$COPY/BepInEx/plugins"
GUICFG="$COPY/CWAN/GUIConfig.json"
case "$MODE" in probe|b) WITH_MOD=0 ;; a|space|shots|off) WITH_MOD=1 ;; *) echo "unknown mode $MODE"; exit 1 ;; esac

# Refusals first, while nothing has changed. The game, by process name (exact): a match on command lines would also
# find this script, whose arguments name the exe.
game_pids() { pgrep -x "Wobbly Life.exe"; pgrep -x "Wobbly Life_EOS"; }
if [ -n "$(game_pids)" ]; then echo "a game is running; not starting"; exit 1; fi
[ -e "$GUICFG" ] && { echo "GUIConfig.json exists; not touching it"; exit 1; }
[ -f "$BK/saves-$NAME.pristine.tar.gz" ] || { echo "no pristine snapshot for $NAME"; exit 1; }
[ "$WITH_MOD" = 0 ] || [ -f "$MODDLL" ] || { echo "mod not built"; exit 1; }
[ -f "$TEST" ] || { echo "MHSelfTest not built"; exit 1; }
[ -f "$TK" ] || { echo "TK not found: $TK"; exit 1; }
[ -d "$PL/ModdingToolkit" ] || { echo "the copy has no ModdingToolkit folder"; exit 1; }
mkdir -p "$RUN"

REAL="$(dirname "$PFX")/Save"
real_sums() { (cd "$REAL" && find . -type f ! -path './*_Backups/*' -print0 | sort -z | xargs -0 sha256sum); }
tsr=$(date +%Y%m%d-%H%M%S)
tar czf "$BK/real-steam-saves-before-mh-$LABEL.bak-$tsr.tar.gz" -C "$(dirname "$REAL")" Save
REAL_BEFORE=$(real_sums)

# This copy's game only: argv[0] holds the copy's path (Windows-style under Proton).
copy_pids() { for p in /proc/[0-9]*; do a=$(tr '\0' '\n' 2>/dev/null < "$p/cmdline" | head -1 || true); case "$a" in *"Wobbly Life"*.exe) case "$a" in *UnityCrashHandler*) ;; *) w=$(echo "$COPY" | tr / '\\'); case "$a" in *"$w"*) basename "$p";; esac;; esac;; esac; done; }

# The game to watch and end: this copy's, or, if the path match finds none, any by exe name (as before; no game ran
# when this script started, so it's ours). The first find is logged with the way it matched.
my_pids() { local c; c=$(copy_pids); if [ -n "$c" ]; then echo "$c"; else game_pids || true; fi; }
how_found() { [ -n "$(copy_pids)" ] && echo "by this copy's path" || echo "by exe name only"; }

# put_saves <why> <archive>: back up the copy's current saves, then swap in the archive's.
put_saves() {
  local ts; ts=$(date +%Y%m%d-%H%M%S)
  tar czf "$BK/saves-$NAME-mh-$1.bak-$ts.tar.gz" -C "$PFX" "$ID"
  local T; T=$(mktemp -d /dev/shm/mh-restore.XXXX)
  tar xzf "$2" -C "$T"
  local want; want=$(tar tzf "$2" | grep -c -v '/$')
  [ "$(find "$T/$ID" -type f | wc -l)" = "$want" ] || { echo "save archive $2 incomplete"; exit 1; }
  mv "$PFX/$ID" "$T/$ID.replaced" && mv "$T/$ID" "$PFX/$ID" && rm -rf "$T"
  echo "saves ($1): backed up to saves-$NAME-mh-$1.bak-$ts, put in $(basename "$2") ($want files)"
  LAST_SAVES_BAK="$BK/saves-$NAME-mh-$1.bak-$ts.tar.gz"
}

ts=$(date +%Y%m%d-%H%M%S)
PCB="$BK/$NAME-plugins-config-before-mh-$LABEL.bak-$ts.tar.gz"
swapped=0; finished=0; wrote_gui=0; moved=0; WD=""
# The copy's whole plugins and config folders as they were before this run.
restore_plugins() {
  local T; T=$(mktemp -d /dev/shm/mh-cfg.XXXX)
  tar xzf "$PCB" -C "$T" && [ -d "$T/BepInEx/plugins/ModdingToolkit" ] || { echo "!!! can't read $PCB; plugins left as they are"; rm -rf "$T"; return 1; }
  rm -rf "$PL" "$COPY/BepInEx/config" "$COPY/BepInEx/mhshots"
  cp -a "$T/BepInEx/plugins" "$COPY/BepInEx/" && cp -a "$T/BepInEx/config" "$COPY/BepInEx/" && rm -rf "$T"
  moved=0
  echo "plugins and config back; toolkit $(sha256sum "$PL/ModdingToolkit/ModdingToolkit.dll" | cut -c1-10); plugins: $(ls "$PL" | tr '\n' ' ')"
}
# Undo, in reverse order, whatever this run changed. Runs on every exit.
undo() {
  local rc=$?
  set +e
  [ -n "$WD" ] && kill "$WD" 2>/dev/null
  for p in $(my_pids); do echo "ending this copy's game ($p)"; kill "$p" 2>/dev/null; done
  for i in $(seq 1 30); do [ -z "$(my_pids)" ] && break; sleep 1; done   # a dying game can still write saves
  [ "$wrote_gui" = 1 ] && rm -f "$GUICFG"
  [ "$moved" = 1 ] && { [ -d "$COPY/BepInEx/mhshots" ] && cp -a "$COPY/BepInEx/mhshots/." "$RUN/"; restore_plugins; }
  [ "$swapped" = 1 ] && [ "$finished" = 0 ] && put_saves aborted-$LABEL "$BK/saves-$NAME.pristine.tar.gz"
  if [ "$(real_sums)" != "$REAL_BEFORE" ]; then
    echo "!!! REAL STEAM SAVES CHANGED. Backup from before: real-steam-saves-before-mh-$LABEL.bak-$tsr.tar.gz"
    diff <(echo "$REAL_BEFORE") <(real_sums) | head -20
    rc=1
  else
    echo "real Steam saves unchanged"
  fi
  exit $rc
}
trap undo EXIT
trap 'exit 130' INT TERM

swapped=1
put_saves before-$LABEL "${SEED:-$BK/saves-$NAME.pristine.tar.gz}"

tar czf "$PCB" -C "$COPY" BepInEx/plugins BepInEx/config
moved=1
aside=$(ls "$PL" | grep -v -x ModdingToolkit | tr '\n' ' ' || true)
for d in "$PL"/*; do [ "$(basename "$d")" = ModdingToolkit ] || rm -rf "$d"; done
[ -n "$aside" ] && echo "moved out for this run (back afterwards): $aside"

cp "$TK" "$PL/ModdingToolkit/ModdingToolkit.dll"
mkdir -p "$PL/MHSelfTest" && cp "$TEST" "$PL/MHSelfTest/"
[ "$WITH_MOD" = 1 ] && mkdir -p "$PL/MultipleHouses" && cp "$MODDLL" "$PL/MultipleHouses/"
printf '[Test]\nSaveSlot = 5\nQuitWhenDone = true\nMode = %s\n' "$MODE" > "$COPY/BepInEx/config/cwan.mhselftest.cfg"
rm -rf "$COPY/BepInEx/mhshots"
echo "installed toolkit $(sha256sum "$TK" | cut -c1-10), MHSelfTest $(sha256sum "$TEST" | cut -c1-10)$([ "$WITH_MOD" = 1 ] && echo ", MultipleHouses $(sha256sum "$MODDLL" | cut -c1-10)")"
printf '{"CommandLines": ["./%s -screen-width 1920 -screen-height 1080 -screen-fullscreen 0"]}\n' "$EXE" > "$GUICFG"; wrote_gui=1

kill_game() { for p in $(my_pids); do kill "$p"; done; }
# Watchdog: no save redirect (toolkit not loaded) means the game would save over the real saves; end it.
( log="$COPY/BepInEx/LogOutput.log"; start=$(date +%s)
  while :; do
    sleep 3
    if [ -n "$(my_pids)" ]; then [ -n "${seen:-}" ] || { seen=1; echo "watchdog: game running (pid $(my_pids | tr '\n' ' '), found $(how_found))"; }
    else [ $(( $(date +%s) - start )) -lt 60 ] || exit 0; fi
    if [ -f "$log" ] && [ "$(stat -c %Y "$log")" -ge "$start" ] && grep -q "ToolkitMods loaded" "$log"; then
      grep -q "saves go to" "$log" || { echo "watchdog: no save redirect, ending the game"; kill_game; exit 0; }
      grep -q "Could not load \[\|Skipping \[" "$log" && { echo "watchdog: a plugin didn't load, ending the game"; kill_game; exit 0; }
      grep -q "\[mhtest\] RESULT" "$log" && exit 0
      [ $(( $(date +%s) - start )) -gt 900 ] && { echo "watchdog: no RESULT after 15 min, ending the game"; kill_game; exit 0; }
      continue
    fi
    [ $(( $(date +%s) - start )) -gt 120 ] && { echo "watchdog: no ToolkitMods line after 120 s, ending the game"; kill_game; exit 0; }
  done ) &
WD=$!

launched=$(date +%s)
mono "${CWAN_CLI:?set CWAN_CLI in local.env}" play "$NAME" > "$RUN/play.out" 2>&1 || echo "cwan play exited $?"
wait $WD 2>/dev/null || true
WD=""
rm -f "$GUICFG"; wrote_gui=0

# A log from before this launch means the game never started (e.g. the copy isn't registered with CWAN): no results.
if [ "$(stat -c %Y "$COPY/BepInEx/LogOutput.log" 2>/dev/null || echo 0)" -lt "$launched" ]; then
  echo "[mhtest] RESULT FAIL: the game didn't start; LogOutput.log is older than this launch ($(tail -1 "$RUN/play.out" | cut -c1-160))" > "$RUN/log.txt"
else
  cp "$COPY/BepInEx/LogOutput.log" "$RUN/log.txt"
fi
[ -d "$COPY/BepInEx/mhshots" ] && cp -a "$COPY/BepInEx/mhshots/." "$RUN/" 2>/dev/null || true
restore_plugins
put_saves after-$LABEL "$BK/saves-$NAME.pristine.tar.gz"
finished=1
cp "$LAST_SAVES_BAK" "$RUN/saves-after.tar.gz"
echo "the run's saves: $RUN/saves-after.tar.gz (a SEED for the next run)"
grep -E "Game version|Multiple Houses\]|mhtest\] (PASS|FAIL|RESULT)|Exception" "$RUN/log.txt" | cut -c1-400 | head -300
grep -q "\[mhtest\] RESULT PASS" "$RUN/log.txt" || { echo "no RESULT PASS line in this run"; exit 1; }
