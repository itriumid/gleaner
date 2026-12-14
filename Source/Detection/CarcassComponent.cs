using System;
using Itrium.Gleaner.Alerts;
using Itrium.Gleaner.Decision;
using Itrium.Gleaner.Notifications;
using Itrium.Gleaner.Settings;
using RimWorld;
using Verse;

namespace Itrium.Gleaner.Detection
{
    /// <summary>
    /// Rides along on a corpse and tells its map's <see cref="CarcassTracker"/> when the corpse
    /// appears and leaves. After loading, every corpse spawns again and registers itself.
    /// <para>
    /// The only thing saved is what can't be worked out again after loading: whether Gleaner meant
    /// the carcass to be allowed, and whether the player forbade it (or a predator was eating it).
    /// They are plain values on the corpse, written only when set, so a save holds no class of
    /// Gleaner's: without Gleaner, the game skips them, and it can still be added to or removed
    /// from a running save.
    /// </para>
    /// <para>
    /// On the corpse's rare tick, which the game already runs every 250 ticks to rot it, it makes
    /// Gleaner's decision: what the carcass is, whether to allow it, and what the alert should say.
    /// </para>
    /// </summary>
    public class CarcassComponent : ThingComp
    {
        /// <summary>What the game reports for a carcass that won't rot at its temperature.</summary>
        public const int FrozenTicks = 72000000;

        /// <summary>Position in the tracker's list, or -1 when not tracked. Owned by the tracker.</summary>
        internal int trackedIndex = -1;

        /// <summary>The tracker listing this carcass, or null when not tracked. Owned by the tracker.</summary>
        internal CarcassTracker tracker;

        private CompRottable rottable;
        private int rareTicksUntilRecheck;
        private int ticksUntilRotWhenChecked = FrozenTicks;
        private int tickChecked;
        private bool broken;

        /// <summary>
        /// Recorded when the corpse first appears, while the dead pawn's mental state is still
        /// there. Kept while the game runs; after loading a save, a manhunter's carcass counts as
        /// a death the colony didn't cause, which the alert covers by default too.
        /// </summary>
        private bool diedHostile;

        /// <summary>
        /// Loaded from a save, and used on the first visit after loading in place of judging the
        /// carcass afresh: a forbidden carcass alone can't tell the game's forbid from the player's.
        /// </summary>
        private bool savedMeantToBeAllowed;

        private CarcassStatus savedStatus = CarcassStatus.New;

        /// <summary>Whether it was urgent on its last visit, so a message goes out only as it turns urgent.</summary>
        private bool wasUrgent;

        public bool IsTracked => trackedIndex >= 0;

        /// <summary>
        /// The carcass was already there when the save loaded. It gets no new message or letter;
        /// it is only matched to a letter already in the letter stack. Kept while the game runs.
        /// </summary>
        public bool PresentAtLoad { get; private set; }

        /// <summary>A message has included it, so it never gets a second one, even after hauling.</summary>
        public bool MessageSent { get; set; }

        /// <summary>Its letter triggers have been weighed, once per carcass.</summary>
        public bool LetterConsidered { get; set; }

        /// <summary>
        /// The letter that mentions it, sent now or found in the letter stack after loading. Kept
        /// while the game runs, never saved: letters are the game's own, saved by the game.
        /// </summary>
        public Letter Letter { get; set; }

        /// <summary>
        /// Its letter is still in the letter stack: the player hasn't dismissed it. A look through
        /// the stack, which usually holds a handful of letters, only for carcasses with a letter.
        /// </summary>
        public bool Lettered => Letter != null && Find.LetterStack.LettersListForReading.Contains(Letter);

        /// <summary>
        /// The last completed judgment found it of a kind, species and size the settings include.
        /// Kept while <see cref="Reconsider"/> waits for the next rare tick, so a carcass that rots
        /// in between still counts as lost.
        /// </summary>
        private bool coveredWhenJudged;

        /// <summary>Gleaner covers it, as last judged.</summary>
        public bool Covered => coveredWhenJudged && !broken;

        /// <summary>
        /// False until the corpse's first rare tick. The game places a new corpse before it forbids
        /// it, so nothing is decided at the moment it appears.
        /// </summary>
        public bool FirstVisitDone { get; private set; }

        public CarcassKind Kind { get; private set; }

        public CarcassOrigin Origin { get; private set; }

        public CarcassStatus Status { get; private set; } = CarcassStatus.New;

        /// <summary>
        /// Whether the carcass should be allowed: it was allowed when first seen (a kill the colony
        /// ordered, or a death inside the home area), or Gleaner allowed it. When it turns up
        /// forbidden after that, a predator or the player did it.
        /// </summary>
        public bool MeantToBeAllowed { get; private set; }

