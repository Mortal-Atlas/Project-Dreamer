using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Util;

namespace DreamMachine.Cli
{
    static class IndependentLearningCommand
    {
        enum SpeechContext { Familiar, Reversed, Ambiguous, OccludedHistory, NewDistance }
        enum Learning { Independent, MemoryMasked, FrozenReflection, MentorGuided }
        const int Son = FamilySeats.Son, Daughter = FamilySeats.Daughter;

        public static int Run(string output)
        {
            Directory.CreateDirectory(output);
            var speech = new List<IList<string>>();
            var schedules = new List<IList<string>>();
            var transfer = new List<IList<string>>();
            var calibration = new List<(ExchangeConfidenceMode Mode, float Probability, bool Success)>();
            for (int seed = 3110; seed < 3126; seed++)
            {
                foreach (var mode in Enum.GetValues<ExchangeConfidenceMode>())
                foreach (var environment in Enum.GetValues<SpeechContext>())
                    SpeechTrial(seed, mode, environment, speech, calibration);
                foreach (var condition in Enum.GetValues<Learning>())
                    MotionTrial(seed, condition, schedules, transfer);
            }
            CsvTable.Write(Path.Combine(output, "held-out-communication.csv"), new[]
            {
                "seed", "mode", "context", "referent_fit", "predicted_match", "comparable_observations", "actual_match", "brier", "receiver_selected"
            }, speech);
            CsvTable.Write(Path.Combine(output, "reliability.csv"), new[] { "mode", "bin", "count", "mean_probability", "accuracy" },
                calibration.GroupBy(row => (row.Mode, Bin: Math.Min(4, (int)(row.Probability * 5f))))
                    .OrderBy(group => group.Key.Mode).ThenBy(group => group.Key.Bin)
                    .Select(group => (IList<string>)new[] { group.Key.Mode.ToString(), N(group.Key.Bin), N(group.Count()),
                        F(group.Average(row => row.Probability)), F(group.Average(row => row.Success ? 1f : 0f)) }).ToList());
            CsvTable.Write(Path.Combine(output, "motion-schedules.csv"), new[]
            {
                "seed", "condition", "opportunity", "day", "stage", "selected", "forecast", "travel", "origin"
            }, schedules);
            CsvTable.Write(Path.Combine(output, "motion-transfer.csv"), new[]
            {
                "seed", "condition", "day", "attempts", "comparisons", "question_retained", "surface", "kind", "forecast", "travel", "brier"
            }, transfer);
            return 0;
        }

        static WorldSimulation Create(int seed)
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
            if (!world.EnableHouseholdLife()) throw new InvalidOperationException("The household is required for this fixture.");
            return world;
        }

        static void SpeechTrial(int seed, ExchangeConfidenceMode mode, SpeechContext environment, List<IList<string>> rows,
            List<(ExchangeConfidenceMode, float, bool)> calibration)
        {
            var world = Create(seed);
            world.ExpressionConfidenceMode = mode;
            var cue = new SensoryFeatureCue(.88f, .15f, .10f, .45f, .15f);
            var foil = new SensoryFeatureCue(.12f, .2f, .91f, .46f, .15f);
            for (int i = 0; i < 5; i++)
            {
                Speak(world, Son, cue);
                Speak(world, Daughter, environment == SpeechContext.Reversed ? foil : cue);
                world.RunTicks(14);
            }
            world.ObserveExpressiveReferent(Son, cue);
            for (int i = 0; i < 8; i++)
            {
                int expected = (seed + i) % 2;
                var options = expected == 0 ? new[] { cue, foil } : new[] { foil, cue };
                Exchange(world, options, .38f, environment != SpeechContext.OccludedHistory);
                world.RunTicks(5);
            }
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            world.ExpressionConfidenceMode = mode;
            float jitter = (seed % 8) * .004f;
            var heldOut = new SensoryFeatureCue(.87f, .17f + jitter, .13f, .47f, .21f);
            var contrast = environment == SpeechContext.Ambiguous ? heldOut :
                new SensoryFeatureCue(.13f, .19f, .89f, .49f, .23f);
            int target = seed % 2;
            var probes = target == 0 ? new[] { heldOut, contrast } : new[] { contrast, heldOut };
            int result = Exchange(world, probes, environment == SpeechContext.NewDistance ? 1.03f : .38f, visible: false);
            var reflection = world.Find("son").State.Expression.Reflection;
            float probability = reflection.PredictedMatch;
            bool success = result == target;
            calibration.Add((mode, probability, success));
            rows.Add(new[] { N(seed), mode.ToString(), environment.ToString(), F(reflection.ReferentFit), F(probability),
                N(reflection.ComparableObservations), success ? "1" : "0", F(Loss(probability, success)), N(result) });
        }

