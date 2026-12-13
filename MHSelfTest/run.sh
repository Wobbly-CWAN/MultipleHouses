#!/usr/bin/env bash
# One MHSelfTest run on a CWAN copy (Multiple Houses). Never touches the game files; plugins and config go back afterwards.
# Settings (Steam library, toolkit DLL, CWAN client, output folder) come from local.env at the repo root.
# Usage: MHSelfTest/run.sh <cwan instance name> <copy dir> <instance id> <label> <mode: probe|a|b> [exe, default "Wobbly Life_EOS.exe"]
#   modes a and off install the mod; probe and b don't. off: a game version the mod must switch itself off on.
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
MODDLL=$repo/MultipleHouses/bin/Release/net472/MultipleHouses.dll
TEST=$HERE/bin/Release/net472/MHSelfTest.dll
TK=${TK:?set TK in local.env: the ModdingToolkit.dll to deploy}
PL="$COPY/BepInEx/plugins"

# The game, by process name (exact): a match on command lines would also find this script, whose arguments name the exe.
game_pids() { pgrep -x "Wobbly Life.exe"; pgrep -x "Wobbly Life_EOS"; }
if [ -n "$(game_pids)" ]; then echo "a game is running; not starting"; exit 1; fi
[ -f "$BK/saves-$NAME.pristine.tar.gz" ] || { echo "no pristine snapshot for $NAME"; exit 1; }
if [ "$MODE" = a ] || [ "$MODE" = off ]; then [ -f "$MODDLL" ] || { echo "mod not built"; exit 1; }; fi
mkdir -p "$RUN"

REAL="$(dirname "$PFX")/Save"
real_sums() { (cd "$REAL" && find . -type f ! -path './*_Backups/*' -print0 | sort -z | xargs -0 sha256sum); }
tsr=$(date +%Y%m%d-%H%M%S)
tar czf "$BK/real-steam-saves-before-mh-$LABEL.bak-$tsr.tar.gz" -C "$(dirname "$REAL")" Save
REAL_BEFORE=$(real_sums)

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
put_saves before-$LABEL "${SEED:-$BK/saves-$NAME.pristine.tar.gz}"

ts=$(date +%Y%m%d-%H%M%S)
PCB="$BK/$NAME-plugins-config-before-mh-$LABEL.bak-$ts.tar.gz"
tar czf "$PCB" -C "$COPY" BepInEx/plugins BepInEx/config
restore_plugins() {
  rm -rf "$PL/MultipleHouses" "$PL/MHSelfTest" "$COPY/BepInEx/mhshots"
  local T; T=$(mktemp -d /dev/shm/mh-cfg.XXXX); tar xzf "$PCB" -C "$T"
  rm -rf "$COPY/BepInEx/config" "$PL/ModdingToolkit" && cp -a "$T/BepInEx/config" "$COPY/BepInEx/" && cp -a "$T/BepInEx/plugins/ModdingToolkit" "$PL/" && rm -rf "$T"
  echo "toolkit back to $(sha256sum "$PL/ModdingToolkit/ModdingToolkit.dll" | cut -c1-10); plugins: $(ls "$PL" | tr '\n' ' ')"
}
GUICFG="$COPY/CWAN/GUIConfig.json"
[ -e "$GUICFG" ] && { echo "GUIConfig.json exists; not touching it"; restore_plugins; exit 1; }

cp "$TK" "$PL/ModdingToolkit/ModdingToolkit.dll"
mkdir -p "$PL/MHSelfTest" && cp "$TEST" "$PL/MHSelfTest/"
if [ "$MODE" = a ] || [ "$MODE" = off ]; then mkdir -p "$PL/MultipleHouses" && cp "$MODDLL" "$PL/MultipleHouses/"; fi
printf '[Test]\nSaveSlot = 5\nQuitWhenDone = true\nMode = %s\n' "$MODE" > "$COPY/BepInEx/config/cwan.mhselftest.cfg"
rm -rf "$COPY/BepInEx/mhshots"
echo "installed toolkit $(sha256sum "$TK" | cut -c1-10), MHSelfTest $(sha256sum "$TEST" | cut -c1-10)$([ "$MODE" != probe ] && [ "$MODE" != b ] && echo ", MultipleHouses $(sha256sum "$MODDLL" | cut -c1-10)")"
printf '{"CommandLines": ["./%s -screen-width 1920 -screen-height 1080 -screen-fullscreen 0"]}\n' "$EXE" > "$GUICFG"

kill_game() { for p in $(game_pids); do kill "$p"; done; }
# Watchdog: no save redirect (toolkit not loaded) means the game would save over the real saves; kill it.
( log="$COPY/BepInEx/LogOutput.log"; start=$(date +%s)
  while :; do
    sleep 3
    if [ -n "$(game_pids)" ]; then [ -n "${seen:-}" ] || { seen=1; echo "watchdog: game running (pid $(game_pids | tr '\n' ' '))"; }
    else [ $(( $(date +%s) - start )) -lt 60 ] || exit 0; fi
    if [ -f "$log" ] && [ "$(stat -c %Y "$log")" -ge "$start" ] && grep -q "ToolkitMods loaded" "$log"; then
      grep -q "saves go to" "$log" || { echo "watchdog: no save redirect, killing the game"; kill_game; exit 0; }
      grep -q "Could not load \[\|Skipping \[" "$log" && { echo "watchdog: a plugin didn't load, killing the game"; kill_game; exit 0; }
      grep -q "\[mhtest\] RESULT" "$log" && exit 0
      [ $(( $(date +%s) - start )) -gt 900 ] && { echo "watchdog: no RESULT after 15 min, killing the game"; kill_game; exit 0; }
      continue
    fi
    [ $(( $(date +%s) - start )) -gt 120 ] && { echo "watchdog: no ToolkitMods line after 120 s, killing the game"; kill_game; exit 0; }
  done ) &
WD=$!

launched=$(date +%s)
mono "${CWAN_CLI:?set CWAN_CLI in local.env}" play "$NAME" > "$RUN/play.out" 2>&1 || echo "cwan play exited $?"
wait $WD 2>/dev/null || true
rm -f "$GUICFG"

# A log from before this launch means the game never started (e.g. the copy isn't registered with CWAN): no results.
if [ "$(stat -c %Y "$COPY/BepInEx/LogOutput.log" 2>/dev/null || echo 0)" -lt "$launched" ]; then
  echo "[mhtest] RESULT FAIL: the game didn't start; LogOutput.log is older than this launch ($(tail -1 "$RUN/play.out" | cut -c1-160))" > "$RUN/log.txt"
else
  cp "$COPY/BepInEx/LogOutput.log" "$RUN/log.txt"
fi
[ -d "$COPY/BepInEx/mhshots" ] && cp -a "$COPY/BepInEx/mhshots/." "$RUN/" 2>/dev/null || true
restore_plugins
put_saves after-$LABEL "$BK/saves-$NAME.pristine.tar.gz"
cp "$LAST_SAVES_BAK" "$RUN/saves-after.tar.gz"
echo "the run's saves: $RUN/saves-after.tar.gz (a SEED for the next run)"
if [ "$(real_sums)" != "$REAL_BEFORE" ]; then
  echo "!!! REAL STEAM SAVES CHANGED. Backup from before: real-steam-saves-before-mh-$LABEL.bak-$tsr.tar.gz"
  diff <(echo "$REAL_BEFORE") <(real_sums) | head -20
else
  echo "real Steam saves unchanged"
fi
grep -E "Game version|Multiple Houses\]|mhtest\] (PASS|FAIL|RESULT)|Exception" "$RUN/log.txt" | cut -c1-400 | head -300
