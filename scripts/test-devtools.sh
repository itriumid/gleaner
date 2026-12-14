#!/usr/bin/env bash
# Runs Gleaner's DevTools tests (Tests/DevTools) in the test copy of the game, and prints Test.log.
#
#   scripts/test-devtools.sh
#   scripts/test-devtools.sh --where '<DevTools filter expression>'
#
# An optional second test path next to scripts/test-in-game.sh, which stays the suite every change
# must pass. It runs tests written for SmashPhil's DevTools (https://github.com/SmashPhil/DevTools),
# the in-game test framework other RimWorld modders use. DevTools isn't on NuGet yet, so it is
# cloned into .devtools/ at the commit below and built from source:
#
#   git clone https://github.com/SmashPhil/DevTools .devtools
#   git -C .devtools checkout <devtools_commit below>
#
# DevTools never ships with Gleaner. The test-only mod Tests/DevTools (never published) carries
# DevTools.dll and the tests; DevTools finds the tests in any loaded mod. The isolation is the same
# as scripts/test-in-game.sh: the game copy in .test-game/, its own Mods links for the length of the
# run, a fresh .test-data/ and a home folder inside it. Harmony, which both Gleaner and DevTools
# need, is the Workshop copy, linked in.
#
# Run scripts/test-in-game.sh once first: it makes and syncs .test-game/. Exits non-zero when a
# test fails or the run doesn't finish.
set -euo pipefail

# The DevTools commit these tests are written against. Move it on purpose, after reading what
# changed upstream: DevTools is still in development and its interface may change.
devtools_commit=ff7beb898cc5da3b011829a45d585c135d04f9c0

repository="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
installed_app="${RIMWORLD_APP:-$HOME/Library/Application Support/Steam/steamapps/common/RimWorld/RimWorld.app}"
installed_folder="$(dirname "$installed_app")"
game_folder="$repository/.test-game"
game_app="$game_folder/$(basename "$installed_app")"
mods_folder="$game_folder/Mods"
data_folder="$repository/.test-data"
home_folder="$data_folder/Home"
devtools="$repository/.devtools"
host_package=itrium.gleaner.devtoolstests
timeout_seconds="${GLEANER_TEST_TIMEOUT:-900}"
filter=()
if [ "${1:-}" = "--where" ]; then
  filter=(--where "$2")
fi

if [ ! -x "$game_app/Contents/MacOS/RimWorld" ]; then
  echo "error: no test copy of the game at $game_app; run scripts/test-in-game.sh first." >&2
  exit 2
fi
if [ ! -f "$devtools/DevTools/DevTools.csproj" ]; then
  echo "error: DevTools isn't cloned; see the top of $0." >&2
  exit 2
fi
if [ "$(git -C "$devtools" rev-parse HEAD)" != "$devtools_commit" ]; then
  echo "error: .devtools/ isn't at the pinned commit: git -C .devtools fetch && git -C .devtools checkout $devtools_commit" >&2
  exit 2
fi

# The Workshop copy of Harmony, found the same way as in scripts/test-in-game.sh. Set HARMONY_MOD
# to a Harmony mod folder elsewhere.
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

game_pattern=$(printf '%s' "$game_app/Contents/MacOS/RimWorld" | sed 's/[][\.*^$(){}?+|]/\\&/g')
if pgrep -f "$game_pattern" > /dev/null; then
  echo "error: another test run's game is still running." >&2
  exit 2
fi

export DOTNET_ROOT="${DOTNET_ROOT:-/opt/homebrew/opt/dotnet/libexec}"
echo "Building"
# Two of DevTools' build defaults are overridden from here, so the clone stays unedited:
# - its output folder is its clone's parent's 1.7/Assemblies, which here is Gleaner's own; it
#   goes to .devtools/out/ instead, so DevTools.dll can never be packaged with Gleaner;
# - its reference package floats to the newest 1.7 build, unstable ones included; it compiles
#   against the test copy's own game assemblies instead, the exact version the tests run on.
#   They are read in place and never copied or committed.
dotnet build "$devtools/DevTools/DevTools.csproj" -c Release -nologo -v quiet \
  "-p:OutDir=$devtools/out/" -p:UseKrafsPackageRef=false "-p:RefDir=$game_app/Contents/MacOS/"
dotnet build "$repository/Source/Gleaner.csproj" -c Release -nologo -v quiet
dotnet build "$repository/Tests/DevTools/Gleaner.Tests.DevTools.csproj" -c Release -nologo -v quiet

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
game=""
stop() {
  if [ -n "$game" ] && kill -0 "$game" 2> /dev/null; then
    kill "$game" 2> /dev/null || true
    wait "$game" 2> /dev/null || true
  fi
  exit 130
}
trap stop INT TERM
mkdir -p "$mods_folder"
link_mod Harmony "$harmony_mod"
link_mod Gleaner "$repository"
link_mod GleanerDevToolsTests "$repository/Tests/DevTools"

rm -rf "$data_folder"
mkdir -p "$data_folder/Config" "$home_folder"
# DevTools writes Test.log into the game's persistent data folder, which on macOS is
# ~/Library/Application Support/ludeon.rimworld under the home the game sees, and doesn't make
# the folder: without it the test runner throws on its first frame and the game never quits.
mkdir -p "$home_folder/Library/Application Support/ludeon.rimworld"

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
    <li>$host_package</li>
  </activeMods>
  <knownExpansions>$known
  </knownExpansions>
</ModsConfigData>
XML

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
  <screenWidth>1280</screenWidth>
  <screenHeight>800</screenHeight>
  <uiScale>1</uiScale>
  <adaptiveTrainingEnabled>False</adaptiveTrainingEnabled>
</PrefsData>
XML

echo "Running the DevTools tests in RimWorld $version (a small window opens; it closes by itself)"
started=$(date +%s)
# No -quicktest: DevTools generates its own world and map.
HOME="$home_folder" "$game_app/Contents/MacOS/RimWorld" -savedatafolder="$data_folder" \
  --pid "$host_package" --test --exit --no-audio ${filter[@]+"${filter[@]}"} > "$data_folder/console.log" 2>&1 &
game=$!

waited=0
while kill -0 "$game" 2> /dev/null; do
  if [ "$waited" -ge "$timeout_seconds" ]; then
    kill "$game" 2> /dev/null || true
    echo "error: the game didn't finish within $timeout_seconds seconds." >&2
    exit 1
  fi
  sleep 2
  waited=$((waited + 2))
done
wait "$game" && status=0 || status=$?
echo "The game ran for $(( $(date +%s) - started )) seconds and exited with $status."

test_log=$(find "$data_folder" -name Test.log -print -quit)
if [ -z "$test_log" ]; then
  echo "error: no Test.log under $data_folder." >&2
  exit 1
fi
echo "$test_log"
cat "$test_log"
if grep -Eq 'Tests finished in [0-9]+ ms with 0 Failed, [1-9][0-9]* Passed' "$test_log"; then
  exit 0
fi
exit 1
