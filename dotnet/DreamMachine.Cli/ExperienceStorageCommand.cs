using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Util;

namespace DreamMachine.Cli
{
    static class ExperienceStorageCommand
    {
        enum StudyArm { Full, Selective, Uniform, AutobiographyMasked }

        public static int Run(string output, string source, int day)
        {
            Directory.CreateDirectory(output);
            var rows = new List<IList<string>>();
            bool lossless = true;
            foreach (string folder in Directory.GetDirectories(source).OrderBy(path => path, StringComparer.Ordinal))
            {
                string path = Path.Combine(folder, "reference", $"day-{day:D2}.checkpoint");
                if (!File.Exists(path)) continue;
                var raw = WorldSimulation.LoadPrimaryCheckpoint(path);
                byte[] full = raw.CaptureCheckpoint();
                var baseline = WorldSimulation.RestoreCheckpoint(full);
                AdvanceOneDay(baseline, day + 1);
                byte[] expected = baseline.CaptureCheckpoint();
                foreach (StudyArm arm in Enum.GetValues<StudyArm>())
                {
                    var armStart = WorldSimulation.RestoreCheckpoint(full);
                    if (arm == StudyArm.AutobiographyMasked)
                        foreach (var participant in armStart.Children)
                            participant.State.LibraryMasks |= LibraryAblationMask.MaskLibraryThree;
                    var encoding = arm switch
                    {
                        StudyArm.Selective => ExperienceStorage.Selective,
                        StudyArm.Uniform => ExperienceStorage.Uniform,
                        _ => ExperienceStorage.Full
                    };
                    var stopwatch = Stopwatch.StartNew();
                    byte[] stored = armStart.CaptureCheckpoint(encoding);
                    float writeTime = (float)stopwatch.Elapsed.TotalMilliseconds;
                    string label = Path.GetFileName(folder);
                    WorldSimulation.PublishCheckpoint(Path.Combine(output, $"{label}-{arm}.checkpoint"), stored,
                        pending => WorldSimulation.LoadPrimaryCheckpoint(pending) != null);
                    stopwatch.Restart();
                    var restored = WorldSimulation.RestoreCheckpoint(stored);
                    float readTime = (float)stopwatch.Elapsed.TotalMilliseconds;
                    bool exact = full.SequenceEqual(restored.CaptureCheckpoint());
                    var metrics = Recall(restored, raw);
                    int before = restored.Home.ExperienceCount;
                    AdvanceOneDay(restored, day + 1);
                    bool continued = expected.SequenceEqual(restored.CaptureCheckpoint());
                    if (arm != StudyArm.AutobiographyMasked) lossless &= exact && continued;
                    rows.Add(new[] { label, arm.ToString(), N(day), N(full.Length), N(stored.Length),
                        F((float)stored.Length / full.Length), F(writeTime), F(readTime), F(metrics.Microseconds),
                        N(metrics.Episodes), N(metrics.Recallable), N(metrics.Words), N(metrics.RecognitionCorrect),
                        N(metrics.NovelCorrect), N(metrics.Firsthand), F(metrics.Trust), B(exact), B(continued),
                        N(restored.Home.ExperienceCount - before) });
                }
            }
            if (rows.Count == 0) throw new InvalidDataException("No reference checkpoints found for the requested day.");
            CsvTable.Write(Path.Combine(output, "experience-storage.csv"), new[] { "seed", "condition", "source_day",
                "raw_bytes", "stored_bytes", "stored_fraction", "encode_ms", "restore_ms", "mean_lookup_us", "archived_appendices",
                "recallable_appendices", "acquired_words", "familiar_choice_correct", "novel_color_choice_correct", "lifetime_firsthand",
                "mean_caregiver_trust", "exact_restored_state", "exact_next_day", "next_day_events" }, rows);
            return lossless ? 0 : 2;
        }

        static void AdvanceOneDay(WorldSimulation world, int day)
        {
            int start = world.TickCount;
            while (world.DayIndex < day)
            {
                if (world.AdvanceLifetime(day, 128) == 0 || world.TickCount - start > 2400)
                    throw new InvalidOperationException("The memory comparison did not reach the next day.");
            }
        }

        static (int Episodes, int Recallable, int Words, int RecognitionCorrect, int NovelCorrect, int Firsthand, float Trust,
            float Microseconds) Recall(WorldSimulation world, WorldSimulation source)
        {
            int archived = 0, visible = 0, words = 0, retained = 0, novel = 0, firsthand = 0, reads = 0;
            float trust = 0f;
            long ticks = 0;
            for (int seat = FamilySeats.Son; seat < FamilySeats.Count; seat++)
            {
                var learner = world.Find(world.Home.PersonId(seat)).State;
                var original = source.Find(source.Home.PersonId(seat)).State.Library;
                var ids = original.Beliefs.Keys.ToArray();
                var history = learner.Library;
                archived += original.AppendixCount;
                words += learner.Lexicon.VocabularyCount;
                bool accessible = (learner.LibraryMasks & LibraryAblationMask.MaskLibraryThree) == 0;
                var clock = Stopwatch.StartNew();
                for (int pass = 0; pass < 128; pass++)
                foreach (string id in ids)
                {
                    var record = accessible ? history.GetOrNull(id) : null;
                    if (pass == 0 && record != null) visible += record.Appendices.Count;
                    reads++;
                }
                ticks += clock.ElapsedTicks;
                float[] trustValues = world.GetInfantStateBySeat(seat).CaregiverTrust;
                trust += trustValues.Average();
                for (int item = 0; item < HouseholdLife.ItemCount; item++) firsthand += world.Home.ReadCompetence(seat, item).IndependentSuccesses;
                var cues = new SensoryFeatureCue[4];
                var altered = new SensoryFeatureCue[4];
                for (int item = 0; item < cues.Length; item++)
                {
                    LifetimeDevelopment.TryConcept(item, out _, out cues[item]);
                    var cue = cues[item];
                    altered[item] = new SensoryFeatureCue(cue.ColorR * .93f, cue.ColorG * .87f, cue.ColorB,
                        cue.SizeBucket + .06f, cue.Roundness);
                }
                for (int item = 0; item < cues.Length; item++)
                {
                    LifetimeDevelopment.TryConcept(item, out string word, out _);
                    uint[] heard = { PhonemeWordCodec.ComputeWordSignature(word) };
                    if (learner.Lexicon.TryChooseSpokenReferent(heard, cues, out int recognized, out _, out _) && recognized == item) retained++;
                    if (learner.Lexicon.TryChooseSpokenReferent(heard, altered, out int transfer, out _, out _) && transfer == item) novel++;
                }
            }
            return (archived, visible, words, retained, novel, firsthand, trust / 2,
                reads == 0 ? 0f : (float)(ticks * 1000000d / Stopwatch.Frequency / reads));
        }

        static string B(bool value) => value ? "1" : "0";
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        static string F(float value) => CsvTable.Format(value);
    }
}
