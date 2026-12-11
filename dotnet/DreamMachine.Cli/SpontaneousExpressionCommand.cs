using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DreamMachine.Audio;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Util;

namespace DreamMachine.Cli
{
    static class SpontaneousExpressionCommand
    {
        static readonly SensoryFeatureCue[] Objects =
        {
            new SensoryFeatureCue(.22f, .73f, .21f, .30f, .22f, salience: .98f),
            new SensoryFeatureCue(.74f, .39f, .16f, .45f, .94f, salience: .98f)
        };
        static readonly string[] Labels = { "luma", "poki" };
        enum Condition { Open, MemoryMasked, NoPeer, PeerArrives, NoGrounding, LowEnergy, ReversedRecipient }

        public static int Run(string output)
        {
            Directory.CreateDirectory(output);
            ObserveOpportunities(output);
            TestAuditoryChannel(output);
            return 0;
        }

        static void ObserveOpportunities(string output)
        {
            var rows = new List<IList<string>>();
            for (int seed = 660; seed < 684; seed++)
            foreach (Condition condition in Enum.GetValues(typeof(Condition)))
            {
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
                if (!world.EnableHouseholdLife()) throw new InvalidOperationException("Household initialization failed.");
                for (int pass = 0; pass < 4; pass++)
                for (int candidate = 0; candidate < Objects.Length; candidate++)
                {
                    Teach(world, FamilySeats.Son, candidate, candidate, condition != Condition.NoGrounding);
                    Teach(world, FamilySeats.Daughter, candidate,
                        condition == Condition.ReversedRecipient ? 1 - candidate : candidate, true);
                    world.RunTicks(14);
                }
                int encountered = (seed / 2) % 2;
                var discovery = Objects[encountered];
                var other = Objects[1 - encountered];
                // The simulated sensor presents an encounter. It supplies neither a communication goal nor words.
                if (!world.ObserveExpressiveReferent(FamilySeats.Son, discovery, investigated: true))
                    throw new InvalidDataException("The sensory study encounter was outside the waking interval.");
                var sender = world.Find("son").State;
                if (condition == Condition.MemoryMasked) sender.LibraryMasks |= LibraryAblationMask.MaskLibraryThree;
                if (condition == Condition.LowEnergy) sender.Physiology.Energy = .20f;
                var initial = world.CaptureCheckpoint();
                world = WorldSimulation.RestoreCheckpoint(initial);
                sender = world.Find("son").State;
                bool swap = (seed & 1) != 0;
                var candidates = swap ? new[] { other, discovery } : new[] { discovery, other };
                int target = swap ? 1 : 0;
                int emissions = 0, feedback = 0, scored = 0, withheld = 0;
                int start = world.TickCount;
                int firstEmission = -1;
                HeardExpression inFlight = default;
                int horizon = 140 + seed % 43;
                for (int elapsed = 0; elapsed < horizon; elapsed++)
                {
                    bool peer = condition != Condition.NoPeer && (condition != Condition.PeerArrives || elapsed >= 45);
                    if (inFlight.Utterance > 0 && world.SimSeconds >= inFlight.AvailableAtSimSeconds)
                    {
                        if (world.InterpretExpression(inFlight, candidates, out int choice, out _, out _))
                        {
                            if (choice == target) scored++;
                            if (world.ObserveExpressionResponse(FamilySeats.Son, FamilySeats.Daughter,
                                inFlight.Utterance, candidates[choice])) feedback++;
                        }
                        inFlight = default;
                    }
                    if (inFlight.Utterance == 0)
                    {
                        inFlight = world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter,
                            peer, -.4f, 1.4f, .4f, 1.4f);
                        if (inFlight.Utterance > 0)
                        {
                            emissions++;
                            if (firstEmission < 0) firstEmission = world.TickCount - start;
                        }
                    }
                    if (sender.Intention.Selection == IntentSelection.Postponed) withheld++;
                    world.Tick();
                }
                rows.Add(new[] { N(seed), condition.ToString(), N(horizon), N(firstEmission), N(emissions), N(feedback),
                    N(scored), N(withheld), N(sender.Intention.Revisions), sender.Intention.Selection.ToString(), sender.Intention.Source,
                    CsvTable.Format(sender.Intention.SharePriority), CsvTable.Format(sender.Intention.ObservePriority),
                    CsvTable.Format(sender.Intention.RestPriority) });
            }
            CsvTable.Write(Path.Combine(output, "spontaneous-opportunities.csv"), new[] { "seed", "condition",
                "observation_ticks", "first_emission_tick", "emissions", "feedback", "correct_responses",
                "postponed_ticks", "revisions", "final_intention", "memory_source",
                "share_priority", "observe_priority", "rest_priority" }, rows);
        }

