using System.Collections.Generic;
using System.Text;
using Itrium.Gleaner.Decision;
using Itrium.Gleaner.Detection;
using Itrium.Gleaner.Notifications;
using Itrium.Gleaner.Settings;
using RimWorld;
using UnityEngine;
using Verse;

namespace Itrium.Gleaner.Alerts
{
    /// <summary>
    /// A standing alert for carcasses that will rot before anyone uses them. The game finds it by
    /// itself (a leaf class with a parameterless constructor) and asks for its report every 24
    /// frames. The report only reads what each carcass decided on its own rare tick, so it costs a
    /// pass over the tracked carcasses (a few comparisons each) and a sort of the few that qualify.
    /// The tooltip is built only while the player hovers over the alert.
    /// <para>
    /// The game asks every alert for its report every 24 frames, even when the alert is off or
    /// has nothing to show, so this is also the clock for grouping messages and letters.
    /// </para>
    /// </summary>
    public class Alert_CarcassesRotting : Alert
    {
        private const int TicksPerHour = 2500;

        private readonly List<CarcassComponent> candidates = new List<CarcassComponent>();
        private readonly List<Thing> culprits = new List<Thing>();
        private bool urgent;

        public Alert_CarcassesRotting()
        {
            defaultPriority = AlertPriority.Medium;
        }

        public override AlertPriority Priority
        {
            get
            {
                GleanerSettings settings = GleanerMod.Settings;
                return urgent && settings.highPriorityWhenUrgent ? AlertPriority.High : AlertPriority.Medium;
            }
        }

        protected override Color BGColor
        {
            get
            {
                if (!urgent)
                {
                    return Color.clear;
                }

                GleanerSettings settings = GleanerMod.Settings;
                if (settings.criticalStyleWhenUrgent)
                {
                    // The game's pulsing red, borrowed without its critical alert class, which
                    // would also post a large threat message every time it starts.
                    return Alert_Critical.BgColor();
                }

                Color tint = settings.urgentColor;
                tint.a = 0.6f;
                return tint;
            }
        }

        public override AlertReport GetReport()
        {
            NotificationCenter.Update(GleanerMod.Settings);
            Collect(GleanerMod.Settings);
            if (candidates.Count == 0)
            {
                return AlertReport.Inactive;
            }

            return AlertReport.CulpritsAre(culprits);
        }

        public override string GetLabel()
        {
            return "Gleaner.Alert.Label".Translate(candidates.Count);
        }

        public override TaggedString GetExplanation()
        {
            GleanerSettings settings = GleanerMod.Settings;
            StringBuilder text = new StringBuilder();
            text.AppendLine("Gleaner.Alert.Intro".Translate());
            text.AppendLine();

            int index = 0;
            while (index < candidates.Count)
            {
                CarcassComponent first = candidates[index];
                int count = 1;
                float meat = settings.showMeatYield ? CarcassFilters.MeatYield(first.Corpse) : 0f;
                if (settings.groupSpecies)
                {
                    // The list is sorted by time left, so carcasses grouped on one line are the
                    // same species waiting for the same reason; the line shows the soonest.
                    for (int other = index + 1; other < candidates.Count; other++)
                    {
                        CarcassComponent next = candidates[other];
                        if (next.Corpse.InnerPawn.def == first.Corpse.InnerPawn.def && next.Status == first.Status)
                        {
                            candidates.RemoveAt(other);
                            candidates.Insert(index + count, next);
                            if (settings.showMeatYield)
                            {
                                meat += CarcassFilters.MeatYield(next.Corpse);
                            }

                            count++;
                        }
                    }
                }

                text.Append("  ").Append(first.Corpse.InnerPawn.def.LabelCap);
                if (count > 1)
                {
                    text.Append(" ×").Append(count);
                }

                text.Append(" · ").Append("Gleaner.Alert.RotsIn".Translate(first.TicksUntilRot.ToStringTicksToPeriod(allowSeconds: false, shortForm: true)));
                if (settings.showMeatYield)
                {
                    text.Append(" · ").Append("Gleaner.Alert.Meat".Translate(Mathf.RoundToInt(meat)));
                }

                if (settings.showReasons)
                {
                    text.Append(" · ").Append(("Gleaner.Reason." + first.Status).Translate());
                }

                text.AppendLine();
                index += count;
            }

            text.AppendLine();
            if (settings.countLostToRot)
            {
                text.AppendLine("Gleaner.Alert.LostToRot".Translate(NotificationCenter.LostToRot.Named("COUNT")));
                text.AppendLine();
            }

            text.Append("Gleaner.Alert.Click".Translate());
            return text.ToString();
        }

        /// <summary>Fills the candidates, soonest to rot first. Public for the in-game tests.</summary>
        public IReadOnlyList<CarcassComponent> Collect(GleanerSettings settings)
        {
            candidates.Clear();
            culprits.Clear();
            urgent = false;
            if (!settings.alert)
            {
                return candidates;
            }

            int window = settings.alertAlways ? CarcassComponent.FrozenTicks : settings.alertWithinHours * TicksPerHour;
            List<Map> maps = Find.Maps;
            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                IReadOnlyList<CarcassComponent> tracked = CarcassTracker.For(maps[mapIndex]).TrackedCarcasses;
                for (int i = 0; i < tracked.Count; i++)
                {
                    CarcassComponent carcass = tracked[i];
                    int ticksLeft = carcass.TicksUntilRot;
                    if (ticksLeft < window && ShouldShow(carcass, settings))
                    {
                        candidates.Add(carcass);
                    }
                }
            }

            if (candidates.Count == 0)
            {
                return candidates;
            }

            candidates.Sort((a, b) => a.TicksUntilRot.CompareTo(b.TicksUntilRot));
            urgent = candidates[0].TicksUntilRot <= settings.urgentWithinHours * TicksPerHour;
            for (int i = 0; i < candidates.Count; i++)
            {
                culprits.Add(candidates[i].Corpse);
            }

            return candidates;
        }

        public bool IsUrgent => urgent;

        /// <summary>Whether a carcass belongs in the alert: nobody is dealing with it, and the player wants to hear about it.</summary>
        public static bool ShouldShow(CarcassComponent carcass, GleanerSettings settings)
        {
            // Frozen, in a freezer or outside in winter: the game's rot timer has stopped.
            if (carcass.TicksUntilRot >= CarcassComponent.FrozenTicks)
            {
                return false;
            }

            // With both the alert and letters on, a carcass a letter already mentions isn't listed twice.
            if (carcass.Lettered && settings.letters && settings.hideLetteredFromAlert)
            {
                return false;
            }

            switch (carcass.Status)
            {
                case CarcassStatus.New:
                case CarcassStatus.NotOurs:
                case CarcassStatus.Claimed:
                case CarcassStatus.ForbiddenByPlayer:
                    return false;
                case CarcassStatus.InWarmStorage:
                    return settings.alertInWarmStorage;
            }

            switch (carcass.Origin)
            {
                case CarcassOrigin.UncausedDeath:
                    return settings.alertWildDeaths;
                case CarcassOrigin.OurKill:
                    return settings.alertOurKills;
                case CarcassOrigin.HostileLeftover:
                    return settings.alertHostileLeftovers;
                case CarcassOrigin.ColonyAnimal:
                    return settings.alertColonyAnimals;
                default:
                    return true;
            }
        }
    }
}
