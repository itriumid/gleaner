# Gleaner: design

Gleaner: Carcasses & Corpses, `itrium.gleaner`. Gleaning is gathering what was left behind in the field, which is what this mod does.

Status: agreed on 2026-12-13; 0.1.0 and 0.1.1 are released. The 0.2.0 features (messages, letters, the lost-to-rot count) were settled on 2026-12-14 and are built, not yet released.

## The problem

Wild animals die all over the map: killed by predators, by disease, by cold, by toxic fallout. Their carcasses are forbidden, nobody notices them, and the meat rots. The same happens to our own hunting kills when the hunter gets pulled away, to the leftovers of a manhunter pack, and to carcasses waiting in a warm stockpile for a butcher who never comes.

The mod makes sure we notice in time, and optionally allows those carcasses for us.

## Why another mod

The closest mod, Allow Dead Animals, has been removed from the Steam Workshop and stops at RimWorld 1.6. It only unforbids predator kills on a timer, and it does that work on a background thread, which is unsafe. Allow Tool needs a button press, so we still have to notice first. Nothing we found tells us _which_ carcasses are about to rot and _why_ nobody is dealing with them. That is our angle.

## Rules this mod follows

These are the standing rules for every Itrium RimWorld mod.

1. **Performance comes first.** It outranks features. Every feature states its cost.
2. **Minimal risk of conflicts.** The game's own extension points first. Harmony patches only where there is none, as prefixes or postfixes, and never on anything that runs during play without a measured reason. Gleaner has one, on loading (see Detect below).
3. **Not a copy.** Every feature earns its place against what already exists.
4. **RimWorld 1.7 and later only,** built for the Waylith engine (`net10.0`).
5. **Everything configurable,** with sensible defaults.
6. **Every setting explains itself:** what it does, what triggers it, what it costs, and what happens when it is off.
7. **Same behavior on every system and device:** Windows, macOS and Linux; desktops, laptops, Steam Deck, Legion Go and other handhelds.
8. **MIT license,** published under Itrium.

## How it works

Three stages, and each one only runs when there is something to do.

1. **Detect.** We add a small component to every flesh corpse type (the types for races we handle; never mechanoids). The game generates corpse types in code, not from XML, and gives them their own components as it does; a Harmony postfix on that step (`DefGenerator.GenerateImpliedDefs_PreResolve`) adds ours at the same moment, so it goes through the game's reference resolving and definition checks like the game's own. It runs only while the game loads. (Version 0.1.0 added it later, from startup code, which skipped those steps; harmless for this component, but the wrong place to change a definition.) The component tells us when a corpse appears (a death, or a carcass put down after hauling) and when it leaves the map (picked up, butchered, eaten, destroyed, buried). Corpses already in a save get the component too when the save loads. We keep a short list of carcasses that matter. Nothing scans the map, ever.
2. **Decide.** The game places a new corpse _before_ it forbids it, so we cannot decide at the moment it appears. Instead we decide on the corpse's next rare tick: the game already ticks every corpse every 250 ticks (about 4 seconds at normal speed) to rot it, and our component rides along on that tick. Each carcass runs through the filters cheapest first, stopping at the first one that rejects it. Carcasses held back by a check that can change (a predator still eating, a hostile nearby) are checked again on a later rare tick, and every tracked carcass caches its time until rot on the same tick, so nothing else has to calculate it.
3. **Show.** The alert, messages and letters read the list we already keep. None of them searches for anything.

No class of ours is written into a save, so the mod can be added to or removed from a running game without errors. The game writes every map and game component into the save by class name and logs an error for each one it can no longer find, so the list of carcasses is kept beside each map instead of in a map component; it is rebuilt as corpses spawn when a save loads. Each carcass saves only what can't be worked out again after loading: whether Gleaner meant it to be allowed, and whether the player forbade it or a predator was eating it. Without them, a carcass the player forbade looks like one the game forbade, and loading would allow it. They are plain values on the corpse, written only when set; without Gleaner the game skips them. The in-game tests check that a save holds no class of Gleaner's, and that the player's forbid survives saving and loading. Anything we want to keep across saves later (such as the count in feature 7) has to respect this, or knowingly give it up.

### Work done during play

