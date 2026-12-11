using System;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Social;

namespace DreamMachine.Sim
{
    public readonly struct HeardExpression
    {
        public readonly int Utterance;
        public readonly int Listener;
        public readonly float AvailableAtSimSeconds;
        internal readonly uint[] AcousticWords;
        internal HeardExpression(int utterance, int listener, float availableAt, uint[] acousticWords)
        {
            Utterance = utterance;
            Listener = listener;
            AvailableAtSimSeconds = availableAt;
            AcousticWords = acousticWords;
        }
        public int HeardUnits => AcousticWords?.Length ?? 0;
    }

    public sealed partial class WorldSimulation
    {
        SimChild ExpressionChild(int seat) =>
            seat >= FamilySeats.Son && seat < FamilySeats.Count ? Find(FamilySeats.Keys[seat]) : null;

        public bool ObserveExpressiveReferent(int seat, in SensoryFeatureCue cue)
        {
            SimChild child = ExpressionChild(seat);
            if (child == null || IsNight || cue.VisualSalience < .2f) return false;
            var state = child.State;
            string source = FormattableString.Invariant($"expression:percept:{TickCount}:{cue.FeatureKey()}");
            state.Library.AppendExperience(source, "Attended to a visible object",
                FormattableString.Invariant($"color={cue.ColorR:.00},{cue.ColorG:.00},{cue.ColorB:.00}; shape={cue.Roundness:.00}"),
                cue.VisualSalience, TickCount, "expressive-perception");
            state.Expression.Remember(source, cue, TickCount);
            return true;
        }

        public HeardExpression OfferExpressionOpportunity(int speaker, int listener, bool voiceAvailable,
            float sx, float sz, float lx, float lz, bool respectTurn = true)
        {
            SimChild child = ExpressionChild(speaker);
            if (child == null || speaker == listener || ExpressionChild(listener) == null || Skeleton == null)
                return default;
            var state = child.State;
            var expression = state.Expression;
            if (expression.LastOpportunityTick == TickCount) return default;
            var infant = GetInfantStateBySeat(speaker);
            bool canPlan = !IsNight && child.Body.Energy >= .16f;
            bool inhibited = !voiceAvailable || !canPlan ||
                infant?.MotorCommand.IsCrying == true || (respectTurn && Conversation.TryGetActive(SimSeconds, out _));
            var source = (state.LibraryMasks & LibraryAblationMask.MaskLibraryThree) == 0
                ? state.Library.GetOrNull(expression.SourceMemoryId) : null;
            uint acousticForm = 0u;
            byte[] sounds = null;
            float confidence = 0f;
            int utterance = 0;
            float availableAt = SimSeconds;
            uint[] heard = Array.Empty<uint>();
            ExpressionDisposition disposition = ExpressionDisposition.Inhibited;
            if (canPlan)
            {
                if (source != null)
                {
                    var cue = expression.RecalledCue;
                    var sensory = new SensoryCanvasPayload();
                    sensory.VisualPatch[0] = cue.ColorR;
                    sensory.VisualPatch[1] = cue.ColorG;
                    sensory.VisualPatch[2] = cue.ColorB;
                    sensory.SemanticSignature[0] = cue.Roundness;
                    var canvas = state.EnsureMentalCanvas();
                    canvas.ProjectInternalExperience(CanvasSourceKind.RememberedLived,
                        "expressive-referent", "Recalled object", "Possible referent for a social exchange",
                        0f, 0f, 0f, .7f, .25f, state.Emotions.Valence, CoordinateMilliseconds,
                        source.Id, "expressive-recall", sensory: sensory);
                    state.EnsureMindCloud().AddRetrievedCue("LibraryIII", source.Id, source.Source,
                        source.Statement, source.Confidence, TickCount);
                    if (state.Callosum != null && state.HybridWetware != null)
                    {
                        var encoding = canvas.EncodeToCallosumVector(state.Callosum.Dim);
                        state.Callosum.StepBidirectional(state.HybridWetware, CoordinateMilliseconds, encoding, Dt,
                            $"expression:{state.AgentId}:{TickCount}");
                    }
                    float modulation = state.HybridWetware?.ComputeReadout(TickCount).ConfidenceDelta ?? 0f;
                    disposition = expression.Plan(state.Lexicon, modulation, out acousticForm, out sounds, out confidence);
                    if (acousticForm != 0 && (state.LibraryMasks & LibraryAblationMask.MaskLibraryTwo) == 0)
                        state.Library.NoteIdea($"expression:possible:{acousticForm}", "Possible practiced form for a recalled percept",
                            confidence, TickCount, "expression-planning");
                }
                else if (state.Emotions.Valence >= .38f && state.Emotions.Curiosity >= .40f &&
                    child.Body.BreathingEfficiency > .6f)
                {
                    disposition = ExpressionDisposition.Cooed;
                    sounds = new byte[] { 5, 1 };
                }
                else disposition = ExpressionDisposition.Unformed;
            }
            if (inhibited) disposition = ExpressionDisposition.Inhibited;
            if (disposition is ExpressionDisposition.Articulated or ExpressionDisposition.Cooed)
            {
                float loudness = .50f * Math.Clamp(child.Body.BreathingEfficiency, .55f, 1f);
                var emitted = Conversation.EmitLearnerSounds(TickCount, SimSeconds, speaker, listener,
                    disposition == ExpressionDisposition.Cooed ? SpeechProsody.Warm : SpeechProsody.Calm, sounds, loudness);
                utterance = emitted.SequenceId;
                availableAt = emitted.StartSimSeconds + emitted.DurationSec;
                var ear = Skeleton.Ears[listener];
                float level = Conversation.DeliverToLearnerEars(emitted, ear, Skeleton.Occlusion, sx, sz, lx, lz, .25f);
                if (level >= .25f)
                {
                    var received = new byte[sounds.Length];
                    for (int i = 0; i < received.Length; i++)
                        received[i] = ear.At(ear.Count - received.Length + i).Id;
                    heard = PhonemeWordCodec.SegmentAcousticWords(received);
                }
                if (disposition == ExpressionDisposition.Articulated)
                {
                    string unit = FormattableString.Invariant($"word:sig_{acousticForm}");
                    var atlas = state.EnsureLinguisticAtlas();
                    atlas.ObserveWordOrUnit(unit, $"sig_{acousticForm}", LinguisticUnitKind.Word, "expressive-recall",
                        $"sig_{acousticForm}", "Learner-recalled acoustic form", false, state.Emotions.Valence,
                        ExperienceOrigin.Lived, CoordinateMilliseconds);
                }
            }
            uint[] planned = PhonemeWordCodec.SegmentAcousticWords(sounds);
            uint otherForm = planned.Length > 1 ? planned[1] : 0;
            expression.Record(TickCount, disposition, disposition == ExpressionDisposition.Articulated ? utterance : 0,
                listener, acousticForm, otherForm, confidence);
            state.Library.AppendExperience($"expression:attempt:{expression.AttemptCount}",
                $"Learner expression {disposition}", $"source={source?.Id}; modality=articulatory; form={acousticForm}; companion={otherForm}; utterance={utterance}; assistance=none",
                confidence, TickCount, "learner-originated-expression");
            return new HeardExpression(utterance, listener, availableAt, heard);
        }

