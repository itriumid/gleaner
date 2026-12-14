using System.Collections.Generic;
using Itrium.Gleaner.Detection;
using Itrium.Gleaner.Settings;
using Verse;

namespace Itrium.Gleaner.Notifications
{
    /// <summary>
    /// What makes a carcass worth a letter, and what the letter says about it. Asked once per
    /// carcass, on its first decision, and only while letters are on.
    /// </summary>
    public static class LetterFacts
    {
        /// <summary>
        /// Whether any letter trigger fires: a large carcass, a valuable body part, or a species on
        /// the player's list. With the alert off and "every carcass" on, any covered carcass does.
        /// Free to Tiny: a stored number, a short list, and the body parts of animals that have one.
        /// </summary>
        public static bool WorthALetter(CarcassComponent carcass, GleanerSettings settings)
        {
            if (!settings.alert && settings.letterEveryCarcassWithoutAlert)
            {
                return true;
            }

            Pawn pawn = carcass.Corpse.InnerPawn;
            if (settings.letterLargeCarcass && pawn.BodySize >= settings.letterMinimumBodySize)
            {
                return true;
            }

            if (settings.letterSpecies.Count > 0 && settings.letterSpecies.Contains(pawn.def.defName))
            {
                return true;
            }

            return settings.letterValuableParts && ValuablePart(pawn) != null;
        }

        /// <summary>
        /// The part butchering would give besides meat and leather, such as a thrumbo horn, or null.
        /// The game hands it out from the animal kind's life stage, depending on age and sex, and
        /// only while that body part isn't missing (<c>Pawn.ButcherProducts</c>); this asks the same.
        /// </summary>
        public static ThingDef ValuablePart(Pawn pawn)
        {
            // The game skips humanlikes, and asking them for a kind life stage logs an error.
            if (pawn.RaceProps.Humanlike || pawn.ageTracker == null)
            {
                return null;
            }

            BodyPartToDrop part = pawn.ageTracker.CurKindLifeStage?.butcherBodyPart;
            if (part == null)
            {
                return null;
            }

            if (pawn.gender == Gender.Male && !part.allowMale || pawn.gender == Gender.Female && !part.allowFemale)
            {
                return null;
            }

            foreach (BodyPartRecord record in pawn.health.hediffSet.GetNotMissingParts())
            {
                if (record.IsInGroup(part.bodyPartGroup))
                {
                    return part.thing ?? record.def.spawnThingOnRemoved;
                }
            }

            return null;
        }

        /// <summary>
        /// How the animal died, from what the death leaves behind, or null when it can't be told.
        /// The newest injury caused by another creature names it ("a warg"); otherwise a condition
        /// at its lethal severity (hypothermia, malnutrition, a disease) names that. One pass over
        /// the dead animal's conditions, only for a carcass that gets a letter.
        /// </summary>
        public static string CauseOfDeath(Pawn pawn)
        {
            Hediff byCreature = null;
            Hediff lethalCondition = null;
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];
                if (hediff is Hediff_Injury && hediff.sourceDef?.race != null)
                {
                    if (byCreature == null || hediff.ageTicks < byCreature.ageTicks)
                    {
                        byCreature = hediff;
                    }
                }
                else if (hediff.def.lethalSeverity > 0f && hediff.Severity >= hediff.def.lethalSeverity)
                {
                    lethalCondition = hediff;
                }
            }

            if (byCreature != null)
            {
                return "Gleaner.Letter.KilledBy".Translate(Find.ActiveLanguageWorker.WithIndefiniteArticle(byCreature.sourceDef.label, Gender.None).Named("CREATURE"));
            }

            if (lethalCondition != null)
            {
                return "Gleaner.Letter.DiedOf".Translate(lethalCondition.def.label.Named("CONDITION"));
            }

            return null;
        }
    }
}
