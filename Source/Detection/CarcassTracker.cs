using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Verse;

namespace Itrium.Gleaner.Detection
{
    /// <summary>
    /// The list of fresh carcasses on one map. Corpses add and remove themselves through
    /// <see cref="CarcassComponent"/>, so nothing ever scans the map. Adding and removing are
    /// constant time: each component remembers its own position in the list.
    /// <para>
    /// This is deliberately not a <see cref="MapComponent"/>: the game writes every map component
    /// into the save by class name, so removing the mod would then log an error for each map on
    /// loading. The list is rebuilt as corpses spawn, so it has nothing to save. Each map's tracker
    /// lives in a table that lets go of it when the map itself is gone.
    /// </para>
    /// </summary>
    public sealed class CarcassTracker
    {
        private static readonly ConditionalWeakTable<Map, CarcassTracker> trackers = new ConditionalWeakTable<Map, CarcassTracker>();

        private readonly List<CarcassComponent> trackedCarcasses = new List<CarcassComponent>();

        private CarcassTracker(Map map)
        {
            Map = map;
        }

        public Map Map { get; }

        public IReadOnlyList<CarcassComponent> TrackedCarcasses => trackedCarcasses;

        /// <summary>The map's tracker, made the first time it is asked for. One table lookup.</summary>
        public static CarcassTracker For(Map map)
        {
            return trackers.GetValue(map, newMap => new CarcassTracker(newMap));
        }

        public void Register(CarcassComponent carcass)
        {
            if (carcass.IsTracked)
            {
                return;
            }

            carcass.trackedIndex = trackedCarcasses.Count;
            carcass.tracker = this;
            trackedCarcasses.Add(carcass);
        }

        public void Unregister(CarcassComponent carcass)
        {
            int index = carcass.trackedIndex;
            if (index < 0 || index >= trackedCarcasses.Count || trackedCarcasses[index] != carcass)
            {
                return;
            }

            int lastIndex = trackedCarcasses.Count - 1;
            CarcassComponent last = trackedCarcasses[lastIndex];
            trackedCarcasses[index] = last;
            last.trackedIndex = index;
            trackedCarcasses.RemoveAt(lastIndex);
            carcass.trackedIndex = -1;
            carcass.tracker = null;
        }
    }
}
