# Gleaner: Carcasses & Corpses

A RimWorld mod for carcasses that rot because nobody noticed them: a warg kills a deer at the
edge of the map, a hunter gets drafted before hauling the kill, a manhunter pack leaves fifteen
bodies behind. Gleaner notices for you.

Gleaner allows the carcasses the game forbids once it is safe to fetch them, and a standing alert
lists the ones about to rot, soonest first, with the reason nobody is dealing with each. Messages,
letters for carcasses worth a detour and a count of carcasses lost to rot are there too, all off
by default. Every setting says what it does and what it costs. [`DESIGN.md`](DESIGN.md) describes all of it.

- RimWorld 1.7 and later only, with [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077).
- Load order doesn't matter beyond loading after Harmony, which the game sorts itself. Gleaner's one
  patch runs while the game loads, never during play, so it is unlikely to clash with other mods.
- Performance first: Gleaner reacts to corpses appearing and leaving, and never scans the map.
- Free and open source, under the [MIT license](LICENSE).

## Installing

Subscribe on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3855553297), or download `Gleaner.zip` from the
[latest release](https://github.com/itriumid/gleaner/releases/latest/download/Gleaner.zip) and
put its `Gleaner` folder in the game's `Mods` folder, with Harmony installed too. Load order
doesn't matter, and it can be added to or removed from a running save: it saves only a few plain
values on carcasses, which the game skips without it.

## Roadmap

- **0.1.0**, the first release: carcass detection, auto-allow with its filters, the alert, and a
  settings window where every setting says what it costs.
- **0.1.1**: a carcass the player forbade stays forbidden after loading a save, an error in one
  kind of carcass is logged once instead of once per body, and Gleaner's component is added while
  the game generates corpse types, with one Harmony patch that runs only while loading. Harmony is
  now required.
- **0.2.0**: optional notifications and statistics: a message per carcass, letters for the ones
  worth stopping for, and a count of carcasses lost to rot.

Progress is tracked in the [milestones](https://github.com/itriumid/gleaner/milestones). There are
no dates: a version is out when it's done and tested.

## Questions

**Why does Gleaner ignore animals killed by toxic fallout?** The game rots a creature's carcass the
moment it dies, with a chance equal to its toxic buildup, so an animal killed by fallout is almost
always rotten already. A rotten carcass gives no meat, so there is nothing left to save: Gleaner
leaves it alone instead of filling the alert. The rest of the game's rotting is untouched too:
stopping it would mean patching the game's death code, which Gleaner doesn't do. A
carcass that stays fresh despite the buildup is handled like any other.

## Help and feedback

Found a bug, have an idea, or wondering whether it works with another mod? Post in the mod forums on Itrium's own [Discord server](https://discord.gg/ARpBjrD77C), tagged
Gleaner (answer "I play RimWorld with your mods" when you join to see them), or open an
[issue](https://github.com/itriumid/gleaner/issues). For a bug, the game version, your mod list
and a log help most. Everything else we make for free is at [itrium.id](https://itrium.id).

## Links

- [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3855553297)
- [Releases](https://github.com/itriumid/gleaner/releases), with `Gleaner.zip` for any copy of
  the game
- [Gleaner on itrium.id](https://itrium.id/mods/gleaner)
- [Itrium's Discord server](https://discord.gg/ARpBjrD77C), with forums for our mods
- [Bug reports and ideas](https://github.com/itriumid/gleaner/issues)
- [Roadmap](https://github.com/itriumid/gleaner/milestones)

## Building

Needs the .NET SDK 10 or later. The game doesn't have to be installed: the build compiles against
reference assemblies (the game's types without its code, which Ludeon allows for reference
purposes), so it works the same on any system.

```bash
dotnet build Source/Gleaner.csproj -c Release
```

The result goes to `1.7/Assemblies/Gleaner.dll`.

## Testing

The in-game tests run in a copy of the installed game (macOS, Steam install), kept in
`.test-game/` and brought up to date with the installed game on every run. It has its own mods
folder, data folder and log, so it never touches your saves, settings, mod list or log, and your
own game can keep running meanwhile:

```bash
scripts/test-in-game.sh
```

A small game window opens on a quick test map, the tests run there, and the game quits and prints
the results. The first run copies about 1 GB. They need the game, so they don't run in continuous integration.

Some tests are also written for [DevTools](https://github.com/SmashPhil/DevTools), the in-game test
framework other RimWorld modders use. They run from a separate test-only mod in the same game copy,
in about ten seconds; DevTools never ships with Gleaner. Clone DevTools first (the commit is at the
top of the script), then:

```bash
scripts/test-devtools.sh
```

To try it, link or copy this folder into the game's `Mods` folder and enable Gleaner in the mod
list.

---

Portions of the materials used to create this content/mod are trademarks and/or copyrighted works
of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not
endorsed by Ludeon.
