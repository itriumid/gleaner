using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Itrium.Gleaner.Alerts;
using Itrium.Gleaner.Decision;
using Itrium.Gleaner.Detection;
using Itrium.Gleaner.Settings;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Itrium.Gleaner.Tests.InGame
{
    /// <summary>
    /// Gleaner's decisions: what a carcass is, whether it gets allowed, and what the alert says.
    /// Most cases run a carcass's decision directly, right after setting up the situation, so
    /// nothing on the map (a colonist hauling, a predator wandering off) can change it first.
    /// </summary>
    public static class DecisionTests
    {
        private const int StressCount = 1000;

        public static IReadOnlyList<TestCase> All { get; } = new[]
        {
            new TestCase("By default, a wild death outside the home area is allowed on its first rare tick", AllowedOnFirstRareTick),
            new TestCase("With auto-allow off, a carcass stays forbidden and the alert lists it", AutoAllowOff),
            new TestCase("A carcass the player forbids after it was allowed is left alone", PlayerForbidsIt),
            new TestCase("Saving and loading keeps the player's forbid, Gleaner's allow, and the game's forbid apart", PlayerForbidSurvivesLoading),
            new TestCase("A carcass waits while a predator eats it, then is allowed", WaitsForPredator),
            new TestCase("A carcass a predator forbids again is allowed once the predator is gone", PredatorForbidsAgain),
            new TestCase("A carcass waits while a hostile is near, then is allowed", WaitsForHostiles),
            new TestCase("A carcass in an unexplored area waits until it is explored", WaitsInFog),
            new TestCase("With an area set, a carcass outside it waits until the area covers it", WaitsOutsideArea),
            new TestCase("Insects, humanlikes, ignored species and small animals are left alone by default settings", NotOurs),
            new TestCase("Changing the settings picks up carcasses the old settings left out", SettingsChangeReconsiders),
            new TestCase("Where a carcass came from: our kills, hostile leftovers and other deaths", Origins),
            new TestCase("The alert lists carcasses soonest first, turns urgent, and follows its scope", AlertListsAndOrders),
            new TestCase("The alert's tooltip groups species and gives readable reasons", AlertTooltip),
            new TestCase("Every setting has the four-part explanation in English", EverySettingHasATooltip),
            new TestCase("The settings window draws each tab without errors, and is captured for review", SettingsWindow),
            new TestCase("The settings window fits screens of other sizes, shapes and interface scales", SettingsWindowOnOtherScreens),
            new TestCase($"{StressCount} carcasses: decisions and alert timing", ThousandCarcasses),
        };

        private static IEnumerable<int> AllowedOnFirstRareTick(TestContext test)
        {
            Corpse corpse = test.KillReachable("Muffalo");
            CarcassComponent component = TestContext.ComponentOf(corpse);
            test.Check(TestContext.IsForbidden(corpse), "forbidden by the game when it appears");

            yield return TestContext.OneRareTick;

            test.Check(component.FirstVisitDone, "decided on its first rare tick");
            test.Check(!TestContext.IsForbidden(corpse), "allowed by Gleaner");
            test.Check(component.Kind == CarcassKind.WildAnimal, $"a wild animal (was {component.Kind})");
            test.Check(component.Origin == CarcassOrigin.UncausedDeath, $"a death the colony didn't cause (was {component.Origin})");
            test.Check(IsAllowedStatus(component.Status), $"marked allowed (was {component.Status})");
            Clean(corpse);
        }

        private static IEnumerable<int> AutoAllowOff(TestContext test)
        {
            test.Settings.autoAllow = false;
            Corpse corpse = test.KillReachable("Muffalo");
            CarcassComponent component = TestContext.ComponentOf(corpse);
            component.Visit(test.Settings);

            test.Check(TestContext.IsForbidden(corpse), "still forbidden");
            test.Check(component.Status == CarcassStatus.Forbidden, $"marked forbidden (was {component.Status})");
            test.Check(new Alert_CarcassesRotting().Collect(test.Settings).Contains(component), "the alert lists it");
            Clean(corpse);
            yield break;
        }

        private static IEnumerable<int> PlayerForbidsIt(TestContext test)
        {
            test.Settings.recheckEveryRareTicks = 1;
            Corpse corpse = test.KillReachable("Muffalo");
            CarcassComponent component = TestContext.ComponentOf(corpse);
            component.Visit(test.Settings);
            test.Check(!TestContext.IsForbidden(corpse), "allowed first");

            corpse.SetForbidden(true, warnOnFail: false);
            component.Visit(test.Settings);
            test.Check(component.Status == CarcassStatus.ForbiddenByPlayer, $"marked forbidden by the player (was {component.Status})");

            yield return TestContext.OneRareTick * 2;

            test.Check(TestContext.IsForbidden(corpse), "still forbidden two rare ticks later: Gleaner never undoes the player's forbid");
            test.Check(!new Alert_CarcassesRotting().Collect(test.Settings).Contains(component), "the alert leaves it out");
            Clean(corpse);
        }

        private static IEnumerable<int> PlayerForbidSurvivesLoading(TestContext test)
        {
            test.Settings.recheckEveryRareTicks = 1;
            Corpse forbiddenByPlayer = test.KillReachable("Muffalo");
            TestContext.ComponentOf(forbiddenByPlayer).Visit(test.Settings);
            forbiddenByPlayer.SetForbidden(true, warnOnFail: false);
            TestContext.ComponentOf(forbiddenByPlayer).Visit(test.Settings);
            test.Check(TestContext.ComponentOf(forbiddenByPlayer).Status == CarcassStatus.ForbiddenByPlayer, "marked forbidden by the player before saving");

            Corpse allowedByGleaner = test.KillReachable("Muffalo");
            TestContext.ComponentOf(allowedByGleaner).Visit(test.Settings);
            test.Check(!TestContext.IsForbidden(allowedByGleaner), "allowed by Gleaner before saving");

            // Forbidden by the game and not yet looked at when the game is saved.
            Corpse forbiddenByGame = test.KillReachable("Muffalo");
            test.Check(TestContext.IsForbidden(forbiddenByGame), "forbidden by the game before saving");

            string playerId = forbiddenByPlayer.ThingID;
            string gleanerId = allowedByGleaner.ThingID;
            string gameId = forbiddenByGame.ThingID;

            yield return TestSession.Reload;
            yield return TestContext.OneRareTick * 2;

            Corpse player = CorpseById(test, playerId);
            Corpse gleaner = CorpseById(test, gleanerId);
            Corpse game = CorpseById(test, gameId);
            test.Check(player != null && gleaner != null && game != null, "all three carcasses are on the map after loading");
            if (player == null || gleaner == null || game == null)
            {
                yield break;
            }

            test.Check(TestContext.IsForbidden(player), "the player's forbid is kept after loading");
            test.Check(TestContext.ComponentOf(player).Status == CarcassStatus.ForbiddenByPlayer,
                $"still marked forbidden by the player (was {TestContext.ComponentOf(player).Status})");
            test.Check(!new Alert_CarcassesRotting().Collect(test.Settings).Contains(TestContext.ComponentOf(player)), "the alert still leaves it out");
            test.Check(!TestContext.IsForbidden(gleaner), "a carcass Gleaner allowed stays allowed");
            test.Check(!TestContext.IsForbidden(game), "a carcass the game forbade is allowed after loading, as before");
            Clean(player);
            Clean(gleaner);
            Clean(game);
        }

        private static Corpse CorpseById(TestContext test, string thingId)
        {
            return test.Map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>()
                .FirstOrDefault(corpse => corpse.ThingID == thingId);
        }

        private static IEnumerable<int> WaitsForPredator(TestContext test)
        {
            test.Settings.recheckEveryRareTicks = 1;
            Corpse corpse = test.KillReachable("Muffalo");
            CarcassComponent component = TestContext.ComponentOf(corpse);
            Pawn predator = StartEating(test, corpse);
            component.Visit(test.Settings);

            test.Check(component.Status == CarcassStatus.WaitingPredator, $"waiting for the predator (was {component.Status})");
            test.Check(TestContext.IsForbidden(corpse), "still forbidden while the predator eats");

            predator.Destroy();
            component.Visit(test.Settings);
            test.Check(!TestContext.IsForbidden(corpse), "allowed once the predator is gone");
            Clean(corpse);
            yield break;
        }

        private static IEnumerable<int> PredatorForbidsAgain(TestContext test)
        {
            test.Settings.recheckEveryRareTicks = 1;
            Corpse corpse = test.KillReachable("Muffalo");
            CarcassComponent component = TestContext.ComponentOf(corpse);
            component.Visit(test.Settings);
            test.Check(!TestContext.IsForbidden(corpse), "allowed first");

            Pawn predator = StartEating(test, corpse);
            corpse.SetForbidden(true, warnOnFail: false);
            component.Visit(test.Settings);
            test.Check(component.Status == CarcassStatus.WaitingPredator, $"waiting for the predator, not taken for the player's forbid (was {component.Status})");

            predator.Destroy();
            component.Visit(test.Settings);
            test.Check(!TestContext.IsForbidden(corpse), "allowed again once the predator is gone");
            Clean(corpse);
            yield break;
        }

        private static IEnumerable<int> WaitsForHostiles(TestContext test)
        {
            test.Settings.recheckEveryRareTicks = 1;
            Corpse corpse = test.KillReachable("Muffalo");
            CarcassComponent component = TestContext.ComponentOf(corpse);
            Pawn hostile = test.Spawn("Squirrel", test.FreeCellNear(corpse.Position));
            hostile.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forced: true);
            component.Visit(test.Settings);

            test.Check(component.Status == CarcassStatus.WaitingHostiles, $"waiting for the hostile (was {component.Status})");
            test.Check(TestContext.IsForbidden(corpse), "still forbidden with a manhunter close by");

            hostile.Destroy();
            component.Visit(test.Settings);
            test.Check(!TestContext.IsForbidden(corpse), "allowed once the hostile is gone");
            Clean(corpse);
            yield break;
        }

        private static IEnumerable<int> WaitsInFog(TestContext test)
        {
            test.Settings.recheckEveryRareTicks = 1;
            Corpse corpse = test.KillReachable("Muffalo");
            CarcassComponent component = TestContext.ComponentOf(corpse);
            test.Map.fogGrid.Refog(CellRect.SingleCell(corpse.Position));
            component.Visit(test.Settings);

            test.Check(component.Status == CarcassStatus.InFog, $"waiting in the fog (was {component.Status})");
            test.Check(TestContext.IsForbidden(corpse), "still forbidden in an unexplored area");

            test.Map.fogGrid.Unfog(corpse.Position);
            component.Visit(test.Settings);
            test.Check(!TestContext.IsForbidden(corpse), "allowed once explored");
            Clean(corpse);
            yield break;
        }

        private static IEnumerable<int> WaitsOutsideArea(TestContext test)
        {
            test.Settings.recheckEveryRareTicks = 1;
            test.Settings.onlyInsideArea = true;
            Corpse anywhere = test.KillReachable("Muffalo");
            TestContext.ComponentOf(anywhere).Visit(test.Settings);
            test.Check(!TestContext.IsForbidden(anywhere), "allowed anywhere while no area has the name");

            test.Check(test.Map.areaManager.TryMakeNewAllowed(out Area_Allowed area), "made an area");
            area.RenamableLabel = test.Settings.areaName;
            Corpse corpse = test.KillReachable("Muffalo");
            CarcassComponent component = TestContext.ComponentOf(corpse);
            component.Visit(test.Settings);
            test.Check(component.Status == CarcassStatus.OutsideArea, $"waiting outside the area (was {component.Status})");

            area[corpse.Position] = true;
            component.Visit(test.Settings);
            test.Check(!TestContext.IsForbidden(corpse), "allowed once the area covers it");

            area.Delete();
            Clean(anywhere);
            Clean(corpse);
            yield break;
        }

        private static IEnumerable<int> NotOurs(TestContext test)
        {
            test.Settings.ignoredSpecies.Add("Boomalope");
            test.Settings.minimumBodySize = 0.5f;
            Corpse insect = test.KillReachable("Megascarab");
            Corpse humanlike = test.KillReachable("Villager", Find.FactionManager.RandomNonHostileFaction(allowNonHumanlike: false));
            Corpse ignored = test.KillReachable("Boomalope");
            Corpse small = test.KillReachable("Squirrel");
            Alert_CarcassesRotting alert = new Alert_CarcassesRotting();
            foreach (Corpse corpse in new[] { insect, humanlike, ignored, small })
            {
                CarcassComponent component = TestContext.ComponentOf(corpse);
                component.Visit(test.Settings);
                test.Check(component.Status == CarcassStatus.NotOurs, $"{corpse.InnerPawn.def.defName}: left alone (was {component.Status})");
                test.Check(TestContext.IsForbidden(corpse), $"{corpse.InnerPawn.def.defName}: still forbidden");
                test.Check(!alert.Collect(test.Settings).Contains(component), $"{corpse.InnerPawn.def.defName}: not in the alert");
                Clean(corpse);
            }

            test.Check(TestContext.ComponentOf(insect).Kind == CarcassKind.Insect, "a megascarab is an insect");
            test.Check(TestContext.ComponentOf(humanlike).Kind == CarcassKind.Humanlike, "a villager is humanlike");
            yield break;
        }

        private static IEnumerable<int> SettingsChangeReconsiders(TestContext test)
        {
            Corpse insect = test.KillReachable("Megascarab");
            CarcassComponent component = TestContext.ComponentOf(insect);
            component.Visit(test.Settings);
            test.Check(component.Status == CarcassStatus.NotOurs, "left alone while insects are off");

            test.Settings.insects = true;
            component.Reconsider();
            component.Visit(test.Settings);
            test.Check(!TestContext.IsForbidden(insect), "allowed once insects are on");
            Clean(insect);
            yield break;
        }

        private static IEnumerable<int> Origins(TestContext test)
        {
            Pawn hunted = test.Spawn("Muffalo", test.FreeCell(inHomeArea: false, reachable: true));
            test.Map.designationManager.AddDesignation(new Designation(hunted, DesignationDefOf.Hunt));
            Corpse ourKill = test.Kill(hunted);

            Pawn manhunter = test.Spawn("Muffalo", test.FreeCell(inHomeArea: false, reachable: true));
            manhunter.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forced: true);
            Corpse leftover = test.Kill(manhunter);

            Corpse raider = test.KillReachable("Villager", Find.FactionManager.RandomEnemyFaction(allowNonHumanlike: false));
            Corpse wild = test.KillReachable("Muffalo");
            Corpse ours = test.KillReachable("Muffalo", Faction.OfPlayer);

            (Corpse corpse, CarcassOrigin origin)[] expected =
            {
                (ourKill, CarcassOrigin.OurKill),
                (leftover, CarcassOrigin.HostileLeftover),
                (raider, CarcassOrigin.HostileLeftover),
                (wild, CarcassOrigin.UncausedDeath),
                (ours, CarcassOrigin.ColonyAnimal),
            };
            foreach ((Corpse corpse, CarcassOrigin origin) in expected)
            {
                CarcassComponent component = TestContext.ComponentOf(corpse);
                component.Visit(test.Settings);
                Pawn dead = corpse.InnerPawn;
                test.Check(component.Origin == origin, $"{origin}: judged {component.Origin} ({dead.def.defName}, faction {dead.Faction?.Name ?? "none"}, last mental state {dead.mindState?.mentalStateHandler?.CurStateDef?.defName ?? "none"}, forbidden {TestContext.IsForbidden(corpse)})");
                Clean(corpse);
            }

            test.Check(TestContext.ComponentOf(ours).Kind == CarcassKind.ColonyAnimal, "our own muffalo is a colony animal");
            test.Check(TestContext.ComponentOf(ours).Status == CarcassStatus.NotOurs, "our own animals are left alone by default");
            yield break;
        }

        private static IEnumerable<int> AlertListsAndOrders(TestContext test)
        {
            test.Settings.autoAllow = false;
            test.Settings.urgentWithinHours = 12;
            Corpse later = test.KillReachable("Muffalo");
            Corpse sooner = test.KillReachable("Muffalo");
            CompRottable rottable = sooner.GetComp<CompRottable>();
            // Rot slows in the cold, so leave little enough rot that even a cold map rots it within 12 hours.
            rottable.RotProgress = rottable.PropsRot.TicksToRotStart - 500;
            CarcassComponent laterComponent = TestContext.ComponentOf(later);
            CarcassComponent soonerComponent = TestContext.ComponentOf(sooner);
            laterComponent.Visit(test.Settings);
            soonerComponent.Visit(test.Settings);

            Alert_CarcassesRotting alert = new Alert_CarcassesRotting();
            List<CarcassComponent> listed = alert.Collect(test.Settings).ToList();
            test.Check(listed.Contains(laterComponent) && listed.Contains(soonerComponent), "both listed");
            test.Check(listed.IndexOf(soonerComponent) < listed.IndexOf(laterComponent), "the one rotting sooner comes first");
            test.Check(alert.IsUrgent, "urgent with a carcass rotting within 12 hours");
            test.Check(alert.GetLabel().Contains(listed.Count.ToString()), $"the label gives the count: {alert.GetLabel()}");

            test.Settings.alertAlways = false;
            test.Settings.alertWithinHours = 12;
            listed = alert.Collect(test.Settings).ToList();
            test.Check(listed.Contains(soonerComponent) && !listed.Contains(laterComponent), "with a 12-hour window, only the one rotting within it is listed");

            test.Settings.alertWildDeaths = false;
            test.Check(!alert.Collect(test.Settings).Contains(soonerComponent), "wild deaths leave the alert when their part is off");

            test.Settings.alertWildDeaths = true;
            test.Settings.alert = false;
            test.Check(alert.Collect(test.Settings).Count == 0, "nothing listed with the alert off");
            Clean(later);
            Clean(sooner);
            yield break;
        }

        private static IEnumerable<int> AlertTooltip(TestContext test)
        {
            test.Settings.autoAllow = false;
            Corpse first = test.KillReachable("Muffalo");
            Corpse second = test.KillReachable("Muffalo");
            TestContext.ComponentOf(first).Visit(test.Settings);
            TestContext.ComponentOf(second).Visit(test.Settings);

            Alert_CarcassesRotting alert = new Alert_CarcassesRotting();
            alert.Collect(test.Settings);
            string tooltip = alert.GetExplanation();
            test.Check(tooltip.Contains("Muffalo ×"), "two muffalo carcasses share a line");
            test.Check(tooltip.Contains("Gleaner.Reason.Forbidden".Translate().ToString()), "the reason is given in words");
            test.Check(!tooltip.Contains("Gleaner."), "no untranslated keys");

            test.Settings.groupSpecies = false;
            test.Settings.showReasons = false;
            test.Settings.showMeatYield = true;
            alert.Collect(test.Settings);
            tooltip = alert.GetExplanation();
            test.Check(!tooltip.Contains("Muffalo ×"), "one line each when grouping is off");
            test.Check(tooltip.Contains("meat"), "meat yield shown when asked");
            Clean(first);
            Clean(second);
            yield break;
        }

        private static IEnumerable<int> EverySettingHasATooltip(TestContext test)
        {
            foreach (FieldInfo field in typeof(GleanerSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                string setting = char.ToUpperInvariant(field.Name[0]) + field.Name.Substring(1);
                foreach (string part in new[] { "Label", "Does", "Runs", "Cost", "Off" })
                {
                    string key = $"Gleaner.Setting.{setting}.{part}";
                    test.Check(key.CanTranslate(), $"{key} is in the English translation");
                    test.Check(GleanerMod.Explanation(setting).Length > 0, $"{setting} has an explanation");
                }
            }

            foreach (CarcassStatus status in System.Enum.GetValues(typeof(CarcassStatus)))
            {
                test.Check(("Gleaner.Reason." + status).CanTranslate(), $"the reason {status} is in the English translation");
            }

            yield break;
        }

        /// <summary>
        /// Opens the real settings window on each tab. Any error while drawing fails the test, and
        /// a screenshot of each tab lands in the test copy's screenshot folder for a look by eye.
        /// </summary>
        private static IEnumerable<int> SettingsWindow(TestContext test)
        {
            GleanerMod mod = LoadedModManager.GetMod<GleanerMod>();
            test.Check(mod != null, "the game loaded Gleaner's settings");
            if (mod == null)
            {
                yield break;
            }

            // The game picks a larger interface scale for a small window on a high-density screen,
            // which leaves the window bigger than the screen. Captured at the scale most players
            // use; put back afterwards.
            float scaleBefore = Prefs.UIScale;
            Prefs.UIScale = 1f;

            // Every notification on, so the Notifications tab draws all its rows.
            test.Settings.letters = true;
            test.Settings.messages = true;
            test.Settings.countLostToRot = true;
            Dialog_ModSettings window = new Dialog_ModSettings(mod);
            Find.WindowStack.Add(window);
            foreach (SettingsTab tab in System.Enum.GetValues(typeof(SettingsTab)))
            {
                GleanerMod.Tab = tab;
                yield return 0;
                yield return 0;
                ScreenshotTaker.TakeNonSteamShot("gleaner-settings-" + tab);
                yield return 0;
                test.Check(Find.WindowStack.IsOpen(window), $"the window is still open on the {tab} tab");
                float content = (float)typeof(GleanerMod).GetField("viewHeight", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mod);
                // The Statistics tab holds one setting and its count, about 60 high; the others hold many.
                float expected = tab == SettingsTab.Statistics ? 40f : 100f;
                test.Check(content > expected, $"the {tab} tab's settings form one scrolling column ({content} high)");
            }

            window.Close(doCloseSound: false);
            Prefs.UIScale = scaleBefore;
            GleanerMod.Tab = SettingsTab.Carcasses;
            TestSession.Note("The settings window's screenshots are in " + GenFilePaths.ScreenshotFolderPath
                + $" (screen {Screen.width}x{Screen.height}, interface scale {Prefs.UIScale}, window {UI.screenWidth}x{UI.screenHeight})");
        }

        /// <summary>
        /// The screens players have, as the window sees them: the game's interface scale divides the
        /// screen, so a scale below 1 stands in for screens bigger than the test window. The last is
        /// below the smallest the game's options allow (1024 by 768 after scaling), for a forced scale.
        /// </summary>
        private static readonly (int width, int height, float scale, string name, bool offered)[] Screens =
        {
            (1024, 768, 1f, "the smallest the game offers, 4 by 3", true),
            (1280, 800, 1f, "a handheld, 16 by 10", true),
            (1440, 810, 0.75f, "1920 by 1080, 16 by 9", true),
            (1365, 576, 0.75f, "an ultrawide, 21 by 9", true),
            (1280, 800, 1.5f, "below the game's minimum, from a forced scale", false),
        };

        /// <summary>
        /// Opens the window on each screen in <see cref="Screens"/>, on its longest tab. It must fit
        /// the screen and leave the settings room for several rows; a screenshot of each is saved.
        /// Below the game's minimum the window, the game's own fixed 900 by 700 for every mod, can't
        /// fit, and only a patch could change that: there only the settings' room is checked.
        /// </summary>
        private static IEnumerable<int> SettingsWindowOnOtherScreens(TestContext test)
        {
            GleanerMod mod = LoadedModManager.GetMod<GleanerMod>();
            int widthBefore = Screen.width;
            int heightBefore = Screen.height;
            float scaleBefore = Prefs.UIScale;
            GleanerMod.Tab = SettingsTab.Alert;
            FieldInfo settingsHeight = typeof(GleanerMod).GetField("settingsHeight", BindingFlags.NonPublic | BindingFlags.Instance);

            foreach ((int width, int height, float scale, string name, bool offered) in Screens)
            {
                ResolutionUtility.SetResolutionRaw(width, height, false);
                for (int frame = 0; frame < 60 && (Screen.width != width || Screen.height != height); frame++)
                {
                    yield return 0;
                }

                Prefs.UIScale = scale;
                Dialog_ModSettings window = new Dialog_ModSettings(mod);
                Find.WindowStack.Add(window);
                yield return 0;
                yield return 0;
                string size = $"{UI.screenWidth}x{UI.screenHeight}";
                ScreenshotTaker.TakeNonSteamShot($"gleaner-settings-{size}");
                yield return 0;

                Rect screen = new Rect(0f, 0f, UI.screenWidth, UI.screenHeight);
                Rect windowRect = window.windowRect;
                test.Check(!offered || windowRect.xMin >= 0f && windowRect.yMin >= 0f && windowRect.xMax <= screen.xMax + 1f && windowRect.yMax <= screen.yMax + 1f,
                    $"on {name} ({size}), the window fits the screen ({windowRect})");
                float room = (float)settingsHeight.GetValue(mod);
                test.Check(room >= 150f, $"on {name} ({size}), the settings have room for several rows ({room} high)");
                window.Close(doCloseSound: false);
                yield return 0;
            }

            Prefs.UIScale = scaleBefore;
            ResolutionUtility.SetResolutionRaw(widthBefore, heightBefore, false);
            GleanerMod.Tab = SettingsTab.Carcasses;
            yield return 0;
        }

        private static IEnumerable<int> ThousandCarcasses(TestContext test)
        {
            test.Settings.autoAllow = false;
            List<Corpse> corpses = new List<Corpse>();
            for (int i = 0; i < StressCount; i++)
            {
                corpses.Add(test.KillAnimal("Muffalo", inHomeArea: false));
            }

            List<CarcassComponent> components = corpses.Select(TestContext.ComponentOf).ToList();
            GleanerSettings settings = test.Settings;
            foreach (CarcassComponent component in components)
            {
                component.Visit(settings);
            }

            const int passes = 20;
            double perVisit = Timing.NanosecondsPer(passes * components.Count, () =>
            {
                for (int pass = 0; pass < passes; pass++)
                {
                    foreach (CarcassComponent component in components)
                    {
                        component.Visit(settings);
                    }
                }
            });
            test.Measure($"rare-tick decision, forbidden carcass with auto-allow off: {perVisit:F0} ns per carcass");

            settings.autoAllow = true;
            settings.recheckEveryRareTicks = 1;
            settings.requireReachable = false;
            foreach (CarcassComponent component in components)
            {
                component.Reconsider();
            }

            double perCheck = Timing.NanosecondsPer(components.Count, () =>
            {
                foreach (CarcassComponent component in components)
                {
                    component.Visit(settings);
                }
            });
            test.Measure($"auto-allow checks without reachability, then allowing: {perCheck:F0} ns per carcass, once per carcass");

            double perAllowedVisit = Timing.NanosecondsPer(passes * components.Count, () =>
            {
                for (int pass = 0; pass < passes; pass++)
                {
                    foreach (CarcassComponent component in components)
                    {
                        component.Visit(settings);
                    }
                }
            });
            test.Measure($"rare-tick decision, allowed carcass (claimed and storage refresh): {perAllowedVisit:F0} ns per carcass");

            Alert_CarcassesRotting alert = new Alert_CarcassesRotting();
            int listed = alert.Collect(settings).Count;
            double perReport = Timing.NanosecondsPer(passes, () =>
            {
                for (int pass = 0; pass < passes; pass++)
                {
                    alert.Collect(settings);
                }
            });
            test.Measure($"alert report with {listed} carcasses listed: {perReport / 1000.0:F1} µs, every 24 frames");

            double perTooltip = Timing.NanosecondsPer(1, () => alert.GetExplanation());
            test.Measure($"alert tooltip: {perTooltip / 1000.0:F1} µs, only while hovered");

            foreach (Corpse corpse in corpses)
            {
                corpse.Destroy();
            }
            yield break;
        }

        /// <summary>A wild predator, next to the carcass, whose current job is eating it.</summary>
        private static Pawn StartEating(TestContext test, Corpse corpse)
        {
            Pawn predator = test.Spawn("Warg", test.FreeCellAdjacent(corpse.Position));
            predator.needs.food.CurLevelPercentage = 0.05f;
            predator.jobs.StartJob(JobMaker.MakeJob(JobDefOf.PredatorHunt, corpse), JobCondition.InterruptForced);
            return predator;
        }

        private static bool IsAllowedStatus(CarcassStatus status)
        {
            return status == CarcassStatus.AllowedNoHauler || status == CarcassStatus.Claimed || status == CarcassStatus.InWarmStorage;
        }

        /// <summary>Removes a test's carcass so later cases start from a quiet map.</summary>
        private static void Clean(Corpse corpse)
        {
            if (!corpse.Destroyed)
            {
                corpse.Destroy();
            }
        }
    }
}
