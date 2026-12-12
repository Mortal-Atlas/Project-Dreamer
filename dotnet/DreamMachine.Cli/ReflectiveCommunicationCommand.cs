using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Util;

namespace DreamMachine.Cli
{
    static class ReflectiveCommunicationCommand
    {
        enum Condition { Familiar, Reversed, ReversedMemoryMasked, Ambiguous, Unfamiliar, Unobservable }

        public static int Run(string output)
        {
            Directory.CreateDirectory(output);
            var rows = new List<IList<string>>();
            for (int seed = 2100; seed < 2116; seed++)
            foreach (var mode in Enum.GetValues<ExchangeReflectionMode>())
            foreach (Condition condition in Enum.GetValues<Condition>())
                rows.Add(Trial(seed, mode, condition));
            CsvTable.Write(Path.Combine(output, "reflective-communication.csv"), new[] { "seed", "mode", "condition",
                "initial_target", "initial_selection", "predicted_match", "external_brier", "observed_outcome",
                "evidence_retained", "retry_strategy", "novel_target", "retry_selection", "final_observation",
                "scored_percepts", "perceptual_brier" }, rows);
            return 0;
        }

        static IList<string> Trial(int seed, ExchangeReflectionMode mode, Condition condition)
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
            if (!world.EnableHouseholdLife()) throw new InvalidOperationException("Household initialization failed.");
            float variation = (seed % 8) * .003f;
            var target = new SensoryFeatureCue(.9f, .12f + variation, .1f, .44f, .91f, salience: .98f);
            var foil = new SensoryFeatureCue(.12f, .26f, .88f, .44f, .91f - variation, salience: .98f);
            var example1 = new SensoryFeatureCue(.9f, .12f, .1f, .37f, .10f);
            var example2 = new SensoryFeatureCue(.9f, .12f, .1f, .37f, .55f);
            world.ExpressionReflectionMode = mode;
            world.ExpressionConfidenceMode = ExchangeConfidenceMode.LexicalBaseline;
            for (int pass = 0; pass < 6; pass++)
            {
                Teach(world, FamilySeats.Son, "dax", target);
                if (condition != Condition.Unfamiliar)
                    Teach(world, FamilySeats.Daughter, "dax", condition == Condition.Familiar ? target : foil);
                if (pass < 4)
                {
                    Teach(world, FamilySeats.Son, "red", pass % 2 == 0 ? example1 : example2);
                    if (condition != Condition.Unfamiliar)
                        Teach(world, FamilySeats.Daughter, "red", pass % 2 == 0 ? example2 : example1);
                }
                world.RunTicks(14);
            }
            world.ObserveExpressiveReferent(FamilySeats.Son, target, investigated: true);
            var first = TryShare(world, 40);
            var source = world.Find("son").State;
            var expression = source.Expression;
            float prediction = expression.Reflection.PredictedMatch;
            int initialTargetIndex = seed % 2;
            var choices = Arrange(initialTargetIndex, target, condition == Condition.Ambiguous ? target : foil);
            int firstChoice = Interpret(world, first, choices, condition != Condition.Unobservable);
            var initialOutcome = expression.ResponseEvidence;
            string evidence = expression.Reflection.Evidence;

            // This ablation removes access after the initial attempt, keeping initial experience matched.
            if (condition == Condition.ReversedMemoryMasked) source.LibraryMasks |= LibraryAblationMask.MaskLibraryThree;
            world.RunTicks(12);
            world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            world.ExpressionReflectionMode = mode;
            world.ExpressionConfidenceMode = ExchangeConfidenceMode.LexicalBaseline;
            expression = world.Find("son").State.Expression;
            bool retained = evidence.Length > 0 && evidence == expression.Reflection.Evidence &&
                world.Find("son").State.Library.GetOrNull(evidence) != null;
            var retry = TryShare(world, 160);
            var strategy = retry.Utterance == 0 ? "None" :
                mode == ExchangeReflectionMode.Frozen ? ExchangeStrategy.RepeatDelivery.ToString() : expression.Reflection.Strategy.ToString();
            int transferTargetIndex = 1 - initialTargetIndex;
            var newTarget = new SensoryFeatureCue(.87f, .14f + variation, .12f, .43f, .79f, salience: .98f);
            var newFoil = new SensoryFeatureCue(.13f, .24f, .90f, .46f, .77f, salience: .98f);
            var unfamiliarChoices = Arrange(transferTargetIndex, newTarget, condition == Condition.Ambiguous ? newTarget : newFoil);
            int retryChoice = Interpret(world, retry, unfamiliarChoices, condition != Condition.Unobservable);
            float error = prediction - (firstChoice == initialTargetIndex ? 1f : 0f);
            return new[] { N(seed), mode.ToString(), condition.ToString(), N(initialTargetIndex), N(firstChoice),
                first.Utterance > 0 && mode != ExchangeReflectionMode.Frozen ? CsvTable.Format(prediction) : "",
                first.Utterance > 0 && mode != ExchangeReflectionMode.Frozen ? CsvTable.Format(error * error) : "",
                initialOutcome.ToString(), retained ? "1" : "0", strategy, N(transferTargetIndex), N(retryChoice),
                expression.ResponseEvidence.ToString(), N(expression.Reflection.ScoredPredictions),
                expression.Reflection.ScoredPredictions > 0 ? CsvTable.Format(expression.Reflection.MeanSquaredError) : "" };
        }

        static HeardExpression TryShare(WorldSimulation world, int budget)
        {
            for (int tick = 0; tick < budget; tick++)
            {
                var packet = world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter,
                    true, -.4f, 1.4f, .4f, 1.4f);
                if (packet.Utterance > 0) return packet;
                world.Tick();
            }
            return default;
        }

        static int Interpret(WorldSimulation world, HeardExpression packet, SensoryFeatureCue[] candidates, bool visible)
        {
            if (packet.Utterance == 0) return -1;
            var expression = world.Find("son").State.Expression;
            while (world.TickCount < expression.ResponseStartTick || world.SimSeconds < packet.AvailableAtSimSeconds)
                world.Tick();
            if (world.InterpretExpression(packet, candidates, out int selected, out _, out _))
            {
                if (visible) world.ObserveExpressionResponse(FamilySeats.Son, FamilySeats.Daughter, packet.Utterance, candidates[selected]);
            }
            else selected = -1;
            while (expression.PendingUtterance > 0)
            {
                if (visible) world.ObserveExpressionAudience(FamilySeats.Son, FamilySeats.Daughter);
                world.Tick();
            }
            return selected;
        }

        static SensoryFeatureCue[] Arrange(int firstIndex, SensoryFeatureCue first, SensoryFeatureCue second) =>
            firstIndex == 0 ? new[] { first, second } : new[] { second, first };

        static void Teach(WorldSimulation world, int seat, string form, in SensoryFeatureCue cue) =>
            world.SpeakHouseholdUtterance(FamilySeats.Mother, seat, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, form, cue, loudness: .85f);

        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
