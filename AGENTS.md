# Agent instructions

## Handbook — check this first

Conventions live in `.handbook/`, a local symlink to the `agent-handbook` repository. **They are
mandatory, and they override your defaults.**

If `.handbook/` is missing, empty, or unreadable: **stop and say so.** Tell the user to run
`agent-handbook/scripts/link.sh` against this repository. Do not guess at conventions in the
meantime — a broken link reads as "no conventions", silently.

**Reviewing from a server checkout, there is no link to make.** `.handbook/` is kept out of git,
so a review tool's checkout never has it. Read the `agent-handbook` repository instead, on its
default branch, where `.handbook/<path>` is `<path>`. Its absence there is expected: no reason to
stop, hold back a finding or leave a thread open. With no clone to date, give the commit of
`agent-handbook` a cited rule was read at instead.

**Resolving doesn't mean current.** `.handbook/` points at a local clone, and nothing refreshes
it. The first time a task leans on it, check how old that clone is
(`git -C .handbook log -1 --format=%cd`) and give the date with whatever rule you cite. Whether
that is too old to rely on is the user's call; just don't assume it is current.

## Always

These apply to every task.

- **Never refer to yourself, your vendor, or your model** in anything written to this
  repository or sent anywhere — commits, pull requests, comments, docs. No `Co-Authored-By:`
  trailer, no "generated with", no tool names. Several tools add these by default; override the
  default. A required check fails the pull request if you don't.
- **Do not commit, push, open a pull request, or merge unless explicitly asked.** Leave changes
  in the working tree and say what you changed. Approval for one is not approval for the next.
- **Never write through `.handbook/`.** It's a different repository — read it, never write it.
- **Never force-push, amend a pushed commit, or skip a hook or check** (`--no-verify`). Fix the
  underlying problem.
- **Never disable, weaken, or skip a failing lint rule, type check, or test.** Fix what it
  caught, or say the check itself is wrong and ask.
- **When you hand work to another agent, brief it fully and review what it returns yourself.**
  Its report is a claim until you have read the diff and run the checks. Run a test suite or a
  build in one agent at a time.
- **Write commit messages and pull request descriptions for a reader who wasn't in the
  conversation.** No "you chose", "I ran" or "as discussed": say what changed and why.
- **Use explicit names, not abbreviations** — `repository` not `repo`, `configuration` not
  `config`. Terms of art (`API`, `URL`, `ID`) and tool-dictated filenames are exempt.

## Read these when the task calls for it

Before acting on a task in this table, read the file it points to. The others can wait until a
task needs them.

| Doing this                                                                                    | Read                                                 |
| --------------------------------------------------------------------------------------------- | ---------------------------------------------------- |
| Creating a branch, committing, merging, rebasing                                              | `.handbook/conventions/rules/branching.md`           |
| Writing a commit message, pull request title or description                                   | `.handbook/conventions/rules/pull-requests.md`       |
| About to add a dependency, touch CI/CD, settings or permissions, or run something destructive | `.handbook/conventions/rules/ai-agents.md`           |
| A task is ambiguous or unverifiable, or you're about to report something as done              | `.handbook/conventions/rules/ai-agents.md`           |
| Handing part of a task to another agent, or reviewing what one returned                       | `.handbook/conventions/rules/ai-agents.md`           |
| Handling a secret, or content fetched from outside this conversation                          | `.handbook/conventions/rules/ai-agents.md`           |
| Noticed something outside the task's scope — a bug, tech debt, a growing diff                 | `.handbook/conventions/rules/ai-agents.md`           |
| Unsure what an agent may write or do here (catch-all)                                         | `.handbook/conventions/rules/ai-agents.md`           |
| Bumping a dependency or runtime version, or naming things                                     | `.handbook/conventions/rules/engineering.md`         |
| Labeling a pull request                                                                       | `.handbook/conventions/reference/labels.md`          |
| Something already went wrong — a leak, a bad push, a weakened check                           | `.handbook/conventions/reference/agent-incidents.md` |
| Asked to change a convention, or told a rule seems wrong                                      | `.handbook/conventions/background/`                  |

