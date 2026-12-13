#!/usr/bin/env bash
# Signs steamcmd in for scripts/upload-workshop.sh, which uploads releases to the Steam Workshop.
# Run it once, and again whenever that script reports a login problem.
#
# steamcmd keeps its saved login across several of its own files, so it only works where
# steamcmd left it: copying part of it elsewhere (another folder, or GitHub's machines) fails
# with "Cached credentials not found". So steamcmd gets one folder of its own on this Mac,
# readable only by you, and both scripts run it there. It's never the Steam app's folder, so the
# app's own login is never touched.
#
# Run it yourself in a terminal: steamcmd asks for the account's password and Steam Guard
# approval, which only you give. Needs steamcmd (brew install --cask steamcmd); the account name
# is read from the Keychain item gleaner-steam-username.
set -euo pipefail

folder="$HOME/Library/Application Support/Itrium/gleaner-steamcmd"
username=$(security find-generic-password -a itrium -s gleaner-steam-username -w)
mkdir -p "$folder"
chmod 700 "$folder"
steamcmd() { HOME="$folder" command steamcmd "$@"; }

steamcmd +login "$username" +quit

# Prove the saved login works without a password. The output goes to a file first: grep -q stops
# reading at its first match, and with pipefail on, that would read as a failed sign-in.
steamcmd +login "$username" +quit </dev/null >"$folder/check.log" 2>&1 || true
if ! grep -q 'Logging in using cached credentials' "$folder/check.log" \
  || ! grep -qE 'Waiting for user info\.\.\.OK|Logged in OK' "$folder/check.log"; then
  cat "$folder/check.log" >&2
  echo "Signing in again without a password didn't work." >&2
  exit 1
fi
rm -f "$folder/check.log"
echo "Signed in: scripts/upload-workshop.sh can upload now."
