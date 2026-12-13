using RimWorld;
using Verse;

namespace Itrium.Gleaner.Detection
{
    /// <summary>
    /// Rides along on a corpse and tells its map's <see cref="CarcassTracker"/> when the corpse
    /// appears and leaves. It saves nothing, so removing the mod from a running save is harmless:
    /// after loading, every corpse spawns again and registers itself.
    /// </summary>
    public class CarcassComponent : ThingComp
    {
        /// <summary>Position in the tracker's list, or -1 when not tracked. Owned by the tracker.</summary>
        internal int trackedIndex = -1;

        private CompRottable rottable;

        public bool IsTracked => trackedIndex >= 0;

        /// <summary>
        /// False until the corpse's first rare tick. The game places a new corpse before it forbids
        /// it, so nothing is decided at the moment it appears.
        /// </summary>
        public bool FirstVisitDone { get; private set; }

        public Corpse Corpse => (Corpse)parent;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            rottable ??= parent.GetComp<CompRottable>();
            FirstVisitDone = false;

            // A carcass that is already rotten, such as one in a save being loaded, can't be used.
            if (rottable != null && rottable.Stage != RotStage.Fresh)
            {
                return;
            }

            parent.Map.GetComponent<CarcassTracker>()?.Register(this);
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            map.GetComponent<CarcassTracker>()?.Unregister(this);
        }

        /// <summary>
        /// The game already rare-ticks every corpse to rot it, so this costs one extra call per
        /// corpse every 250 ticks. Carcasses that can no longer be used stop being tracked here.
        /// </summary>
        public override void CompTickRare()
        {
            base.CompTickRare();
            if (!IsTracked)
            {
                return;
            }

            if (rottable != null && rottable.Stage != RotStage.Fresh)
            {
                parent.Map?.GetComponent<CarcassTracker>()?.Unregister(this);
                return;
            }

            FirstVisitDone = true;
        }
    }
}
