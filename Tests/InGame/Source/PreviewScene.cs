using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Itrium.Gleaner.Alerts;
using Itrium.Gleaner.Notifications;
using Itrium.Gleaner.Settings;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Itrium.Gleaner.Tests.InGame
{
    /// <summary>
    /// Not a test: sets up scenes for the Workshop preview and gallery images and has the game take
    /// their screenshots. Runs instead of the tests when the script is given --preview. The hauling
    /// scene, the preview, is shot with Gleaner's alert explanation showing, as it does under the
    /// mouse, and without. Each gallery scene is shot once, with a one-line caption the game draws
    /// along the bottom of the part of the screen the image keeps (its crop, noted in the results).
    /// </summary>
    public static class PreviewScene
    {
        public const string CommandLineArgument = "gleanerpreview";

        // Crops are in the screenshot's pixels (1920 by 1080); the game's interface is drawn at its
        // own scale, so what is placed on screen converts them first (ToInterface).
        /// <summary>The part of the screen the preview keeps: the bottom right, with the alerts.</summary>
        private static readonly Rect PreviewCrop = new Rect(560f, 315f, 1360f, 765f);
        private static readonly Rect WholeScreen = new Rect(0f, 0f, 1920f, 1080f);

        // Itrium's graphite and off-white, for the caption strip.
        private static readonly Color CaptionBackground = new Color32(0x2b, 0x2b, 0x2b, 0xff);
        private static readonly Color CaptionText = new Color32(0xf2, 0xf2, 0xf2, 0xff);
        // The caption's size in the finished 1280 by 720 image, whatever the crop it is scaled from.
        private const float ImageWidth = 1280f;
        private const float CaptionHeightInImage = 44f;
        private const float CaptionTextInImage = 20f;
        private const float CaptionInsetInImage = 20f;

        private static bool showExplanation;
        private static string caption;
        private static float captionPixelsPerImagePixel = 1f;
        private static bool captionTooLong;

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

            if (GenLocalDate.Season(map) == Season.Winter || GenLocalDate.Season(map) == Season.PermanentWinter)
            {
                test.Check(false, "WRONG SEASON winter: run again for green grass");
                yield break;
            }

            map.weatherManager.curWeather = WeatherDefOf.Clear;
            map.weatherManager.lastWeather = WeatherDefOf.Clear;

            // Midday light, no development mode buttons, and Gleaner's explanation drawn by a
            // window that has no body of its own.
            int hours = (12 - GenLocalDate.HourInteger(map) + 24) % 24;
            yield return hours * GenDate.TicksPerHour;
            Prefs.DevMode = false;
            Find.WindowStack.Add(new ExplanationPane());
            CaptionStrip strip = new CaptionStrip();
            Find.WindowStack.Add(strip);
            GleanerSettings settings = GleanerMod.Settings;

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
            foreach (int step in Shoot(test, strip, "2-predator", den.ToVector3Shifted(), 5.5f, new Shot
            {
                Caption = "A warg is still eating this deer, so Gleaner waits, and the alert says why.",
            }))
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
            foreach (int step in Shoot(test, strip, "3-aftermath", aftermath.ToVector3Shifted(), 14f, new Shot
            {
                Caption = "After a manhunter pack, the alert counts every carcass nobody's hauling yet.",
            }))
            {
                yield return step;
            }

            ClearCorpses(map);

            // 4. A letter: an adult thrumbo, horn and all, killed by a warg, with its letter open.
            settings.letters = true;
            settings.groupWithinHours = 0;
            IntVec3 clearing = OpenCellNear(map, home, 16f, 40);
            Clear(map, clearing, 10f);
            PawnKindDef thrumboKind = PawnKindDef.Named("Thrumbo");
            float adultAge = thrumboKind.RaceProps.lifeStageAges.Last().minAge + 1f;
            Pawn thrumbo = PawnGenerator.GeneratePawn(new PawnGenerationRequest(thrumboKind, fixedBiologicalAge: adultAge, fixedChronologicalAge: adultAge));
            GenSpawn.Spawn(thrumbo, clearing, map);
            map.areaManager.Home[clearing] = false;
            Pawn killer = test.Spawn("Warg", test.FreeCellAdjacent(clearing));
            // Bites to the torso only, so the horn stays on and the letter can name the killer.
            for (int bite = 0; bite < 200 && !thrumbo.Dead; bite++)
            {
                thrumbo.TakeDamage(new DamageInfo(DamageDefOf.Bite, 30f, instigator: killer, hitPart: thrumbo.RaceProps.body.corePart, weapon: killer.def));
            }

            killer.Destroy();
            test.Check(thrumbo.Dead, "the thrumbo died");
            yield return TestContext.OneRareTick * 2;
            Letter letter = Find.LetterStack.LettersListForReading.LastOrDefault();
            test.Check(letter != null && letter.Label.ToString().ToLowerInvariant().Contains(thrumboKind.label.ToLowerInvariant()), $"the thrumbo has a letter (was {letter?.Label.ToString() ?? "none"})");
            letter?.OpenLetter();
            float letterSize = 7f;
            foreach (int step in Shoot(test, strip, "4-letter", ViewPlacing(thrumbo.Corpse.DrawPos, new Vector2(1560f, 760f), letterSize), letterSize, new Shot
            {
                Caption = "Optional letters for carcasses worth a detour: time left, what it yields, how it died.",
                Crop = WholeScreen,
                Explanation = false,
            }))
            {
                yield return step;
            }

            // The letter's window is a kind of Dialog_NodeTree, not always that exact type.
            foreach (Dialog_NodeTree open in Find.WindowStack.Windows.OfType<Dialog_NodeTree>().ToList())
            {
                open.Close(doCloseSound: false);
            }

            settings.letters = false;
            settings.groupWithinHours = 1;
            ClearCorpses(map);

            // 5. A message: three carcasses allowed together share one quiet message.
            settings.messages = true;
            IntVec3 meadow = OpenCellNear(map, home, 14f, 40);
            Clear(map, meadow, 10f);
            List<Corpse> allowed = KillHerd(test, meadow, new[] { "Deer", "WildBoar", "Alpaca" }, 3);
            yield return TestContext.OneRareTick * 2;
            test.Check(NotificationCenter.PendingMessages == allowed.Count, $"the allowed carcasses wait in one group ({NotificationCenter.PendingMessages} of {allowed.Count})");
            Messages.Clear();
            NotificationCenter.SendPending(settings);
            float messageSize = 8f;
            foreach (int step in Shoot(test, strip, "5-message", ViewPlacing(meadow.ToVector3Shifted(), new Vector2(820f, 430f), messageSize), messageSize, new Shot
            {
                Caption = "Optional quiet messages: carcasses allowed close together share one.",
                Crop = new Rect(0f, 0f, 1360f, 765f),
                Explanation = false,
                KeepMessages = true,
            }))
            {
                yield return step;
            }

            settings.messages = false;
            Messages.Clear();

            // 6. The Notifications tab. Nothing is under the mouse (the game can't be made to think
            // so inside a window's groups), so the explanation shows its hint.
            settings.letters = true;
            settings.messages = true;
            GleanerMod.Tab = SettingsTab.Notifications;
            Dialog_ModSettings dialog = new Dialog_ModSettings(LoadedModManager.GetMod<GleanerMod>());
            Find.WindowStack.Add(dialog);
            // At the top of the screen and a little shorter, so the caption fits under it; its
            // settings scroll, and the explanation keeps its place at the bottom.
            float captionTop = ToInterface(new Rect(0f, WholeScreen.yMax - CaptionHeightInImage * WholeScreen.width / ImageWidth, 0f, 0f)).y;
            dialog.windowRect = new Rect(dialog.windowRect.x, 8f, dialog.windowRect.width, Mathf.Min(dialog.windowRect.height, captionTop - 16f));
            foreach (int step in Shoot(test, strip, "6-settings", Find.CameraDriver.MapPosition.ToVector3Shifted(), Find.CameraDriver.RootSize, new Shot
            {
                Caption = "Every setting says what it does, when it runs, what it costs, and what happens when it's off.",
                Crop = WholeScreen,
                Explanation = false,
            }))
            {
                yield return step;
            }

            dialog.Close(doCloseSound: false);
            settings.Reset();

            TestSession.Note("Preview screenshots are in " + GenFilePaths.ScreenshotFolderPath
                + $" (screen {Screen.width}x{Screen.height}, biome {map.Biome.defName})");
        }

        /// <summary>What a gallery image shows besides the map: its caption, crop, and what else is on screen.</summary>
        private sealed class Shot
        {
            public string Caption;
            public Rect Crop = PreviewCrop;
            public bool Explanation = true;
            public bool KeepMessages;
        }

        /// <summary>One captioned shot of a view, its crop noted in the results.</summary>
        private static IEnumerable<int> Shoot(TestContext test, CaptionStrip strip, string name, Vector3 view, float size, Shot shot)
        {
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(view, size);
            showExplanation = shot.Explanation;
            caption = shot.Caption;
            captionTooLong = false;
            captionPixelsPerImagePixel = shot.Crop.width / ImageWidth;
            float stripHeight = CaptionHeightInImage * captionPixelsPerImagePixel;
            strip.windowRect = ToInterface(new Rect(shot.Crop.x, shot.Crop.yMax - stripHeight, shot.Crop.width, stripHeight));
            if (!shot.KeepMessages)
            {
                Messages.Clear();
            }

            for (int frame = 0; frame < 4; frame++)
            {
                yield return 0;
            }

            ScreenshotTaker.TakeNonSteamShot($"gleaner-{name}");
            yield return 0;
            yield return 0;
            test.Check(!captionTooLong, $"the caption of {name} fits on one line");
            TestSession.Note($"gleaner-{name}: crop x {shot.Crop.x:0}, y {shot.Crop.y:0}, {shot.Crop.width:0} by {shot.Crop.height:0}");
            showExplanation = false;
            caption = null;
        }

        /// <summary>
        /// The camera position that puts a point of the map at a point of the screen, so a subject
        /// lands inside its image's crop and clear of what covers the rest.
        /// </summary>
        private static Vector3 ViewPlacing(Vector3 subject, Vector2 onScreen, float size)
        {
            float cell = Screen.height / (2f * size);
            return subject + new Vector3((Screen.width / 2f - onScreen.x) / cell, 0f, (onScreen.y - Screen.height / 2f) / cell);
        }

        /// <summary>A rectangle of screenshot pixels in the game's interface units.</summary>
        private static Rect ToInterface(Rect pixels)
        {
            float scale = (float)Screen.width / UI.screenWidth;
            return new Rect(pixels.x / scale, pixels.y / scale, pixels.width / scale, pixels.height / scale);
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

        /// <summary>
        /// The gallery images' caption: one line of off-white on graphite across the bottom of the
        /// image's crop, above every dialog.
        /// </summary>
        private sealed class CaptionStrip : Window
        {
            public CaptionStrip()
            {
                doWindowBackground = false;
                drawShadow = false;
                preventCameraMotion = false;
                absorbInputAroundWindow = false;
                closeOnClickedOutside = false;
                layer = WindowLayer.Super;
            }

            public override Vector2 InitialSize => ToInterface(new Rect(0f, 0f, PreviewCrop.width, CaptionHeightInImage)).size;

            protected override float Margin => 0f;

            public override void DoWindowContents(Rect inRect)
            {
                if (caption == null)
                {
                    return;
                }

                // Sized in the finished image's pixels: the game's font, at one size in every image.
                float interfaceUnitsPerImagePixel = captionPixelsPerImagePixel * UI.screenWidth / Screen.width;
                Widgets.DrawBoxSolid(inRect, CaptionBackground);
                GUIStyle style = new GUIStyle(Text.fontStyles[(int)GameFont.Medium])
                {
                    fontSize = Mathf.RoundToInt(CaptionTextInImage * interfaceUnitsPerImagePixel),
                    alignment = TextAnchor.MiddleLeft,
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                };
                style.normal.textColor = CaptionText;
                float inset = CaptionInsetInImage * interfaceUnitsPerImagePixel;
                Rect line = new Rect(inRect.x + inset, inRect.y, inRect.width - 2f * inset, inRect.height);
                captionTooLong |= style.CalcSize(new GUIContent(caption)).x > line.width;
                GUI.Label(line, caption, style);
            }
        }
    }
}
