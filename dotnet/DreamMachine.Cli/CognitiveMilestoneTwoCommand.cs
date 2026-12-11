using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Util;
using DreamMachine.Vision;
using DreamMachine.Wetware;

namespace DreamMachine.Cli
{
    static class CognitiveMilestoneTwoCommand
    {
        enum Exposure { Joint, AudioOnly, VisualOnly, IncorrectPair, Untrained }

        const int SeedCount = 36;
        const int DelayTicks = 400;
        const string Label = "dax";
        static readonly SensoryFeatureCue Target = new SensoryFeatureCue(.78f, .26f, .20f, .35f, .10f);
        static readonly SensoryFeatureCue Foil = new SensoryFeatureCue(.22f, .65f, .80f, .3f, .92f);
        static readonly SensoryFeatureCue Third = new SensoryFeatureCue(.52f, .88f, .30f, .63f, .61f);

        public static int Run(string output)
        {
            Directory.CreateDirectory(output);
            ReferentTrials(output);
            WetwareTrials(output);
            DreamTrials(output);
            return DevelopmentalPilot(output) ? 0 : 1;
        }

        static WorldSimulation NewHousehold(int seed)
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
            if (!world.EnableHouseholdLife()) throw new InvalidOperationException("Household initialization failed.");
            return world;
        }

