using System;
using System.Collections.Generic;
using DreamMachine.Util;

namespace DreamMachine.Body
{
    public enum SupportModality : byte
    {
        None = 0,
        FurnitureCruising = 1,
        OneHandCaregiver = 2,
        TwoHandCaregiver = 3,
        StationaryActivityCenter = 4,
        RingTrainer = 5
    }

    public enum LocomotorEvidenceSource : byte
    {
        ControlledNativePhysics = 0,
        ExternalSynthetic = 1
    }

    /// <summary>
    /// Tracks assisted standing/walking support separately from genuinely unsupported balance and propulsion.
    /// External assistance fades gradually and can never unlock independent standing or walking milestones.
    /// </summary>
    public sealed class AssistedLocomotionState
    {
        public SupportModality ActiveSupport = SupportModality.None;
        public float ExternalSupportFraction;
        public float AssistedStandingSec;
        public int AssistedSteps;
        public float UnsupportedStandingSec;
        public int UnsupportedSteps;
        public float UnsupportedDistanceM;

        public bool IsExternallyAssisted => ActiveSupport != SupportModality.None && ExternalSupportFraction > 0.001f;
        public bool QualifiesForIndependentStanding => UnsupportedStandingSec >= 2.0f;
        public bool QualifiesForIndependentWalking => UnsupportedSteps >= 4 && UnsupportedDistanceM >= 0.35f;

        public void BeginSupport(SupportModality modality, float supportFraction)
        {
            if (modality == SupportModality.None || supportFraction <= 0.001f)
            {
                ActiveSupport = SupportModality.None;
                ExternalSupportFraction = 0f;
                return;
            }
            ActiveSupport = modality;
            ExternalSupportFraction = Math.Max(0f, Math.Min(1f, supportFraction));
        }

        public void FadeSupport(float deltaFraction)
        {
            if (deltaFraction <= 0f) return;
            ExternalSupportFraction = Math.Max(0f, ExternalSupportFraction - deltaFraction);
            if (ExternalSupportFraction <= 0.001f)
            {
                ExternalSupportFraction = 0f;
                ActiveSupport = SupportModality.None;
            }
        }

