using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;

namespace Itrium.Gleaner.Tests.InGame
{
    /// <summary>
    /// Runs the in-game tests when the game is started with <c>-gleanertests=&lt;repository path&gt;</c>.
    /// Each test is a sequence of steps; a step returns how many ticks to advance before the next
    /// one, or <see cref="Reload"/> to save and reload the game first. The session drives the
    /// game's clock itself, with the game paused, so the results don't depend on frame rate.
    /// State lives in static fields because a reload replaces every game object, this runner's
    /// component included.
    /// </summary>
    public static class TestSession
    {
        public const string CommandLineArgument = "gleanertests";

        /// <summary>Yield this from a test to save the game and load it again before the next step.</summary>
        public const int Reload = -1;

        public const string SaveName = "GleanerTests";

        /// <summary>Most ticks advanced in one frame, so the window keeps responding.</summary>
        private const int TicksPerFrame = 500;

        private static readonly List<TestResult> results = new List<TestResult>();
        private static readonly List<string> notes = new List<string>();
        private static IReadOnlyList<TestCase> cases;
        private static int caseIndex = -1;
        private static IEnumerator<int> steps;
        private static TestResult currentResult;
        private static int ticksToAdvance;
        private static bool gameReady;
        private static bool finished;
        private static bool? enabled;
        private static Dictionary<LogMessage, int> errorsBeforeCase;

        // The game counts "-flag" as passed but not "-flag=value", which is how the script passes the
        // repository path; so both forms are checked.
        public static bool Enabled => enabled ??= GenCommandLine.CommandLineArgPassed(CommandLineArgument)
            || GenCommandLine.TryGetCommandLineArg(CommandLineArgument, out _);

        public static TestResult CurrentResult => currentResult;

        public static void Note(string note) => notes.Add(note);

        /// <summary>Called once a game, new or loaded, has finished initializing.</summary>
        public static void OnGameReady()
        {
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            // No raids, animal herds or other events during the tests: they would add pawns and
            // corpses the tests don't expect.
            Find.Storyteller.storytellerComps.Clear();
            Find.Storyteller.incidentQueue.Clear();
            gameReady = true;

            if (cases == null)
            {
                cases = PreviewScene.Enabled ? PreviewScene.All.ToList() : DetectionTests.All.Concat(DecisionTests.All).Concat(NotificationTests.All).ToList();
                CheckGleanerIsTheDevelopmentBuild();
            }
        }

        /// <summary>Called every frame while a game is running.</summary>
        public static void Update()
        {
            if (!gameReady || finished || LongEventHandler.AnyEventNowOrWaiting)
            {
                return;
            }

            if (ticksToAdvance > 0)
            {
                int ticks = Math.Min(ticksToAdvance, TicksPerFrame);
                for (int i = 0; i < ticks; i++)
                {
                    Find.TickManager.DoSingleTick();
                }

                ticksToAdvance -= ticks;
                return;
            }

            if (steps == null && !StartNextCase())
            {
                Finish();
                return;
            }

            bool more;
            try
            {
                more = steps.MoveNext();
            }
            catch (Exception exception)
            {
                currentResult.Fail($"threw {exception}");
                more = false;
            }

            if (!more)
            {
                FailOnNewErrors();
                results.Add(currentResult);
                steps = null;
                return;
            }

            if (steps.Current == Reload)
            {
                gameReady = false;
                GameDataSaveLoader.SaveGame(SaveName);
                GameDataSaveLoader.LoadGame(SaveName);
                return;
            }

            ticksToAdvance = Math.Max(0, steps.Current);
        }

        private static bool StartNextCase()
        {
            caseIndex++;
            if (caseIndex >= cases.Count)
            {
                return false;
            }

            TestCase testCase = cases[caseIndex];
            currentResult = new TestResult(testCase.Name);

            // Every case starts from the default settings; a case changes what it needs.
            Itrium.Gleaner.Settings.GleanerMod.Settings.Reset();
            errorsBeforeCase = Errors();
            steps = testCase.Run(new TestContext()).GetEnumerator();
            return true;
        }

