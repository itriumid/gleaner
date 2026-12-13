#!/usr/bin/env bash
# Runs Gleaner's in-game tests (Tests/InGame) in a copy of the game, and prints the results.
#
#   scripts/test-in-game.sh
#   scripts/test-in-game.sh --preview   # sets up the Workshop preview scene and takes its screenshots
#
# The tests never touch the player's game, so it can keep running while they do:
# - The game itself is a copy in .test-game/ in this repository, made from the installed game the
#   first time and again whenever the installed game's version changes. Its Mods folder is its own.
# - Its data folder is .test-data/, made fresh each run, so the player's saves, settings and mod
#   list are never read or written. Only Core, the installed expansions, Harmony (the
#   Workshop copy, linked in), Gleaner and the test runner are active.
# - Its log is .test-data/Player.log, so the player's own Player.log is left alone.
# The test game opens a small window for a minute or two, starts a quick test map, runs the tests,
# writes .test-data/GleanerTestResults.txt and quits.
#
# Needs RimWorld 1.7, the Harmony mod and the .NET SDK. The installed game is looked for in Steam's default macOS
# location; set RIMWORLD_APP to the RimWorld.app elsewhere. Exits non-zero when a test fails.
set -euo pipefail

repository="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
installed_app="${RIMWORLD_APP:-$HOME/Library/Application Support/Steam/steamapps/common/RimWorld/RimWorld.app}"
installed_folder="$(dirname "$installed_app")"
game_folder="$repository/.test-game"
game_app="$game_folder/$(basename "$installed_app")"
mods_folder="$game_folder/Mods"
data_folder="$repository/.test-data"
results="$data_folder/GleanerTestResults.txt"
game_log="$data_folder/Home/Library/Application Support/Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log"
timeout_seconds="${GLEANER_TEST_TIMEOUT:-600}"
scene=()
screen_width=1280
screen_height=800
if [ "${1:-}" = "--preview" ]; then
  scene=(-gleanerpreview)
  screen_width=1920
  screen_height=1080
fi

if [ ! -x "$installed_app/Contents/MacOS/RimWorld" ]; then
  echo "error: RimWorld not found at $installed_app; set RIMWORLD_APP." >&2
  exit 2
fi

# Only another test run is in the way: the player's own game is a different copy.
# pgrep reads a pattern, so characters such as the brackets in "RimWorld (test)" are escaped.
game_pattern=$(printf '%s' "$game_app/Contents/MacOS/RimWorld" | sed 's/[][\.*^$(){}?+|]/\\&/g')
if pgrep -f "$game_pattern" > /dev/null; then
  echo "error: another test run's game is still running." >&2
  exit 2
fi

# The copy is brought in line with the installed game on every run, so the tests never run on an
# older game than the player's: Steam can update a game without changing its version number.
# The first run copies about 1 GB; later runs compare file sizes and dates and copy only what
# changed, which takes a second or two. Its Mods folder is left out: it holds only this script's links.
mkdir -p "$game_folder"
changed=$(rsync -a --delete --itemize-changes --exclude /Mods/ "$installed_folder/" "$game_folder/" | grep -c '^[<>c*]' || true)
if [ "$changed" -gt 0 ]; then
  echo "Brought the test copy of the game up to date: $changed files ($(cat "$game_folder/Version.txt" 2> /dev/null || echo "unknown version"))"
fi
mkdir -p "$mods_folder"

export DOTNET_ROOT="${DOTNET_ROOT:-/opt/homebrew/opt/dotnet/libexec}"
echo "Building"
dotnet build "$repository/Source/Gleaner.csproj" -c Release -nologo -v quiet
dotnet build "$repository/Tests/InGame/Gleaner.Tests.InGame.csproj" -c Release -nologo -v quiet

# The game only finds mods in its own Mods folder: the copy's, linked only for the length of the run.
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
# Gleaner requires Harmony: the Workshop copy is linked in, never copied. Set HARMONY_MOD to a
# Harmony mod folder elsewhere.
harmony_mod="${HARMONY_MOD:-}"
if [ -z "$harmony_mod" ]; then
  workshop="$(dirname "$(dirname "$installed_folder")")/workshop/content/294100"
  for about in "$workshop"/*/About/About.xml; do
    if grep -qi '<packageId>brrainz.harmony</packageId>' "$about" 2> /dev/null; then
      harmony_mod="$(dirname "$(dirname "$about")")"
      break
    fi
  done
fi
if [ -z "$harmony_mod" ] || [ ! -f "$harmony_mod/About/About.xml" ]; then
  echo "error: Harmony not found; subscribe to it on the Workshop, or set HARMONY_MOD." >&2
  exit 2
fi
link_mod Harmony "$harmony_mod"
link_mod Gleaner "$repository"
link_mod GleanerTestRunner "$repository/Tests/InGame"

# A fresh data folder each run: no leftover saves, and the same starting point every time.
rm -rf "$data_folder"
mkdir -p "$data_folder/Config"

version=$(cat "$game_folder/Version.txt" 2> /dev/null || echo "1.7")
active="    <li>ludeon.rimworld</li>"$'\n'"    <li>brrainz.harmony</li>"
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

# Silent, and in development mode so errors show in the log with their stack traces. The learning
# helper is off, so it covers nothing in the screenshots the tests take.
cat > "$data_folder/Config/Prefs.xml" << XML
<?xml version="1.0" encoding="utf-8"?>
<PrefsData>
  <devMode>True</devMode>
  <volumeMaster>0</volumeMaster>
  <volumeGame>0</volumeGame>
  <volumeMusic>0</volumeMusic>
  <volumeAmbient>0</volumeAmbient>
  <runInBackground>True</runInBackground>
  <fullscreen>False</fullscreen>
  <screenWidth>$screen_width</screenWidth>
  <screenHeight>$screen_height</screenHeight>
  <uiScale>1</uiScale>
  <adaptiveTrainingEnabled>False</adaptiveTrainingEnabled>
</PrefsData>
XML

echo "Running the tests in RimWorld $(cat "$game_folder/Version.txt" 2> /dev/null) (a small window opens; it closes by itself)"
# The game writes its log under the home folder, whatever the data folder, so the test game gets a
# home of its own inside the data folder. The player's own Player.log is then left alone.
mkdir -p "$data_folder/Home"
HOME="$data_folder/Home" "$game_app/Contents/MacOS/RimWorld" -savedatafolder="$data_folder" -quicktest \
  -"gleanertests=$repository" ${scene[@]+"${scene[@]}"} > "$data_folder/console.log" 2>&1 &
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
