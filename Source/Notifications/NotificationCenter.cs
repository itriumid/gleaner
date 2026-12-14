using System.Collections.Generic;
using System.Text;
using Itrium.Gleaner.Detection;
using Itrium.Gleaner.Settings;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Itrium.Gleaner.Notifications
{
    /// <summary>
    /// Messages, letters and the lost-to-rot count. Carcasses report what happened to them on
    /// their own rare tick; this groups messages and letters over the group window and sends them.
    /// <para>
    /// Nothing here is saved, so a save still holds no class of Gleaner's. The grouping clock is
    /// the game's alert update (<see cref="Alerts.Alert_CarcassesRotting"/> calls
    /// <see cref="Update"/>), which runs every 24 frames during play whether the alert shows or not.
    /// It can't be the carcasses' own tick: allowed carcasses are often hauled away before the
    /// window closes, and a group would then never be sent. Each update is one comparison while a
    /// group is pending, and nothing otherwise.
    /// </para>
    /// <para>
    /// Everything starts again with every game loaded, which is what "since you loaded this game"
    /// means for the count. Carcasses already in a save when it loads get no new message or letter;
    /// they are only matched to letters already in the letter stack.
    /// </para>
    /// </summary>
    public static class NotificationCenter
    {
        public const int TicksPerHour = 2500;

        private static readonly List<CarcassComponent> pendingMessages = new List<CarcassComponent>();
        private static readonly List<CarcassComponent> pendingLetters = new List<CarcassComponent>();
        private static Game game;
        private static int messageGroupStarted;
        private static int letterGroupStarted;
        private static int lostToRot;

        /// <summary>Which message the pending group is, fixed when its first carcass joins.</summary>
        private static MessageWhen pendingMessageKind;

        /// <summary>
        /// "a muffalo carcass" for the group's first carcass, taken when it joins: a carcass hauled
        /// or butchered before the group is sent still counts, but may no longer say what it was.
        /// </summary>
        private static string firstMessageCarcass;

        /// <summary>Carcasses that turned rotten while Gleaner covered them, since this game was loaded.</summary>
        public static int LostToRot
        {
            get
            {
                StartWithGame();
                return lostToRot;
            }
        }

        /// <summary>Carcasses waiting for the message group window to close. For the in-game tests.</summary>
        public static int PendingMessages => pendingMessages.Count;

        /// <summary>Carcasses waiting for the letter group window to close. For the in-game tests.</summary>
        public static int PendingLetters => pendingLetters.Count;

        /// <summary>Called by a carcass when it reaches a moment a message can be about.</summary>
        public static void Notify(CarcassComponent carcass, MessageWhen moment, GleanerSettings settings)
        {
            if (!settings.messages || settings.messageWhen != moment || carcass.MessageSent || carcass.PresentAtLoad)
            {
                return;
            }

            if (settings.messageSkipOurKills && carcass.Origin == Decision.CarcassOrigin.OurKill)
            {
                return;
            }

            StartWithGame();
            if (pendingMessages.Count > 0 && pendingMessageKind != moment)
            {
                // The moment changed in the settings while a group waited: its wording fits only
                // the old moment, so it goes now.
                SendMessage(settings);
            }

            carcass.MessageSent = true;
            if (pendingMessages.Count == 0)
            {
                messageGroupStarted = Find.TickManager.TicksGame;
                pendingMessageKind = moment;
                firstMessageCarcass = ACarcass(carcass);
            }

            pendingMessages.Add(carcass);
            if (settings.groupWithinHours == 0)
            {
                SendMessage(settings);
            }
        }

        /// <summary>Called by a carcass on its first decision as one Gleaner covers.</summary>
        public static void ConsiderLetter(CarcassComponent carcass, GleanerSettings settings)
        {
            if (!settings.letters || carcass.LetterConsidered)
            {
                return;
            }

            carcass.LetterConsidered = true;
            if (carcass.PresentAtLoad)
            {
                // Already there when the save loaded: it may have a letter from before saving.
                carcass.Letter = FindLetter(carcass.Corpse);
                return;
            }

            if (!LetterFacts.WorthALetter(carcass, settings))
            {
                return;
            }

            StartWithGame();
            if (pendingLetters.Count == 0)
            {
                letterGroupStarted = Find.TickManager.TicksGame;
            }

            pendingLetters.Add(carcass);
            if (settings.groupWithinHours == 0)
            {
                SendLetter(settings);
            }
        }

        /// <summary>
        /// Called by a carcass when it leaves Gleaner's list: picked up, butchered, eaten, buried,
        /// destroyed, or rotten.
        /// </summary>
        public static void Gone(CarcassComponent carcass, bool rotted, GleanerSettings settings)
        {
            // A message reports what Gleaner did, which stays true after the carcass is gone, so it
            // stays in its group. A letter asks the player to fetch it, which no longer applies.
            StartWithGame();
            pendingLetters.Remove(carcass);
            if (rotted && carcass.Covered)
            {
                lostToRot++;
            }

            if (carcass.Letter != null && settings.removeLetterWhenGone && Current.Game != null)
            {
                RemoveLetterIfAllGone(carcass.Letter, carcass.Corpse);
            }
        }

        /// <summary>
        /// The grouping clock: sends a group once its window has passed. Called with the game's
        /// alert update; one comparison per pending group.
        /// </summary>
        public static void Update(GleanerSettings settings)
        {
            if (pendingMessages.Count == 0 && pendingLetters.Count == 0)
            {
                return;
            }

            StartWithGame();
            DropTurnedOff(settings);
            int now = Find.TickManager.TicksGame;
            int window = settings.groupWithinHours * TicksPerHour;
            if (pendingMessages.Count > 0 && now - messageGroupStarted >= window)
            {
                SendMessage(settings);
            }

            if (pendingLetters.Count > 0 && now - letterGroupStarted >= window)
            {
                SendLetter(settings);
            }
        }

        /// <summary>Sends whatever is pending now, whatever the window. For the in-game tests.</summary>
        public static void SendPending(GleanerSettings settings)
        {
            StartWithGame();
            DropTurnedOff(settings);
            if (pendingMessages.Count > 0)
            {
                SendMessage(settings);
            }

            if (pendingLetters.Count > 0)
            {
                SendLetter(settings);
            }
        }

        /// <summary>A group whose channel was turned off while it waited is dropped, not sent.</summary>
        private static void DropTurnedOff(GleanerSettings settings)
        {
            if (!settings.messages)
            {
                pendingMessages.Clear();
            }

            if (!settings.letters)
            {
                pendingLetters.Clear();
            }
        }

        /// <summary>
        /// The game's positive letter pointing at this carcass, or null. Letters are the game's own
        /// class and the link to their carcasses isn't saved, so this looks through the letter
        /// stack, which usually holds a handful of letters.
        /// </summary>
        public static Letter FindLetter(Corpse corpse)
        {
            List<Letter> letters = Find.LetterStack.LettersListForReading;
            for (int i = 0; i < letters.Count; i++)
            {
                Letter letter = letters[i];
                if (letter.def == LetterDefOf.PositiveEvent && letter.lookTargets?.targets != null && Targets(letter, corpse))
                {
                    return letter;
                }
            }

            return null;
        }

        private static bool Targets(Letter letter, Thing thing)
        {
            List<GlobalTargetInfo> targets = letter.lookTargets.targets;
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i].Thing == thing)
                {
                    return true;
                }
            }

            return false;
        }

        private static void RemoveLetterIfAllGone(Letter letter, Corpse gone)
        {
            if (!Find.LetterStack.LettersListForReading.Contains(letter) || letter.lookTargets?.targets == null)
            {
                return;
            }

            List<GlobalTargetInfo> targets = letter.lookTargets.targets;
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i].Thing is Corpse other && other != gone && other.Spawned
                    && other.GetComp<CarcassComponent>() is { IsTracked: true })
                {
                    return;
                }
            }

            Find.LetterStack.RemoveLetter(letter);
        }

        private static void SendMessage(GleanerSettings settings)
        {
            List<GlobalTargetInfo> targets = StillThere(pendingMessages);
            string kind = "Gleaner.Message." + pendingMessageKind;
            string text = pendingMessages.Count == 1
                ? (kind + ".One").Translate(firstMessageCarcass.Named("CARCASS"))
                : (kind + ".Many").Translate(pendingMessages.Count.Named("COUNT"));
            text = text.CapitalizeFirst();
            pendingMessages.Clear();
            Messages.Message(text, new LookTargets(targets), MessageTypeDefOf.SilentInput, settings.messageKeepInHistory);
        }

        private static void SendLetter(GleanerSettings settings)
        {
            // A carcass already gone before the window closed would have its letter removed at once.
            pendingLetters.RemoveAll(carcass => !carcass.IsTracked);
            if (pendingLetters.Count == 0)
            {
                return;
            }

            List<GlobalTargetInfo> targets = StillThere(pendingLetters);
            string label;
            StringBuilder text = new StringBuilder();
            if (pendingLetters.Count == 1)
            {
                CarcassComponent carcass = pendingLetters[0];
                Pawn pawn = carcass.Corpse.InnerPawn;
                label = "Gleaner.Letter.One.Label".Translate(pawn.def.label.Named("SPECIES")).CapitalizeFirst();
                AppendProse(text, carcass, settings);
            }
            else
            {
                label = "Gleaner.Letter.Many.Label".Translate(pendingLetters.Count.Named("COUNT"));
                text.Append("Gleaner.Letter.Many.Text".Translate(pendingLetters.Count.Named("COUNT"))).AppendLine().AppendLine();
                for (int i = 0; i < pendingLetters.Count; i++)
                {
                    AppendLine(text, pendingLetters[i], settings);
                }
            }

            Letter letter = LetterMaker.MakeLetter(label, text.ToString().TrimEnd(), LetterDefOf.PositiveEvent, new LookTargets(targets));
            for (int i = 0; i < pendingLetters.Count; i++)
            {
                pendingLetters[i].Letter = letter;
            }

            pendingLetters.Clear();
            Find.LetterStack.ReceiveLetter(letter);
        }

        /// <summary>A letter about one carcass, in sentences: what died, how long it has, what butchering yields, and how it died.</summary>
        private static void AppendProse(StringBuilder text, CarcassComponent carcass, GleanerSettings settings)
        {
            Pawn pawn = carcass.Corpse.InnerPawn;
            string animal = Find.ActiveLanguageWorker.WithIndefiniteArticle(pawn.def.label, Gender.None).CapitalizeFirst();
            string time = carcass.TicksUntilRot.ToStringTicksToPeriod(allowSeconds: false);
            text.Append("Gleaner.Letter.One.Text".Translate(animal.Named("ANIMAL"), time.Named("TIME"), ("Gleaner.Reason." + carcass.Status).Translate().Named("REASON")));
            ThingDef part = LetterFacts.ValuablePart(pawn);
            if (part != null)
            {
                text.Append(' ').Append("Gleaner.Letter.One.Yields".Translate(Find.ActiveLanguageWorker.WithIndefiniteArticle(part.label, Gender.None).Named("PART")));
            }

            if (settings.letterCauseOfDeath && LetterFacts.CauseOfDeath(pawn) is string cause)
            {
                text.Append(' ').Append("Gleaner.Letter.One.Cause".Translate(cause.Named("CAUSE")).CapitalizeFirst());
            }
        }

        /// <summary>"a muffalo carcass", with the article the language needs.</summary>
        private static string ACarcass(CarcassComponent carcass)
        {
            return Find.ActiveLanguageWorker.WithIndefiniteArticle("Gleaner.Message.Carcass".Translate(carcass.Corpse.InnerPawn.def.label.Named("SPECIES")), Gender.None);
        }

        /// <summary>One carcass in a letter: species, time left, where it stands, a valuable part and the cause of death.</summary>
        private static void AppendLine(StringBuilder text, CarcassComponent carcass, GleanerSettings settings)
        {
            Pawn pawn = carcass.Corpse.InnerPawn;
            text.Append("  ").Append(pawn.def.LabelCap);
            text.Append(" · ").Append("Gleaner.Alert.RotsIn".Translate(carcass.TicksUntilRot.ToStringTicksToPeriod(allowSeconds: false, shortForm: true)));
            text.Append(" · ").Append(("Gleaner.Reason." + carcass.Status).Translate());
            ThingDef part = LetterFacts.ValuablePart(pawn);
            if (part != null)
            {
                text.Append(" · ").Append("Gleaner.Letter.Yields".Translate(part.label.Named("PART")));
            }

            if (settings.letterCauseOfDeath && LetterFacts.CauseOfDeath(pawn) is string cause)
            {
                text.Append(" · ").Append(cause);
            }

            text.AppendLine();
        }

        private static List<GlobalTargetInfo> StillThere(List<CarcassComponent> carcasses)
        {
            List<GlobalTargetInfo> targets = new List<GlobalTargetInfo>(carcasses.Count);
            for (int i = 0; i < carcasses.Count; i++)
            {
                Corpse corpse = carcasses[i].Corpse;
                if (corpse.Spawned)
                {
                    targets.Add(new GlobalTargetInfo(corpse));
                }
            }

            return targets;
        }

        /// <summary>Clears everything when another game has been loaded or started.</summary>
        private static void StartWithGame()
        {
            if (game == Current.Game)
            {
                return;
            }

            game = Current.Game;
            pendingMessages.Clear();
            pendingLetters.Clear();
            lostToRot = 0;
        }
    }
}
