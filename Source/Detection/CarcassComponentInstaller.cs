using RimWorld;
using Verse;

namespace Itrium.Gleaner.Detection
{
    /// <summary>
    /// Adds <see cref="CarcassComponent"/> to every flesh corpse type. The game generates corpse
    /// types in code, not from XML, in <see cref="DefGenerator.GenerateImpliedDefs_PreResolve"/>,
    /// and gives them their own components there; a Harmony postfix on that step adds ours at the
    /// same moment, so it goes through the game's reference resolving and error checks like theirs.
    /// It runs once while the game loads (twice with a hot reload, which reuses the corpse types),
    /// never during play. Mechanoid corpses are skipped: they neither rot nor give meat.
    /// </summary>
    public static class CarcassComponentInstaller
    {
        /// <summary>The postfix, applied in <see cref="Settings.GleanerMod"/>'s constructor.</summary>
        public static void AfterImpliedDefinitions()
        {
            int installedCount = 0;
            foreach (ThingDef thingDefinition in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (!thingDefinition.IsCorpse)
                {
                    continue;
                }

                // The game decides whether a corpse rots with the same check, at the same point.
                RaceProperties race = thingDefinition.ingestible?.sourceDef?.race;
                if (race == null || !race.IsFlesh)
                {
                    continue;
                }

                if (thingDefinition.HasComp(typeof(CarcassComponent)))
                {
                    continue;
                }

                thingDefinition.comps.Add(new CompProperties(typeof(CarcassComponent)));
                installedCount++;
            }

            if (Prefs.DevMode)
            {
                Log.Message($"[Gleaner] Watching {installedCount} corpse types.");
            }
        }
    }
}