        public Corpse Corpse => (Corpse)parent;

        /// <summary>
        /// Ticks until it rots at the temperature it had on its last rare tick, counted down since,
        /// so the alert asks the game for nothing. Frozen carcasses report <see cref="FrozenTicks"/>.
        /// </summary>
        public int TicksUntilRot
        {
            get
            {
                if (ticksUntilRotWhenChecked >= FrozenTicks)
                {
                    return FrozenTicks;
                }

                return Math.Max(0, ticksUntilRotWhenChecked - (Find.TickManager.TicksGame - tickChecked));
            }
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            rottable ??= parent.GetComp<CompRottable>();
            if (respawningAfterLoad)
            {
                PresentAtLoad = true;
            }

            FirstVisitDone = false;
            Status = CarcassStatus.New;
            MeantToBeAllowed = false;
            ticksUntilRotWhenChecked = FrozenTicks;

            // A carcass that is already rotten, such as one in a save being loaded, can't be used;
            // one that never rots (some creatures from other mods) never needs saving from rot.
            if (rottable == null || rottable.Stage != RotStage.Fresh)
            {
                return;
            }

            // Tiny: a faction check and a field read, once per corpse appearing.
            if (!diedHostile && !respawningAfterLoad && ((Corpse)parent).InnerPawn is Pawn pawn)
            {
                diedHostile = CarcassFacts.DiedHostile(pawn);
            }

            CarcassTracker.For(parent.Map).Register(this);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            bool meantToBeAllowed = MeantToBeAllowed;
            CarcassStatus kept = Status == CarcassStatus.ForbiddenByPlayer || Status == CarcassStatus.WaitingPredator
                ? Status
                : CarcassStatus.New;
            if (Scribe.mode == LoadSaveMode.Saving && !FirstVisitDone)
            {
                // Saved again before its first visit since loading: keep what was loaded.
                meantToBeAllowed = savedMeantToBeAllowed;
                kept = savedStatus;
            }

            // Written only when they differ from the defaults, so most carcasses write nothing.
            Scribe_Values.Look(ref meantToBeAllowed, "gleanerMeantToBeAllowed", false);
            Scribe_Values.Look(ref kept, "gleanerStatus", CarcassStatus.New);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                savedMeantToBeAllowed = meantToBeAllowed;
                savedStatus = kept;
            }
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            if (tracker == null)
            {
                return;
            }

            tracker.Unregister(this);
            NotificationCenter.Gone(this, rotted: false, GleanerMod.Settings);
        }

        /// <summary>
        /// The game already rare-ticks every corpse to rot it, so this costs one extra call per
        /// corpse every 250 ticks. Most visits are a few comparisons; the filters run on the first
        /// visit and then only on rechecks for carcasses still waiting.
        /// </summary>
        public override void CompTickRare()
        {
            base.CompTickRare();
            if (!IsTracked || broken)
            {
                return;
            }

            if (rottable.Stage != RotStage.Fresh)
            {
                tracker.Unregister(this);
                NotificationCenter.Gone(this, rotted: true, GleanerMod.Settings);
                return;
            }

            try
            {
                Visit(GleanerMod.Settings);
            }
            catch (Exception exception)
            {
                // A creature from another mod that breaks an assumption: leave this carcass alone
                // instead of failing every 250 ticks, and say so once per kind of carcass, not once
                // per body, so a modded hive's dozen dead bugs log one error, not a dozen.
                broken = true;
                Status = CarcassStatus.NotOurs;
                Log.ErrorOnce($"[Gleaner] Skipping {parent.def.label} carcasses after an error; please report it with your mod list. {exception}",
                    Gen.HashCombineInt(parent.def.shortHash, 0x6c65616e));
            }
        }

        /// <summary>
        /// One rare tick's decision, then whether it just turned urgent (only when a message is
        /// waiting for that moment). Public so the in-game tests can run it directly.
        /// </summary>
        public void Visit(GleanerSettings settings)
        {
            Judge(settings);
            if (settings.messages && settings.messageWhen == MessageWhen.BecomesUrgent)
            {
                // Tiny: a subtraction and the alert's own checks on this carcass.
                bool urgent = TicksUntilRot <= settings.urgentWithinHours * NotificationCenter.TicksPerHour
                    && Alert_CarcassesRotting.ShouldShow(this, settings);
                if (urgent && !wasUrgent)
                {
                    NotificationCenter.Notify(this, MessageWhen.BecomesUrgent, settings);
                }

                wasUrgent = urgent;
            }
        }

