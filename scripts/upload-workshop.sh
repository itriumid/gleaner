#!/usr/bin/env bash
# Uploads a published GitHub release of Gleaner to its Steam Workshop item, from this Mac.
#
#   scripts/upload-workshop.sh v0.1.0     upload that release
#   scripts/upload-workshop.sh --check    only sign in and out, to see that the saved login works
#
# It uploads the release's own Gleaner.zip, not a fresh build, so the Workshop gets exactly what
# GitHub offers, and keeps the Workshop page in step with the release: the title is About.xml's
# name, the preview is About/Preview.png, and the description is About.xml's description with the
# lines in scripts/workshop-links.txt (read at the release's tag) just above Ludeon's notice. Those
# links are for the Workshop page only; the mod itself carries no links to our own pages. Edits
# made to these on Steam are replaced by the next upload, so change the files instead. The release
# notes become the change note. Visibility is left alone: it's set on the Workshop page.
#
# Why from a Mac and not from GitHub Actions: a steamcmd login saved on one computer isn't
# accepted on GitHub's machines, and keeping the login off GitHub is safer anyway.
#
# steamcmd runs in its own folder, where scripts/steam-login.sh signed it in (see that script for
# why), so the Steam app's own folder is never touched. Needs steamcmd
# (brew install --cask steamcmd), gh, unzip and python3.
set -euo pipefail

account=itrium
repository=itriumid/gleaner
app_id=294100

if [ $# -ne 1 ]; then
  echo "Usage: $0 <tag, such as v0.1.0> | --check" >&2
  exit 2
fi
tag=$1

username=$(security find-generic-password -a "$account" -s gleaner-steam-username -w)
folder="$HOME/Library/Application Support/Itrium/gleaner-steamcmd"
if [ ! -d "$folder" ]; then
  echo "steamcmd isn't signed in yet: run scripts/steam-login.sh first." >&2
  exit 1
fi
steamcmd() { HOME="$folder" command steamcmd "$@"; }

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

commands=()
if [ "$tag" != "--check" ]; then
  echo "Getting $tag from GitHub..."
  gh release download "$tag" --repo "$repository" --pattern Gleaner.zip --dir "$work"
  unzip -q "$work/Gleaner.zip" -d "$work"
  gh release view "$tag" --repo "$repository" --json body --jq .body > "$work/notes.txt"
  gh api "repos/$repository/contents/scripts/workshop-links.txt?ref=$tag" \
    -H "Accept: application/vnd.github.raw" > "$work/links.txt"

  # Only a byte order mark and whitespace around the number are dropped: "123\n456" is rejected
  # rather than read as 123456, another item's number.
  id=$(sed '1s/^\xEF\xBB\xBF//' "$work/Gleaner/About/PublishedFileId.txt")
  id="${id#"${id%%[![:space:]]*}"}"
  id="${id%"${id##*[![:space:]]}"}"
  if ! [[ "$id" =~ ^[0-9]+$ ]]; then
    echo "About/PublishedFileId.txt should hold only the Workshop item's number, not '$id'." >&2
    exit 1
  fi
  # Files macOS leaves behind would reach every player, so the upload stops if any is there.
  junk=$(find "$work/Gleaner" \( -name .DS_Store -o -name '._*' -o -name __MACOSX \) -print)
  if [ -n "$junk" ]; then
    printf 'The release holds files macOS left behind; nothing was uploaded:\n%s\n' "$junk" >&2
    exit 1
  fi
  if [ ! -f "$work/Gleaner/About/Preview.png" ]; then
    echo "The release has no About/Preview.png." >&2
    exit 1
  fi

  # Writes the whole item file: About.xml's name and description with the XML escapes undone,
  # the links above Ludeon's notice, and every value in quotes for Valve's file format.
  python3 -I - "$work" "$id" "$tag" "$app_id" <<'PYTHON'
import re
import sys
import xml.etree.ElementTree as ElementTree
work, item, tag, app = sys.argv[1:5]
about = ElementTree.parse(f"{work}/Gleaner/About/About.xml").getroot()
name = about.findtext("name", "").strip()
description = about.findtext("description", "").strip()
if not name or not description:
    sys.exit("About.xml has no name or no description")
links = open(f"{work}/links.txt", encoding="utf-8").read().strip()
paragraphs = description.split("\n\n")
notice = [paragraphs.pop()] if paragraphs[-1].startswith("Portions of the materials") else []
description = "\n\n".join(paragraphs + ([links] if links else []) + notice)
notes = open(f"{work}/notes.txt", encoding="utf-8").read().strip()
# Release notes are Markdown; Steam's change notes use its own tags, so bold is carried over.
notes = re.sub(r"\*\*(.+?)\*\*", r"[b]\1[/b]", notes)
note = f"Gleaner {tag}\n\n{notes}"
def quoted(text):
    # steamcmd reads this file without escape sequences: a backslash stays a backslash, and a
    # straight double quote ends the value, so everything after it is lost (Steam then logs
    # "key name too long" and drops the rest of the file). Paired quotes become curly ones,
    # which read the same on the Workshop page; any other straight quote becomes a closing one.
    text = re.sub(r'"([^"\n]*)"', "\u201c\\1\u201d", text).replace('"', "\u201d")
    return '"' + text + '"'
fields = {
    "appid": app,
    "publishedfileid": item,
    "contentfolder": f"{work}/Gleaner",
    "previewfile": f"{work}/Gleaner/About/Preview.png",
    "title": name,
    "description": description,
    "changenote": note,
}
with open(f"{work}/item.vdf", "w", encoding="utf-8") as out:
    out.write('"workshopitem"\n{\n')
    for key, value in fields.items():
        out.write(f"\t{quoted(key)} {quoted(value)}\n")
    out.write("}\n")
PYTHON
  commands=(+workshop_build_item "$work/item.vdf")
  echo "Uploading $tag to Workshop item $id..."
fi

# steamcmd's exit code can't be trusted, so its output is checked too. No input: if the saved
# login doesn't work, it fails instead of asking for a password.
set +e
steamcmd +login "$username" ${commands[@]+"${commands[@]}"} +quit </dev/null 2>&1 | tee "$work/steamcmd.log"
status=${PIPESTATUS[0]}
set -e

if [ "$status" -ne 0 ] || ! grep -q 'Logging in using cached credentials' "$work/steamcmd.log" \
  || grep -qiE 'FAILED|ERROR|Login Failure|Steam Guard|password:' "$work/steamcmd.log"; then
  echo >&2
  if grep -q 'key name too long' "$work/steamcmd.log"; then
    # steamcmd still reports success, but it read the item file wrongly and dropped what follows.
    echo "Steam misread the item file: the Workshop page may now have a cut-off description and an empty change note. Fix the item file this script writes, then upload again." >&2
  else
    echo "That didn't work. If the log shows a login problem, run scripts/steam-login.sh for a fresh login, then try again." >&2
  fi
  exit 1
fi
if [ "$tag" = "--check" ]; then
  echo "The saved login works."
else
  echo "Uploaded $tag: https://steamcommunity.com/sharedfiles/filedetails/?id=$id"
fi
