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
using DreamMachine.Vision;

namespace DreamMachine.Cli
{
    static class CreativeCommunicationCommand
    {
        static readonly SensoryFeatureCue[] Cues =
        {
            new SensoryFeatureCue(.18f, .78f, .20f, .30f, .13f, salience: .98f),
            new SensoryFeatureCue(.81f, .23f, .15f, .55f, .87f, salience: .98f)
        };
        static readonly string[] Forms = { "luma", "poki" };
        enum Drawing { Full, MemoryMasked, RecombinationMasked, NoTool, OneSource, ToolReturns, HigherMotorPrecision }
        enum Response { Matching, Reversed, Delayed, WatchedSilence, IntermittentVisibility, NoPeer }

        public static int Run(string output)
        {
            Directory.CreateDirectory(output);
            var drawing = new List<IList<string>>();
            var response = new List<IList<string>>();
            for (int seed = 841; seed < 857; seed++)
            {
                foreach (Drawing condition in Enum.GetValues<Drawing>())
                    drawing.Add(TraceDrawing(seed, condition, output));
                foreach (Response condition in Enum.GetValues<Response>())
                    response.Add(TraceResponse(seed, condition));
            }
            CsvTable.Write(Path.Combine(output, "drawing-controls.csv"), new[] { "seed", "condition", "stage",
                "first_source", "second_source", "idea", "deposited_marks", "revision_passes", "artifact_record", "mark_replay_equal",
                "mark_span_x", "mark_span_y", "motor_precision_at_start", "final_tip_error" }, drawing);
            CsvTable.Write(Path.Combine(output, "reciprocal-controls.csv"), new[] { "seed", "condition", "utterance",
                "candidate_selected", "correct_candidate", "response_evidence", "feedback_count",
                "visible_samples", "intention_revisions", "repair_emitted" }, response);
            return 0;
        }

