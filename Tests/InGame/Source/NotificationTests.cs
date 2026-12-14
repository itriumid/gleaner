using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Itrium.Gleaner.Alerts;
using Itrium.Gleaner.Detection;
using Itrium.Gleaner.Notifications;
using Itrium.Gleaner.Settings;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Itrium.Gleaner.Tests.InGame
{
    /// <summary>
    /// Messages, letters and the lost-to-rot count. Cases run a carcass's decision directly and
    /// send pending groups by hand, so the group window needn't pass in game time.
    /// </summary>
    public static class NotificationTests
    {
        public static IReadOnlyList<TestCase> All { get; } = new[]
        {
            new TestCase("Messages are off by default; when on, carcasses allowed together bring one silent message", GroupedMessage),
            new TestCase("A message group waits for its window, and our own kills get no message by default", MessageWindowAndOurKills),
            new TestCase("A message can wait for a carcass to turn urgent, and comes once", UrgentMessage),
            new TestCase("Letters are off by default; when on, a large carcass gets one and a muffalo none", LargeCarcassLetter),
            new TestCase("A lettered carcass leaves the alert until the player dismisses its letter", LetteredCarcassAndTheAlert),
            new TestCase("A grouped letter is removed once all its carcasses are gone", LetterRemovedWhenGone),
            new TestCase("Valuable parts follow the game's rules: adults with the part, not calves or muffalo", ValuableParts),
            new TestCase("The cause of death names the creature or the condition", CauseOfDeath),
            new TestCase("With the alert off, every covered carcass gets a letter", LettersWithoutAlert),
            new TestCase("Carcasses lost to rot are counted, shown in the alert, and the count starts again on loading", LostToRot),
        };

        private static IEnumerable<int> GroupedMessage(TestContext test)
        {
            Corpse quiet = test.KillReachable("Muffalo");
            TestContext.ComponentOf(quiet).Visit(test.Settings);
            test.Check(NotificationCenter.PendingMessages == 0, "no message with the default settings");
            Clean(quiet);

            test.Settings.messages = true;
            Corpse[] corpses = { test.KillReachable("Muffalo"), test.KillReachable("Muffalo"), test.KillReachable("Muffalo") };
            foreach (Corpse corpse in corpses)
            {
                TestContext.ComponentOf(corpse).Visit(test.Settings);
            }

            test.Check(NotificationCenter.PendingMessages == 3, $"three allowed carcasses wait in one group (was {NotificationCenter.PendingMessages})");
            HashSet<Message> before = new HashSet<Message>(LiveMessages());
            NotificationCenter.SendPending(test.Settings);
            List<Message> sent = LiveMessages().Where(message => !before.Contains(message)).ToList();
            test.Check(sent.Count == 1, $"one message for the group (was {sent.Count})");
            if (sent.Count == 1)
            {
                Message message = sent[0];
                test.Check(message.def == MessageTypeDefOf.SilentInput, $"a silent message (was {message.def.defName})");
                test.Check(message.text == "Allowed 3 carcasses.", $"it counts the carcasses ({message.text})");
                test.Check(message.lookTargets.targets.Count == 3, $"it points at all three (was {message.lookTargets.targets.Count})");
            }

            foreach (Corpse corpse in corpses)
            {
                TestContext.ComponentOf(corpse).Visit(test.Settings);
            }

            test.Check(NotificationCenter.PendingMessages == 0, "a carcass is in one message only");
            CleanAll(corpses);
            yield break;
        }

        private static IEnumerable<int> MessageWindowAndOurKills(TestContext test)
        {
            test.Settings.messages = true;
            test.Settings.messageWhen = MessageWhen.FirstSeen;
            test.Settings.groupWithinHours = 1;

            // Allowed when first seen outside the home area: a kill the colony ordered.
            Corpse ourKill = test.KillReachable("Muffalo");
            ourKill.SetForbidden(false, warnOnFail: false);
            TestContext.ComponentOf(ourKill).Visit(test.Settings);
            test.Check(NotificationCenter.PendingMessages == 0, "no message for our own kill");

            Corpse wild = test.KillReachable("Muffalo");
            TestContext.ComponentOf(wild).Visit(test.Settings);
            test.Check(NotificationCenter.PendingMessages == 1, "a wild death waits for its group");
            NotificationCenter.Update(test.Settings);
            test.Check(NotificationCenter.PendingMessages == 1, "still waiting before the hour has passed");

            test.Settings.groupWithinHours = 0;
            NotificationCenter.Update(test.Settings);
            test.Check(NotificationCenter.PendingMessages == 0, "sent once the window has passed");
            CleanAll(ourKill, wild);
            yield break;
        }

        private static IEnumerable<int> UrgentMessage(TestContext test)
        {
            test.Settings.messages = true;
            test.Settings.messageWhen = MessageWhen.BecomesUrgent;
            test.Settings.autoAllow = false;
            Corpse corpse = test.KillReachable("Muffalo");
            CarcassComponent component = TestContext.ComponentOf(corpse);
            component.Visit(test.Settings);
            test.Check(NotificationCenter.PendingMessages == 0, "no message while it has days left");

            CompRottable rottable = corpse.GetComp<CompRottable>();
            rottable.RotProgress = rottable.PropsRot.TicksToRotStart - 1000;
            component.Visit(test.Settings);
            test.Check(NotificationCenter.PendingMessages == 1, "a message once it turns urgent");
            component.Visit(test.Settings);
            test.Check(NotificationCenter.PendingMessages == 1, "only one, however long it stays urgent");
            NotificationCenter.SendPending(test.Settings);
            Clean(corpse);
            yield break;
        }

        private static IEnumerable<int> LargeCarcassLetter(TestContext test)
        {
            Corpse unlettered = KillAdult(test, "Thrumbo");
            TestContext.ComponentOf(unlettered).Visit(test.Settings);
            test.Check(NotificationCenter.PendingLetters == 0, "no letter with the default settings");
            Clean(unlettered);

            test.Settings.letters = true;
            Corpse thrumbo = KillAdult(test, "Thrumbo");
            Corpse muffalo = test.KillReachable("Muffalo");
            TestContext.ComponentOf(thrumbo).Visit(test.Settings);
            TestContext.ComponentOf(muffalo).Visit(test.Settings);
            test.Check(NotificationCenter.PendingLetters == 1, $"one carcass worth a letter (was {NotificationCenter.PendingLetters})");

            NotificationCenter.SendPending(test.Settings);
            Letter letter = NotificationCenter.FindLetter(thrumbo);
            test.Check(letter != null, "the thrumbo's letter is in the letter stack");
            test.Check(NotificationCenter.FindLetter(muffalo) == null, "the muffalo has none");
            if (letter != null)
            {
                test.Check(letter.def == LetterDefOf.PositiveEvent, "the game's own positive letter");
                test.Check(letter.Label.ToString().ToLowerInvariant().Contains("thrumbo"), $"it names the species ({letter.Label})");
                string text = ((ChoiceLetter)letter).Text.ToString();
                test.Check(text.StartsWith("A thrumbo has died."), $"it reads as a sentence ({text})");
                test.Check(text.Contains("Butchering it yields a thrumbo horn."), $"it names the horn ({text})");
                Find.LetterStack.RemoveLetter(letter);
            }

            CleanAll(thrumbo, muffalo);
            yield break;
        }

        private static IEnumerable<int> LetteredCarcassAndTheAlert(TestContext test)
        {
            test.Settings.letters = true;
            test.Settings.autoAllow = false;
            Corpse thrumbo = KillAdult(test, "Thrumbo");
            CarcassComponent component = TestContext.ComponentOf(thrumbo);
            component.Visit(test.Settings);
            test.Check(Alert_CarcassesRotting.ShouldShow(component, test.Settings), "listed while its letter waits for the group");

            NotificationCenter.SendPending(test.Settings);
            test.Check(component.Lettered, "lettered once the letter is sent");
            test.Check(!Alert_CarcassesRotting.ShouldShow(component, test.Settings), "left out of the alert while the letter is up");
            test.Settings.hideLetteredFromAlert = false;
            test.Check(Alert_CarcassesRotting.ShouldShow(component, test.Settings), "listed again with the setting off");
            test.Settings.hideLetteredFromAlert = true;

            Find.LetterStack.RemoveLetter(component.Letter);
            test.Check(Alert_CarcassesRotting.ShouldShow(component, test.Settings), "listed again once the player dismisses the letter");
            Clean(thrumbo);
            yield break;
        }

        private static IEnumerable<int> LetterRemovedWhenGone(TestContext test)
        {
            test.Settings.letters = true;
            Corpse elephant = KillAdult(test, "Elephant");
            Corpse thrumbo = KillAdult(test, "Thrumbo");
            TestContext.ComponentOf(elephant).Visit(test.Settings);
            TestContext.ComponentOf(thrumbo).Visit(test.Settings);
            NotificationCenter.SendPending(test.Settings);

            Letter letter = NotificationCenter.FindLetter(elephant);
            test.Check(letter != null && letter == NotificationCenter.FindLetter(thrumbo), "one letter for both");
            if (letter == null)
            {
                CleanAll(elephant, thrumbo);
                yield break;
            }

            test.Check(letter.Label.ToString().Contains("2"), $"it counts them ({letter.Label})");
            elephant.Destroy();
            test.Check(Find.LetterStack.LettersListForReading.Contains(letter), "kept while one carcass is left");
            thrumbo.Destroy();
            test.Check(!Find.LetterStack.LettersListForReading.Contains(letter), "removed once both are gone");
        }

        private static IEnumerable<int> ValuableParts(TestContext test)
        {
            Pawn adult = SpawnAged(test, "Elephant", adult: true);
            Pawn calf = SpawnAged(test, "Elephant", adult: false);
            Pawn muffalo = test.Spawn("Muffalo", test.FreeCell(inHomeArea: false));
            ThingDef part = LetterFacts.ValuablePart(adult);
            test.Check(part != null && part.defName == "ElephantTusk", $"an adult elephant gives a tusk (was {part?.defName ?? "nothing"})");
            test.Check(LetterFacts.ValuablePart(calf) == null, "a calf gives none");
            test.Check(LetterFacts.ValuablePart(muffalo) == null, "a muffalo gives none");

            test.Settings.letterLargeCarcass = false;
            test.Settings.letters = true;
            Corpse corpse = test.Kill(adult);
            TestContext.ComponentOf(corpse).Visit(test.Settings);
            test.Check(NotificationCenter.PendingLetters == 1, "the part alone is worth a letter");
            NotificationCenter.SendPending(test.Settings);
            Find.LetterStack.RemoveLetter(NotificationCenter.FindLetter(corpse));
            CleanAll(corpse, test.Kill(calf), test.Kill(muffalo));
            yield break;
        }

        private static IEnumerable<int> CauseOfDeath(TestContext test)
        {
            Pawn bitten = test.Spawn("Muffalo", test.FreeCell(inHomeArea: false));
            BodyPartRecord part = bitten.health.hediffSet.GetNotMissingParts().First(record => record.depth == BodyPartDepth.Outside && record.coverageAbs > 0f);
            Hediff_Injury bite = (Hediff_Injury)HediffMaker.MakeHediff(HediffDefOf.Bite, bitten, part);
            bite.Severity = 1f;
            bite.sourceDef = ThingDef.Named("Warg");
            bitten.health.AddHediff(bite);
            string cause = LetterFacts.CauseOfDeath(bitten);
            test.Check(cause == "killed by a warg", $"names the creature (was {cause ?? "nothing"})");

            Pawn frozen = test.Spawn("Muffalo", test.FreeCell(inHomeArea: false));
            Hediff cold = HediffMaker.MakeHediff(HediffDefOf.Hypothermia, frozen);
            cold.Severity = HediffDefOf.Hypothermia.lethalSeverity;
            frozen.health.hediffSet.AddDirect(cold);
            cause = LetterFacts.CauseOfDeath(frozen);
            test.Check(cause == "died of hypothermia", $"names the condition (was {cause ?? "nothing"})");

            Pawn plain = test.Spawn("Muffalo", test.FreeCell(inHomeArea: false));
            test.Check(LetterFacts.CauseOfDeath(plain) == null, "says nothing when it can't be told");
            CleanAll(test.Kill(bitten), test.Kill(frozen), test.Kill(plain));
            yield break;
        }

        private static IEnumerable<int> LettersWithoutAlert(TestContext test)
        {
            test.Settings.alert = false;
            test.Settings.letters = true;
            Corpse muffalo = test.KillReachable("Muffalo");
            TestContext.ComponentOf(muffalo).Visit(test.Settings);
            test.Check(NotificationCenter.PendingLetters == 1, "a muffalo gets a letter when letters are the only notice");
            NotificationCenter.SendPending(test.Settings);

            test.Settings.letterEveryCarcassWithoutAlert = false;
            Corpse other = test.KillReachable("Muffalo");
            TestContext.ComponentOf(other).Visit(test.Settings);
            test.Check(NotificationCenter.PendingLetters == 0, "only the triggers count with that setting off");
            CleanAll(muffalo, other);
            yield break;
        }

        private static IEnumerable<int> LostToRot(TestContext test)
        {
            test.Settings.ignoredSpecies.Add("Boomalope");
            int before = NotificationCenter.LostToRot;
            Corpse covered = test.KillReachable("Muffalo");
            Corpse ignored = test.KillReachable("Boomalope");
            foreach (Corpse corpse in new[] { covered, ignored })
            {
                CarcassComponent component = TestContext.ComponentOf(corpse);
                component.Visit(test.Settings);
                CompRottable rottable = corpse.GetComp<CompRottable>();
                rottable.RotProgress = rottable.PropsRot.TicksToRotStart + 1;
                component.CompTickRare();
                test.Check(!component.IsTracked, $"the rotten {corpse.InnerPawn.def.label} leaves the list");
            }

            test.Check(NotificationCenter.LostToRot == before + 1, $"one covered carcass lost to rot (was {NotificationCenter.LostToRot - before})");

            test.Settings.countLostToRot = true;
            test.Settings.autoAllow = false;
            Corpse listed = test.KillReachable("Muffalo");
            TestContext.ComponentOf(listed).Visit(test.Settings);
            Alert_CarcassesRotting alert = new Alert_CarcassesRotting();
            alert.Collect(test.Settings);
            string tooltip = alert.GetExplanation();
            test.Check(tooltip.Contains("Lost to rot since you loaded this game: " + NotificationCenter.LostToRot), "the alert's tooltip shows the count");
            CleanAll(covered, ignored, listed);

            yield return TestSession.Reload;

            test.Check(NotificationCenter.LostToRot == 0, $"the count starts again after loading (was {NotificationCenter.LostToRot})");
        }

        /// <summary>An adult of the kind, killed outside the home area where a colonist can walk.</summary>
        private static Corpse KillAdult(TestContext test, string pawnKind)
        {
            return test.Kill(SpawnAged(test, pawnKind, adult: true));
        }

        private static Pawn SpawnAged(TestContext test, string pawnKind, bool adult)
        {
            PawnKindDef kind = PawnKindDef.Named(pawnKind);
            List<LifeStageAge> stages = kind.RaceProps.lifeStageAges;
            float age = adult ? stages[stages.Count - 1].minAge + 1f : stages[0].minAge + 0.01f;
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, fixedBiologicalAge: age, fixedChronologicalAge: age));
            GenSpawn.Spawn(pawn, test.FreeCell(inHomeArea: false, reachable: true), test.Map);
            return pawn;
        }

        private static List<Message> LiveMessages()
        {
            return (List<Message>)typeof(Messages).GetField("liveMessages", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        }

        private static void CleanAll(params Corpse[] corpses)
        {
            foreach (Corpse corpse in corpses)
            {
                Clean(corpse);
            }
        }

        private static void Clean(Corpse corpse)
        {
            if (corpse != null && !corpse.Destroyed)
            {
                corpse.Destroy();
            }
        }
    }
}