| Work                                                               | When                                                                                       | Cost                                        |
| ------------------------------------------------------------------ | ------------------------------------------------------------------------------------------ | ------------------------------------------- |
| Add or remove a carcass from our list                              | A corpse appears or leaves the map                                                         | Tiny                                        |
| Rare-tick visit (first decision, rechecks, caching time until rot) | The game's own rare tick of each corpse with our component; most visits return at once     | Tiny                                        |
| Filters                                                            | Once per new carcass, then on rechecks for waiting ones                                    | Tiny to Moderate, depending on which are on |
| Alert label and urgency                                            | Every 24 frames, when the game recalculates our alert; reads the cached list only          | Tiny                                        |
| Alert tooltip                                                      | Only while the player hovers over the alert                                                | Tiny                                        |
| Message and letter grouping                                        | One number comparison each time the game updates its alerts, only while a group is pending | Tiny                                        |

There is no per-frame work and no timer of our own for deciding or rechecking: that work rides on the game's existing corpse tick. The message and letter grouping window can't ride on that tick, because allowed carcasses are often hauled away before the window closes and a group with no carcass left would never be sent. It rides on the game's alert update instead, which runs a few times a second during play, saves nothing, and is skipped only in a game's first 600 ticks and under the tutorial storyteller (a pending group waits until then). It is idle unless a group is pending.

## Features

### 1. Detection

The base every other feature uses. It has no setting on purpose: switched off, the mod would do nothing, and if every other section is off it costs next to nothing.

### 2. Auto-allow (on by default)

Unforbids carcasses that pass the filters. The filters, in the order they run:

| Filter                                 | Default                              | Cost                                   | Notes                                                                                                                                                                                                                                                                                                                                                                      |
| -------------------------------------- | ------------------------------------ | -------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Corpse type                            | Animal on, insect off, humanlike off | Free                                   | Insect meat upsets most colonists; humanlike needs cannibalism                                                                                                                                                                                                                                                                                                             |
| Species ignore list                    | Empty                                | Free                                   | "Never bother me about squirrels"                                                                                                                                                                                                                                                                                                                                          |
| Size measure                           | Body size                            | Free (body size) or Small (meat yield) | Body size is already stored; meat yield is a game calculation                                                                                                                                                                                                                                                                                                              |
| Minimum size                           | To be tuned in testing               | Free                                   |                                                                                                                                                                                                                                                                                                                                                                            |
| Not in unexplored (fogged) area        | On                                   | Free                                   |                                                                                                                                                                                                                                                                                                                                                                            |
| Area                                   | Anywhere                             | Free                                   | Anywhere, or only inside an area the player paints (a "hunting grounds" area). The home area is pointless here: the game never forbids corpses inside it                                                                                                                                                                                                                   |
| Predator still eating                  | On                                   | Tiny                                   | Its own toggle. On: wait until the predator is done, since a wild predator forbids its kill again when it starts eating and keeps eating until it is 90 percent full; a predator robbed of its kill also stays hungry and hunts again, possibly our livestock. Off: allow right away; the predator may forbid it again, and the alert then shows "forbidden by a predator" |
| Hostiles nearby                        | On, with a radius                    | Small                                  | Don't send colonists toward danger                                                                                                                                                                                                                                                                                                                                         |
| Reachable by a colonist                | On                                   | Moderate, cached by the game           | Runs last, only when everything above passed                                                                                                                                                                                                                                                                                                                               |
| Recheck interval for waiting carcasses | Every few rare ticks, to be tuned    | Tiny                                   | The only setting that changes how often we do work                                                                                                                                                                                                                                                                                                                         |

### 3. Alert (on by default)

The main feature: a standing alert in the right-hand column, not a message that scrolls away.

**Scope.** By default the alert covers any carcass that will rot before anyone uses it. Each part is its own toggle:

| Part                                                                | Default |
| ------------------------------------------------------------------- | ------- |
| Deaths the colony did not cause (predators, disease, cold, fallout) | On      |
| Our own hunting kills nobody hauled                                 | On      |
| Manhunter and raid leftovers                                        | On      |
| Carcasses in storage that is not cold enough to stop rot            | On      |
| Our own dead colony animals                                         | Off     |