        public bool InterpretExpression(in HeardExpression heard, SensoryFeatureCue[] perceivedCandidates,
            out int selected, out bool recognized, out float confidence)
        {
            var child = ExpressionChild(heard.Listener);
            selected = -1;
            recognized = false;
            confidence = 0f;
            if (child == null || heard.Utterance <= 0 || SimSeconds < heard.AvailableAtSimSeconds) return false;
            bool choice = child.State.Lexicon.TryChooseSpokenReferent(heard.AcousticWords, perceivedCandidates,
                out selected, out recognized, out confidence);
            child.State.Library.AppendExperience($"expression:received:{heard.Utterance}",
                choice ? "Interpreted a perceived vocal expression" : "No clear referent for the heard expression",
                $"acousticUnits={heard.HeardUnits}; recognized={recognized}", confidence, TickCount, "recipient-perception");
            return choice;
        }

        public bool ObserveExpressionResponse(int speaker, int listener, int utterance, in SensoryFeatureCue response, bool learn = true)
        {
            var child = ExpressionChild(speaker);
            if (child == null || response.VisualSalience < .2f ||
                !child.State.Expression.Acknowledge(utterance, listener, response, learn)) return false;
            var state = child.State;
            var expression = state.Expression;
            string record = $"expression:feedback:{utterance}";
            state.Library.AppendExperience(record, "Saw the recipient's subsequent interaction",
                $"matchesRecalledCue={expression.LastAcknowledgement}; recipient={listener}",
                .65f, TickCount, "expression-sensory-feedback");
            state.EnsureMindCloud().AddObservation(TickCount, "social", record,
                expression.LastAcknowledgement ? "similar response cue" : "different response cue", 0f, .65f);
            if (learn)
                state.HybridWetware?.ApplyExperiencedOutcome(utterance, record, expression.LastAcknowledgement, expression.PendingConfidence);
            return true;
        }
    }
}