        static WorldSimulation Create(int seed)
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, seed);
            if (!world.EnableHouseholdLife()) throw new InvalidOperationException("Household initialization failed.");
            return world;
        }

        static IList<string> TraceDrawing(int seed, Drawing condition, string output)
        {
            var world = Create(seed);
            int first = seed % 2;
            world.ObserveExpressiveReferent(FamilySeats.Son, Cues[first], investigated: true);
            if (condition != Drawing.OneSource)
                world.ObserveExpressiveReferent(FamilySeats.Son, Cues[1 - first], investigated: true);
            var state = world.Find("son").State;
            if (condition == Drawing.MemoryMasked) state.LibraryMasks |= LibraryAblationMask.MaskLibraryThree;
            if (condition == Drawing.RecombinationMasked) state.LibraryMasks |= LibraryAblationMask.MaskLibraryTwo;
            var infant = world.GetInfantStateBySeat(FamilySeats.Son);
            if (condition == Drawing.HigherMotorPrecision) infant.MotorPrecision = .80f;
            float initialPrecision = infant.MotorPrecision;
            for (int tick = 0; tick < 24; tick++) Draw(world, condition, tick);
            var replay = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            for (int tick = 24; tick < 144; tick++)
            {
                Draw(world, condition, tick);
                Draw(replay, condition, tick);
            }
            var sketch = state.Sketch;
            var restored = replay.Find("son").State.Sketch;
            bool equal = sketch.Stage == restored.Stage && sketch.Revisions == restored.Revisions &&
                sketch.Marks.SequenceEqual(restored.Marks);
            if (seed == 841 && condition == Drawing.Full && sketch.Marks.Count > 0)
            {
                const int width = 288, height = 224;
                File.WriteAllBytes(Path.Combine(output, "deposited-marks.png"),
                    DreamMediaVerifier.EncodeValidRgbaPng(width, height, sketch.RenderPaper(width, height)));
            }
            float spanX = sketch.Marks.Count == 0 ? 0f : sketch.Marks.Max(m => m.X) - sketch.Marks.Min(m => m.X);
            float spanY = sketch.Marks.Count == 0 ? 0f : sketch.Marks.Max(m => m.Y) - sketch.Marks.Min(m => m.Y);
            bool recorded = state.Library.GetOrNull($"sketch:artifact:{sketch.ProposalTick}") != null;
            return new[] { N(seed), condition.ToString(), sketch.Stage.ToString(), sketch.FirstSource, sketch.SecondSource,
                sketch.ProposalTick >= 0 ? sketch.IdeaId : "", N(sketch.Marks.Count), N(sketch.Revisions), B(recorded), B(equal),
                CsvTable.Format(spanX), CsvTable.Format(spanY), CsvTable.Format(initialPrecision), CsvTable.Format(sketch.LastMotorError) };
        }

        static void Draw(WorldSimulation world, Drawing condition, int elapsed)
        {
            bool tool = condition != Drawing.NoTool && (condition != Drawing.ToolReturns || elapsed < 17 || elapsed >= 50);
            world.ObserveDrawingAffordance(FamilySeats.Son, paperVisible: true, toolAccessible: tool);
            world.Tick();
        }

        static IList<string> TraceResponse(int seed, Response condition)
        {
            var world = Create(seed);
            for (int pass = 0; pass < 4; pass++)
            for (int cue = 0; cue < Cues.Length; cue++)
            {
                Teach(world, FamilySeats.Son, cue, cue);
                Teach(world, FamilySeats.Daughter, cue, condition == Response.Reversed ? 1 - cue : cue);
                world.RunTicks(14);
            }
            int encountered = (seed / 2) % 2;
            world.ObserveExpressiveReferent(FamilySeats.Son, Cues[encountered], investigated: true);
            bool peer = condition != Response.NoPeer;
            var heard = world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter, peer, -.4f, 1.4f, .4f, 1.4f);
            var source = world.Find("son").State;
            int choice = -1;
            int correct = seed % 2;
            var candidates = new SensoryFeatureCue[2];
            candidates[correct] = Cues[encountered];
            candidates[1 - correct] = Cues[1 - encountered];
            if (heard.Utterance > 0)
            {
                int start = source.Expression.ResponseStartTick;
                int deadline = source.Expression.ResponseDeadlineTick;
                // The test harness retains this transmitted packet while the sender's checkpoint is restored.
                for (int tick = world.TickCount; tick < deadline; tick++)
                {
                    if (tick == start + 12)
                    {
                        world = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
                        source = world.Find("son").State;
                    }
                    if (tick >= start && (condition != Response.IntermittentVisibility || tick % 13 == 0))
                        world.ObserveExpressionAudience(FamilySeats.Son, FamilySeats.Daughter);
                    bool opportunity = condition is Response.Matching or Response.Reversed or Response.Delayed;
                    int responseTick = start + (condition == Response.Delayed ? 65 : 8);
                    if (opportunity && tick == responseTick &&
                        world.InterpretExpression(heard, candidates, out int selected, out _, out _))
                    {
                        choice = selected;
                        world.ObserveExpressionResponse(FamilySeats.Son, FamilySeats.Daughter, heard.Utterance, candidates[selected]);
                    }
                    world.Tick();
                }
            }
            var evidence = source.Expression.ResponseEvidence;
            int visible = source.Expression.VisibleResponseSamples;
            bool repair = false;
            for (int elapsed = 0; heard.Utterance > 0 && elapsed < 64 && !repair; elapsed++)
            {
                repair = world.StepSpontaneousExpression(FamilySeats.Son, FamilySeats.Daughter,
                    peer, -.4f, 1.4f, .4f, 1.4f).Utterance > 0;
                world.Tick();
            }
            return new[] { N(seed), condition.ToString(), N(heard.Utterance), N(choice), N(correct),
                evidence.ToString(), N(source.Expression.ReceivedFeedbackCount),
                N(visible), N(source.Intention.Revisions), B(repair) };
        }

        static void Teach(WorldSimulation world, int seat, int form, int cue) =>
            world.SpeakHouseholdUtterance(FamilySeats.Mother, seat, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, Forms[form], Cues[cue], new[] { Cues[1 - cue] }, 0f, 1.4f, 0f, 1.4f, true, .8f);

        static string B(bool value) => value ? "1" : "0";
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
