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
        // Research control for the running fixture. Existing saves use the production default.
        public ExchangeReflectionMode ExpressionReflectionMode { get; set; }
        public ExchangeConfidenceMode ExpressionConfidenceMode { get; set; }

        SimChild ExpressionChild(int seat) =>
            seat >= FamilySeats.Son && seat < FamilySeats.Count ? Find(FamilySeats.Keys[seat]) : null;

        public bool ObserveExpressiveReferent(int seat, in SensoryFeatureCue cue, bool investigated = false)
        {
            SimChild child = ExpressionChild(seat);
            if (child == null || IsNight || cue.VisualSalience < .2f) return false;
            var state = child.State;
            string source = FormattableString.Invariant($"expression:percept:{TickCount}:{cue.FeatureKey()}");
            state.Library.AppendExperience(source, "Attended to a visible object",
                FormattableString.Invariant($"color={cue.ColorR:.00},{cue.ColorG:.00},{cue.ColorB:.00}; shape={cue.Roundness:.00}"),
                cue.VisualSalience, TickCount, "expressive-perception");
            RememberExpressiveEvidence(state, source, cue, investigated);
            return true;
        }

        void RememberExpressiveEvidence(AgentPersistentState state, string source, in SensoryFeatureCue cue, bool investigated)
        {
            state.Expression.Remember(source, cue, TickCount);
            if (investigated)
            {
                state.Intention.Notice(source, cue, TickCount);
                state.Intention.PracticedReach();
                state.Sketch.Observe(source, cue);
            }
        }

        public HeardExpression StepSpontaneousExpression(int speaker, int listener, bool peerAvailable,
            float sx, float sz, float lx, float lz, bool gestureAvailable = false)
        {
            var child = ExpressionChild(speaker);
            if (child == null || IsNight || !child.State.Intention.HasEvidence) return default;
            var state = child.State;
            var intent = state.Intention;
            if (intent.EvaluatedAt >= 0 && TickCount - intent.EvaluatedAt < 8) return default;
            var infant = GetInfantStateBySeat(speaker);
            bool hasMemory = (state.LibraryMasks & LibraryAblationMask.MaskLibraryThree) == 0 &&
                state.Library.GetOrNull(intent.Source) != null;
            var neural = state.HybridWetware?.ComputeReadout(TickCount);
            var proposal = PlanExpression(state, listener, intent.Source, intent.Cue, intent.Repairing,
                neural?.ConfidenceDelta ?? 0f, out _, out _, out float confidence, out _);
            bool available = peerAvailable && !Conversation.TryGetActive(SimSeconds, out _) &&
                state.Expression.PendingUtterance == 0 &&
                (state.Expression.LastOpportunityTick < 0 || TickCount - state.Expression.LastOpportunityTick >= 80);
            bool share = intent.Deliberate(TickCount, child.Body.Energy, state.Emotions.Curiosity, state.Emotions.Valence,
                proposal == ExpressionDisposition.Articulated ? confidence : gestureAvailable ? .62f : 0f, hasMemory, available,
                !string.IsNullOrEmpty(state.MindCloud?.ActiveQuestionId), neural?.ExplorationBias ?? 0f);
            if (!share || proposal != ExpressionDisposition.Articulated ||
                infant?.BeingHeld == true || infant?.NeedsCaregiverAttention == true) return default;
            var sound = ExecuteExpression(speaker, listener, true, sx, sz, lx, lz, true, spontaneous: true);
            if (sound.Utterance > 0) intent.Shared(TickCount);
            return sound;
        }

        public int PlanDemonstrativeReach(int speaker, SensoryFeatureCue[] visibleOptions)
        {
            var child = ExpressionChild(speaker);
            var intent = child?.State.Intention;
            if (intent == null || intent.Selection != IntentSelection.Share || intent.EvaluatedAt != TickCount ||
                intent.ReachPractices < 2 || visibleOptions == null) return -1;
            int chosen = -1;
            float best = 0f, second = 0f;
            for (int i = 0; i < visibleOptions.Length; i++)
            {
                float match = intent.Cue.Similarity(visibleOptions[i]);
                if (match > best) { second = best; best = match; chosen = i; }
                else second = Math.Max(second, match);
            }
            return best >= .88f && best - second >= .075f ? chosen : -1;
        }

        public void CommitDemonstrativeReach(int speaker) => ExpressionChild(speaker)?.State.Intention.Gestured(TickCount);

        public void RecordDemonstrativeReach(int speaker, bool contact, bool interpreted, bool started)
        {
            var state = ExpressionChild(speaker)?.State;
            if (state == null) return;
            state.Library.AppendExperience($"expression:gesture:{TickCount}", "Executed a demonstrative reach",
                $"source={state.Intention.Source}; contact={contact}; interpreted={interpreted}; recipientMotorStarted={started}; assistance=none",
                contact ? .65f : .25f, TickCount, "spontaneous-gesture");
        }

        public HeardExpression OfferExpressionOpportunity(int speaker, int listener, bool voiceAvailable,
            float sx, float sz, float lx, float lz, bool respectTurn = true) =>
            ExecuteExpression(speaker, listener, voiceAvailable, sx, sz, lx, lz, respectTurn, spontaneous: false);

        ExpressionDisposition PlanExpression(AgentPersistentState state, int peer, string source, in SensoryFeatureCue cue,
            bool repairing, float modulation, out uint form, out byte[] sounds, out float confidence, out ExchangeStrategy strategy)
        {
            var expression = state.Expression;
            var reflection = expression.Reflection;
            if (repairing && ExpressionReflectionMode == ExchangeReflectionMode.Adaptive &&
                (state.LibraryMasks & (LibraryAblationMask.MaskLibraryTwo | LibraryAblationMask.MaskLibraryThree)) == 0 &&
                reflection.CanDisambiguate(source, peer) && state.Library.GetOrNull(reflection.Evidence) != null &&
                expression.TryDescribeDifference(state.Lexicon, cue, reflection.Form, expression.PendingCompanionSignature,
                    reflection.ObservedAlternative, out form, out sounds, out confidence))
            {
                strategy = ExchangeStrategy.DescribeProperty;
                return ExpressionDisposition.Articulated;
            }
            strategy = repairing ? ExchangeStrategy.RepeatDelivery : ExchangeStrategy.Initial;
            return expression.Plan(state.Lexicon, cue, modulation, out form, out sounds, out confidence);
        }

        HeardExpression ExecuteExpression(int speaker, int listener, bool voiceAvailable,
            float sx, float sz, float lx, float lz, bool respectTurn, bool spontaneous)
        {
            SimChild child = ExpressionChild(speaker);
            if (child == null || speaker == listener || ExpressionChild(listener) == null || Skeleton == null)
                return default;
            var state = child.State;
            var expression = state.Expression;
            var cue = spontaneous ? state.Intention.Cue : expression.RecalledCue;
            string sourceId = spontaneous ? state.Intention.Source : expression.SourceMemoryId;
            if (expression.LastOpportunityTick == TickCount) return default;
            var infant = GetInfantStateBySeat(speaker);
            bool canPlan = !IsNight && child.Body.Energy >= .16f;
            bool inhibited = !voiceAvailable || !canPlan ||
                infant?.MotorCommand.IsCrying == true || (respectTurn && Conversation.TryGetActive(SimSeconds, out _));
            var source = (state.LibraryMasks & LibraryAblationMask.MaskLibraryThree) == 0
                ? state.Library.GetOrNull(sourceId) : null;
            uint acousticForm = 0u;
            byte[] sounds = null;
            float confidence = 0f;
            int utterance = 0;
            float availableAt = SimSeconds;
            uint[] heard = Array.Empty<uint>();
            bool repairing = spontaneous && state.Intention.Repairing;
            ExchangeStrategy strategy = ExchangeStrategy.None;
            ExpressionDisposition disposition = ExpressionDisposition.Inhibited;
            if (canPlan)
            {
                if (source != null)
                {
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
                    disposition = PlanExpression(state, listener, sourceId, cue, repairing, modulation,
                        out acousticForm, out sounds, out confidence, out strategy);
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
                if (repairing) loudness = Math.Min(.58f, loudness * 1.12f);
                var emitted = Conversation.EmitLearnerSounds(TickCount, SimSeconds, speaker, listener,
                    disposition == ExpressionDisposition.Cooed || (spontaneous && state.Emotions.Valence > .32f)
                        ? SpeechProsody.Warm : SpeechProsody.Calm, sounds, loudness,
                    spontaneous ? state.Intention.ExperiencedCadence * (repairing ? .82f : 1f) : 1f);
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
                listener, acousticForm, otherForm, confidence, cue, spontaneous, sourceId,
                TickCount + (int)Math.Ceiling(Math.Max(0f, availableAt - SimSeconds) / Dt));
            if (disposition == ExpressionDisposition.Articulated && ExpressionReflectionMode != ExchangeReflectionMode.Frozen)
            {
                float fit = ExpressiveDevelopment.MeasureReferentFit(state.Lexicon, acousticForm, cue);
                if (otherForm != 0) fit = Math.Min(fit, ExpressiveDevelopment.MeasureReferentFit(state.Lexicon, otherForm, cue));
                expression.Reflection.Predict(sourceId, listener, acousticForm, fit, confidence, strategy,
                    (sx - lx) * (sx - lx) + (sz - lz) * (sz - lz) >= 1.44f, ExpressionConfidenceMode);
            }
            state.Library.AppendExperience($"expression:attempt:{expression.AttemptCount}",
                $"Learner expression {disposition}", $"source={source?.Id}; spontaneous={spontaneous}; repair={repairing}; strategy={strategy}; modality=articulatory; form={acousticForm}; companion={otherForm}; utterance={utterance}; assistance=none",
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
                !child.State.Expression.Acknowledge(TickCount, utterance, listener, response, learn)) return false;
            var state = child.State;
            var expression = state.Expression;
            if (learn && ExpressionReflectionMode != ExchangeReflectionMode.NoRepair &&
                expression.PendingSpontaneous && expression.PendingSource == state.Intention.Source)
                state.Intention.Reflect(expression.LastAcknowledgement, TickCount);
            string record = $"expression:feedback:{utterance}";
            state.Library.AppendExperience(record, "Saw the recipient's subsequent interaction",
                $"matchesRecalledCue={expression.LastAcknowledgement}; recipient={listener}",
                .65f, TickCount, "expression-sensory-feedback");
            if (learn && ExpressionReflectionMode != ExchangeReflectionMode.Frozen)
                expression.Reflection.Evaluate(expression.ResponseEvidence, record, response,
                    adapt: ExpressionConfidenceMode == ExchangeConfidenceMode.Adaptive);
            state.EnsureMindCloud().AddObservation(TickCount, "social", record,
                expression.LastAcknowledgement ? "similar response cue" : "different response cue", 0f, .65f);
            if (learn)
                state.HybridWetware?.ApplyExperiencedOutcome(utterance, record, expression.LastAcknowledgement, expression.PendingConfidence);
            var cloud = state.EnsureMindCloud();
            string questionTarget = "expression:meaning:" + expression.PendingSource;
            if (expression.LastAcknowledgement) cloud.ResolveQuestionForTarget(questionTarget);
            else cloud.GenerateQuestion(TickCount, questionTarget, .7f, "perceived-response-mismatch");
            return true;
        }

        public void ObserveExpressionAudience(int speaker, int visibleRecipient)
        {
            var expression = ExpressionChild(speaker)?.State.Expression;
            if (expression != null && expression.PendingRecipient == visibleRecipient)
                expression.WatchResponse(TickCount);
        }

        void StepExpressionResponses()
        {
            foreach (var child in Children)
            {
                var state = child.State;
                var expression = state.Expression;
                int expired = expression.ExpireResponse(TickCount);
                if (expired == 0) continue;
                string record = $"expression:timeout:{expired}";
                state.Library.AppendExperience(record, expression.ResponseEvidence.ToString(),
                    $"observedAudienceSamples={expression.VisibleResponseSamples}", .45f, TickCount, "response-window");
                if (ExpressionReflectionMode != ExchangeReflectionMode.Frozen)
                    expression.Reflection.Evaluate(expression.ResponseEvidence, record, default);
                if (expression.ResponseEvidence != ResponseEvidence.NoObservedResponse) continue;
                state.EnsureMindCloud().GenerateQuestion(TickCount, "expression:meaning:" + expression.PendingSource,
                    .76f, "watched-without-visible-response");
                if (ExpressionReflectionMode != ExchangeReflectionMode.NoRepair &&
                    expression.PendingSpontaneous && expression.PendingSource == state.Intention.Source)
                    state.Intention.Reflect(false, TickCount);
            }
        }
    }
}
