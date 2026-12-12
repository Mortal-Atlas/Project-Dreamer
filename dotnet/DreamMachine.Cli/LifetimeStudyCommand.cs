using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Util;

namespace DreamMachine.Cli
{
    static class LifetimeStudyCommand
    {
        public static int Run(string output, int days)
        {
            if (days < 1 || days > 7) throw new ArgumentOutOfRangeException(nameof(days));
            Directory.CreateDirectory(output);
            var results = new List<IList<string>>();
            var equivalence = new List<IList<string>>();
            var timer = Stopwatch.StartNew();
            bool equivalent = true;
            for (int seed = 4301; seed <= 4304; seed++)
            {
                var trace = Execute(output, seed, days, false, results);
                var batched = Execute(output, seed, days, true, results);
                for (int day = 0; day < days; day++)
                {
                    bool match = trace[day] == batched[day];
                    equivalent &= match;
                    equivalence.Add(new[] { N(seed), N(day + 1), trace[day], batched[day], B(match) });
                }
            }
            CsvTable.Write(Path.Combine(output, "daily-development.csv"), new[] { "seed", "mode", "day", "agent", "birth_seed",
                "tick", "age_days", "energy", "hunger", "thirst", "sleep_pressure", "firsthand", "changed", "imitation", "witnessed",
                "failed", "eating", "drinking", "household_replay", "dream_episodes_total", "mentor_utterances_today", "grounded_lessons_today",
                "assessments_today", "vocabulary", "retention_checks", "retention_correct", "transfer_checks", "transfer_correct",
                "native_competence_attempts", "care_episodes", "mean_caregiver_trust", "checkpoint_bytes", "elapsed_seconds" }, results);
            CsvTable.Write(Path.Combine(output, "execution-equivalence.csv"), new[] { "seed", "day", "reference_sha256", "batched_sha256", "exact" }, equivalence);
            File.WriteAllText(Path.Combine(output, "run-resources.txt"), FormattableString.Invariant(
                $"Run seconds {timer.Elapsed.TotalSeconds:F2}\nPeak process working set bytes {Process.GetCurrentProcess().PeakWorkingSet64}\n"));
            return equivalent ? 0 : 2;
        }

        static string[] Execute(string output, int seed, int days, bool batched, List<IList<string>> results)
        {
            string mode = batched ? "batched" : "reference";
            string directory = Path.Combine(output, N(seed), mode);
            Directory.CreateDirectory(directory);
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
            if (!world.EnableHouseholdLife()) throw new InvalidOperationException("The lifetime fixture requires a household.");
            world.EnableLifetimeDevelopment();
            int birthSeed = world.Find("son").Spec.BirthSeed;
            var hashes = new string[days];
            for (int day = 1; day <= days; day++)
            {
                string path = Path.Combine(directory, $"day-{day:D2}.checkpoint");
                int firstEvent = world.Home.ExperienceCount;
                int previousSpeech = world.Conversation.MentorToMentorCount + world.Conversation.MentorToLearnerCount;
                int previousLessons = world.Lifetime.GroundedLessons;
                int previousAssessment = world.Lifetime.DelayedChecks;
                var elapsed = Stopwatch.StartNew();
                if (File.Exists(path)) world = WorldSimulation.LoadPrimaryCheckpoint(path);
                else
                {
                    int firstTick = world.TickCount;
                    while (world.DayIndex < day)
                    {
                        int before = world.TickCount;
                        if (batched) world.AdvanceLifetime(day, 64, 30);
                        else world.Tick();
                        if (world.TickCount <= before || world.TickCount > firstTick + 2400)
                            throw new InvalidOperationException($"The authoritative clock did not finish day {day} within the budget.");
                    }
                    world.SaveCheckpoint(path);
                }
                if (world.DayIndex != day || world.Lifetime == null || world.Find("son").Spec.BirthSeed != birthSeed)
                    throw new InvalidDataException("The checkpoint does not describe the requested lifetime day.");
                var data = File.ReadAllBytes(path);
                hashes[day - 1] = Convert.ToHexString(SHA256.HashData(data));
                var events = Enumerable.Range(firstEvent, world.Home.ExperienceCount - firstEvent)
                    .Select(world.Home.Experience).ToArray();
                foreach (int seat in new[] { FamilySeats.Son, FamilySeats.Daughter })
                {
                    var actual = events.Where(e => e.Actor == seat).ToArray();
                    var learner = world.Find(world.Home.PersonId(seat));
                    var progress = learner.State.Education;
                    var physiology = world.Home.ReadPerson(seat);
                    var infant = world.GetInfantStateBySeat(seat);
                    results.Add(new[] { N(seed), mode, N(day), learner.Spec.Id, N(learner.Spec.BirthSeed), N(world.TickCount),
                        F(learner.Body.AgeDays), F(learner.Body.Energy), F(learner.Body.Hunger), F(physiology.Thirst), F(physiology.SleepPressure),
                        N(actual.Count(e => e.Evidence == HomeEvidence.Firsthand)), N(actual.Count(e => e.Changed)),
                        N(actual.Count(e => e.Evidence == HomeEvidence.Imitation)), N(actual.Count(e => e.Evidence == HomeEvidence.Witnessed)),
                        N(actual.Count(e => e.Evidence == HomeEvidence.Failed)),
                        N(actual.Count(e => e.Activity == HomeActivity.Eat && e.Changed)),
                        N(actual.Count(e => e.Activity == HomeActivity.Drink && e.Changed)),
                        N(actual.Count(e => e.Evidence == HomeEvidence.Replay)), N(learner.State.Dreams?.Episodes.Count ?? 0),
                        N(world.Conversation.MentorToMentorCount + world.Conversation.MentorToLearnerCount - previousSpeech),
                        N(world.Lifetime.GroundedLessons - previousLessons), N(world.Lifetime.DelayedChecks - previousAssessment),
                        N(learner.State.Lexicon.VocabularyCount), N(progress.RetentionChecks), N(progress.CorrectRetention),
                        N(progress.TransferChecks), N(progress.CorrectTransfer), N(learner.State.Competence.IndependentAttempts),
                        N(infant.CareEpisodesReceived), F(infant.CaregiverTrust.Average()),
                        N(data.Length), F((float)elapsed.Elapsed.TotalSeconds) });
                }
            }
            return hashes;
        }

        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        static string F(float value) => CsvTable.Format(value);
        static string B(bool value) => value ? "1" : "0";
    }
}
