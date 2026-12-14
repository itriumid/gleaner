using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using DevTools.Testing;
using Itrium.Gleaner.Alerts;
using Itrium.Gleaner.Decision;
using Itrium.Gleaner.Detection;
using Itrium.Gleaner.Settings;
using RimWorld;
using Verse;

namespace Itrium.Gleaner.Tests.DevTools
{
    /// <summary>
    /// Gleaner's save-and-load case from Tests/InGame (DecisionTests.PlayerForbidSurvivesLoading),
    /// on DevTools: the framework generates the game, the test saves and loads it itself, as
    /// DevTools' own Test_SaveLoad does.
    /// </summary>
    [TestFixture(TestType.Playing)]
    public class SaveLoadTests
    {
        private const string SaveName = "Gleaner_DevTools_SaveLoad";
        private const int OneRareTick = 260;
        private const int TicksPerFrame = 50;
        private const int LoadTimeoutSeconds = 120;

        private static GleanerSettings Settings => GleanerMod.Settings;

        [SetUp]
        public void QuietGame()
        {
            Settings.Reset();
            Quiet();
        }

        [OneTimeTearDown]
        public void DeleteSave()
        {
            string path = GenFilePaths.FilePathForSavedGame(SaveName);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        [Test]
        public IEnumerator PlayerForbidSurvivesLoading()
        {
            Settings.recheckEveryRareTicks = 1;
            Corpse forbiddenByPlayer = KillReachable("Muffalo");
            ComponentOf(forbiddenByPlayer).Visit(Settings);
            forbiddenByPlayer.SetForbidden(true, warnOnFail: false);
            ComponentOf(forbiddenByPlayer).Visit(Settings);
            Expect.AreEqual(CarcassStatus.ForbiddenByPlayer, ComponentOf(forbiddenByPlayer).Status, "marked forbidden by the player before saving");

            Corpse allowedByGleaner = KillReachable("Muffalo");
            ComponentOf(allowedByGleaner).Visit(Settings);
            Expect.IsFalse(IsForbidden(allowedByGleaner), "allowed by Gleaner before saving");

            // Forbidden by the game and not yet looked at when the game is saved.
            Corpse forbiddenByGame = KillReachable("Muffalo");
            Expect.IsTrue(IsForbidden(forbiddenByGame), "forbidden by the game before saving");

            string playerId = forbiddenByPlayer.ThingID;
            string gleanerId = allowedByGleaner.ThingID;
            string gameId = forbiddenByGame.ThingID;

            GameDataSaveLoader.SaveGame(SaveName);
            GameDataSaveLoader.LoadGame(SaveName);
            Stopwatch loading = Stopwatch.StartNew();
            while (Current.ProgramState != ProgramState.Playing || LongEventHandler.AnyEventNowOrWaiting)
            {
                if (loading.Elapsed.TotalSeconds > LoadTimeoutSeconds)
                {
                    Expect.IsTrue(false, "timed out loading the save");
                    yield break;
                }

                yield return null;
            }

            Quiet();
            yield return Ticks(OneRareTick * 2);

            Corpse player = CorpseById(playerId);
            Corpse gleaner = CorpseById(gleanerId);
            Corpse game = CorpseById(gameId);
            Expect.IsTrue(player != null && gleaner != null && game != null, "all three carcasses are on the map after loading");
            if (player == null || gleaner == null || game == null)
            {
                yield break;
            }

            Expect.IsTrue(IsForbidden(player), "the player's forbid is kept after loading");
            Expect.AreEqual(CarcassStatus.ForbiddenByPlayer, ComponentOf(player).Status, "still marked forbidden by the player");
            Expect.IsFalse(new Alert_CarcassesRotting().Collect(Settings).Contains(ComponentOf(player)), "the alert still leaves it out");
            Expect.IsFalse(IsForbidden(gleaner), "a carcass Gleaner allowed stays allowed");
            Expect.IsFalse(IsForbidden(game), "a carcass the game forbade is allowed after loading, as before");
            player.Destroy();
            gleaner.Destroy();
            game.Destroy();
        }

        /// <summary>No raids or herds while a case runs, and time moves only when a test ticks it.</summary>
        private static void Quiet()
        {
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            Find.Storyteller.storytellerComps.Clear();
            Find.Storyteller.incidentQueue.Clear();
        }

        private static IEnumerator Ticks(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Find.TickManager.DoSingleTick();
                if (i % TicksPerFrame == TicksPerFrame - 1)
                {
                    yield return null;
                }
            }
        }

        private static CarcassComponent ComponentOf(Corpse corpse) => corpse?.GetComp<CarcassComponent>();

        private static bool IsForbidden(Corpse corpse) => corpse.IsForbidden(Faction.OfPlayer);

        private static Corpse CorpseById(string thingId)
        {
            return Find.CurrentMap.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>()
                .FirstOrDefault(corpse => corpse.ThingID == thingId);
        }

        /// <summary>A wild animal killed outside the home area where a colonist can walk, so auto-allow's checks pass.</summary>
        private static Corpse KillReachable(string pawnKind)
        {
            Map map = Find.CurrentMap;
            if (!CellFinder.TryFindRandomCell(map, cell => IsFree(cell, map) && !cell.Fogged(map) && map.reachability.CanReachColony(cell), out IntVec3 cell))
            {
                throw new System.InvalidOperationException($"No free cell on {map}.");
            }

            map.areaManager.Home[cell] = false;
            Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDef.Named(pawnKind));
            GenSpawn.Spawn(pawn, cell, map);
            pawn.Kill(null);
            return pawn.Corpse;
        }

        private static bool IsFree(IntVec3 cell, Map map)
        {
            return cell.InBounds(map)
                && !cell.InNoBuildEdgeArea(map)
                && cell.Standable(map)
                && cell.GetFirstItem(map) == null
                && cell.GetFirstPawn(map) == null
                && cell.GetFirstBuilding(map) == null;
        }
    }
}