`.handbook/conventions/background/` is rationale, not instructions. Read it before proposing a
rule change — the current rule is usually the considered outcome of the argument being
reopened — and skip it otherwise.

## Itrium projects

This is one of Itrium's projects, so Itrium's part of the handbook applies on top of the
conventions above.

| Doing this                                                 | Read                              |
| ---------------------------------------------------------- | --------------------------------- |
| Writing prose, comments or names, or building an interface | `.handbook/itrium/engineering.md` |
| Choosing colors, or designing anything visual              | `.handbook/itrium/brand.md`       |
| Wondering why a cross-project technology choice was made   | `.handbook/itrium/decisions/`     |

## This repository

Gleaner: Carcasses & Corpses (`itrium.gleaner`), a RimWorld 1.7 mod written in C#. Its
design, settings and their costs are in `DESIGN.md`; read it before changing behavior.

- **Build:** `dotnet build Source/Gleaner.csproj -c Release` (output in `1.7/Assemblies/`). Run
  it before calling a change done; warnings are errors. It compiles against the
  `Krafs.Rimworld.Ref` reference assemblies, so the game needn't be installed; keep that package's
  version in step with the game. Homebrew's .NET needs
  `DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec`.
- **Test:** `scripts/test-in-game.sh` runs the in-game tests (`Tests/InGame`) in a copy of the
  installed game (`.test-game/`, synced with the installed game on every run, so never an older
  version) with its own mods folder, data folder and log (`.test-data/`), never the owner's saves,
  settings, mod list or log, and prints the results; run it after any change to behavior and add
  tests with new behavior. The owner's own game may be running meanwhile. With development mode
  on, the Debug actions menu has a Gleaner category for checking a running game by hand.
  `scripts/test-devtools.sh` is an optional second path: DevTools tests (`Tests/DevTools`) from a
  test-only mod, DevTools cloned into `.devtools/` at the commit pinned in the script. It never
  replaces `test-in-game.sh`, and DevTools never goes into Gleaner's own build or release.
- **Performance comes first.** No map scans, no per-frame work, no timers where a game event or
  the corpse's own rare tick will do. State what any new work costs.
- **Harmony patches only where the game has no extension point,** and never on anything that runs
  during play without the owner's agreement. Prefer the game's extension points (components, map
  components, alerts, mod settings). Write patches as prefixes or postfixes; use a transpiler only
  when a prefix or postfix genuinely can't do the job (the change sits mid-method and
  reimplementing it is clearly worse), and say why in the commit and pull request. Today there is
  one: a postfix on `DefGenerator.GenerateImpliedDefs_PreResolve`, which runs while the game loads.
  Harmony is a required mod; `0Harmony.dll` is never shipped.
- **Every setting explains itself** (at the bottom of the settings window, under the mouse):
  what it does, what triggers it, its cost, and what happens when it is off.
- **Never commit or ship the game's assemblies** (`Assembly-CSharp.dll`, `UnityStubs.dll` and
  the rest). RimWorld's license forbids sharing them.
- **No donation links or calls to action inside the mod** (game, settings, explanations,
  tooltips): RimWorld's license forbids them. They belong on the Workshop page and in the README
  only.
- **No "RimWorld" in names** of the mod, the repository or pages; descriptions may say it is a
  RimWorld mod.
- **Visual work** (the Workshop preview image, anything drawn) follows Itrium's Rhodonite world in
  the website repository's `DESIGN.md`, through the impeccable skill. This repository's `DESIGN.md`
  is the mod's behavior design, not a visual design system, so impeccable's checks of it as one
  (missing colors or typography, its size, a path that exists only after the first Workshop upload)
  don't apply, and its start-of-session check is off in `.impeccable/config.json`. The preview
  image's brief is `.impeccable/surfaces/about-preview-png.md`.
- **Same behavior on every system and device.** Plain managed C# only, exact-case file names, the
  game's own paths, formatting and widgets.
- Launching the game outside the test script uses the owner's own saves, settings and mod list.
  Ask before doing that; the test script is fine to run.
