#!/usr/bin/env python3
"""Posts a published release to Itrium's Discord server, in #updates and #mod-updates.

    python3 scripts/announce_release.py <release.json> [--dry-run]

<release.json> is a GitHub release object: the event payload's `release` in a workflow, or
`gh api repos/itriumid/gleaner/releases/tags/<tag>` by hand. The webhook addresses come from
the DISCORD_RELEASES_WEBHOOK (#updates, every free thing Itrium makes) and
DISCORD_MOD_UPDATES_WEBHOOK (#mod-updates, Itrium's RimWorld mods) environment variables and
are never printed. With --dry-run, the
message is printed instead of sent. Standard library only.

It notifies nobody: the post is news, not a call to test. Run it from the repository's root:
the Steam Workshop link comes from About/PublishedFileId.txt, once the mod has one.
"""
import argparse
import json
import os
import re
import sys
import urllib.error
import urllib.request
from pathlib import Path

NAME = "Gleaner: Carcasses & Corpses"
PAGE = "github.com/itriumid/gleaner"
PINK = 0xFEBFCA  # Rhodonite's pastel pink, the brand's accent.
DESCRIPTION_LIMIT = 4096  # Discord's limit for an embed's description.
# (what people call it, a pattern matching the release file's whole name)
DOWNLOADS = [
    ("Download the zip", r"Gleaner\.zip"),
]
# Written by the game on the mod's first Workshop upload, then committed.
WORKSHOP_ID_FILE = Path("About/PublishedFileId.txt")


def also():
    """Links that aren't release files, shown after the downloads."""
    found = []
    if WORKSHOP_ID_FILE.is_file():
        workshop_id = WORKSHOP_ID_FILE.read_text().strip()
        if workshop_id.isdigit():
            found.append(("Steam Workshop", f"https://steamcommunity.com/sharedfiles/filedetails/?id={workshop_id}"))
    found.append(("Bugs and ideas", "https://discord.gg/ARpBjrD77C"))
    return found


def notes(body, url):
    """The release notes in Discord's markdown: headings become bold lines (embeds don't
    show headings), and GitHub's own footer lines go."""
    lines = []
    skipping = False
    for line in (body or "").replace("\r\n", "\n").split("\n"):
        heading = re.match(r"^#{1,6}\s+(.*)$", line)
        if heading:
            title = heading.group(1).strip()
            skipping = title.lower() == "new contributors"
            if skipping or title.lower() == "what's new" or title.lower() == "what's changed":
                continue  # The embed's title already says it.
            line = f"**{title}**"
        if skipping or line.startswith("**Full Changelog**"):
            continue
        # GitHub's generated notes credit an author on every line; the pull request is enough.
        line = re.sub(r" by @[\w-]+ in https://github\.com/[^/\s]+/[^/\s]+/pull/(\d+)", r" (#\1)", line)
        lines.append(line)
    text = re.sub(r"\n{3,}", "\n\n", "\n".join(lines)).strip()
    if len(text) <= DESCRIPTION_LIMIT:
        return text
    more = f"\n\n[Read the rest on GitHub]({url})"
    cut = text[: DESCRIPTION_LIMIT - len(more)]
    # End at a whole line, so a bullet or a link is never cut in half. If not even the first
    # line fits, the link to the rest is all there is.
    end = cut.rfind("\n")
    if end < 0:
        return more.strip()
    return cut[:end].rstrip() + more


def links(assets):
    found = []
    for label, pattern in DOWNLOADS:
        asset = next((a for a in assets if re.fullmatch(pattern, a["name"])), None)
        if asset:
            found.append(f"[{label}]({asset['browser_download_url']})")
    found += [f"[{label}]({url})" for label, url in also()]
    return " · ".join(found)


def message(release):
    embed = {
        "title": release["name"] or f"{NAME} {release['tag_name']}",
        "url": release["html_url"],
        "color": PINK,
        "description": notes(release.get("body"), release["html_url"]),
        "footer": {"text": PAGE},
    }
    if release.get("published_at"):
        embed["timestamp"] = release["published_at"]
    found = links(release.get("assets", []))
    if found:
        embed["fields"] = [{"name": "Get it", "value": found}]
    return {
        "username": "Gleaner",
        "embeds": [embed],
        # Nobody is notified: never @everyone or a role by accident.
        "allowed_mentions": {"parse": []},
    }


def send(payload, webhook):
    request = urllib.request.Request(webhook + "?wait=true", data=json.dumps(payload).encode(), method="POST",
                                     headers={"Content-Type": "application/json", "User-Agent": "gleaner"})
    try:
        with urllib.request.urlopen(request, timeout=30):
            pass
    except urllib.error.HTTPError as error:
        # The error body is Discord's explanation; the address itself is never shown.
        sys.exit(f"Discord refused the announcement ({error.code}): {error.read().decode(errors='replace')[:500]}")


# Each channel and the environment variable holding its webhook address.
CHANNELS = {"updates": "DISCORD_RELEASES_WEBHOOK", "mod-updates": "DISCORD_MOD_UPDATES_WEBHOOK"}


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("release", help="a GitHub release object, as JSON")
    parser.add_argument("--dry-run", action="store_true", help="print the message instead of sending it")
    parser.add_argument("--channel", choices=sorted(CHANNELS) + ["both"], default="both",
                        help="where to post; one channel only to retry after the other already has it")
    arguments = parser.parse_args()
    with open(arguments.release) as file:
        release = json.load(file)
    if release.get("draft"):
        sys.exit("That release is still a draft. Publish it first.")
    payload = message(release)
    if arguments.dry_run:
        print(json.dumps(payload, indent=2, ensure_ascii=False))
        return
    channels = sorted(CHANNELS) if arguments.channel == "both" else [arguments.channel]
    missing = [CHANNELS[channel] for channel in channels if not os.environ.get(CHANNELS[channel])]
    if missing:
        sys.exit(f"{' and '.join(missing)} must be set. See the comment at the top of the workflow.")
    for channel in channels:
        # Posted one at a time and reported as it goes, so a failure says which channel to retry.
        send(payload, os.environ[CHANNELS[channel]])
        print(f"Announced {payload['embeds'][0]['title']} in #{channel}.")


if __name__ == "__main__":
    main()