Carcasses that are frozen never appear, because the game's rot timer already accounts for temperature. Mechanoids are out of scope entirely: they do not rot and give no meat.

**Label.** Short, because the alert column has a fixed width and translations run longer:

```
Carcasses rotting (4)
```

**Tooltip.** Built only while hovering:

```
These carcasses will rot before anyone uses them.

  Muffalo        rots in 5h    waiting: predator eating
  Deer ×2        rots in 11h   allowed, no hauler yet
  Boomalope      rots in 1d    unreachable

Click to jump to the most urgent; click again for the next.
```

The reason column tells the player _why_ nobody is dealing with a carcass, and so what to do about it. It reads what the filters already recorded, so it costs nothing extra.

**Clicking.** The game cycles through the alert's targets in the order we give them. We sort by soonest rot, so the first click goes to the most urgent carcass. Targets can sit on other maps (gravship maps, a second colony).

**Urgency.**

| State  | When                          | Looks like                                                    |
| ------ | ----------------------------- | ------------------------------------------------------------- |
| Hidden | Nothing rots within X hours   | Nothing                                                       |
| Normal | Something rots within X hours | Standard alert                                                |
| Urgent | Something rots within Y hours | Soft amber tint, most urgent carcass listed and visited first |

The alert stays at the game's normal priority even when urgent. The game rings a bell and bounces any alert that _starts_ at high priority, and a mod cannot turn that off without a patch, so high priority is an opt-in setting that brings the bell with it.

We do not use the red critical style by default. The game keeps that for things like a colonist needing rescue; using it for meat would teach players to ignore red. When a player turns it on, we only borrow the pulsing red background; we never build on the game's critical alert class, which also posts a large threat message every time it starts. Color is never the only signal: urgent carcasses also come first in the list and say how long they have.

**Alert settings.**

| Setting                                                                                       | Default                                                 | Cost  |
| --------------------------------------------------------------------------------------------- | ------------------------------------------------------- | ----- |
| Show when rotting within X hours                                                              | Always (as soon as a carcass is unclaimed), to be tuned | Free  |
| Urgent within Y hours                                                                         | About 12 hours, to be tuned                             | Free  |
| Minimum size before showing                                                                   | Same as auto-allow                                      | Free  |
| Group the same species on one line                                                            | On                                                      | Free  |
| Show the reason column                                                                        | On                                                      | Free  |
| Show meat yield in the tooltip                                                                | Off                                                     | Small |
| Urgent tint color                                                                             | Game's amber, with "Reset to game default"              | Free  |
| Raise to high priority when urgent (the game then bounces it and rings a bell when it starts) | Off                                                     | Free  |
| Use the red critical style when urgent                                                        | Off                                                     | Free  |

Colors use the game's own color picker (`Widgets.ColorSelector`, `Dialog_ChooseColor`).

### 4. Notification choice

One setting at the top of the notifications section:

**Notify me with:** Alert only (default) · Letters only · Alert and letters · Nothing

- **Letters only** loosens the letter thresholds to "any carcass that passes the filters", because letters are then the only warning. The player can raise them again.
- **Alert and letters** has a sub-option, "Hide lettered carcasses from the alert" (on), so the two do not overlap even then.
- **Nothing** leaves auto-allow working silently.

### 5. Message per carcass (off by default)

A log of what the mod did, separate from the warning channels above.

| Setting                 | Default                                                               | Cost |
| ----------------------- | --------------------------------------------------------------------- | ---- |
| Fire when               | A carcass is auto-allowed (other choices: first seen, becomes urgent) | Tiny |
| Group window            | One in-game hour                                                      | Tiny |
| Minimum size            | Same as the alert                                                     | Free |
| Skip our own kills      | On                                                                    | Free |
| Keep in the History tab | Off                                                                   | Free |

Messages use the game's silent type (`SilentInput`): no sound, the plain look. The game has no silent event type; every event type plays a sound. We don't define a message type of our own either: a message kept in the History tab is saved with its type, so a type of ours would leave saves pointing at a missing type once Gleaner is removed. Grouped, they read:

```
Allowed 12 carcasses.        (clicking jumps to the first of them)
Allowed a muffalo carcass.
```