        static void Expose(WorldSimulation world, Exposure condition)
        {
            if (condition == Exposure.VisualOnly)
                world.Find("son").State.Development.StepRegulationAndPlay(
                    world.TickCount, .1f, .25f, .25f, false, false, false, .8f, .7f, Target);
            if (condition is Exposure.Untrained or Exposure.VisualOnly) return;
            bool mispaired = condition == Exposure.IncorrectPair;
            world.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son,
                UtteranceKind.MentorToLearner, SpeechProsody.Descriptive, Label,
                mispaired ? Foil : Target, new[] { mispaired ? Target : Foil, Third },
                0f, 1.5f, -.4f, 1.4f, condition != Exposure.AudioOnly);
        }

        static void ReferentTrials(string output)
        {
            var rows = new List<IList<string>>();
            var summaries = new Dictionary<(Exposure Exposure, bool Consolidated, bool Delayed, bool Restored), int>();
            var orderRandom = new Random(27491);
            uint signature = PhonemeWordCodec.ComputeWordSignature(Label);
            for (int trial = 0; trial < SeedCount; trial++)
            {
                int seed = 14000 + trial;
                foreach (Exposure condition in Enum.GetValues(typeof(Exposure)).Cast<Exposure>().OrderBy(_ => orderRandom.Next()))
                foreach (bool consolidate in new[] { false, true })
                {
                    var original = NewHousehold(seed);
                    for (int exposure = 0; exposure < 4; exposure++)
                    {
                        Expose(original, condition);
                        original.RunTicks(20);
                    }
                    if (consolidate) original.ConsolidateNightLearning();
                    var restored = WorldSimulation.RestoreCheckpoint(original.CaptureCheckpoint());
                    for (int delay = 0; delay < 2; delay++)
                    {
                        bool delayed = delay != 0;
                        if (delayed)
                        {
                            original.RunTicks(DelayTicks);
                            restored.RunTicks(DelayTicks);
                        }
                        // Balance each target side, speaker, wording and cue location over seeds.
                        int targetIndex = (trial + delay) % 3;
                        int testSpeaker = (trial / 3 + delay) % 2;
                        bool otherWording = (trial / 6 + delay) % 2 != 0;
                        int location = (trial / 12 + delay) % 3;
                        float shift = (location - 1) * .19f;
                        var random = new Random(seed + 89 * delay);
                        var candidates = new[] { Novel(Foil, random), Novel(Third, random), Novel(Target, random) };
                        (candidates[2], candidates[targetIndex]) = (candidates[targetIndex], candidates[2]);
                        int wrongLabelIndex = targetIndex == 0 ? 2 : 0;
                        foreach (var (world, resumed) in new[] { (original, false), (restored, true) })
                        {
                            var learner = world.Find("son").State;
                            uint[] heard = world.DeliverReferentPrompt(testSpeaker, FamilySeats.Son,
                                otherWording ? "Find the dax." : "Dax, please.", shift, 1.50f, -.4f + shift, 1.40f);
                            var known = learner.Lexicon.FindBySignature(signature);
                            bool chosen = learner.Lexicon.TryChooseSpokenReferent(heard, candidates,
                                out int selected, out bool recognized, out float confidence);
                            bool correct = chosen && selected == targetIndex;
                            var key = (condition, consolidate, delayed, resumed);
                            summaries.TryGetValue(key, out int previous);
                            summaries[key] = previous + (correct ? 1 : 0);
                            rows.Add(new[] { N(seed), condition.ToString(), B(consolidate), B(delayed), B(resumed),
                                N(location), N(testSpeaker), B(otherWording), B(heard.Length != 0), B(recognized),
                                B(known?.Acquired == true), N(chosen ? selected : -1), N(targetIndex), N(wrongLabelIndex),
                                B(correct), CsvTable.Format(confidence) });
                        }
                    }
                }
            }
            CsvTable.Write(Path.Combine(output, "referents.csv"), new[] { "seed", "exposure", "consolidated",
                "delayed", "restored", "acoustic_geometry", "speaker", "alternate_wording", "heard",
                "recognized", "associated", "selected", "evaluator_target", "evaluator_wrong_pair",
                "correct", "confidence" }, rows);
            var summary = summaries.Select(pair =>
            {
                var (lo, hi) = Wilson(pair.Value, SeedCount);
                var key = pair.Key;
                return (IList<string>)new[] { key.Exposure.ToString(), B(key.Consolidated), B(key.Delayed), B(key.Restored),
                    N(pair.Value), N(SeedCount), CsvTable.Format(lo), CsvTable.Format(hi) };
            }).ToList();
            CsvTable.Write(Path.Combine(output, "referent-summary.csv"), new[] { "exposure", "consolidated",
                "delayed", "restored", "correct", "trials", "wilson95_low", "wilson95_high" }, summary);
        }

        static SensoryFeatureCue Novel(SensoryFeatureCue cue, Random random)
        {
            float Noise() => ((float)random.NextDouble() - .5f) * .22f;
            return new SensoryFeatureCue(cue.ColorR + Noise(), cue.ColorG + Noise(), cue.ColorB + Noise(),
                cue.SizeBucket + Noise(), cue.Roundness + Noise());
        }

        static (float Lower, float Upper) Wilson(int successes, int trials)
        {
            const double z = 1.95996398454;
            double p = (double)successes / trials;
            double scale = 1 + z * z / trials;
            double center = (p + z * z / (2 * trials)) / scale;
            double half = z * Math.Sqrt((p * (1 - p) + z * z / (4 * trials)) / trials) / scale;
            return ((float)Math.Max(0, center - half), (float)Math.Min(1, center + half));
        }

        static void WetwareTrials(string output)
        {
            var rows = new List<IList<string>>();
            var transfer = new Dictionary<(WetwareBridgeMode Mode, int Seed), (int Success, int Changed)>();
            foreach (WetwareBridgeMode mode in Enum.GetValues(typeof(WetwareBridgeMode)))
            for (int seed = 699; seed < 715; seed++)
            {
                var engine = SceneWorldBuilder.BuildWorld(FunctionalScenarios.BuildUniversityFestivalSpec(), out _);
                var learner = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", BirthSeed = seed });
                var bridge = learner.EnableHybridWetware(mode, 128);
                engine.SetActorLocation(learner.AgentId, "main-stage");
                for (int step = 0; step < 24; step++)
                {
                    if (step == 12)
                    {
                        learner = AgentPersistentState.FromJson(learner.ToJson(), beginNewSession: false);
                        bridge = learner.HybridWetware;
                        engine = SceneWorldBuilder.BuildWorld(FunctionalScenarios.BuildRailSignalStationSpec(), out _);
                        engine.SetActorLocation(learner.AgentId, "platform-junction");
                    }
                    engine.AdvanceFixedStep(.05);
                    var result = UniverseCognitiveRunner.StepSquireDecision(learner, engine,
                        "investigate equipment", "equipment");
                    if (step >= 12)
                    {
                        transfer.TryGetValue((mode, seed), out var totals);
                        transfer[(mode, seed)] = (totals.Success + (result.Status == ActionOutcomeStatus.Succeeded ? 1 : 0),
                            totals.Changed + (result.StateChanged ? 1 : 0));
                    }
                    rows.Add(new[] { mode.ToString(), N(seed), N(step), B(step >= 12), result.Status.ToString(),
                        B(result.StateChanged), N(bridge.TotalSpikes), N(bridge.TotalPlasticityUpdates) });
                }
            }
            CsvTable.Write(Path.Combine(output, "wetware.csv"), new[] { "mode", "seed", "step", "transfer",
                "status", "environment_changed", "cumulative_spikes", "cumulative_plasticity_updates" }, rows);
            var summaries = new List<IList<string>>();
            foreach (WetwareBridgeMode mode in Enum.GetValues(typeof(WetwareBridgeMode)))
            {
                int[] seeds = Enumerable.Range(699, 16).ToArray();
                int[] differences = seeds.Select(seed => transfer[(mode, seed)].Success -
                    transfer[(WetwareBridgeMode.SiliconOnly, seed)].Success).ToArray();
                var random = new Random(17920);
                var bootstrap = new float[4000];
                for (int sample = 0; sample < bootstrap.Length; sample++)
                {
                    int sum = 0;
                    for (int seed = 0; seed < differences.Length; seed++) sum += differences[random.Next(differences.Length)];
                    bootstrap[sample] = (float)sum / differences.Length;
                }
                Array.Sort(bootstrap);
                summaries.Add(new[] { mode.ToString(), N(seeds.Length),
                    N(seeds.Sum(seed => transfer[(mode, seed)].Success)),
                    N(seeds.Sum(seed => transfer[(mode, seed)].Changed)),
                    CsvTable.Format((float)differences.Average()),
                    CsvTable.Format(bootstrap[100]), CsvTable.Format(bootstrap[3899]) });
            }
            CsvTable.Write(Path.Combine(output, "wetware-summary.csv"), new[] { "mode", "seeds", "transfer_success",
                "transfer_state_changes", "success_difference_per_seed", "paired_bootstrap95_low", "paired_bootstrap95_high" }, summaries);
        }

        static bool DevelopmentalPilot(string output)
        {
            var reference = NewHousehold(5101);
            var batch = NewHousehold(5101);
            var rows = new List<IList<string>>();
            bool pass = true;
            for (int interval = 0; interval < 6; interval++)
            {
                Expose(reference, Exposure.Joint);
                Expose(batch, Exposure.Joint);
                for (int tick = 0; tick < 80; tick++) reference.Tick();
                batch.RunTicks(80);
                if (interval == 3)
                {
                    reference.ConsolidateNightLearning();
                    batch.ConsolidateNightLearning();
                }
                string path = Path.Combine(output, $"pilot-checkpoint-{interval + 1}.bin");
                File.WriteAllBytes(path, batch.CaptureCheckpoint());
                batch = WorldSimulation.RestoreCheckpoint(File.ReadAllBytes(path));
                var a = reference.Find("son").State;
                var b = batch.Find("son").State;
                bool same = reference.TickCount == batch.TickCount && a.ToJson() == b.ToJson();
                pass &= same;
                rows.Add(new[] { N(interval + 1), N(batch.TickCount),
                    CsvTable.Format(b.Physiology.AgeDays), N(b.Lexicon.VocabularyCount), N(b.Library.Count), B(same) });
            }
            CsvTable.Write(Path.Combine(output, "accelerated-pilot.csv"), new[] { "checkpoint", "tick",
                "age_days", "vocabulary", "memory_records", "learner_state_equal" }, rows);
            return pass;
        }

        static void DreamTrials(string output)
        {
            var comparisons = new List<IList<string>>();
            for (int seed = 15001; seed <= 15016; seed++)
            {
                var baseline = NewHousehold(seed);
                for (int exposure = 0; exposure < 4; exposure++)
                {
                    Expose(baseline, Exposure.Joint);
                    baseline.RunTicks(20);
                }
                var state = baseline.Find("son").State;
                state.Library.AppendExperience("experiment:seen-prop", "Saw the study object",
                    "research stimulus", .8f, baseline.TickCount, "dream-pilot");
                state.EnsureMentalCanvas().ObserveMultimodalReality(
                    "study-object", "Study object", "play-object", .3f, .1f, .2f,
                    .9f, .3f, .2f, baseline.CoordinateMilliseconds, new SensoryCanvasPayload(), "experiment:seen-prop");
                var treated = WorldSimulation.RestoreCheckpoint(baseline.CaptureCheckpoint());
                var dreamer = treated.Find("son").State;
                long start = baseline.CoordinateMilliseconds;
                var dream = MultimodalDreamBuilder.BeginProgressiveDreamSession(dreamer, 1, start);
                while (!dream.IsComplete)
                    MultimodalDreamBuilder.AdvanceProgressiveDreamSession(dreamer, dream, dream.NextFrameAvailableAtMs);
                if (seed == 15001)
                    File.WriteAllText(Path.Combine(output, "dream-episode.json"),
                        MiniJson.Stringify(dreamer.Dreams.Episodes.Last().ToData()));
                var candidates = new[] { Novel(Foil, new Random(seed)), Novel(Target, new Random(seed + 1)) };
                foreach (var (world, enabled) in new[] { (baseline, false), (treated, true) })
                {
                    world.RunTicks(DelayTicks);
                    var subject = world.Find("son").State;
                    uint[] words = world.DeliverReferentPrompt(FamilySeats.Father, FamilySeats.Son, "Dax, please.",
                        0f, 1.5f, -.4f, 1.4f);
                    bool success = subject.Lexicon.TryChooseSpokenReferent(words, candidates, out int choice, out _, out float confidence);
                    comparisons.Add(new[] { N(seed), B(enabled), B(enabled && dream.ConstructedFrames.Last().Approach?.Inspected == true),
                        B(success && choice == 1), CsvTable.Format(confidence), B(enabled && dreamer.Dreams.Episodes.Last().WakingVerificationRun) });
                }
            }
            CsvTable.Write(Path.Combine(output, "dream-waking.csv"), new[] { "seed", "dream_enabled",
                "dream_inspected", "waking_referent_correct", "confidence", "dream_claim_waking_verified" }, comparisons);
        }

        static string N(long value) => value.ToString(CultureInfo.InvariantCulture);
        static string B(bool value) => value ? "1" : "0";
    }
}
