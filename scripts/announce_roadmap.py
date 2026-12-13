#!/usr/bin/env python3
"""Posts a change to Gleaner's roadmap (a GitHub milestone) in #mod-updates on Itrium's Discord server.

    python3 scripts/announce_roadmap.py <event.json> [--dry-run]

<event.json> is a GitHub `milestone` event payload. The webhook address comes from the
DISCORD_MOD_UPDATES_WEBHOOK environment variable and is never printed. With --dry-run, the message
is printed instead of sent. Standard library only. It notifies nobody.
"""
import argparse
import json
import os
import sys
import urllib.error
import urllib.request

PINK = 0xFEBFCA  # Rhodonite's pastel pink, the brand's accent.
MILESTONES = "https://github.com/itriumid/gleaner/milestones"
# What happened to the milestone, in the players' words. Other actions aren't announced.
WHAT_HAPPENED = {
    "created": "planned",
    "edited": "updated",
    "closed": "done",
    "opened": "back in progress",
    "deleted": "dropped",
}


def message(event):
    action = event.get("action")
    if action not in WHAT_HAPPENED:
        return None
    milestone = event["milestone"]
    lines = [milestone.get("description") or ""]
    if action != "deleted":
        done, left = milestone.get("closed_issues", 0), milestone.get("open_issues", 0)
        if done or left:
            lines.append(f"{done} of {done + left} done.")
    lines.append(f"[The whole roadmap]({MILESTONES})")
    return {
        "username": "Gleaner",
        "embeds": [{
            "title": f"Roadmap: {milestone['title']} {WHAT_HAPPENED[action]}",
            "url": milestone.get("html_url") or MILESTONES,
            "color": PINK,
            "description": "\n\n".join(line for line in lines if line),
        }],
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
        sys.exit(f"Discord refused the post ({error.code}): {error.read().decode(errors='replace')[:500]}")


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("event", help="a GitHub milestone event payload, as JSON")
    parser.add_argument("--dry-run", action="store_true", help="print the message instead of sending it")
    arguments = parser.parse_args()
    with open(arguments.event) as file:
        payload = message(json.load(file))
    if payload is None:
        print("Nothing to announce for this kind of change.")
        return
    if arguments.dry_run:
        print(json.dumps(payload, indent=2, ensure_ascii=False))
        return
    webhook = os.environ.get("DISCORD_MOD_UPDATES_WEBHOOK")
    if not webhook:
        sys.exit("DISCORD_MOD_UPDATES_WEBHOOK isn't set. See the comment at the top of the workflow.")
    send(payload, webhook)
    print(f"Announced {payload['embeds'][0]['title']} on Discord.")


if __name__ == "__main__":
    main()
