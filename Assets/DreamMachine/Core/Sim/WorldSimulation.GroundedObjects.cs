using System;
using System.Collections.Generic;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;

namespace DreamMachine.Sim
{
    public sealed partial class WorldSimulation
    {
        void SampleSomaticPhysiology()
        {
            foreach (var child in Children)
            {
                var field = child.State.Somatic;
                if (field == null) continue;
                var body = child.Body;
                long time = CoordinateMilliseconds;
                const Body.SomaticSource source = Body.SomaticSource.Physiology;
                field.Record(Body.SomaticSite.Heart, Body.SomaticChannel.HeartRate, time, body.HeartRate,
                    body.RestingHeartRate, .5f, 1f, source);
                field.Record(Body.SomaticSite.Lungs, Body.SomaticChannel.BreathRate, time, body.BreathingRate,
                    body.RestingBreathRate, .5f, 1f, source);
                field.Record(Body.SomaticSite.MuscleSystem, Body.SomaticChannel.MotorActivation, time,
                    body.MeanActivation, 0f, .5f, 1f, source);
                field.Record(Body.SomaticSite.MuscleSystem, Body.SomaticChannel.Fatigue, time,
                    body.MeanFatigue, 0f, .5f, 1f, source);
                if (Home != null && GetInfantState(child.Spec.Id) is InfantState infant)
                    field.Record(Body.SomaticSite.Interoception, Body.SomaticChannel.Discomfort, time,
                        infant.Discomfort, 0f, .5f, 1f, source);
            }
        }

        public bool ObserveObjectAttention(int seat, int track, in ObjectPercept percept, float alignment)
        {
            var state = ExpressionChild(seat)?.State;
            if (state == null || IsNight || !state.ObjectAttention.Attend(track, TickCount, percept, alignment))
                return false;
            string evidence = $"object:attention:{TickCount}";
            state.ObjectAttention.LastEvidence = evidence;
            state.Library.AppendExperience(evidence, "Sustained attention to nearby sensory evidence",
                FormattableString.Invariant($"channels {percept.Senses}, shape {percept.Visual.Roundness:F2}, surface recess {percept.Recess:F2}, contact yield {percept.Yield:F2}, resonance {percept.Resonance:F2}"),
                alignment, TickCount, "object-perception");
            state.EnsureMindCloud().AddObservation(TickCount, percept.Senses.ToString(), evidence,
                "attended sensory features", 0f, alignment);
            return true;
        }

        static string ObjectTopic(ObjectTrial trial, ObjectSenses senses) => $"object:{trial}:{senses}";

        public void MaintainObjectAttention(int seat, int track)
        {
            if (!IsNight) ExpressionChild(seat)?.State.ObjectAttention.Maintain(track, TickCount);
        }

