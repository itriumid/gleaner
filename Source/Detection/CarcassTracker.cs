using System.Collections.Generic;
using Verse;

namespace Itrium.Gleaner.Detection
{
    /// <summary>
    /// The list of fresh carcasses on one map. Corpses add and remove themselves through
    /// <see cref="CarcassComponent"/>, so nothing ever scans the map. Adding and removing are
    /// constant time: each component remembers its own position in the list.
    /// </summary>
    public class CarcassTracker : MapComponent
    {
        private readonly List<CarcassComponent> trackedCarcasses = new List<CarcassComponent>();

        public CarcassTracker(Map map)
            : base(map)
        {
        }

        public IReadOnlyList<CarcassComponent> TrackedCarcasses => trackedCarcasses;

        public void Register(CarcassComponent carcass)
        {
            if (carcass.IsTracked)
            {
                return;
            }

            carcass.trackedIndex = trackedCarcasses.Count;
            trackedCarcasses.Add(carcass);
        }

        public void Unregister(CarcassComponent carcass)
        {
            int index = carcass.trackedIndex;
            if (index < 0 || index >= trackedCarcasses.Count || trackedCarcasses[index] != carcass)
            {
                carcass.trackedIndex = -1;
                return;
            }

            int lastIndex = trackedCarcasses.Count - 1;
            CarcassComponent last = trackedCarcasses[lastIndex];
            trackedCarcasses[index] = last;
            last.trackedIndex = index;
            trackedCarcasses.RemoveAt(lastIndex);
            carcass.trackedIndex = -1;
        }
    }
}
