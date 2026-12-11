using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Util;
using DreamMachine.Vision;
using DreamMachine.Wetware;

namespace DreamMachine.Cli
{
    static class ExpressiveDevelopmentCommand
    {
        enum Condition { Grounded, AudioOnly, VisualOnly, Reversed, Untrained, Frozen, VoiceUnavailable }
        static readonly SensoryFeatureCue[] Views = {
            new SensoryFeatureCue(.85f, .19f, .10f, .32f, .08f),
            new SensoryFeatureCue(.15f, .36f, .89f, .44f, .96f)
        };
        static readonly string[] Sounds = { "dax", "mip" };
        static readonly uint[] Forms = Sounds.Select(PhonemeWordCodec.ComputeWordSignature).ToArray();

        public static int Run(string output)
        {
            Directory.CreateDirectory(output);
            var rows = new List<IList<string>>();
            var wetware = new List<IList<string>>();
            for (int seed = 3030; seed < 3062; seed++)
            {
                var random = new Random(seed);
                foreach (var condition in Enum.GetValues(typeof(Condition)).Cast<Condition>().OrderBy(_ => random.Next()))
                    RunTrials(seed, condition, WetwareBridgeMode.SiliconOnly, false, rows);
                if (seed < 3046)
                    foreach (var mode in Enum.GetValues(typeof(WetwareBridgeMode)).Cast<WetwareBridgeMode>())
                        RunTrials(seed, Condition.Grounded, mode, true, wetware);
            }
            string[] headers = { "seed", "condition", "mode", "probe", "target_slot", "location", "recipient_seed",
                "sender_receptive", "sender_attempt", "signal_sent", "form_matches_evaluator", "heard", "recognized",
                "recipient_abstained", "correct", "observed_response", "synthetic_plasticity_updates", "recall_delay_seconds" };
            CsvTable.Write(Path.Combine(output, "reciprocity.csv"), headers, rows);
            CsvTable.Write(Path.Combine(output, "reciprocal-wetware.csv"), headers, wetware);
            WriteRestoredProbeSummary(output, "reciprocity-summary.csv", headers, rows);
            WriteRestoredProbeSummary(output, "reciprocal-wetware-summary.csv", headers, wetware);
            DreamAndLifetime(output);
            return 0;
        }

        static void RunTrials(int seed, Condition condition, WetwareBridgeMode mode, bool difficult, List<IList<string>> result)
        {
            var pop = PopulationConfig.CreateDefault();
            pop.Find("daughter").BirthSeed = 400 + seed % 4;
            var world = WorldSimulation.Create(pop, QualityPreset.Phone, seed);
            if (!world.EnableHouseholdLife()) throw new InvalidOperationException("Household setup failed.");
            var sender = world.Find("son").State;
            if (mode != WetwareBridgeMode.SiliconOnly)
            {
                sender.EnableHybridWetware(mode, 128);
                sender.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8,
                    CallosumRepresentationProfile.Multimodal40D);
            }
            int training = difficult ? 3 : 4;
            for (int pass = 0; pass < training; pass++)
            for (int word = 0; word < 2; word++)
            {
                int alternate = condition == Condition.Reversed ? 1 - word : word;
                Train(world, FamilySeats.Daughter, word, word, true);
                if (condition is Condition.Grounded or Condition.Reversed or Condition.Frozen or Condition.VoiceUnavailable)
                    Train(world, FamilySeats.Son, word, alternate, true, difficult ? .55f : .8f);
                else if (condition == Condition.AudioOnly)
                    Train(world, FamilySeats.Son, word, word, false);
                else if (condition == Condition.VisualOnly)
                    world.ObserveExpressiveReferent(FamilySeats.Son, Views[word]);
                world.RunTicks(11);
            }