        static void Teach(WorldSimulation world, int seat, int form, int objectIndex, bool joint) =>
            world.SpeakHouseholdUtterance(FamilySeats.Mother, seat, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, Labels[form], Objects[objectIndex], new[] { Objects[1 - objectIndex] },
                0f, 1.4f, 0f, 1.4f, joint, .8f);

        static void TestAuditoryChannel(string output)
        {
            var rows = new List<IList<string>>();
            var conditions = new[] { "clean", "pitch", "cadence", "distance", "orientation", "noise", "reflection", "articulation", "combined", "untrained", "silent", "reversed" };
            for (int seed = 760; seed < 784; seed++)
            {
                var learned = new WaveformReferents();
                var reversed = new WaveformReferents();
                var untrained = new WaveformReferents();
                for (int exemplar = 0; exemplar < 4; exemplar++)
                for (int form = 0; form < Labels.Length; form++)
                {
                    float[] samples = Render(form, 170 + exemplar * 22, .93f + exemplar * .04f, .9f, 0f, 0f, false, seed);
                    learned.Observe(samples, Objects[form], true);
                    reversed.Observe(samples, Objects[1 - form], true);
                    untrained.Observe(samples, Objects[form], false);
                }
                int intended = (seed / 2) % 2;
                int target = seed % 2;
                var candidates = new SensoryFeatureCue[2];
                candidates[target] = Objects[intended];
                candidates[1 - target] = Objects[1 - intended];
                foreach (string condition in conditions)
                {
                    bool combined = condition == "combined";
                    float pitch = condition == "pitch" || combined ? 290f : (seed & 1) == 0 ? 181f : 223f;
                    float cadence = condition == "cadence" || combined ? 1.33f : 1.02f;
                    float gain = condition == "distance" || combined ? .26f : .76f;
                    bool offAxis = condition == "orientation" || combined;
                    float noise = condition == "noise" || combined ? .013f : .000f;
                    float reflection = condition == "reflection" || combined ? .42f : 0f;
                    bool articulationError = condition == "articulation" || combined;
                    float[] wave = condition == "silent" ? new float[WaveformReferents.SampleRate / 2] :
                        Render(intended, pitch, cadence, gain, noise, reflection, articulationError, seed, offAxis);
                    var receiver = condition == "untrained" ? untrained : condition == "reversed" ? reversed : learned;
                    bool chose = receiver.Interpret(wave, candidates, out int selection, out float margin);
                    rows.Add(new[] { N(seed), condition, N(target), N(selection), chose && selection == target ? "1" : "0",
                        CsvTable.Format(margin), CsvTable.Format(pitch), CsvTable.Format(cadence), CsvTable.Format(gain),
                        CsvTable.Format(noise), CsvTable.Format(reflection) });
                }
            }
            CsvTable.Write(Path.Combine(output, "waveform-only.csv"), new[] { "seed", "condition", "target", "selected",
                "correct", "margin", "pitch", "cadence", "distance_gain", "noise", "reflection" }, rows);
        }

        static float[] Render(int form, float pitch, float cadence, float gain, float noise, float echo,
            bool articulationError, int seed, bool offAxis = false)
        {
            const int rate = WaveformReferents.SampleRate;
            var shape = TractScale.FromBodySize(pitch > 200 ? .37f : .66f);
            var tract = new TractScale(shape.BodySize, shape.LengthMetres, pitch);
            var vocalizer = new VoiceSynth(rate);
            var tokens = PhonemeWordCodec.EncodePhrase(Labels[form]);
            if (articulationError) tokens[tokens.Length - 2] = 2;
            var utterance = new SpeechUtterance { Phonemes = tokens, Prosody = SpeechProsody.Warm };
            var signal = new float[(int)(rate * .48f * cadence)];
            for (int index = 0; index < signal.Length; index += 96)
            {
                float position = (float)index / signal.Length;
                var frame = VoiceVowels.Pose(0, tract);
                frame.Loudness = .6f * MathF.Sin(MathF.PI * position);
                VoiceParams.ApplyPhonemeArticulation(ref frame, utterance, position, tract);
                vocalizer.Render(frame, signal, index, Math.Min(96, signal.Length - index));
            }
            var mixed = new float[signal.Length];
            var rng = new Random(seed * 733 + form);
            float last = 0f;
            for (int index = 0; index < signal.Length; index++)
            {
                float direct = signal[index] + (index >= 1057 ? echo * signal[index - 1057] : 0f);
                last = .82f * last + .18f * direct;
                mixed[index] = gain * (offAxis ? last : direct) + noise * (2f * (float)rng.NextDouble() - 1f);
            }
            return mixed;
        }

        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
