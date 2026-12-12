using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;

namespace DreamMachine.Sim
{
    public sealed partial class WorldSimulation
    {
        public bool RecordDrawingContact(int seat, float x, float y, float pressure)
        {
            var child = ExpressionChild(seat);
            return child != null && !IsNight && child.State.Sketch.DepositNativeMark(x, y, pressure);
        }

        /// <summary>A visible sheet exposes a drawing affordance. It includes no requested drawing or success criterion.</summary>
        public void ObserveDrawingAffordance(int seat, bool paperVisible, bool toolAccessible, bool allowRecombination = true)
        {
            var child = ExpressionChild(seat);
            if (child == null || IsNight || !paperVisible) return;
            var state = child.State;
            var sketch = state.Sketch;
            if (!sketch.HasEvidence || sketch.Stage is SketchStage.Completed or SketchStage.Abandoned) return;
            bool memory = (state.LibraryMasks & LibraryAblationMask.MaskLibraryThree) == 0 &&
                state.Library.GetOrNull(sketch.FirstSource) != null && state.Library.GetOrNull(sketch.SecondSource) != null;
            bool recombine = allowRecombination && (state.LibraryMasks & LibraryAblationMask.MaskLibraryTwo) == 0;
            if (sketch.Propose(TickCount, state.Emotions.Curiosity, child.Body.Energy, state.Emotions.Valence, memory, recombine))
            {
                var cue = sketch.Possibility;
                var cloud = state.EnsureMindCloud();
                foreach (string id in new[] { sketch.FirstSource, sketch.SecondSource })
                {
                    var source = state.Library.GetOrNull(id);
                    cloud.AddRetrievedCue("LibraryIII", id, source.Source, source.Statement, source.Confidence, TickCount);
                }
                cloud.SetHypothesis("Recombined observed color and contour", sketch.IdeaId, .45f, TickCount);
                cloud.GenerateQuestion(TickCount, sketch.IdeaId, .65f, "untested-drawing-possibility");
                var sensory = new SensoryCanvasPayload();
                sensory.VisualPatch[0] = cue.ColorR;
                sensory.VisualPatch[1] = cue.ColorG;
                sensory.VisualPatch[2] = cue.ColorB;
                sensory.SemanticSignature[0] = cue.Roundness;
                var canvas = state.EnsureMentalCanvas();
                canvas.ProjectInternalExperience(CanvasSourceKind.Imagination, sketch.IdeaId, "Recombined outline",
                    "A possible drawing from two observed objects", 0f, 0f, 0f, cue.VisualSalience, .55f,
                    state.Emotions.Valence, CoordinateMilliseconds, sketch.IdeaId, "library-II-sketch-recombination",
                    sensory: sensory);
                canvas.LinkAssociation(sketch.IdeaId, sketch.FirstSource, .6f, .4f, CanvasSourceKind.Imagination);
                canvas.LinkAssociation(sketch.IdeaId, sketch.SecondSource, .6f, .4f, CanvasSourceKind.Imagination);
                if (state.Callosum != null && state.HybridWetware != null)
                    state.Callosum.StepBidirectional(state.HybridWetware, CoordinateMilliseconds,
                        canvas.EncodeToCallosumVector(state.Callosum.Dim), Dt, sketch.IdeaId);
            }

            var infant = GetInfantStateBySeat(seat);
            bool canDraw = toolAccessible && child.Body.Energy >= .24f && infant?.BeingHeld != true &&
                infant?.NeedsCaregiverAttention != true;
            if (!sketch.Step(TickCount, infant?.MotorPrecision ?? .05f, paperVisible, canDraw)) return;
            string artifact = $"sketch:artifact:{sketch.ProposalTick}";
            bool complete = sketch.Stage == SketchStage.Completed;
            state.Library.AppendExperience(artifact, complete ? "Observed the resulting drawing" : "Left an unfinished drawing",
                $"medium=pressure-sensitive-paper; source1={sketch.FirstSource}; source2={sketch.SecondSource}; " +
                $"possibility={sketch.IdeaId}; marks={sketch.Marks.Count}; revisions={sketch.Revisions}; assistance=none",
                complete ? .7f : .35f, TickCount, "learner-executed-drawing");
            var mind = state.EnsureMindCloud();
            mind.AddObservation(TickCount, "visual", artifact, complete ? "closed stroke visible" : "open stroke visible", 0f, .7f);
            if (complete) mind.ResolveQuestionForTarget(sketch.IdeaId);
        }
    }
}
