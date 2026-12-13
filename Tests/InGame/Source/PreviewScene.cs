using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Itrium.Gleaner.Alerts;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Itrium.Gleaner.Tests.InGame
{
    /// <summary>
    /// Not a test: sets up scenes for the Workshop preview and gallery images and has the game take
    /// their screenshots. Runs instead of the tests when the script is given --preview. Each scene
    /// is shot twice: with Gleaner's alert explanation showing, as it does under the mouse, and
    /// without.
    /// </summary>
    public static class PreviewScene
    {
        public const string CommandLineArgument = "gleanerpreview";

        private static bool showExplanation;

        public static bool Enabled => GenCommandLine.CommandLineArgPassed(CommandLineArgument);

        public static IReadOnlyList<TestCase> All { get; } = new[]
        {
            new TestCase("Preview scenes", Scenes),
        };

        private static IEnumerable<int> Scenes(TestContext test)
        {
            Map map = test.Map;
            if (map.Biome != BiomeDefOf.TemperateForest)
            {
                test.Check(false, $"WRONG BIOME {map.Biome.defName}: run again for a temperate forest");
                yield break;
            }

            // Midday light, no development mode buttons, and Gleaner's explanation drawn by a
            // window that has no body of its own.
            int hours = (12 - GenLocalDate.HourInteger(map) + 24) % 24;
            yield return hours * GenDate.TicksPerHour;
            Prefs.DevMode = false;
            Find.WindowStack.Add(new ExplanationPane());

            List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned.ToList();
            IntVec3 home = colonists[0].Position;

            // 1. Carcasses outside the colony, a stockpile a short walk away, two colonists hauling.
            IntVec3 field = OpenCellNear(map, home, 14f, 30);
            Clear(map, field, 20f);
            List<Corpse> carcasses = KillHerd(test, field, new[] { "Muffalo", "Deer", "WildBoar", "Alpaca", "Hare", "Muffalo" }, 4);
            IntVec3 storage = (field.ToVector3() + (home.ToVector3() - field.ToVector3()).normalized * 8f).ToIntVec3();
            Zone_Stockpile stockpile = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, map.zoneManager);
            map.zoneManager.RegisterZone(stockpile);
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(storage, 2.2f, true))
            {
                if (cell.InBounds(map) && cell.Standable(map) && map.zoneManager.ZoneAt(cell) == null)
                {
                    stockpile.AddCell(cell);
                }
            }

            stockpile.settings.filter.SetAllow(ThingCategoryDefOf.CorpsesAnimal, true);
            yield return TestContext.OneRareTick * 2;

            Vector3 view = Vector3.Lerp(field.ToVector3Shifted(), storage.ToVector3Shifted(), 0.4f);
            foreach (int step in Shoot("1-field", view, 11f))
            {
                yield return step;
            }

            for (int i = 0; i < 2 && i < colonists.Count; i++)
            {
                Pawn colonist = colonists[i];
                colonist.Position = OpenCellNear(map, storage, 1f, 5, outside: false);
                colonist.Notify_Teleported();
                Job haul = HaulAIUtility.HaulToStorageJob(colonist, carcasses[i * 2], false);
                if (haul != null)
                {
                    colonist.jobs.TryTakeOrderedJob(haul);
                }
            }

            int carrying = 0;
            for (int moment = 0; moment < 60 && carrying < 4; moment++)
            {
                yield return 15;
                if (colonists.Any(colonist => colonist.carryTracker.CarriedThing is Corpse))
                {
                    foreach (int step in Shoot("1-haul-" + carrying, view, 11f))
                    {
                        yield return step;
                    }

                    carrying++;
                    yield return 45;
                }
            }

            // 2. A predator at a carcass: Gleaner waits, and says why.
            ClearCorpses(map);
            IntVec3 den = OpenCellNear(map, home, 20f, 40);
            Clear(map, den, 12f);
            Corpse deer = test.Kill(test.Spawn("Deer", den));
            Pawn warg = test.Spawn("Warg", test.FreeCellAdjacent(deer.Position));
            warg.needs.food.CurLevelPercentage = 0.05f;
            warg.jobs.StartJob(JobMaker.MakeJob(JobDefOf.PredatorHunt, deer), JobCondition.InterruptForced);
            yield return TestContext.OneRareTick * 2;
            foreach (int step in Shoot("2-predator", den.ToVector3Shifted(), 5.5f))
            {
                yield return step;
            }

            warg.Destroy();
            ClearCorpses(map);

            // 3. After a manhunter pack: twenty carcasses, and the alert counts them.
            IntVec3 aftermath = OpenCellNear(map, home, 16f, 40);
            Clear(map, aftermath, 16f);
            KillHerd(test, aftermath, Enumerable.Repeat("Muffalo", 20).ToArray(), 7);
            yield return TestContext.OneRareTick * 2;
            foreach (int step in Shoot("3-aftermath", aftermath.ToVector3Shifted(), 14f))
            {
                yield return step;
            }

            TestSession.Note("Preview screenshots are in " + GenFilePaths.ScreenshotFolderPath
                + $" (screen {Screen.width}x{Screen.height}, biome {map.Biome.defName})");
        }

        /// <summary>Two shots of one view: with Gleaner's explanation showing, then without.</summary>
        private static IEnumerable<int> Shoot(string name, Vector3 view, float size)
        {
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(view, size);
            foreach (bool explanation in new[] { true, false })
            {
                showExplanation = explanation;
                Messages.Clear();
                for (int frame = 0; frame < 4; frame++)
                {
                    yield return 0;
                }

                ScreenshotTaker.TakeNonSteamShot($"gleaner-{name}{(explanation ? "-list" : "")}");
                yield return 0;
                yield return 0;
            }

            showExplanation = false;
        }

        private static List<Corpse> KillHerd(TestContext test, IntVec3 center, string[] kinds, int radius)
        {
            Map map = test.Map;
            List<Corpse> corpses = new List<Corpse>();
            List<IntVec3> used = new List<IntVec3>();
            foreach (string kind in kinds)
            {
                if (!CellFinder.TryFindRandomCellNear(center, map, radius, cell => IsOpen(cell, map)
                        && !used.Any(other => other.DistanceTo(cell) < 1.5f), out IntVec3 cell))
                {
                    continue;
                }

                used.Add(cell);
                map.areaManager.Home[cell] = false;
                corpses.Add(test.Kill(test.Spawn(kind, cell)));
            }

            return corpses;
        }

        /// <summary>Removes the test map's starting items (and, when asked, carcasses) from a view.</summary>
        private static void Clear(Map map, IntVec3 center, float radius, bool corpses = false)
        {
            foreach (Thing thing in map.listerThings.AllThings.ToList())
            {
                if (thing.Spawned && thing.Position.DistanceTo(center) <= radius && thing.def.category == ThingCategory.Item
                    && (corpses || !(thing is Corpse)))
                {
                    thing.Destroy();
                }
            }
        }

        private static void ClearCorpses(Map map)
        {
            foreach (Thing corpse in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).ToList())
            {
                if (corpse is Corpse body && !body.InnerPawn.IsColonist)
                {
                    corpse.Destroy();
                }
            }
        }

        private static IntVec3 OpenCellNear(Map map, IntVec3 from, float atLeast, int within, bool outside = true)
        {
            if (CellFinder.TryFindRandomCellNear(from, map, within, cell => IsOpen(cell, map) && cell.DistanceTo(from) >= atLeast
                    && (!outside || !map.areaManager.Home[cell]) && map.reachability.CanReachColony(cell), out IntVec3 found))
            {
                return found;
            }

            throw new System.InvalidOperationException($"No open ground near {from}.");
        }

        private static bool IsOpen(IntVec3 cell, Map map)
        {
            return cell.InBounds(map) && cell.Standable(map) && !cell.Fogged(map) && !cell.Roofed(map)
                && !cell.GetTerrain(map).IsWater && cell.GetTerrain(map).passability == Traversability.Standable
                && cell.GetTerrain(map).pathCost < 10
                && cell.GetFirstPawn(map) == null && cell.GetFirstItem(map) == null && cell.GetEdifice(map) == null;
        }

        /// <summary>
        /// Shows Gleaner's alert explanation as the game does when the mouse is over the alert,
        /// without a mouse: the game draws it at the mouse's height.
        /// </summary>
        private sealed class ExplanationPane : Window
        {
            private static readonly FieldInfo ActiveAlerts = typeof(AlertsReadout).GetField("activeAlerts", BindingFlags.NonPublic | BindingFlags.Instance);

            public ExplanationPane()
            {
                doWindowBackground = false;
                drawShadow = false;
                preventCameraMotion = false;
                layer = WindowLayer.GameUI;
            }

            public override Vector2 InitialSize => Vector2.zero;

            public override void DoWindowContents(Rect inRect)
            {
            }

            public override void ExtraOnGUI()
            {
                if (!showExplanation)
                {
                    return;
                }

                Alert alert = ((List<Alert>)ActiveAlerts.GetValue(((UIRoot_Play)Find.UIRoot).alerts))
                    .FirstOrDefault(active => active is Alert_CarcassesRotting);
                if (alert == null)
                {
                    return;
                }

                Vector2 mouse = Event.current.mousePosition;
                Event.current.mousePosition = new Vector2(UI.screenWidth - 80f, 330f);
                alert.DrawInfoPane();
                Event.current.mousePosition = mouse;
            }
        }
    }
}
