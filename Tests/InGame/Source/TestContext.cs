using System.Linq;
using Itrium.Gleaner.Detection;
using RimWorld;
using Verse;

namespace Itrium.Gleaner.Tests.InGame
{
    /// <summary>Helpers the tests share: finding cells, making corpses, and recording checks.</summary>
    public sealed class TestContext
    {
        /// <summary>A little more than one rare tick, so every corpse has had its rare tick.</summary>
        public const int OneRareTick = 260;

        public Map Map => Find.CurrentMap;

        public CarcassTracker Tracker => Map.GetComponent<CarcassTracker>();

        public void Check(bool condition, string expectation)
        {
            if (!condition)
            {
                TestSession.CurrentResult.Fail(expectation);
            }
        }

        public void Measure(string measurement) => TestSession.CurrentResult.Measure(measurement);

        /// <summary>An empty, standable cell, inside or outside the home area as asked.</summary>
        public IntVec3 FreeCell(bool inHomeArea)
        {
            Map map = Map;
            if (!CellFinder.TryFindRandomCell(map, cell => IsFree(cell, map), out IntVec3 found))
            {
                throw new System.InvalidOperationException("No free cell on the test map.");
            }

            map.areaManager.Home[found] = inHomeArea;
            return found;
        }

        /// <summary>An empty, standable cell within a few cells of another.</summary>
        public IntVec3 FreeCellNear(IntVec3 center)
        {
            Map map = Map;
            if (!CellFinder.TryFindRandomCellNear(center, map, 4, cell => cell != center && IsFree(cell, map), out IntVec3 found))
            {
                throw new System.InvalidOperationException($"No free cell near {center}.");
            }

            return found;
        }

        public Pawn Spawn(string pawnKind, IntVec3 cell, Faction faction = null)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDef.Named(pawnKind), faction);
            GenSpawn.Spawn(pawn, cell, Map);
            return pawn;
        }

        public Corpse Kill(Pawn pawn)
        {
            pawn.Kill(null);
            return pawn.Corpse;
        }

        /// <summary>A freshly killed wild animal of the given kind, outside or inside the home area.</summary>
        public Corpse KillAnimal(string pawnKind, bool inHomeArea)
        {
            return Kill(Spawn(pawnKind, FreeCell(inHomeArea)));
        }

        public static CarcassComponent ComponentOf(Corpse corpse) => corpse?.GetComp<CarcassComponent>();

        public bool IsTracked(Corpse corpse)
        {
            CarcassComponent component = ComponentOf(corpse);
            return component != null && Tracker.TrackedCarcasses.Contains(component);
        }

        public static bool IsForbidden(Corpse corpse) => corpse.IsForbidden(Faction.OfPlayer);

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
