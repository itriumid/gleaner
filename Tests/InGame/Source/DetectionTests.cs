using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Itrium.Gleaner.Detection;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Itrium.Gleaner.Tests.InGame
{
    /// <summary>
    /// Carcass detection: corpses join their map's list when they appear and leave it when they
    /// leave the map or rot, whatever the way.
    /// </summary>
    public static class DetectionTests
    {
        private const int StressCount = 1000;

        public static IReadOnlyList<TestCase> All { get; } = new[]
        {
            new TestCase("A wild death outside the home area is tracked, forbidden, and decided on the first rare tick", WildDeathOutsideHome),
            new TestCase("A death inside the home area is tracked and stays allowed", DeathInsideHome),
            new TestCase("A kill marked for hunting is tracked and stays allowed", HuntDesignatedKill),
            new TestCase("A wild predator forbids its kill again when it starts eating", PredatorForbidsItsKill),
            new TestCase("A carcass picked up leaves the list and joins it again when put down", PickedUpAndPutDown),
            new TestCase("Every flesh corpse type gets the component once while the game loads, mechanoids never", InstalledWhileLoading),
            new TestCase("A destroyed carcass (butchered, eaten, burned) leaves the list", Destroyed),
            new TestCase("A carcass that rots leaves the list on its next rare tick", RotsAway),
            new TestCase("A toxic death that rots at once is never kept", ToxicDeath),
            new TestCase("Insect and humanlike carcasses are tracked", InsectAndHumanlike),
            new TestCase("Mechanoid wrecks are never tracked", Mechanoid),
            new TestCase("A carcass moved to another map is tracked there, and a removed map takes its carcasses along", MovedBetweenMaps),
            new TestCase("Saving and reloading rebuilds the list exactly, and the save holds no class of Gleaner's", SaveAndReload),
            new TestCase($"{StressCount} carcasses: timing", ThousandCarcasses),
        };

        /// <summary>
        /// The Harmony postfix on the game's corpse type generation adds the component to every
        /// flesh corpse type once, and to no mechanoid's, before the game checks its definitions.
        /// </summary>
        private static IEnumerable<int> InstalledWhileLoading(TestContext test)
        {
            int flesh = 0;
            foreach (ThingDef corpse in DefDatabase<ThingDef>.AllDefsListForReading.Where(definition => definition.IsCorpse))
            {
                RaceProperties race = corpse.ingestible?.sourceDef?.race;
                int components = corpse.comps.Count(properties => properties.compClass == typeof(CarcassComponent));
                if (race != null && race.IsFlesh)
                {
                    flesh++;
                    test.Check(components == 1, $"{corpse.defName} has Gleaner's component once (has {components})");
                }
                else
                {
                    test.Check(components == 0, $"{corpse.defName} has no Gleaner component (has {components})");
                }
            }

            test.Check(flesh > 50, $"flesh corpse types were found ({flesh})");
            yield break;
        }

        private static IEnumerable<int> WildDeathOutsideHome(TestContext test)
        {
            // What the game itself does, so Gleaner keeps its hands off.
            test.Settings.autoAllow = false;
            Corpse corpse = test.KillAnimal("Muffalo", inHomeArea: false);
            CarcassComponent component = TestContext.ComponentOf(corpse);
            test.Check(component != null, "the corpse has Gleaner's component");
            test.Check(test.IsTracked(corpse), "tracked as soon as it appears");
            test.Check(component != null && !component.FirstVisitDone, "nothing decided before its first rare tick");

            yield return TestContext.OneRareTick;

            test.Check(component != null && component.FirstVisitDone, "decided on its first rare tick");
            test.Check(test.IsTracked(corpse), "still tracked while fresh");
            test.Check(TestContext.IsForbidden(corpse), "forbidden by the game outside the home area");
        }

        private static IEnumerable<int> DeathInsideHome(TestContext test)
        {
            Corpse corpse = test.KillAnimal("Muffalo", inHomeArea: true);

            yield return TestContext.OneRareTick;

            test.Check(test.IsTracked(corpse), "tracked");
            test.Check(!TestContext.IsForbidden(corpse), "the game never forbids corpses inside the home area");
        }

        private static IEnumerable<int> HuntDesignatedKill(TestContext test)
        {
            Pawn animal = test.Spawn("Muffalo", test.FreeCell(inHomeArea: false));
            test.Map.designationManager.AddDesignation(new Designation(animal, DesignationDefOf.Hunt));
            Corpse corpse = test.Kill(animal);

            yield return TestContext.OneRareTick;

            test.Check(test.IsTracked(corpse), "tracked");
            test.Check(!TestContext.IsForbidden(corpse), "a kill marked for hunting stays allowed, even outside the home area");
        }

        private static IEnumerable<int> PredatorForbidsItsKill(TestContext test)
        {
            // What the game itself does, so Gleaner keeps its hands off.
            test.Settings.autoAllow = false;
            Corpse corpse = test.KillAnimal("Muffalo", inHomeArea: false);
            corpse.SetForbidden(false, warnOnFail: false);
            Pawn predator = test.Spawn("Warg", test.FreeCellNear(corpse.Position));
            predator.needs.food.CurLevelPercentage = 0.05f;
            predator.jobs.StartJob(JobMaker.MakeJob(JobDefOf.PredatorHunt, corpse), JobCondition.InterruptForced);

            yield return 60;

            test.Check(TestContext.IsForbidden(corpse), "the predator forbade the carcass again");
            test.Check(predator.CurJobDef == JobDefOf.PredatorHunt && predator.CurJob.targetA.Thing == corpse,
                "the predator's current job is a predator hunt targeting this carcass, which is what Gleaner's check will look for");
            test.Check(test.IsTracked(corpse), "still tracked while being eaten");

            predator.Destroy();
        }

        private static IEnumerable<int> PickedUpAndPutDown(TestContext test)
        {
            Corpse corpse = test.KillAnimal("Muffalo", inHomeArea: false);
            CarcassComponent component = TestContext.ComponentOf(corpse);

            yield return TestContext.OneRareTick;

            corpse.DeSpawn();
            test.Check(!test.IsTracked(corpse) && !component.IsTracked, "left the list when picked up");

            GenPlace.TryPlaceThing(corpse, test.FreeCell(inHomeArea: true), test.Map, ThingPlaceMode.Near);
            test.Check(test.IsTracked(corpse), "joined the list again when put down");
            test.Check(!component.FirstVisitDone, "decided again after being put down");

            yield return TestContext.OneRareTick;

            test.Check(component.FirstVisitDone, "decided on the rare tick after being put down");
            test.Check(test.Tracker.TrackedCarcasses.Count(tracked => tracked == component) == 1, "listed exactly once");
        }

        private static IEnumerable<int> Destroyed(TestContext test)
        {
            Corpse corpse = test.KillAnimal("Muffalo", inHomeArea: false);
            CarcassComponent component = TestContext.ComponentOf(corpse);

            yield return TestContext.OneRareTick;

            corpse.Destroy();
            test.Check(!test.Tracker.TrackedCarcasses.Contains(component) && !component.IsTracked, "left the list when destroyed");
        }

        private static IEnumerable<int> RotsAway(TestContext test)
        {
            Corpse corpse = test.KillAnimal("Muffalo", inHomeArea: false);
            CompRottable rottable = corpse.GetComp<CompRottable>();

            yield return TestContext.OneRareTick;

            test.Check(test.IsTracked(corpse), "tracked while fresh");
            rottable.RotProgress = rottable.PropsRot.TicksToRotStart + 1;

            yield return TestContext.OneRareTick;

            test.Check(corpse.Spawned, "the rotten carcass is still on the map");
            test.Check(!test.IsTracked(corpse), "left the list once rotten");
        }

        private static IEnumerable<int> ToxicDeath(TestContext test)
        {
            Pawn animal = test.Spawn("Muffalo", test.FreeCell(inHomeArea: false));
            HealthUtility.AdjustSeverity(animal, HediffDefOf.ToxicBuildup, 0.99f);
            Corpse corpse = test.Kill(animal);
            bool rottedAtOnce = corpse.GetComp<CompRottable>().Stage != RotStage.Fresh;

            yield return TestContext.OneRareTick;

            // The game rots a toxic corpse at once with a chance equal to the buildup's severity.
            test.Check(test.IsTracked(corpse) == !rottedAtOnce,
                rottedAtOnce ? "a corpse that rotted at death is not kept" : "a corpse that stayed fresh is kept");
        }

        private static IEnumerable<int> InsectAndHumanlike(TestContext test)
        {
            Corpse insect = test.Kill(test.Spawn("Megascarab", test.FreeCell(inHomeArea: false), Faction.OfInsects));
            Corpse human = test.Kill(test.Spawn("Villager", test.FreeCell(inHomeArea: false)));

            yield return TestContext.OneRareTick;

            test.Check(test.IsTracked(insect), "an insect carcass is tracked");
            test.Check(test.IsTracked(human), "a humanlike corpse is tracked");
        }

        private static IEnumerable<int> Mechanoid(TestContext test)
        {
            Corpse wreck = test.Kill(test.Spawn("Mech_Scyther", test.FreeCell(inHomeArea: false), Faction.OfMechanoids));

            yield return TestContext.OneRareTick;

            test.Check(wreck == null || TestContext.ComponentOf(wreck) == null, "a mechanoid wreck has no Gleaner component");
            test.Check(wreck == null || !test.IsTracked(wreck), "a mechanoid wreck is not tracked");
        }

        private static IEnumerable<int> SaveAndReload(TestContext test)
        {
            Corpse fresh = test.KillAnimal("Muffalo", inHomeArea: false);
            Corpse alsoFresh = test.KillAnimal("Muffalo", inHomeArea: true);
            Corpse rotten = test.KillAnimal("Muffalo", inHomeArea: false);
            CompRottable rottable = rotten.GetComp<CompRottable>();
            rottable.RotProgress = rottable.PropsRot.TicksToRotStart + 1;

            yield return TestContext.OneRareTick;

            HashSet<string> expected = TrackedIds(test);
            string freshId = fresh.ThingID;
            string alsoFreshId = alsoFresh.ThingID;
            string rottenId = rotten.ThingID;

            yield return TestSession.Reload;

            HashSet<string> afterReload = TrackedIds(test);
            test.Check(afterReload.Contains(freshId) && afterReload.Contains(alsoFreshId), "fresh carcasses are tracked after reloading");
            test.Check(!afterReload.Contains(rottenId), "a carcass that was already rotten isn't tracked again when the save loads");
            test.Check(test.Tracker.TrackedCarcasses.Count == afterReload.Count, "no carcass is listed twice");

            yield return TestContext.OneRareTick;

            HashSet<string> settled = TrackedIds(test);
            test.Check(settled.SetEquals(expected), $"the list matches the one before saving ({settled.Count} against {expected.Count})");
            test.Check(settled.SetEquals(FreshCarcassIdsOnMap(test)), "the list matches every fresh carcass on the map");

            // No class of Gleaner's is written into a save, so it can be added to or removed from
            // a running game: the game logs an error for every saved class it can't find, but
            // skips plain values nobody reads, such as the ones each carcass saves. The
            // test runner's own classes and the mod list in the save's header don't count.
            string save = File.ReadAllText(GenFilePaths.FilePathForSavedGame(TestSession.SaveName));
            string body = Regex.Replace(save, "<meta>.*?</meta>", string.Empty, RegexOptions.Singleline);
            MatchCollection traces = Regex.Matches(body, @"Itrium\.Gleaner\.(?!Tests\.)[A-Za-z.]*");
            test.Check(traces.Count == 0,
                "the save holds no class of Gleaner's" + (traces.Count > 0 ? $" (found {string.Join(", ", traces.Cast<Match>().Select(match => match.Value).Distinct())})" : string.Empty));
        }

        private static IEnumerable<int> MovedBetweenMaps(TestContext test)
        {
            Map home = test.Map;
            if (!TileFinder.TryFindNewSiteTile(out PlanetTile tile, home.Tile, 2, 20))
            {
                test.Check(false, "found a free world tile for a second map");
                yield break;
            }

            // A small camp, the same kind of map the game makes when a caravan settles somewhere.
            Map camp = GetOrGenerateMapUtility.GetOrGenerateMap(tile, new IntVec3(60, 1, 60), WorldObjectDefOf.Camp);

            // The game removes a camp as soon as no colonist is on it; one stays until the end.
            Pawn keeper = test.Spawn("Colonist", camp.Center, Faction.OfPlayer, camp);

            Corpse corpse = test.KillAnimal("Muffalo", inHomeArea: false);
            CarcassComponent component = TestContext.ComponentOf(corpse);
            Corpse killedThere = test.KillAnimal("Muffalo", inHomeArea: false, onMap: camp);

            yield return TestContext.OneRareTick;

            test.Check(test.IsTracked(corpse, home), "tracked on the map where it died");
            test.Check(test.IsTracked(killedThere, camp), "a carcass on the second map is tracked on that map");
            test.Check(!test.IsTracked(killedThere, home), "and not on the first");

            // What a caravan or a shuttle does: the carcass leaves one map and appears on another.
            corpse.DeSpawn();
            GenSpawn.Spawn(corpse, test.FreeCell(inHomeArea: false, camp), camp);
            test.Check(!test.IsTracked(corpse, home), "left the first map's list");
            test.Check(test.IsTracked(corpse, camp), "joined the second map's list");
            test.Check(!component.FirstVisitDone, "decided again on the new map");

            yield return TestContext.OneRareTick;

            test.Check(component.FirstVisitDone && test.IsTracked(corpse, camp), "decided on its first rare tick on the new map");

            keeper.Destroy();
            int homeCount = test.Tracker.TrackedCarcasses.Count;
            MapParent campParent = camp.Parent;
            Current.Game.DeinitAndRemoveMap(camp, notifyPlayer: false);
            if (!campParent.Destroyed)
            {
                campParent.Destroy();
            }

            yield return TestContext.OneRareTick;

            test.Check(!Find.Maps.Contains(camp), "the second map is gone");
            test.Check(test.Tracker.TrackedCarcasses.Count == homeCount, "the first map's list is untouched");
        }

        private static IEnumerable<int> ThousandCarcasses(TestContext test)
        {
            List<Corpse> corpses = new List<Corpse>(StressCount);
            for (int i = 0; i < StressCount; i++)
            {
                corpses.Add(test.KillAnimal("Hare", inHomeArea: false));
            }

            yield return TestContext.OneRareTick;

            List<CarcassComponent> components = corpses.Select(TestContext.ComponentOf).ToList();
            test.Check(components.All(component => component != null && component.IsTracked), $"all {StressCount} carcasses are tracked");

            const int passes = 100;
            double perVisit = Timing.NanosecondsPer(passes * components.Count, () =>
            {
                for (int pass = 0; pass < passes; pass++)
                {
                    foreach (CarcassComponent component in components)
                    {
                        component.CompTickRare();
                    }
                }
            });
            test.Measure($"rare-tick visit: {perVisit:F0} ns per carcass ({perVisit * StressCount / 1000.0:F1} µs for all {StressCount}, once every 250 ticks)");

            CarcassTracker tracker = test.Tracker;
            double perPair = Timing.NanosecondsPer(passes * components.Count, () =>
            {
                for (int pass = 0; pass < passes; pass++)
                {
                    foreach (CarcassComponent component in components)
                    {
                        tracker.Unregister(component);
                        tracker.Register(component);
                    }
                }
            });
            test.Measure($"leaving and joining the list: {perPair:F0} ns per carcass");

            // For comparison with the map component it replaced: the game finds a map component
            // by walking the map's list of them; the last one in the list is the worst case.
            Map map = test.Map;
            MapComponent lastComponent = map.components[map.components.Count - 1];
            System.Type lastType = lastComponent.GetType();
            double perLookup = Timing.NanosecondsPer(passes * components.Count, () =>
            {
                for (int i = 0; i < passes * components.Count; i++)
                {
                    CarcassTracker.For(map);
                }
            });
            double perComponentLookup = Timing.NanosecondsPer(passes * components.Count, () =>
            {
                for (int i = 0; i < passes * components.Count; i++)
                {
                    map.GetComponent(lastType);
                }
            });
            test.Measure($"finding a map's list: {perLookup:F0} ns (finding a map component instead: up to {perComponentLookup:F0} ns across {map.components.Count} components); once per carcass appearing");
            test.Check(tracker.TrackedCarcasses.Distinct().Count() == tracker.TrackedCarcasses.Count, "no carcass listed twice after the churn");

            foreach (Corpse corpse in corpses)
            {
                corpse.Destroy();
            }

            test.Check(components.All(component => !component.IsTracked), "all leave the list when destroyed");
        }

        private static HashSet<string> TrackedIds(TestContext test)
        {
            return new HashSet<string>(test.Tracker.TrackedCarcasses.Select(component => component.Corpse.ThingID));
        }

        private static HashSet<string> FreshCarcassIdsOnMap(TestContext test)
        {
            return new HashSet<string>(test.Map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse)
                .OfType<Corpse>()
                .Where(corpse => TestContext.ComponentOf(corpse) != null
                    && corpse.GetComp<CompRottable>()?.Stage == RotStage.Fresh)
                .Select(corpse => corpse.ThingID));
        }
    }
}
