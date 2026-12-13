# Gleaner: Carcasses & Corpses

A RimWorld mod for carcasses that rot because nobody noticed them: a warg kills a deer at the
edge of the map, a hunter gets drafted before hauling the kill, a manhunter pack leaves fifteen
bodies behind. Gleaner notices for you.

**Work in progress.** Carcass detection is built. Auto-allow, the carcass alert, messages and
letters follow; [`DESIGN.md`](DESIGN.md) describes all of it, with every setting and what it
costs.

- RimWorld 1.7 and later only.
- No Harmony patches: everything goes through the game's own extension points, so it is unlikely
  to clash with other mods.
- Performance first: Gleaner reacts to corpses appearing and leaving, and never scans the map.
- Free and open source, under the [MIT license](LICENSE).

## Building

Needs the .NET SDK (10 or later) and RimWorld installed. The build compiles against the game's own
assemblies from the local install and never copies them.

```bash
dotnet build Source/Gleaner.csproj -c Release
```

The result goes to `1.7/Assemblies/Gleaner.dll`. On macOS the Steam install is found
automatically; elsewhere, point the build at the folder holding `Assembly-CSharp.dll`:

```bash
dotnet build Source/Gleaner.csproj -c Release -p:RimWorldManagedPath=/path/to/folder
```

To try it, link or copy this folder into the game's `Mods` folder and enable Gleaner in the mod
list.

---

Portions of the materials used to create this content/mod are trademarks and/or copyrighted works
of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not
endorsed by Ludeon.