Clicking a message jumps to its first target only; the game gives a message no way to cycle. The alert is the way to visit every carcass.

### 6. Letters (off by default)

Letters stay until dismissed, so they are for carcasses worth stopping for. Letters as a whole are off by default; once a player turns them on, the first two triggers start on. Any one trigger is enough:

| Trigger                                                            | Default once letters are on   | Cost |
| ------------------------------------------------------------------ | ----------------------------- | ---- |
| Large carcass, at or above a body size                             | On, body size 3, configurable | Free |
| A valuable body part when butchered (thrumbo horn, elephant tusks) | On                            | Tiny |
| Our own species list                                               | Empty                         | Free |

**Body size 3** is rhinoceros-sized and up: ten kinds across Core, the expansions and Vanilla Animals Expanded (rhinoceros, the elephants, thrumbos, megasloth, mastodon, giraffe, mega wolverine, anaconda). At 2.4 the herd animals join in (muffalo, cows, bison, horses: 18 kinds), so one dead herd would make letters routine; at 4 only six giants remain. Body size is the species' size times its life stage's factor, so a young animal is smaller: a juvenile thrumbo is 2 (4 × 0.5) and stays under 3, and only adults count as large. The threshold costs nothing: one comparison against a number the game already stores.

**Valuable body parts** don't come from the animal's own definition but from its kind's life stage (`PawnKindDef.lifeStages[].butcherBodyPart`), which the game hands out when butchering, depending on the animal's age and sex, and only while that body part isn't missing (a thrumbo whose horn was shot off yields no horn). We read the same thing for the carcass's current age and sex, and check the part is still there. Today only four animals have one (elephant, thrumbo, mastodon, alpha thrumbo), all also above body size 3, so this trigger matters for other mods' smaller animals.

Other letter settings:

| Setting                                                                                                                         | Default          | Cost                                                                                                     |
| ------------------------------------------------------------------------------------------------------------------------------- | ---------------- | -------------------------------------------------------------------------------------------------------- |
| Cause of death in the letter                                                                                                    | On               | Small, only for carcasses that get a letter. Only if it can be done without patching; see open questions |
| Remove the letter once the carcass is gone (hauled, butchered, eaten, rotted); a grouped letter once all its carcasses are gone | On               | Tiny: we already get that event, then look through the letter stack                                      |
| Group window                                                                                                                    | Same as messages | Tiny                                                                                                     |

Letters use the blue positive type, because free meat is good news. They are the game's own letter class (`LetterMaker.MakeLetter`), never one of ours: the game saves letters, in the letter stack and in the History tab, by class name, so a class of ours would break clean removal. The link from a letter to its carcasses isn't saved either. To remove a letter, or to avoid sending a second one for the same carcass after loading, Gleaner looks through the game's letter stack (usually a handful of letters) for a positive letter pointing at that carcass; only when a carcass leaves the map or is first decided, and only with letters on.

```
Thrumbo carcass
A thrumbo has died near the north edge of the map. Its carcass has
been allowed and will rot in about 2 days. Butchering it yields a
thrumbo horn.
```

### 7. Carcasses lost to rot (off by default)

A count in the alert tooltip: "Lost to rot since you loaded this game: 3". It measures the problem we care about and shows whether the settings work. We know it reliably, because we see a carcass on our list turn rotten. Cost: free, a counter. It starts again at every load, and the label says so.

Decided on 2026-12-14 against keeping it across saves. Every way to do that breaks clean removal or tells the wrong story: a saved component or the game's own History tab graph (`HistoryAutoRecorderDef`) makes the game log an error ("Could not load reference") when a save is loaded without Gleaner, and a count kept in Gleaner's settings file would keep the newer number when an older save is loaded and wouldn't travel with the save.

We considered "meat recovered" and dropped it: we can tell that a carcass left the map, not whether it was butchered, eaten or burned, so the number would be a guess without a patch. Waste is waste regardless of the amount.

## Releases

- **0.1.0:** features 1 to 3 (detection, auto-allow, the alert), the notification choice reduced to the alert or nothing, and the settings window. Features 5 to 7 are off by default, so a first release without them loses nothing a player sees by default.
- **0.2.0:** features 5 to 7 (messages, letters, the lost-to-rot count) and the full notification choice.