        public void RecordAssistedStep(float dt, bool loadedFoot, bool balanced, bool completedFootstep)
        {
            if (!IsExternallyAssisted || !loadedFoot || !balanced || dt <= 0f) return;
            AssistedStandingSec += dt;
            if (completedFootstep) AssistedSteps++;
        }

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "mod", (int)ActiveSupport },
            { "frac", ExternalSupportFraction },
            { "astSec", AssistedStandingSec },
            { "astSteps", AssistedSteps },
            { "unsSec", UnsupportedStandingSec },
            { "unsSteps", UnsupportedSteps },
            { "unsDist", UnsupportedDistanceM }
        };

        public void LoadData(Dictionary<string, object> data)
        {
            if (data == null) return;
            ActiveSupport = (SupportModality)(data.TryGetValue("mod", out object md) ? MiniJson.AsInt(md) : 0);
            ExternalSupportFraction = data.TryGetValue("frac", out object fr) ? MiniJson.AsFloat(fr) : 0f;
            AssistedStandingSec = data.TryGetValue("astSec", out object aso) ? MiniJson.AsFloat(aso) : 0f;
            AssistedSteps = data.TryGetValue("astSteps", out object ast) ? MiniJson.AsInt(ast) : 0;
            UnsupportedStandingSec = data.TryGetValue("unsSec", out object us) ? MiniJson.AsFloat(us) : 0f;
            UnsupportedSteps = data.TryGetValue("unsSteps", out object ust) ? MiniJson.AsInt(ust) : 0;
            UnsupportedDistanceM = data.TryGetValue("unsDist", out object ud) ? MiniJson.AsFloat(ud) : 0f;
        }
    }

    /// <summary>
    /// Learner-owned independent locomotor experimentation policy (stride cadence, stance width,
    /// push scale) adapting purely from unsupported physical outcomes and persisting across sleep.
    /// </summary>
    public sealed class LocomotorExperimentTracker
    {
        public bool FrozenPolicy;
        public float StrideCadenceBias = 1.0f;
        public float StanceWidthBias;
        public float PushForceScale = 1.0f;
        public float RollingLocomotorCompetence;
        public float PostSleepRetention;
        public int CompletedSleepCycles;
        public bool AwaitingPostSleepVerification;
        public int IndependentTrials;
        public int IndependentSuccesses;
        public int GrowthTransferSuccesses;

        public bool EvaluateLocomotorTrial(float externalSupportFraction, float measuredDistanceM,
            float tiltErrorDeg, bool fell, bool novelCondition, out float score)
        {
            // Assisted trials cannot be credited to independent locomotor competence.
            if (externalSupportFraction > 0.05f)
            {
                score = 0f;
                return false;
            }

            float prog = Math.Max(0f, Math.Min(1f, measuredDistanceM / 0.25f));
            float tiltCost = Math.Max(0f, Math.Min(1f, tiltErrorDeg / 55f)) * 0.30f;
            float fallCost = fell ? 0.35f : 0f;
            score = Math.Max(0f, Math.Min(1f, prog - tiltCost - fallCost));

            IndependentTrials++;
            bool succeeded = !fell && measuredDistanceM >= 0.08f && tiltErrorDeg < 35f;
            if (succeeded)
            {
                IndependentSuccesses++;
                if (novelCondition) GrowthTransferSuccesses++;
            }

            float alpha = IndependentTrials <= 3 ? 0.45f : 0.28f;
            RollingLocomotorCompetence = RollingLocomotorCompetence * (1f - alpha) + score * alpha;
            if (AwaitingPostSleepVerification && CompletedSleepCycles > 0)
            {
                PostSleepRetention = score;
                AwaitingPostSleepVerification = false;
            }

            if (!FrozenPolicy)
            {
                if (fell || tiltErrorDeg > 25f)
                {
                    StanceWidthBias = Math.Min(0.12f, StanceWidthBias + 0.025f);
                    StrideCadenceBias = Math.Max(0.75f, StrideCadenceBias - 0.05f);
                }
                else if (succeeded)
                {
                    StrideCadenceBias = Math.Min(1.22f, StrideCadenceBias + 0.03f);
                }
                if (measuredDistanceM < 0.08f && !fell)
                {
                    PushForceScale = Math.Min(1.35f, PushForceScale + 0.07f);
                }
            }
            return succeeded;
        }

        public void MarkSleepCycleCompleted(int dayIndex)
        {
            if (dayIndex <= 0) return;
            CompletedSleepCycles++;
            AwaitingPostSleepVerification = true;
        }

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "frozen", FrozenPolicy },
            { "cadence", StrideCadenceBias },
            { "stance", StanceWidthBias },
            { "push", PushForceScale },
            { "comp", RollingLocomotorCompetence },
            { "ret", PostSleepRetention },
            { "sleepCycles", CompletedSleepCycles },
            { "awaitSleep", AwaitingPostSleepVerification },
            { "tri", IndependentTrials },
            { "suc", IndependentSuccesses },
            { "trn", GrowthTransferSuccesses }
        };

        public void LoadData(Dictionary<string, object> data)
        {
            if (data == null) return;
            FrozenPolicy = data.TryGetValue("frozen", out object fr) && MiniJson.AsBool(fr);
            StrideCadenceBias = data.TryGetValue("cadence", out object cd) ? MiniJson.AsFloat(cd) : 1f;
            StanceWidthBias = data.TryGetValue("stance", out object st) ? MiniJson.AsFloat(st) : 0f;
            PushForceScale = data.TryGetValue("push", out object ps) ? MiniJson.AsFloat(ps) : 1f;
            RollingLocomotorCompetence = data.TryGetValue("comp", out object cp) ? MiniJson.AsFloat(cp) : 0f;
            PostSleepRetention = data.TryGetValue("ret", out object rt) ? MiniJson.AsFloat(rt) : 0f;
            CompletedSleepCycles = data.TryGetValue("sleepCycles", out object scyc) ? MiniJson.AsInt(scyc) : 0;
            AwaitingPostSleepVerification = data.TryGetValue("awaitSleep", out object aw) && MiniJson.AsBool(aw);
            IndependentTrials = data.TryGetValue("tri", out object tr) ? MiniJson.AsInt(tr) : 0;
            IndependentSuccesses = data.TryGetValue("suc", out object sc) ? MiniJson.AsInt(sc) : 0;
            GrowthTransferSuccesses = data.TryGetValue("trn", out object tn) ? MiniJson.AsInt(tn) : 0;
        }
    }
}