            for (int trial = 0; trial < 4; trial++)
            {
                int target = (seed + trial) % 2;
                int targetSlot = (seed / 2 + trial) % 2;
                var candidates = new SensoryFeatureCue[2];
                candidates[targetSlot] = Variant(Views[target], difficult ? .2f + .06f * trial : .10f);
                candidates[1 - targetSlot] = Variant(Views[1 - target], difficult ? .28f : .12f);
                world.ObserveExpressiveReferent(FamilySeats.Son,
                    difficult ? Variant(Views[target], .24f + .16f * ((seed + trial) % 5)) : Views[target]);
                world.RunTicks(trial == 0 ? 20 : 80);
                if (trial == 2) world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
                sender = world.Find("son").State;
                bool canReceive = sender.Lexicon.FindBySignature(Forms[target])?.Acquired == true;
                float shift = .13f * ((seed + trial) % 3 - 1);
                var heard = world.OfferExpressionOpportunity(FamilySeats.Son, FamilySeats.Daughter,
                    condition != Condition.VoiceUnavailable, -.4f + shift, 1.4f, .4f + shift, 1.4f, respectTurn: false);
                while (world.SimSeconds < heard.AvailableAtSimSeconds) world.Tick();
                bool chosen = world.InterpretExpression(heard, candidates, out int selected, out bool recognized, out _);
                bool visibleResponse = chosen && world.ObserveExpressionResponse(FamilySeats.Son, FamilySeats.Daughter,
                    heard.Utterance, candidates[selected], condition != Condition.Frozen);
                result.Add(new[] { N(seed), condition.ToString(), mode.ToString(), N(trial), N(targetSlot), N((seed + trial) % 3),
                    N(pop.Find("daughter").BirthSeed), B(canReceive), sender.Expression.LastDisposition.ToString(),
                    B(heard.Utterance > 0), B(heard.Utterance > 0 && sender.Expression.PendingSignature == Forms[target]), N(heard.HeardUnits),
                    B(recognized), B(!chosen), B(chosen && selected == targetSlot), B(visibleResponse),
                    N(sender.HybridWetware?.TotalPlasticityUpdates ?? 0), CsvTable.Format(trial == 0 ? 1f : 4f) });
            }
        }

        static void Train(WorldSimulation world, int learner, int word, int view, bool joint, float loudness = .8f) =>
            world.SpeakHouseholdUtterance(word == 0 ? FamilySeats.Mother : FamilySeats.Father,
                learner, UtteranceKind.MentorToLearner, SpeechProsody.Descriptive, Sounds[word],
                Views[view], new[] { Views[1 - view] }, 0f, 1.5f, 0f, 1.4f, joint, loudness: loudness);

        static SensoryFeatureCue Variant(in SensoryFeatureCue cue, float blend) =>
            new SensoryFeatureCue(cue.ColorR * (1 - blend) + .5f * blend, cue.ColorG * (1 - blend) + .5f * blend,
                cue.ColorB * (1 - blend) + .5f * blend, cue.SizeBucket * (1 - blend) + .5f * blend,
                cue.Roundness * (1 - blend) + .5f * blend);

