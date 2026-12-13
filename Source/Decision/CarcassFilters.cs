using System.Collections.Generic;
using Itrium.Gleaner.Settings;
using RimWorld;
using Verse;
using Verse.AI;

namespace Itrium.Gleaner.Decision
{
    /// <summary>
    /// The checks a carcass goes through, cheapest first. Each says which setting it follows and
    /// what it costs; the settings window repeats that in each tooltip.
    /// </summary>
    public static class CarcassFilters
    {
        /// <summary>
        /// Whether Gleaner looks after this carcass at all: its kind, species and size. Free, or
        /// Small when size is measured by meat yield. Runs once per carcass appearing.
        /// </summary>
        public static bool IsOurs(Corpse corpse, CarcassKind kind, GleanerSettings settings)
        {
            switch (kind)
            {
                case CarcassKind.WildAnimal when !settings.wildAnimals:
                case CarcassKind.ColonyAnimal when !settings.colonyAnimals:
                case CarcassKind.Insect when !settings.insects:
                case CarcassKind.Humanlike when !settings.humanlikes:
                case CarcassKind.Other when !settings.otherCreatures:
                    return false;
            }

            Pawn pawn = corpse.InnerPawn;
            if (settings.ignoredSpecies.Count > 0 && settings.ignoredSpecies.Contains(pawn.def.defName))
            {
                return false;
            }

            if (settings.sizeMeasure == SizeMeasure.BodySize)
            {
                return settings.minimumBodySize <= 0f || pawn.BodySize >= settings.minimumBodySize;
            }

            return settings.minimumMeatYield <= 0f || MeatYield(corpse) >= settings.minimumMeatYield;
        }

        public static float MeatYield(Corpse corpse)
        {
            return corpse.InnerPawn.GetStatValue(StatDefOf.MeatAmount);
        }

        /// <summary>
        /// What stands between this carcass and being allowed, or null when nothing does. Runs
        /// on the first rare tick, then on rechecks while it waits.
        /// </summary>
        public static CarcassStatus? Obstacle(Corpse corpse, GleanerSettings settings)
        {
            Map map = corpse.Map;
            IntVec3 cell = corpse.Position;

            // Free: the fog grid is an array lookup.
            if (settings.skipFogged && cell.Fogged(map))
            {
                return CarcassStatus.InFog;
            }

            // Free: an area is a grid. Until the named area exists on a map, that map allows anywhere.
            if (settings.onlyInsideArea && !string.IsNullOrEmpty(settings.areaName))
            {
                Area area = map.areaManager.GetLabeled(settings.areaName);
                if (area != null && !area[cell])
                {
                    return CarcassStatus.OutsideArea;
                }
            }

            // Tiny: the pawns on nine cells.
            if (settings.waitForPredators && PredatorEating(corpse))
            {
                return CarcassStatus.WaitingPredator;
            }

            // Small: the map's cached list of hostile targets.
            if (settings.waitForHostiles && HostileNear(map, cell, settings.hostileRadius))
            {
                return CarcassStatus.WaitingHostiles;
            }

            // Moderate, but cached by the game: whether a colonist can walk there.
            if (settings.requireReachable && !map.reachability.CanReachColony(cell))
            {
                return CarcassStatus.Unreachable;
            }

            return null;
        }

        /// <summary>
        /// A wild predator doesn't reserve its kill, so the reservation system can't say. Its job
        /// targets the dead animal until it starts eating, then the corpse.
        /// </summary>
        public static bool PredatorEating(Corpse corpse)
        {
            Map map = corpse.Map;
            foreach (IntVec3 cell in GenAdjFast.AdjacentCells8Way(corpse.Position))
            {
                if (cell.InBounds(map) && IsEatingIt(cell, map, corpse))
                {
                    return true;
                }
            }

            return IsEatingIt(corpse.Position, map, corpse);
        }

        private static bool IsEatingIt(IntVec3 cell, Map map, Corpse corpse)
        {
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Pawn pawn && pawn.CurJobDef == JobDefOf.PredatorHunt)
                {
                    Thing target = pawn.CurJob.targetA.Thing;
                    if (target == corpse || target == corpse.InnerPawn)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool HostileNear(Map map, IntVec3 cell, int radius)
        {
            int radiusSquared = radius * radius;
            foreach (IAttackTarget target in map.attackTargetsCache.TargetsHostileToColony)
            {
                Thing thing = target.Thing;
                if (thing.Spawned && (thing.Position - cell).LengthHorizontalSquared <= radiusSquared && !target.ThreatDisabled(null))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
