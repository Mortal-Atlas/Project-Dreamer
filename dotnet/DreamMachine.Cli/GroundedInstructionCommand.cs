using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Util;
using DreamMachine.Wetware;

namespace DreamMachine.Cli
{
    static class GroundedInstructionCommand
    {
        public static int Run(string output)
        {
            var rows = new List<IList<string>>();
            var taught = new SensoryFeatureCue(.78f, .26f, .20f, .35f, .10f);
            var distractor = new SensoryFeatureCue(.90f, .78f, .32f, .30f, .92f);
            var transfer = new SensoryFeatureCue(.86f, .72f, .42f, .34f, .14f);
            var unrelated = new SensoryFeatureCue(.92f, .80f, .30f, .32f, .94f);
            const string cue = "dax";
            uint signature = PhonemeWordCodec.ComputeWordSignature(cue);
            int correctGrounded = 0, correctControl = 0;

            for (int seed = 70; seed < 78; seed++)
            {
                foreach (bool jointAttention in new[] { false, true })
                {
                    var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
                    if (!world.EnableHouseholdLife()) throw new InvalidOperationException("Household setup failed.");
                    for (int exposure = 0; exposure < 4; exposure++)
                    {
                        world.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son,
                            UtteranceKind.MentorToLearner, SpeechProsody.Descriptive, cue, taught,
                            new[] { distractor }, 0f, 1.5f, -.4f, 1.4f, jointAttention);
                        world.RunTicks(20);
                    }
                    world.ConsolidateNightLearning();
                    var learner = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint()).Find("son");
                    bool targetFirst = (seed & 1) == 0;
                    var candidates = targetFirst ? new[] { transfer, unrelated } : new[] { unrelated, transfer };
                    bool attempted = learner.State.Lexicon.EvaluateComprehension(signature, candidates,
                        out int chosen, out float confidence);
                    int expected = targetFirst ? 0 : 1;
                    bool correct = attempted && chosen == expected;
                    if (correct && jointAttention) correctGrounded++;
                    if (correct && !jointAttention) correctControl++;
                    string unit = $"word:sig_{signature}";
                    bool atlasConsolidated = learner.State.LinguisticAtlas.Nodes.TryGetValue(unit, out var node);
                    if (atlasConsolidated && (node.Label != $"sig_{signature}" || node.Comprehension != 0))
                        throw new InvalidDataException("Consolidation imported a transcript or unmeasured comprehension.");
                    rows.Add(new[] { seed.ToString(CultureInfo.InvariantCulture),
                        jointAttention ? "joint_attention" : "audio_only", "4", attempted ? "1" : "0",
                        chosen.ToString(CultureInfo.InvariantCulture), expected.ToString(CultureInfo.InvariantCulture),
                        correct ? "1" : "0", CsvTable.Format(confidence), atlasConsolidated ? "1" : "0" });
                }
            }
            Directory.CreateDirectory(output);
            CsvTable.Write(Path.Combine(output, "heldout.csv"), new[] { "seed", "condition", "exposures",
                "attempted", "choice", "evaluator_target", "correct", "confidence", "acoustic_unit_consolidated" }, rows);
            Console.WriteLine($"Held-out scored choices: joint attention {correctGrounded}/8, audio only {correctControl}/8.");
            return 0;
        }

        public static int ReadBrianReplay(string path)
        {
            var replay = ReplayFileWetware.LoadCsv(path);
            var distinct = new HashSet<string>();
            int spikes = 0;
            for (int i = 0; i < replay.Rows.Count; i++)
            {
                distinct.Add(string.Join(",", replay.Readout()));
                spikes += replay.CurrentSpikeCount;
                replay.Step(.005f, null);
            }
            Console.WriteLine($"Brian2 replay adapter: {replay.Rows.Count} rows, {distinct.Count} distinct voltage readouts, {spikes} occupied spike bins.");
            return replay.Rows.Count > 0 && spikes > 0 ? 0 : 1;
        }
    }
}