        static void DreamAndLifetime(string output)
        {
            var rows = new List<IList<string>>();
            var history = new List<IList<string>>();
            for (int seed = 5021; seed <= 5036; seed++)
            {
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
                world.EnableHouseholdLife();
                for (int interval = 0; interval < 24; interval++)
                {
                    int objectIndex = interval & 1;
                    if (!world.IsNight)
                    {
                        Train(world, FamilySeats.Son, objectIndex, objectIndex, true);
                        Train(world, FamilySeats.Daughter, objectIndex, objectIndex, true);
                        world.ObserveExpressiveReferent(FamilySeats.Son, Views[objectIndex]);
                    }
                    world.RunTicks(40);
                    if ((interval + 1) % 8 == 0) world.ConsolidateNightLearning();
                    if ((interval + 1) % 4 == 0)
                    {
                        byte[] snapshot = world.CaptureCheckpoint();
                        var representative = world.Find("son").State;
                        var resumed = WorldSimulation.RestoreCheckpoint(snapshot).Find("son").State;
                        bool identical = representative.ToJson() == resumed.ToJson();
                        if (!identical) throw new InvalidDataException("The expressive checkpoint changed learner state.");
                        history.Add(new[] { N(seed), N(interval + 1), N(world.TickCount), CsvTable.Format(representative.Physiology.AgeDays),
                            N(representative.Lexicon.VocabularyCount), N(representative.Expression.PracticedForms), B(identical) });
                        if (seed == 5021)
                            File.WriteAllBytes(Path.Combine(output, $"expressive-development-{interval + 1}.bin"), snapshot);
                    }
                }
                while (world.IsNight) world.Tick();
                int target = seed % 2;
                if (!world.ObserveExpressiveReferent(FamilySeats.Son, Views[target]))
                    throw new InvalidDataException("The evaluation presentation was not observed.");
                var state = world.Find("son").State;
                state.EnsureMentalCanvas().ObserveMultimodalReality("remembered-prop", "Object", "toy",
                    .2f, .08f, .4f, .99f, .25f, .1f, world.CoordinateMilliseconds,
                    new SensoryCanvasPayload(), state.Expression.SourceMemoryId);
                byte[] checkpoint = world.CaptureCheckpoint();
                foreach (bool withDream in new[] { false, true })
                {
                    var branch = WorldSimulation.RestoreCheckpoint(checkpoint);
                    var brain = branch.Find("son").State;
                    uint imagined = 0;
                    if (withDream)
                    {
                        var session = MultimodalDreamBuilder.BeginProgressiveDreamSession(brain, 1, branch.CoordinateMilliseconds);
                        while (!session.IsComplete)
                            MultimodalDreamBuilder.AdvanceProgressiveDreamSession(brain, session, session.NextFrameAvailableAtMs);
                        imagined = session.ConstructedFrames.Select(frame => frame.ImaginedVocalForm).FirstOrDefault(form => form != 0);
                        if (seed == 5021)
                            File.WriteAllText(Path.Combine(output, "expressive-dream.json"),
                                MiniJson.Stringify(brain.Dreams.Episodes.Last().ToData()));
                    }
                    branch.RunTicks(100);
                    float blend = .71f + .044f * (seed % 7);
                    var cue = branch.OfferExpressionOpportunity(FamilySeats.Son, FamilySeats.Daughter,
                        true, -.4f, 1.4f, .4f, 1.4f, respectTurn: false);
                    while (branch.SimSeconds < cue.AvailableAtSimSeconds) branch.Tick();
                    var candidates = new[] { Variant(Views[0], blend), Variant(Views[1], blend) };
                    bool chose = branch.InterpretExpression(cue, candidates, out int selected, out _, out float conf);
                    rows.Add(new[] { N(seed), B(withDream), B(imagined != 0), N(target),
                        N(chose ? selected : -1), B(chose && selected == target), CsvTable.Format(conf) });
                }
            }
            CsvTable.Write(Path.Combine(output, "expressive-dream-waking.csv"), new[] { "seed", "dream", "imagined_form",
                "evaluator_target", "waking_choice", "correct", "confidence" }, rows);
            CsvTable.Write(Path.Combine(output, "expressive-development.csv"), new[] { "seed", "interval",
                "tick", "age_days", "receptive_forms", "practiced_forms", "restored_learner_equal" }, history);
        }

        static void WriteRestoredProbeSummary(string output, string file, string[] headers, List<IList<string>> rows)
        {
            var summaries = new List<IList<string>>();
            int probe = Array.IndexOf(headers, "probe");
            int condition = Array.IndexOf(headers, "condition");
            int mode = Array.IndexOf(headers, "mode");
            int success = Array.IndexOf(headers, "correct");
            int abstention = Array.IndexOf(headers, "recipient_abstained");
            foreach (var group in rows.Where(row => row[probe] == "2").GroupBy(row => (Condition: row[condition], Mode: row[mode])))
            {
                int n = group.Count();
                int correct = group.Count(row => row[success] == "1");
                double p = (double)correct / n;
                const double z = 1.96;
                double scale = 1 + z * z / n;
                double center = (p + z * z / (2 * n)) / scale;
                double half = z * Math.Sqrt((p * (1 - p) + z * z / (4 * n)) / n) / scale;
                summaries.Add(new[] { group.Key.Condition, group.Key.Mode, N(n), N(correct),
                    CsvTable.Format((float)Math.Max(0, center - half)), CsvTable.Format((float)Math.Min(1, center + half)),
                    N(group.Count(row => row[abstention] == "1")) });
            }
            CsvTable.Write(Path.Combine(output, file), new[] { "condition", "mode", "seeds", "correct",
                "wilson95_low", "wilson95_high", "recipient_abstentions" }, summaries);
        }

        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        static string B(bool value) => value ? "1" : "0";
    }
}