        /// <summary>What the carcass is on its first visit, then whether to allow it.</summary>
        private void Judge(GleanerSettings settings)
        {
            ticksUntilRotWhenChecked = rottable.TicksUntilRotAtCurrentTemp;
            tickChecked = Find.TickManager.TicksGame;

            Corpse corpse = Corpse;
            if (!FirstVisitDone)
            {
                FirstVisitDone = true;
                Pawn pawn = corpse.InnerPawn;
                bool forbidden = corpse.IsForbidden(Faction.OfPlayer);
                Kind = CarcassFacts.KindOf(pawn);
                Origin = CarcassFacts.OriginOf(pawn, corpse.Map, corpse.Position, forbidden, diedHostile);
                MeantToBeAllowed = savedMeantToBeAllowed || !forbidden;
                Status = savedStatus;
                savedMeantToBeAllowed = false;
                savedStatus = CarcassStatus.New;

                // Only covered carcasses are saved with a status of their own.
                coveredWhenJudged = Status != CarcassStatus.New;
                if (PresentAtLoad)
                {
                    // Relinks a letter sent before saving, whatever the status it was saved with.
                    NotificationCenter.ConsiderLetter(this, settings);
                }
            }

            if (Status == CarcassStatus.New)
            {
                if (!CarcassFilters.IsOurs(corpse, Kind, settings))
                {
                    Status = CarcassStatus.NotOurs;
                    coveredWhenJudged = false;
                    return;
                }

                coveredWhenJudged = true;
                Decide(corpse, settings);
                NotificationCenter.Notify(this, MessageWhen.FirstSeen, settings);
                NotificationCenter.ConsiderLetter(this, settings);
                return;
            }

            if (Status == CarcassStatus.NotOurs || Status == CarcassStatus.ForbiddenByPlayer)
            {
                return;
            }

            // Waiting carcasses are looked at again every few rare ticks; the others only need
            // their claimed or stored state refreshed, which is cheap.
            if (CarcassFacts.IsWaiting(Status) && --rareTicksUntilRecheck > 0)
            {
                return;
            }

            Decide(corpse, settings);
        }

        /// <summary>
        /// Runs the checks again on the next rare tick, after the settings change, so a carcass
        /// the old settings left out can be picked up. What it is and how it died stay as judged on
        /// its first visit, and a carcass the player forbade stays theirs.
        /// </summary>
        public void Reconsider()
        {
            if (FirstVisitDone && !broken && Status != CarcassStatus.ForbiddenByPlayer)
            {
                Status = CarcassStatus.New;
            }
        }

        private void Decide(Corpse corpse, GleanerSettings settings)
        {
            bool forbidden = corpse.IsForbidden(Faction.OfPlayer);
            if (forbidden && MeantToBeAllowed)
            {
                // Allowed before and forbidden now: a wild predator forbids its kill when it starts
                // eating. Once it has gone, the carcass goes through the checks again below.
                // Without a predator, the player did it, and Gleaner never undoes that.
                if (CarcassFilters.PredatorEating(corpse))
                {
                    Wait(CarcassStatus.WaitingPredator, settings);
                    return;
                }

                if (Status != CarcassStatus.WaitingPredator)
                {
                    Status = CarcassStatus.ForbiddenByPlayer;
                    return;
                }
            }

            if (forbidden)
            {
                if (!settings.autoAllow)
                {
                    Status = CarcassStatus.Forbidden;
                    return;
                }

                CarcassStatus? obstacle = CarcassFilters.Obstacle(corpse, settings);
                if (obstacle.HasValue)
                {
                    Wait(obstacle.Value, settings);
                    return;
                }

                corpse.SetForbidden(false, warnOnFail: false);
                NotificationCenter.Notify(this, MessageWhen.Allowed, settings);
            }

            // Allowed now, by Gleaner, the game or the player: if it turns up forbidden later,
            // that was a predator or the player.
            MeantToBeAllowed = true;
            Status = AllowedStatus(corpse);
        }

        private void Wait(CarcassStatus status, GleanerSettings settings)
        {
            Status = status;
            rareTicksUntilRecheck = Math.Max(1, settings.recheckEveryRareTicks);
        }

        /// <summary>For an allowed carcass: claimed by a colonist, sitting in storage that isn't cold, or waiting for a hauler.</summary>
        private static CarcassStatus AllowedStatus(Corpse corpse)
        {
            if (corpse.Map.reservationManager.IsReservedByAnyoneOf(corpse, Faction.OfPlayer))
            {
                return CarcassStatus.Claimed;
            }

            return corpse.IsInValidStorage() ? CarcassStatus.InWarmStorage : CarcassStatus.AllowedNoHauler;
        }
    }
}
