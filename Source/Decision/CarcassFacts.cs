using RimWorld;
using Verse;

namespace Itrium.Gleaner.Decision
{
    /// <summary>What kind of creature a carcass was, from its race's own flags.</summary>
    public enum CarcassKind
    {
        WildAnimal,
        ColonyAnimal,
        Insect,
        Humanlike,

        /// <summary>Anything else with flesh: the game's entities and creatures from other mods.</summary>
        Other,
    }

    /// <summary>
    /// How the carcass came to be, judged only from what every death leaves behind, so that
    /// factions, disasters and creatures from other mods are covered too.
    /// </summary>
    public enum CarcassOrigin
    {
        /// <summary>Nothing the colony ordered: predators, disease, weather, anything else.</summary>
        UncausedDeath,

        /// <summary>A kill the colony ordered: the game leaves those allowed outside the home area.</summary>
        OurKill,

        /// <summary>A pawn hostile to the colony, or one that died in an aggressive mental state.</summary>
        HostileLeftover,

        /// <summary>One of the colony's own animals.</summary>
        ColonyAnimal,
    }

    /// <summary>Where a carcass stands, and so what the alert says about it.</summary>
    public enum CarcassStatus
    {
        /// <summary>Not yet looked at: the corpse hasn't had its first rare tick.</summary>
        New,

        /// <summary>A kind, species or size the settings leave out. Gleaner ignores it.</summary>
        NotOurs,

        /// <summary>Someone of the colony has claimed it: a hauler or butcher is on the way.</summary>
        Claimed,

        /// <summary>Allowed, and nobody has claimed it yet.</summary>
        AllowedNoHauler,

        /// <summary>In a stockpile or shelf that isn't cold enough to stop rot.</summary>
        InWarmStorage,

        /// <summary>Forbidden, and auto-allow is off.</summary>
        Forbidden,

        /// <summary>Forbidden by the player after it was allowed. Gleaner leaves it alone.</summary>
        ForbiddenByPlayer,

        WaitingPredator,
        WaitingHostiles,
        InFog,
        OutsideArea,
        Unreachable,
    }

    public static class CarcassFacts
    {
        public static CarcassKind KindOf(Pawn pawn)
        {
            RaceProperties race = pawn.RaceProps;
            if (race.Humanlike)
            {
                return CarcassKind.Humanlike;
            }

            if (race.Insect)
            {
                return CarcassKind.Insect;
            }

            if (race.Animal && !race.IsAnomalyEntity)
            {
                return pawn.Faction == Faction.OfPlayer ? CarcassKind.ColonyAnimal : CarcassKind.WildAnimal;
            }

            return CarcassKind.Other;
        }

        /// <summary>
        /// Whether the pawn died hostile to the colony: in a hostile faction, or in an aggressive
        /// mental state such as manhunting. Asked when the corpse appears, because the game clears
        /// the mental state a moment after placing the corpse.
        /// </summary>
        public static bool DiedHostile(Pawn pawn)
        {
            if (pawn.Faction != null && pawn.Faction != Faction.OfPlayer && pawn.Faction.HostileTo(Faction.OfPlayer))
            {
                return true;
            }

            MentalStateDef lastState = pawn.mindState?.mentalStateHandler?.CurStateDef;
            return lastState != null && lastState.IsAggro;
        }

        /// <summary>
        /// Judged on the corpse's first rare tick. <paramref name="forbiddenByTheGame"/> is whether
        /// the corpse was forbidden then: outside the home area the game forbids every corpse
        /// except kills the colony ordered (hunting, slaughter), which it leaves allowed.
        /// </summary>
        public static CarcassOrigin OriginOf(Pawn pawn, Map map, IntVec3 cell, bool forbiddenByTheGame, bool diedHostile)
        {
            if (pawn.Faction == Faction.OfPlayer)
            {
                return CarcassOrigin.ColonyAnimal;
            }

            if (diedHostile || DiedHostile(pawn))
            {
                return CarcassOrigin.HostileLeftover;
            }

            bool insideHome = map.areaManager.Home[cell];
            if (!insideHome && !forbiddenByTheGame)
            {
                return CarcassOrigin.OurKill;
            }

            return CarcassOrigin.UncausedDeath;
        }

        public static bool IsWaiting(CarcassStatus status)
        {
            return status == CarcassStatus.WaitingPredator
                || status == CarcassStatus.WaitingHostiles
                || status == CarcassStatus.InFog
                || status == CarcassStatus.OutsideArea
                || status == CarcassStatus.Unreachable;
        }
    }
}