        public bool ObserveObjectTouch(int seat, int track, Body.BodySegment palm, float normalForce,
            float seconds, System.Numerics.Vector3 localContact, bool assisted, int patch = 0)
        {
            var learner = ExpressionChild(seat)?.State;
            if (learner == null || IsNight || !learner.ObjectAttention.IsAttending(track, TickCount) ||
                !(normalForce > 0f && seconds >= .04f) ||
                !float.IsFinite(normalForce) || !float.IsFinite(seconds) ||
                !float.IsFinite(localContact.X) || !float.IsFinite(localContact.Y) || !float.IsFinite(localContact.Z) ||
                (palm != Body.BodySegment.LeftHand && palm != Body.BodySegment.RightHand)) return false;
            string id = $"object:touch:{TickCount}";
            if (learner.ObjectAttention.LastTouchEvidence == id) return false;
            string anchor = learner.ObjectAttention.LastEvidence;
            int site = Body.SomaticSite.Skin(palm, patch);
            learner.Library.AppendExperience(id, "Felt surface contact at a palm patch",
                FormattableString.Invariant($"patch {palm}, peak normal force {normalForce:F3} N, sampled contact {seconds:F3} s, local point {localContact.X:F4}/{localContact.Y:F4}/{localContact.Z:F4} m, linked attention {anchor}, assisted {assisted}"),
                .70f, TickCount, "native-palm-contact", ExperienceOrigin.Lived,
                site.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var sensory = new SensoryCanvasPayload();
            sensory.TactileForces[0] = normalForce;
            sensory.TactileForces[1] = seconds;
            var appearance = learner.ObjectAttention.Percept.Visual;
            sensory.VisualPatch[0] = appearance.ColorR;
            sensory.VisualPatch[1] = appearance.ColorG;
            sensory.VisualPatch[2] = appearance.ColorB;
            sensory.SemanticSignature[0] = appearance.SizeBucket;
            sensory.SemanticSignature[1] = appearance.Roundness;
            sensory.SemanticSignature[2] = (learner.ObjectAttention.Percept.Senses & ObjectSenses.Visual) != 0 ? 1f : 0f;
            var canvas = learner.EnsureMentalCanvas();
            canvas.ObserveMultimodalReality(id, "Palm contact", palm.ToString(), localContact.X, localContact.Y,
                localContact.Z, .70f, .5f, learner.Emotions.Valence, CoordinateMilliseconds, sensory, id);
            canvas.LinkAssociation(id, anchor, .70f, .5f, CanvasSourceKind.ObservedReality);
            learner.ObjectAttention.LastTouchEvidence = id;
            return true;
        }

        public bool RecallObjectTouch(int seat, in ObjectPercept percept)
        {
            var learner = ExpressionChild(seat)?.State;
            if (learner == null || !learner.SomaticFeedbackEnabled || IsNight || (percept.Senses & ObjectSenses.Visual) == 0 ||
                (learner.LibraryMasks & LibraryAblationMask.MaskLibraryThree) != 0) return false;
            string id = learner.ObjectAttention.LastTouchEvidence;
            var record = learner.Library.GetOrNull(id);
            if (record == null || !int.TryParse(record.ContextTag, out int site)) return false;
            var canvas = learner.EnsureMentalCanvas();
            foreach (var node in canvas.Entities)
            {
                if (node.EntityId != id || node.SourceKind != CanvasSourceKind.ObservedReality || node.Sensory == null ||
                    node.Sensory.SemanticSignature[2] < .5f) continue;
                var sensory = node.Sensory;
                var cue = new SensoryFeatureCue(sensory.VisualPatch[0], sensory.VisualPatch[1], sensory.VisualPatch[2],
                    sensory.SemanticSignature[0], sensory.SemanticSignature[1]);
                if (cue.Similarity(percept.Visual) < .86f) return false;
                float recalledForce = Math.Min(1.5f, sensory.TactileForces[0] * .35f);
                var field = learner.Somatic ??= new Body.SomaticField();
                if (!field.Record(site, Body.SomaticChannel.NormalForce, CoordinateMilliseconds,
                    recalledForce, 0f, .15f, .45f, Body.SomaticSource.Recall)) return false;
                var replay = new SensoryCanvasPayload();
                replay.TactileForces[0] = recalledForce;
                canvas.ProjectInternalExperience(CanvasSourceKind.RememberedLived, id, "Remembered palm contact",
                    "Partial recall from a similar view", node.X, node.Y, node.Z, .45f, .55f,
                    learner.Emotions.Valence, CoordinateMilliseconds, id, "Library III palm experience",
                    tactileCue: "remembered pressure", sensory: replay);
                return true;
            }
            return false;
        }

        public (float Pressure, float SpeedScale) WorkshopGripCommand(int seat, Body.BodySegment hand, int patch, float pressure)
        {
            var learner = ExpressionChild(seat)?.State;
            if (learner == null || !learner.SomaticFeedbackEnabled || learner.Somatic == null)
                return (pressure, 1f);
            return learner.Somatic.RegulateGrip(Body.SomaticSite.Skin(hand, patch), CoordinateMilliseconds, pressure);
        }

        public InquiryDecision ForecastObjectEffect(int seat, ObjectTrial trial, in ObjectPercept percept)
        {
            var agent = ExpressionChild(seat)?.State;
            if (agent == null) return default;
            var access = ReflectiveAccess.All;
            if ((agent.LibraryMasks & LibraryAblationMask.MaskLibraryThree) != 0) access &= ~ReflectiveAccess.Autobiography;
            if ((agent.LibraryMasks & LibraryAblationMask.MaskLibraryTwo) != 0) access &= ~ReflectiveAccess.Generation;
            var option = new InquiryOption(0, percept.FeatureBits, .08f);
            return ReflectiveInquiry.Plan(agent.Library, ObjectTopic(trial, percept.Senses), new[] { option },
                InquiryStrategy.AdaptiveInformation, access, 0);
        }

        public bool ObserveObjectEffect(int seat, int track, ObjectTrial trial, in ObjectPercept percept,
            bool observedEffect, float visibility, in InquiryDecision prior, bool assisted = false)
        {
            var state = ExpressionChild(seat)?.State;
            if (state == null || IsNight || !(visibility >= .65f) ||
                !state.ObjectAttention.IsAttending(track, TickCount) ||
                prior.Option.Evidence != percept.FeatureBits) return false;
            var attention = state.ObjectAttention;
            if (attention.LastEvidence == attention.LastTrialEvidence) return false;
            attention.LastTrialEvidence = attention.LastEvidence;
            string topic = ObjectTopic(trial, percept.Senses);
            ReflectiveInquiry.Complete(state.Library, topic, prior, observedEffect, TickCount,
                $"perceived consequence from experiment, attention {attention.LastEvidence}, assisted {assisted}");
            attention.ObservedOutcomes++;
            attention.LastPrediction = prior.Forecast;
            attention.LastOutcomeError = (observedEffect ? 1f : 0f) - prior.Forecast;
            attention.LastUncertainty = prior.Uncertainty;
            attention.RecalledEvidence = prior.Supporting + " / " + prior.Contradicting;
            string episode = FormattableString.Invariant($"object:effect:{TickCount}:{track}");
            state.Library.AppendExperience(episode, observedEffect ? "Observed action effect" : "Expected action effect absent",
                FormattableString.Invariant($"trial={trial}; effect={observedEffect}; attention={attention.LastEvidence}; forecast={prior.Forecast:F3}; uncertainty={prior.Uncertainty:F3}; assisted={assisted}; channels={percept.Senses}"),
                visibility, TickCount, "lived-object-outcome", ExperienceOrigin.Lived, trial.ToString());
            attention.LastEffectEvidence = episode;
            string evidence = "phase4:effects:" + topic;
            var cloud = state.EnsureMindCloud();
            cloud.SetHypothesis("A perceived affordance may recur", evidence, prior.Forecast, TickCount);
            cloud.AddObservation(TickCount, percept.Senses.ToString(), evidence,
                observedEffect ? "observed the action effect" : "action effect absent", 0f, visibility);
            var canvas = state.EnsureMentalCanvas();
            var sensory = new SensoryCanvasPayload();
            sensory.VisualPatch[0] = percept.Visual.ColorR;
            sensory.VisualPatch[1] = percept.Visual.ColorG;
            sensory.VisualPatch[2] = percept.Visual.ColorB;
            sensory.SemanticSignature[0] = percept.Recess;
            sensory.TactileForces[0] = percept.Yield;
            sensory.AuditorySpectrum[0] = percept.Resonance;
            canvas.ObserveMultimodalReality(evidence, "Object action effect", trial.ToString(),
                0f, 0f, 0f, visibility, prior.Forecast, state.Emotions.Valence, CoordinateMilliseconds, sensory, episode);
            canvas.LinkAssociation(evidence, attention.LastEvidence, visibility, prior.Forecast, CanvasSourceKind.ObservedReality);
            if (state.HybridWetware != null)
                state.HybridWetware.ApplyExperiencedOutcome(attention.ObservedOutcomes, evidence, observedEffect, prior.Forecast);
            if ((percept.Senses & ObjectSenses.Visual) != 0 && percept.Visual.VisualSalience >= .2f && !assisted)
                RememberExpressiveEvidence(state, episode, percept.Visual, investigated: true);
            return true;
        }

        public int ChooseObjectForAction(int seat, ObjectTrial trial, IReadOnlyList<ObjectPercept> candidates,
            out float forecast, out float margin)
        {
            forecast = 0f;
            float runnerUp = 0f;
            int selection = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                var prediction = ForecastObjectEffect(seat, trial, candidates[i]);
                if (prediction.Forecast > forecast)
                {
                    runnerUp = forecast;
                    forecast = prediction.Forecast;
                    selection = i;
                }
                else runnerUp = Math.Max(runnerUp, prediction.Forecast);
            }
            margin = forecast - runnerUp;
            return candidates.Count >= 2 && forecast >= .60f && margin >= .12f ? selection : -1;
        }
    }
}