The [milestones](https://github.com/itriumid/gleaner/milestones) are the source of truth; the Workshop page, the website and the README summarize them and link there.

## Settings window

- Three parts, top to bottom: tabs, the open tab's settings, and an explanation of the setting under the mouse. The tabs, in this order: Carcasses, Auto-allow, Alert, then in 0.2.0 Notifications (the choice, messages, letters) and Statistics. "Reset to defaults" sits at the right of the tabs.
- **Carcasses** is shared by every feature: which kinds count (wild animals on; our own animals, insects, humanlikes and other creatures off), the species ignore list (found by typing part of a name), and the minimum size with its measure. "Other creatures" covers the game's own entities and creatures from other mods, whose purpose differs from mod to mod.
- A master switch at the top of every tab, and one "Reset to defaults" button. Changing the settings has every carcass run its checks again on its next rare tick; a carcass the player forbade stays forbidden.
- The tab's settings scroll; the tabs and the explanation stay put. Tabs keep each list short, so it fits a 1280 by 800 handheld screen at a high interface scale. The in-game tests open the real window on every tab, fail on any error while it draws, and save a screenshot of each for review. They also open it on five screens: the smallest the game's options allow (1024 by 768 after the interface scale), a 16 by 10 handheld, 1920 by 1080, a 21 by 9 ultrawide, and one below the game's minimum from a forced scale. On every screen the options allow, the window, the game's own fixed 900 by 700 for every mod's settings, fits and leaves the settings room for several rows. Below the minimum the game's window overflows the screen, as it does for every mod (only a patch could change that), and the explanation gives way first, to a third of the height, scrolling, so the settings keep their room.

### Explanations

Every setting explains itself in the same four parts. The explanation shows at the bottom of the window while the mouse is over the setting, not in a tooltip, so nothing covers the settings; its height fits the longest explanation, so it doesn't jump as the mouse moves:

```
Hostiles nearby check
Holds back auto-allow while a hostile or manhunter is within the radius,
so colonists aren't sent toward danger.
Runs: once per carcass, then again during the slow recheck.
Cost: Small.
Off: carcasses are allowed even with danger close by.
```

While nothing is pointed at, the same place says how to read it and explains the cost levels:

| Level    | Meaning                                         |
| -------- | ----------------------------------------------- |
| Free     | No work during play (display choices, colors)   |
| Tiny     | One cheap check per carcass                     |
| Small    | A lookup per carcass, or a short repeated check |
| Moderate | Pathfinding or searching, cached but real       |

The predator check, as an example of an explanation that covers a game behavior the player may not know:

```
Wait for predators to finish
Holds back auto-allow while a wild predator is eating the carcass.
A wild predator forbids its kill again when it starts eating, and eats
until it is nearly full, so allowing it early is often undone.
Runs: once per carcass, then on each recheck while a predator is eating.
Cost: Tiny (looks at the 9 cells around the carcass).
Off: carcasses are allowed at once; a predator may forbid them again.
```

The levels in this document are estimates. We set the final ones from profiling, not from guesses. All explanation text lives in the translation files.

## Every system and every device

- Plain C# compiled for `net10.0`. No native libraries, no calls into the operating system. The game ships its own runtime on each platform, so one DLL runs everywhere.
- File and folder names match their exact case. Windows and macOS forgive `about/about.xml`; Linux, and so the Steam Deck, does not. Continuous integration checks this.
- The game handles every path and stores the settings. We never build a path.
- Numbers and times use the game's own formatting, so players with a decimal comma see the right thing.
- Only the game's own widgets, so mouse, touch and controller (through the game and Steam Input) all work the way they do everywhere else in RimWorld.
- No per-frame work, which matters on laptops and handhelds running on battery.

Testing: macOS directly; Windows and Linux builds and file checks in continuous integration. Steam Deck and other handhelds are untested until someone plays on one, and the release notes say so.

## Free, open source, and donations

The mod is open source (MIT) and free, and always will be. We accept donations; the channel is not set up yet.

RimWorld's license (`EULA.txt` in the game folder) sets the rules for mods, and they fit how we work anyway:

- **Mods must be free.** No selling, no advertisements, no paid features or early access.
- **Donations are allowed, but only for our modding work in general.** A donation can never unlock or buy anything, such as a feature, a faster fix, or a vote on what comes next.
- **Asking for donations must be unobtrusive.** No pressure and no nagging.
- **Nothing inside the mod itself.** No donation link, no "support us" line, and no call to action of any kind in the game, the settings window, its explanations or the tooltips. That includes links to our own website. Donation links go only on the Steam Workshop page, the GitHub repository (README and a `FUNDING.yml` once the channel exists) and the itrium.id page, kept low-key.
- **Required disclaimer.** Every place we publish the mod (Workshop page, README) carries Ludeon's exact wording:
  > Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.
- **No "RimWorld" in our names.** The license forbids using Ludeon's marks, or anything confusingly similar, in a domain name, website name or other title. So the mod name, the repository name and any itrium.id page path avoid "RimWorld"; descriptions may say it is a RimWorld mod.
- **Never commit or ship the game's files.** We compile against the game's assemblies from the local install, but `Assembly-CSharp.dll`, `UnityStubs.dll` and the rest stay out of the repository and out of release zips.
- **Ludeon gets a permanent license to whatever we make for the game.** That is a condition of making mods at all, and it fits MIT.

## Project setup

- `packageId`: `itrium.gleaner`, fixed forever once released.
- `supportedVersions`: 1.7.
- License: MIT, plus the Ludeon disclaimer above.
- Published on the Steam Workshop (uploaded from the game in development mode; we commit `About/PublishedFileId.txt`) and as a zip on GitHub releases under `itriumid`, for players without the Workshop.
- .NET SDK 11 installed on the development Mac through Homebrew (2026-12-13); it builds `net10.0`. Tools need `DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec`.

## Checked against the game (RimWorld 1.7.5028, 2026-12-13)

We decompiled the relevant classes from the installed game to answer the open questions. Findings and what they changed:

1. **Alert: confirmed.** `RimWorld.Alert` lets us override `GetReport`, `GetLabel`, `GetExplanation`, `Priority`, `BGColor` and `OnClick`. The game finds our alert by itself: it must be a leaf class (nothing inherits from it) with a parameterless constructor. The game recalculates it every 24 frames, so `GetReport` must only read our cached list. The label area is 148 pixels wide and right-aligned. Right-clicking the alert already cycles backwards through targets, for free. _Changed:_ the game bounces and rings a bell for any alert that starts at high or critical priority, and that cannot be turned off without a patch, so urgent no longer means high priority by default (see the alert section). The red style borrows the background only.
2. **Corpse component: confirmed, with one change.** Corpse types are generated in code while the game loads, and the game looks components up in each type's plain list with no cache, so adding ours there works. Corpses loaded from a save get it too. Every way a corpse leaves the map (hauling, butchering, being eaten, burning, burial) goes through `PostDeSpawn`. _Changed:_ the game places a corpse first and forbids it a moment later (only outside the home area, and not for hunting or slaughter kills, which it leaves allowed), so we make the decision on the corpse's next rare tick instead of at the moment it appears. That tick also carries the rechecks and the cached time until rot, which removed the recheck timer we had planned.
3. **Cause of death: feasible without a patch.** A dead animal keeps its health conditions. Injuries record their source: for an animal's bite or scratch that is the attacker's species, and for a gun it is the weapon. Conditions such as hypothermia, heatstroke, malnutrition, toxic buildup and diseases have a lethal severity we can compare against. So: the newest injury with an animal source gives "killed by a warg"; a condition at lethal severity gives "froze to death", "starved" and so on; anything else falls back to "died". One pass over a handful of conditions, and only for carcasses that get a letter.
4. **Predator still eating: a cheap check, and more important than we thought.** A wild predator does not reserve its kill, so the game's reservation system cannot tell us. Worse, when a wild predator starts eating, it forbids the carcass again, undoing an early auto-allow, and it keeps eating until it is 90 percent full. The check: look at the pawns on the nine cells around the carcass for one whose current job is a predator hunt targeting this carcass. Nine cell lookups, so Tiny.
5. **Default thresholds: partly settled.** A corpse rots after 2.5 days at normal temperatures. A 24-hour "show within" default would hide a carcass for the first 60 percent of its life, so the alert now shows unclaimed carcasses right away, with urgent at about 12 hours. Minimum size, the letter's size threshold and the recheck interval are still to be tuned in play. _Also changed:_ the game never forbids corpses inside the home area, so a "home area" filter would do nothing; the area filter is now "anywhere" or "only inside an area the player paints".
6. **Cost levels: measured.** The in-game tests time everything with 1,000 carcasses on the map. Detection alone: about 19 nanoseconds per carcass per rare tick, and about 11 nanoseconds to join or leave the list. With 0.1.0's decisions, a carcass's rare tick costs about 0.25 microseconds (0.25 milliseconds for all 1,000, once every 250 ticks); the auto-allow checks, without reachability, about 0.9 microseconds once per carcass; the alert's report about 0.14 milliseconds every 24 frames with all 1,000 listed, and its tooltip about 0.18 milliseconds, only while hovered. Reachability is the game's own cached answer and isn't timed here.
7. **A manhunter's state doesn't survive death.** The game places the corpse, then clears the dead pawn's mental state a moment later. So Gleaner records whether the pawn died hostile (hostile faction, or an aggressive mental state such as manhunting) as the corpse appears. That record isn't saved: after loading, a manhunter's carcass counts as a death the colony didn't cause, which the alert also covers by default.
8. **A predator's forbid isn't the player's.** When a carcass that was allowed turns up forbidden, Gleaner first looks for a predator eating it. If one is, the carcass waits, and once the predator has gone it goes through the checks again. Only without a predator is the forbid taken as the player's, and then never undone. If the player forbids a carcass while a predator is eating it, Gleaner can't tell the difference and allows it again after the predator leaves.
9. **Errors in other mods' creatures stay contained.** A carcass whose decision throws an error is logged once, with a request to report it with the mod list, and then left alone, so one unusual creature never fails every 250 ticks.

## Checked for 0.2.0 (RimWorld 1.7.5028, 2026-12-14)

Decompiled game code, and the game's definitions as loaded (after inheritance and every patch) with Core, Biotech, Ideology, Odyssey, Vanilla Expanded Framework, Vanilla Animals Expanded and its Endangered pack, exported with [RimSearcher](https://github.com/kearril/RimSearcher).

10. **A message has one click target.** Clicking jumps to `lookTargets.TryGetPrimaryTarget()` (`Verse.Message`); nothing cycles. _Changed:_ grouped messages jump to their first carcass.
11. **No silent event message type.** Every event `MessageTypeDef` plays a sound; `SilentInput` and `SituationResolved` don't. _Changed:_ messages use `SilentInput`.
12. **Valuable parts come from the animal kind's life stage**, not `ThingDef.butcherProducts` (empty for every flesh animal but the hive queen). `Pawn.ButcherProducts` yields the life stage's `butcherBodyPart` per age and sex while the part isn't missing. _Changed:_ the letter trigger reads that.
13. **Letters and History-tab entries are saved by class name, and graphs by definition name.** A missing definition logs "Could not load reference" on load (`ScribeExtractor.DefFromNode`). _Changed:_ letters use the game's own class; the lost-to-rot count isn't saved.
14. **The alert update is a clock that saves nothing.** `AlertsReadout.AlertsReadoutUpdate` runs during play except in the first 600 ticks and when the storyteller disables alerts, which only the tutorial storyteller (Tutor) does. _Changed:_ message and letter grouping rides on it.
15. **Body sizes across 169 flesh animals:** 57 at 1 or more, 31 at 2 or more, 18 at 2.4 or more, 10 at 3 or more, 6 at 4 or more. _Changed:_ the letter's size threshold defaults to 3.

## Not now, but noted

- **Urgent hauling or butchering priority.** Needs a custom work giver that the game checks every time any colonist looks for work, a real ongoing cost, plus conflicts with hauling mods such as Pick Up And Haul.
- **Stockpile and freezer space awareness.** Storage searches are among the more expensive calls in the game.
- **Translations from players** ([#9](https://github.com/itriumid/gleaner/issues/9)). All text is already in one English file. Idea: a Discord forum for submitting translations, verified by other speakers of the language, then added by a reviewed pull request.
- **Meat recovered statistic.** Inaccurate without a patch on butchering.