        static int Exchange(WorldSimulation world, SensoryFeatureCue[] options, float spacing, bool visible)
        {
            var packet = world.OfferExpressionOpportunity(Son, Daughter, true, -spacing, 1.4f, spacing, 1.4f, respectTurn: false);
            if (packet.Utterance == 0) return -1;
            var expression = world.Find("son").State.Expression;
            while (world.TickCount < expression.ResponseStartTick || world.SimSeconds < packet.AvailableAtSimSeconds) world.Tick();
            if (!world.InterpretExpression(packet, options, out int selected, out _, out _)) return -1;
            if (visible) world.ObserveExpressionResponse(Son, Daughter, packet.Utterance, options[selected]);
            return selected;
        }

        static void Speak(WorldSimulation world, int learner, in SensoryFeatureCue cue) =>
            world.SpeakHouseholdUtterance(FamilySeats.Mother, learner, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "nema", cue, loudness: .85f);

        static void MotionTrial(int seed, Learning treatment, List<IList<string>> schedule, List<IList<string>> transfer)
        {
            var world = Create(seed);
            Configure(world, treatment);
            var objects = new[] { SurfaceObject(false, false, seed), SurfaceObject(true, false, seed) };
            foreach (int encountered in new[] { seed % 2, 1 - seed % 2 })
            {
                var cue = objects[encountered];
                world.ObserveReleaseMotion(Son, cue, Release(cue, .06f, seed), .9f);
                world.RunTicks(18);
            }

            for (int opportunity = 0; opportunity < 8; opportunity++)
            {
                if (opportunity == 4)
                {
                    int nextDay = world.DayIndex + 1;
                    for (int tick = 0; tick < 1300 && (world.DayIndex < nextDay || world.IsNight); tick++) world.Tick();
                    world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
                    Configure(world, treatment);
                }
                if (world.IsNight) throw new InvalidOperationException("The fixture did not reach a waking opportunity.");
                var presented = opportunity % 2 == 0 ? objects : new[] { objects[1], objects[0] };
                int choice;
                InquiryDecision decision;
                bool guided = treatment == Learning.MentorGuided;
                if (guided)
                {
                    choice = 0;
                    decision = world.ForecastReleaseMotion(Son, presented[choice]);
                }
                else choice = world.ChooseMotionInvestigation(Son, presented, out decision);
                float distance = 0f;
                if (choice >= 0 && world.CanConsiderMotionInquiry(Son))
                {
                    world.BeginMotionInvestigation(Son, decision, guided);
                    // The environment receives only the chosen object and executes a release.
                    distance = Release(presented[choice], .06f, seed + opportunity);
                    world.RunTicks(16);
                    world.ObserveReleaseMotion(Son, presented[choice], distance, .90f, decision, guided);
                }
                else choice = -1;
                var study = world.Find("son").State.MotionStudy;
                schedule.Add(new[] { N(seed), treatment.ToString(), N(opportunity), N(world.DayIndex),
                    study.Progress.ToString(), N(choice < 0 ? -1 : decision.Option.Evidence),
                    choice < 0 ? "" : F(decision.Forecast), choice < 0 ? "" : F(distance),
                    choice < 0 ? "no-attempt" : guided ? "mentor-guided" : "self-selected" });
                world.RunTicks(126);
                while (world.IsNight) world.Tick();
            }

            var state = world.Find("son").State;
            foreach (float slope in new[] { .03f, .45f })
            for (int kind = 0; kind < 2; kind++)
            {
                var cue = SurfaceObject(kind == 1, true, seed);
                float forecast = world.ForecastReleaseMotion(Son, cue).Forecast;
                float distance = Release(cue, slope, seed + 123);
                transfer.Add(new[] { N(seed), treatment.ToString(), N(world.DayIndex), N(state.MotionStudy.Attempts),
                    N(state.MotionStudy.Comparisons), state.MindCloud?.Questions.Exists(q => q.Target == MotionInquiry.Topic) == true ? "1" : "0",
                    F(slope), N(kind), F(forecast), F(distance), F(Loss(forecast, distance >= .10f)) });
            }
        }

        static void Configure(WorldSimulation world, Learning treatment)
        {
            world.MotionInquiryStrategy = treatment == Learning.FrozenReflection ? InquiryStrategy.Fixed : InquiryStrategy.AdaptiveInformation;
            if (treatment == Learning.MemoryMasked) world.Find("son").State.LibraryMasks |= LibraryAblationMask.MaskLibraryThree;
        }

        static SensoryFeatureCue SurfaceObject(bool round, bool novel, int seed) =>
            new SensoryFeatureCue(novel ? .25f : .84f, novel ? .69f : .24f, .16f + seed % 9 * .015f,
                novel ? .56f : .29f, round ? .89f : .12f);

        static float Release(in SensoryFeatureCue shape, float slope, int seed)
        {
            const float dt = .025f;
            float velocity = .50f + seed % 9 * .013f;
            float loss = (1.65f - shape.Roundness * 1.40f) * (1f + shape.SizeBucket * .15f);
            float travel = 0f;
            for (int step = 0; step < 32; step++)
            {
                velocity = Math.Max(0f, velocity + (slope - loss) * dt);
                travel += velocity * dt;
            }
            return travel;
        }

        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        static string F(float value) => CsvTable.Format(value);
        static float Loss(float p, bool match) { float error = p - (match ? 1f : 0f); return error * error; }
    }
}
