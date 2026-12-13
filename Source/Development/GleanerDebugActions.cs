using System.Text;
using Itrium.Gleaner.Detection;
using LudeonTK;
using RimWorld;
using Verse;

namespace Itrium.Gleaner.Development
{
    /// <summary>
    /// Tools in the game's development-mode menu (Debug actions → Gleaner), for checking the mod
    /// in a running game. They cost nothing until someone clicks them.
    /// </summary>
    public static class GleanerDebugActions
    {
        [DebugAction("Gleaner", "List tracked carcasses", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void ListTrackedCarcasses()
        {
            Map map = Find.CurrentMap;
            CarcassTracker tracker = map.GetComponent<CarcassTracker>();
            if (tracker == null)
            {
                Log.Error("[Gleaner] This map has no carcass tracker.");
                return;
            }

            StringBuilder report = new StringBuilder();
            report.AppendLine($"[Gleaner] {tracker.TrackedCarcasses.Count} tracked carcasses on {map}:");
            foreach (CarcassComponent carcass in tracker.TrackedCarcasses)
            {
                Corpse corpse = carcass.Corpse;
                CompRottable rottable = corpse.GetComp<CompRottable>();
                string rotsIn = rottable == null ? "never" : rottable.TicksUntilRotAtCurrentTemp.ToStringTicksToPeriod();
                report.AppendLine(
                    $"  {corpse.LabelCap} at {corpse.Position}: "
                    + $"{(corpse.IsForbidden(Faction.OfPlayer) ? "forbidden" : "allowed")}, "
                    + $"{(carcass.FirstVisitDone ? "visited" : "waiting for its first rare tick")}, "
                    + $"rots in {rotsIn}");
            }

            Log.Message(report.ToString().TrimEnd());
            Messages.Message($"Gleaner is tracking {tracker.TrackedCarcasses.Count} carcasses; details in the log.", MessageTypeDefOf.NeutralEvent, historical: false);
        }
    }
}
