#!/usr/bin/env bash
# Runs Gleaner's in-game tests (Tests/InGame) in the installed game, and prints the results.
#
#   scripts/test-in-game.sh
#
# The game runs with its own data folder (.test-data/ in this repository), so it never touches the
# player's saves, settings or mod list. Its log still goes to the usual place (Player.log, with the
# player's previous log kept as Player-prev.log). Only Core, the installed expansions, Gleaner and the test
# runner are active there. The game opens a window for a minute or two, starts a quick test map,
# runs the tests, writes .test-data/GleanerTestResults.txt and quits.
#
# Needs RimWorld 1.7 and the .NET SDK. The game is looked for in Steam's default macOS location;
# set RIMWORLD_APP to the RimWorld.app elsewhere. Exits non-zero when a test fails.
set -euo pipefail

repository="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
game_app="${RIMWORLD_APP:-$HOME/Library/Application Support/Steam/steamapps/common/RimWorld/RimWorld.app}"
game_folder="$(dirname "$game_app")"
mods_folder="$game_folder/Mods"
data_folder="$repository/.test-data"
results="$data_folder/GleanerTestResults.txt"
game_log="$HOME/Library/Application Support/Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log"
timeout_seconds="${GLEANER_TEST_TIMEOUT:-600}"

if [ ! -x "$game_app/Contents/MacOS/RimWorld" ]; then
  echo "error: RimWorld not found at $game_app; set RIMWORLD_APP." >&2
  exit 2
fi

# pgrep reads a pattern, so characters such as the brackets in "RimWorld (test)" are escaped.
game_pattern=$(printf '%s' "$game_app/Contents/MacOS/RimWorld" | sed 's/[][\.*^$(){}?+|]/\\&/g')
if pgrep -f "$game_pattern" > /dev/null; then
  echo "error: RimWorld is already running; close it first." >&2
  exit 2
fi

export DOTNET_ROOT="${DOTNET_ROOT:-/opt/homebrew/opt/dotnet/libexec}"
echo "Building"
dotnet build "$repository/Source/Gleaner.csproj" -c Release -nologo -v quiet
dotnet build "$repository/Tests/InGame/Gleaner.Tests.InGame.csproj" -c Release -nologo -v quiet

# The game only finds mods in its own Mods folder. Gleaner may already be linked there for
# development; the test runner is linked only for the length of the run.
cleanup=()
link_mod() {
  local name=$1 target=$2
  if [ -e "$mods_folder/$name" ] || [ -L "$mods_folder/$name" ]; then
    if [ "$(readlink "$mods_folder/$name")" != "$target" ]; then
      echo "error: $mods_folder/$name exists and isn't a link to $target." >&2
      exit 2
    fi
    return
  fi
  ln -s "$target" "$mods_folder/$name"
  cleanup+=("$mods_folder/$name")
}
remove_links() {
  for link in "${cleanup[@]+"${cleanup[@]}"}"; do rm -f "$link"; done
}
trap remove_links EXIT
# Stopped early (Control-C, or a timeout from outside): close this run's game first, so the
# next run isn't refused for a game left running, then the links go on exit.
game=""
stop() {
  if [ -n "$game" ] && kill -0 "$game" 2> /dev/null; then
    kill "$game" 2> /dev/null || true
    wait "$game" 2> /dev/null || true
  fi
  exit 130
}
trap stop INT TERM
link_mod Gleaner "$repository"
link_mod GleanerTestRunner "$repository/Tests/InGame"

# A fresh data folder each run: no leftover saves, and the same starting point every time.
rm -rf "$data_folder"
mkdir -p "$data_folder/Config"

version=$(cat "$game_folder/Version.txt" 2> /dev/null || echo "1.7")
active="    <li>ludeon.rimworld</li>"
known=""
for about in "$game_folder"/Data/*/About/About.xml; do
  package=$(sed -n 's:.*<packageId>\(.*\)</packageId>.*:\1:p' "$about" | head -n 1 | tr '[:upper:]' '[:lower:]')
  [ -z "$package" ] || [ "$package" = "ludeon.rimworld" ] && continue
  active+=$'\n'"    <li>$package</li>"
  known+=$'\n'"    <li>$package</li>"
done
cat > "$data_folder/Config/ModsConfig.xml" << XML
<?xml version="1.0" encoding="utf-8"?>
<ModsConfigData>
  <version>$version</version>
  <activeMods>
$active
    <li>itrium.gleaner</li>
    <li>itrium.gleaner.testrunner</li>
  </activeMods>
  <knownExpansions>$known
  </knownExpansions>
</ModsConfigData>
XML

# Silent, and in development mode so errors show in the log with their stack traces.
cat > "$data_folder/Config/Prefs.xml" << XML
<?xml version="1.0" encoding="utf-8"?>
<PrefsData>
  <devMode>True</devMode>
  <volumeMaster>0</volumeMaster>
  <volumeGame>0</volumeGame>
  <volumeMusic>0</volumeMusic>
  <volumeAmbient>0</volumeAmbient>
  <runInBackground>True</runInBackground>
</PrefsData>
XML

echo "Running the tests in RimWorld (a game window opens; it closes by itself)"
"$game_app/Contents/MacOS/RimWorld" -savedatafolder="$data_folder" -quicktest \
  -"gleanertests=$repository" > "$data_folder/console.log" 2>&1 &
game=$!

waited=0
while kill -0 "$game" 2> /dev/null; do
  if [ "$waited" -ge "$timeout_seconds" ]; then
    kill "$game" 2> /dev/null || true
    echo "error: the game didn't finish within $timeout_seconds seconds. See $game_log." >&2
    exit 1
  fi
  sleep 2
  waited=$((waited + 2))
done

if [ ! -f "$results" ]; then
  echo "error: the game quit without writing results. See $game_log." >&2
  exit 1
fi

cat "$results"
if grep -q '^RESULT PASSED' "$results"; then
  exit 0
fi
exit 1
