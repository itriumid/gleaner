using Verse;

namespace Itrium.Gleaner.Detection
{
    /// <summary>
    /// Adds <see cref="CarcassComponent"/> to every flesh corpse type once the game has loaded its
    /// definitions. The game generates corpse types itself rather than reading them from XML, and
    /// it does so before startup code like this runs, so a code change is the only way in.
    /// Mechanoid corpses are skipped: they neither rot nor give meat.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class CarcassComponentInstaller
    {
        static CarcassComponentInstaller()
        {
            int installedCount = 0;
            foreach (ThingDef thingDefinition in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (!thingDefinition.IsCorpse)
                {
                    continue;
                }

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