        /// <summary>
        /// A Workshop copy of Gleaner has the same package ID as the development build, and the
        /// game would load only one of them. Testing the wrong one would pass or fail for nothing.
        /// </summary>
        /// <summary>
        /// The game catches exceptions thrown while ticking and logs them as errors, so a test
        /// would never see them. Any error logged while a test ran fails that test.
        /// </summary>
        private static void FailOnNewErrors()
        {
            foreach (KeyValuePair<LogMessage, int> error in Errors())
            {
                if (!errorsBeforeCase.TryGetValue(error.Key, out int repeatsBefore) || error.Value > repeatsBefore)
                {
                    string firstLine = error.Key.text.Split('\n')[0];
                    currentResult.Fail($"logged an error: {firstLine}");
                }
            }
        }

        private static Dictionary<LogMessage, int> Errors()
        {
            return Log.Messages
                .Where(message => message.type == LogMessageType.Error)
                .ToDictionary(message => message, message => message.repeats);
        }

        private static void CheckGleanerIsTheDevelopmentBuild()
        {
            GenCommandLine.TryGetCommandLineArg(CommandLineArgument, out string expected);
            ModContentPack gleaner = LoadedModManager.RunningModsListForReading
                .FirstOrDefault(mod => string.Equals(mod.PackageId, "itrium.gleaner", StringComparison.OrdinalIgnoreCase));
            if (gleaner == null)
            {
                Note("Gleaner is not loaded.");
                cases = Array.Empty<TestCase>();
                return;
            }

            string loaded = ResolvedPath(gleaner.RootDir);
            if (!string.IsNullOrEmpty(expected) && ResolvedPath(expected) != loaded)
            {
                Note($"The game loaded Gleaner from {loaded}, not from {expected}. Remove the other copy and run again.");
                cases = Array.Empty<TestCase>();
                return;
            }

            Note($"Testing Gleaner from {loaded}.");
        }

        private static string ResolvedPath(string path)
        {
            FileSystemInfo target = Directory.ResolveLinkTarget(path, returnFinalTarget: true);
            return Path.GetFullPath(target?.FullName ?? path).TrimEnd(Path.DirectorySeparatorChar);
        }

        private static void Finish()
        {
            finished = true;
            int passed = results.Count(result => result.Passed);
            bool allPassed = cases.Count > 0 && passed == results.Count;

            StringBuilder report = new StringBuilder();
            foreach (string note in notes)
            {
                report.AppendLine($"NOTE {note}");
            }

            foreach (TestResult result in results)
            {
                report.AppendLine($"{(result.Passed ? "PASS" : "FAIL")} {result.Name}");
                foreach (string failure in result.Failures)
                {
                    report.AppendLine($"     - {failure}");
                }

                foreach (string measurement in result.Measurements)
                {
                    report.AppendLine($"     · {measurement}");
                }
            }

            report.AppendLine($"RESULT {(allPassed ? "PASSED" : "FAILED")} {passed}/{results.Count}");

            string path = Path.Combine(GenFilePaths.SaveDataFolderPath, "GleanerTestResults.txt");
            File.WriteAllText(path, report.ToString());
            Log.Message($"[Gleaner tests]\n{report}");
            Root.Shutdown();
        }
    }

    public sealed class TestCase
    {
        public TestCase(string name, Func<TestContext, IEnumerable<int>> run)
        {
            Name = name;
            Run = run;
        }

        public string Name { get; }

        public Func<TestContext, IEnumerable<int>> Run { get; }
    }

    public sealed class TestResult
    {
        private readonly List<string> failures = new List<string>();
        private readonly List<string> measurements = new List<string>();

        public TestResult(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public bool Passed => failures.Count == 0;

        public IReadOnlyList<string> Failures => failures;

        public IReadOnlyList<string> Measurements => measurements;

        public void Fail(string failure) => failures.Add(failure);

        public void Measure(string measurement) => measurements.Add(measurement);
    }

    /// <summary>Adds the test session to every game; it does nothing unless tests were asked for.</summary>
    public class TestRunnerComponent : GameComponent
    {
        public TestRunnerComponent(Game game)
        {
        }

        public override void FinalizeInit()
        {
            if (TestSession.Enabled)
            {
                TestSession.OnGameReady();
            }
        }

        public override void GameComponentUpdate()
        {
            if (TestSession.Enabled)
            {
                TestSession.Update();
            }
        }
    }

    /// <summary>Measures how long an action takes, in nanoseconds per repetition.</summary>
    public static class Timing
    {
        public static double NanosecondsPer(int repetitions, Action action)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            action();
            stopwatch.Stop();
            return stopwatch.Elapsed.TotalMilliseconds * 1_000_000.0 / repetitions;
        }
    }
}
