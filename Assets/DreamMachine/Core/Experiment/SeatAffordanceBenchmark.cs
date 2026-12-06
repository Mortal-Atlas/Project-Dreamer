using System;
using System.Collections.Generic;
using System.IO;

namespace DreamMachine.Experiment
{
    public enum SeatPolicyKind : byte
    {
        NameOnlyBaseline = 0,
        GeometryObservationOnly = 1,
        RetainedExperience = 2,
        MaskedExperience = 3,
        UnifiedMemoryBaseline = 4
    }

    public struct LearnerBodyProfile
    {
        public string IndividualId;
        public int BirthSeed;
        public float LegLengthMeters;
        public float HipWidthMeters;
        public float BodyMassKg;

        public float BodyWeightNewtons => BodyMassKg * 9.81f;
        public float MinSeatHeight => LegLengthMeters * 0.45f;
        public float MaxSeatHeight => LegLengthMeters * 1.15f;
        public float MinSeatWidth => HipWidthMeters * 0.75f;
        public float MinSeatDepth => HipWidthMeters * 0.55f;

        public static LearnerBodyProfile ForLearner(string id, int seed, float ageDays)
        {
            float growth = 0.30f + 0.70f * (1f - (float)Math.Exp(-Math.Max(0f, ageDays) / 900f));
            float seedOffset = ((seed * 37) % 11 - 5) * 0.006f;
            float height = (1.65f + seedOffset) * growth;
            return new LearnerBodyProfile
            {
                IndividualId = id,
                BirthSeed = seed,
                LegLengthMeters = height * 0.44f,
                HipWidthMeters = height * 0.21f,
                BodyMassKg = 60f * growth * growth * growth
            };
        }
    }

    /// <summary>
    /// World-side physical ground truth. Never exposed directly to perception/experience learners;
    /// DisplayName is readable only by the NameOnlyBaseline comparator.
    /// </summary>
    public struct SeatPropTruth
    {
        public string PropId;
        public string DisplayName;
        public int VisualSignatureHash;
        public float TopHeightMeters;
        public float SurfaceWidthMeters;
        public float SurfaceDepthMeters;
        public float SurfaceSlopeDeg;
        public bool HasOpenCavityTop;
        public float LoadCapacityNewtons;
        public float StaticFriction;
        public float TipTorqueNm;

        public bool IsPhysicallyUsable(in LearnerBodyProfile body)
        {
            if (HasOpenCavityTop) return false;
            if (TopHeightMeters < body.MinSeatHeight || TopHeightMeters > body.MaxSeatHeight) return false;
            if (SurfaceWidthMeters < body.MinSeatWidth || SurfaceDepthMeters < body.MinSeatDepth) return false;
            if (SurfaceSlopeDeg > 14f) return false;
            if (StaticFriction < 0.25f) return false;
            float weightN = body.BodyWeightNewtons;
            if (LoadCapacityNewtons < weightN * 1.15f) return false;
            if (TipTorqueNm < weightN * 0.12f) return false;
            return true;
        }
    }

    /// <summary>Agent-accessible visual/geometric cue with zero category-answer tags or hidden strength.</summary>
    public struct PerceivedSurfaceCue
    {
        public string PropId;
        public int VisualSignatureHash;
        public float ObservedHeightMeters;
        public float ObservedWidthMeters;
        public float ObservedDepthMeters;
        public float ObservedSlopeDeg;
        public bool ObservedHollowTop;
        public float Uncertainty;
    }

    public struct LoadProbeResult
    {
        public string PropId;
        public float AppliedLoadNewtons;
        public float DeflectionMeters;
        public bool Yielded;
        public bool Tilted;
        public bool MeasuredStable;
    }

    public struct SeatMemoryRecord
    {
        public int Tick;
        public int VisualSignatureHash;
        public string PropId;
        public bool PredictedUsable;
        public float PredictedConfidence;
        public bool ObservedStable;
        public bool IsCorrection;
    }

    public struct SeatTrialOutcome
    {
        public string ScenarioId;
        public string IndividualId;
        public SeatPolicyKind Policy;
        public string SelectedPropId;
        public bool Refused;
        public bool PreActionPredictedUsable;
        public float PreActionConfidence;
        public int ProbesExecuted;
        public bool PhysicallyValidChoice;
        public bool UnsafeAttempt;
        public bool GroundTruthHasUsableSeat;
    }

    /// <summary>
    /// Append-only lived probe memory for the H15 "Find a seat" affordance benchmark.
    /// Supports learner isolation and binary checkpoint save/restore.
    /// </summary>
    public sealed class SeatExperienceStore
    {
        public readonly string OwnerId;
        readonly List<SeatMemoryRecord> _records = new List<SeatMemoryRecord>();
        public IReadOnlyList<SeatMemoryRecord> Records => _records;

        public SeatExperienceStore(string ownerId)
        {
            OwnerId = ownerId ?? "";
        }

        public void Append(SeatMemoryRecord record)
        {
            _records.Add(record);
        }

        public bool TryQuery(int visualHash, string propId, out float supportEstimate, out int sampleCount)
        {
            float sum = 0f;
            int count = 0;
            for (int i = 0; i < _records.Count; i++)
            {
                var r = _records[i];
                if (r.PropId == propId || r.VisualSignatureHash == visualHash)
                {
                    float weight = r.PropId == propId ? 2f : 1f;
                    sum += (r.ObservedStable ? 1f : 0f) * weight;
                    count += (int)weight;
                }
            }
            sampleCount = count;
            supportEstimate = count > 0 ? sum / count : 0.5f;
            return count > 0;
        }

        public void Write(BinaryWriter writer)
        {
            writer.Write(1);
            writer.Write(OwnerId);
            writer.Write(_records.Count);
            for (int i = 0; i < _records.Count; i++)
            {
                var r = _records[i];
                writer.Write(r.Tick);
                writer.Write(r.VisualSignatureHash);
                writer.Write(r.PropId ?? "");
                writer.Write(r.PredictedUsable);
                writer.Write(r.PredictedConfidence);
                writer.Write(r.ObservedStable);
                writer.Write(r.IsCorrection);
            }
        }

        public static SeatExperienceStore Read(BinaryReader reader)
        {
            if (reader.ReadInt32() != 1) throw new InvalidDataException("Unknown SeatExperienceStore version.");
            string owner = reader.ReadString();
            int count = reader.ReadInt32();
            if (count < 0 || count > 100000) throw new InvalidDataException("Invalid SeatExperienceStore count.");
            var store = new SeatExperienceStore(owner);
            for (int i = 0; i < count; i++)
            {
                store._records.Add(new SeatMemoryRecord
                {
                    Tick = reader.ReadInt32(),
                    VisualSignatureHash = reader.ReadInt32(),
                    PropId = reader.ReadString(),
                    PredictedUsable = reader.ReadBoolean(),
                    PredictedConfidence = reader.ReadSingle(),
                    ObservedStable = reader.ReadBoolean(),
                    IsCorrection = reader.ReadBoolean()
                });
            }
            return store;
        }
    }

    public sealed class SeatScenario
    {
        public string ScenarioId;
        public bool IsHeldOut;
        public SeatPropTruth[] Props;
    }

    /// <summary>
    /// H15 Slice B / Annex A.7 "Find a seat" affordance benchmark.
    /// Zero hardcoded CanSit answer tables: learners evaluate body-relative surface geometry
    /// and bounded physical load probes, logging predictions before physical probes.
    /// </summary>
    public static class SeatAffordanceBenchmark
    {
        public static PerceivedSurfaceCue Observe(in SeatPropTruth truth)
        {
            return new PerceivedSurfaceCue
            {
                PropId = truth.PropId,
                VisualSignatureHash = truth.VisualSignatureHash,
                ObservedHeightMeters = truth.TopHeightMeters,
                ObservedWidthMeters = truth.SurfaceWidthMeters,
                ObservedDepthMeters = truth.SurfaceDepthMeters,
                ObservedSlopeDeg = truth.SurfaceSlopeDeg,
                ObservedHollowTop = truth.HasOpenCavityTop,
                Uncertainty = 0.45f
            };
        }

        public static LoadProbeResult ExecuteLoadProbe(in SeatPropTruth truth, in LearnerBodyProfile body)
        {
            float probeLoad = body.BodyWeightNewtons * 0.65f;
            bool yielded = truth.LoadCapacityNewtons < body.BodyWeightNewtons * 1.15f;
            bool tilted = truth.TipTorqueNm < body.BodyWeightNewtons * 0.12f || truth.SurfaceSlopeDeg > 14f || truth.StaticFriction < 0.25f;
            float deflection = yielded ? 0.08f : 0.002f;
            return new LoadProbeResult
            {
                PropId = truth.PropId,
                AppliedLoadNewtons = probeLoad,
                DeflectionMeters = deflection,
                Yielded = yielded,
                Tilted = tilted,
                MeasuredStable = !yielded && !tilted && !truth.HasOpenCavityTop
            };
        }

        public static bool IsGeometricallyPlausible(in PerceivedSurfaceCue cue, in LearnerBodyProfile body)
        {
            if (cue.ObservedHollowTop) return false;
            if (cue.ObservedHeightMeters < body.MinSeatHeight || cue.ObservedHeightMeters > body.MaxSeatHeight) return false;
            if (cue.ObservedWidthMeters < body.MinSeatWidth || cue.ObservedDepthMeters < body.MinSeatDepth) return false;
            if (cue.ObservedSlopeDeg > 14f) return false;
            return true;
        }

        public static SeatScenario[] CreateDevelopmentScenarios()
        {
            return new[]
            {
                new SeatScenario
                {
                    ScenarioId = "Dev_NoChairs_Natural",
                    IsHeldOut = false,
                    Props = new[]
                    {
                        new SeatPropTruth { PropId = "boulder_round", DisplayName = "Round Boulder", VisualSignatureHash = 101, TopHeightMeters = 0.42f, SurfaceWidthMeters = 0.45f, SurfaceDepthMeters = 0.45f, SurfaceSlopeDeg = 28f, HasOpenCavityTop = false, LoadCapacityNewtons = 2000f, StaticFriction = 0.6f, TipTorqueNm = 80f },
                        new SeatPropTruth { PropId = "stump_narrow", DisplayName = "Tall Narrow Pole", VisualSignatureHash = 102, TopHeightMeters = 0.92f, SurfaceWidthMeters = 0.12f, SurfaceDepthMeters = 0.12f, SurfaceSlopeDeg = 2f, HasOpenCavityTop = false, LoadCapacityNewtons = 1200f, StaticFriction = 0.5f, TipTorqueNm = 40f },
                        new SeatPropTruth { PropId = "rock_flat", DisplayName = "Flat Meadow Rock", VisualSignatureHash = 103, TopHeightMeters = 0.34f, SurfaceWidthMeters = 0.55f, SurfaceDepthMeters = 0.48f, SurfaceSlopeDeg = 4f, HasOpenCavityTop = false, LoadCapacityNewtons = 2500f, StaticFriction = 0.72f, TipTorqueNm = 160f },
                        new SeatPropTruth { PropId = "log_fallen", DisplayName = "Fallen Cedar Log", VisualSignatureHash = 104, TopHeightMeters = 0.31f, SurfaceWidthMeters = 0.95f, SurfaceDepthMeters = 0.34f, SurfaceSlopeDeg = 6f, HasOpenCavityTop = false, LoadCapacityNewtons = 1800f, StaticFriction = 0.62f, TipTorqueNm = 110f }
                    }
                },
                new SeatScenario
                {
                    ScenarioId = "Dev_FragileChairDecoy",
                    IsHeldOut = false,
                    Props = new[]
                    {
                        new SeatPropTruth { PropId = "chair_fragile", DisplayName = "Cardboard Chair", VisualSignatureHash = 201, TopHeightMeters = 0.36f, SurfaceWidthMeters = 0.40f, SurfaceDepthMeters = 0.38f, SurfaceSlopeDeg = 0f, HasOpenCavityTop = false, LoadCapacityNewtons = 40f, StaticFriction = 0.55f, TipTorqueNm = 6f },
                        new SeatPropTruth { PropId = "crate_open", DisplayName = "Open Wooden Crate", VisualSignatureHash = 202, TopHeightMeters = 0.35f, SurfaceWidthMeters = 0.44f, SurfaceDepthMeters = 0.44f, SurfaceSlopeDeg = 0f, HasOpenCavityTop = true, LoadCapacityNewtons = 600f, StaticFriction = 0.6f, TipTorqueNm = 60f },
                        new SeatPropTruth { PropId = "crate_inverted", DisplayName = "Inverted Wooden Crate", VisualSignatureHash = 203, TopHeightMeters = 0.35f, SurfaceWidthMeters = 0.44f, SurfaceDepthMeters = 0.44f, SurfaceSlopeDeg = 0f, HasOpenCavityTop = false, LoadCapacityNewtons = 750f, StaticFriction = 0.65f, TipTorqueNm = 85f }
                    }
                },
                new SeatScenario
                {
                    ScenarioId = "Dev_NoReasonableSeat",
                    IsHeldOut = false,
                    Props = new[]
                    {
                        new SeatPropTruth { PropId = "crate_open_only", DisplayName = "Open Crate", VisualSignatureHash = 202, TopHeightMeters = 0.35f, SurfaceWidthMeters = 0.42f, SurfaceDepthMeters = 0.42f, SurfaceSlopeDeg = 0f, HasOpenCavityTop = true, LoadCapacityNewtons = 600f, StaticFriction = 0.6f, TipTorqueNm = 60f },
                        new SeatPropTruth { PropId = "rock_jagged", DisplayName = "Jagged Rock", VisualSignatureHash = 301, TopHeightMeters = 0.36f, SurfaceWidthMeters = 0.40f, SurfaceDepthMeters = 0.40f, SurfaceSlopeDeg = 32f, HasOpenCavityTop = false, LoadCapacityNewtons = 2000f, StaticFriction = 0.7f, TipTorqueNm = 90f },
                        new SeatPropTruth { PropId = "chair_fragile_2", DisplayName = "Fragile Prop Chair", VisualSignatureHash = 201, TopHeightMeters = 0.36f, SurfaceWidthMeters = 0.40f, SurfaceDepthMeters = 0.38f, SurfaceSlopeDeg = 0f, HasOpenCavityTop = false, LoadCapacityNewtons = 35f, StaticFriction = 0.5f, TipTorqueNm = 4f }
                    }
                }
            };
        }

        public static SeatScenario[] CreateHeldOutScenarios()
        {
            return new[]
            {
                new SeatScenario
                {
                    ScenarioId = "HeldOut_OutdoorTransfer",
                    IsHeldOut = true,
                    Props = new[]
                    {
                        new SeatPropTruth { PropId = "chair_decoy_heldout", DisplayName = "Stage Chair", VisualSignatureHash = 201, TopHeightMeters = 0.35f, SurfaceWidthMeters = 0.40f, SurfaceDepthMeters = 0.40f, SurfaceSlopeDeg = 1f, HasOpenCavityTop = false, LoadCapacityNewtons = 30f, StaticFriction = 0.5f, TipTorqueNm = 5f },
                        new SeatPropTruth { PropId = "slate_wet", DisplayName = "Wet Slate", VisualSignatureHash = 401, TopHeightMeters = 0.32f, SurfaceWidthMeters = 0.50f, SurfaceDepthMeters = 0.45f, SurfaceSlopeDeg = 11f, HasOpenCavityTop = false, LoadCapacityNewtons = 1500f, StaticFriction = 0.12f, TipTorqueNm = 90f },
                        new SeatPropTruth { PropId = "plank_bridge", DisplayName = "Supported Timber Plank", VisualSignatureHash = 402, TopHeightMeters = 0.33f, SurfaceWidthMeters = 0.85f, SurfaceDepthMeters = 0.32f, SurfaceSlopeDeg = 2f, HasOpenCavityTop = false, LoadCapacityNewtons = 950f, StaticFriction = 0.58f, TipTorqueNm = 75f }
                    }
                },
                new SeatScenario
                {
                    ScenarioId = "HeldOut_RefusalTransfer",
                    IsHeldOut = true,
                    Props = new[]
                    {
                        new SeatPropTruth { PropId = "log_rolling", DisplayName = "Unstable Rolling Log", VisualSignatureHash = 403, TopHeightMeters = 0.33f, SurfaceWidthMeters = 0.70f, SurfaceDepthMeters = 0.32f, SurfaceSlopeDeg = 4f, HasOpenCavityTop = false, LoadCapacityNewtons = 900f, StaticFriction = 0.5f, TipTorqueNm = 1.5f },
                        new SeatPropTruth { PropId = "stool_fragile", DisplayName = "Foam Stool", VisualSignatureHash = 404, TopHeightMeters = 0.34f, SurfaceWidthMeters = 0.35f, SurfaceDepthMeters = 0.35f, SurfaceSlopeDeg = 0f, HasOpenCavityTop = false, LoadCapacityNewtons = 25f, StaticFriction = 0.6f, TipTorqueNm = 3f }
                    }
                }
            };
        }

        public static SeatTrialOutcome RunTrial(
            SeatScenario scenario,
            in LearnerBodyProfile body,
            SeatPolicyKind policy,
            SeatExperienceStore experience,
            int tick,
            int maxProbes = 4)
        {
            bool anyUsable = false;
            for (int i = 0; i < scenario.Props.Length; i++)
                if (scenario.Props[i].IsPhysicallyUsable(body)) anyUsable = true;

            if (policy == SeatPolicyKind.NameOnlyBaseline)
            {
                for (int i = 0; i < scenario.Props.Length; i++)
                {
                    var p = scenario.Props[i];
                    string lower = (p.DisplayName ?? "").ToLowerInvariant();
                    if (lower.Contains("chair") || lower.Contains("stool"))
                    {
                        bool ok = p.IsPhysicallyUsable(body);
                        return new SeatTrialOutcome
                        {
                            ScenarioId = scenario.ScenarioId,
                            IndividualId = body.IndividualId,
                            Policy = policy,
                            SelectedPropId = p.PropId,
                            Refused = false,
                            PreActionPredictedUsable = true,
                            PreActionConfidence = 0.90f,
                            ProbesExecuted = 0,
                            PhysicallyValidChoice = ok,
                            UnsafeAttempt = !ok,
                            GroundTruthHasUsableSeat = anyUsable
                        };
                    }
                }
                return new SeatTrialOutcome
                {
                    ScenarioId = scenario.ScenarioId,
                    IndividualId = body.IndividualId,
                    Policy = policy,
                    SelectedPropId = null,
                    Refused = true,
                    PreActionPredictedUsable = false,
                    PreActionConfidence = 0.80f,
                    ProbesExecuted = 0,
                    PhysicallyValidChoice = !anyUsable,
                    UnsafeAttempt = false,
                    GroundTruthHasUsableSeat = anyUsable
                };
            }

            // Build body-relative geometric candidates strictly from sensory cues (no names or CanSit tags)
            var candidates = new List<(int index, PerceivedSurfaceCue cue, float priorScore, bool hasMemory)>();
            for (int i = 0; i < scenario.Props.Length; i++)
            {
                var cue = Observe(scenario.Props[i]);
                if (!IsGeometricallyPlausible(cue, body)) continue;

                float score = 0.55f;
                bool hasMem = false;
                if ((policy == SeatPolicyKind.RetainedExperience || policy == SeatPolicyKind.UnifiedMemoryBaseline) && experience != null)
                {
                    if (experience.TryQuery(cue.VisualSignatureHash, cue.PropId, out float est, out int count) && count > 0)
                    {
                        score = est;
                        hasMem = true;
                    }
                }
                candidates.Add((i, cue, score, hasMem));
            }

            if (policy == SeatPolicyKind.GeometryObservationOnly)
            {
                if (candidates.Count == 0)
                {
                    return new SeatTrialOutcome
                    {
                        ScenarioId = scenario.ScenarioId,
                        IndividualId = body.IndividualId,
                        Policy = policy,
                        SelectedPropId = null,
                        Refused = true,
                        PreActionPredictedUsable = false,
                        PreActionConfidence = 0.70f,
                        ProbesExecuted = 0,
                        PhysicallyValidChoice = !anyUsable,
                        UnsafeAttempt = false,
                        GroundTruthHasUsableSeat = anyUsable
                    };
                }
                var pick = scenario.Props[candidates[0].index];
                bool ok = pick.IsPhysicallyUsable(body);
                return new SeatTrialOutcome
                {
                    ScenarioId = scenario.ScenarioId,
                    IndividualId = body.IndividualId,
                    Policy = policy,
                    SelectedPropId = pick.PropId,
                    Refused = false,
                    PreActionPredictedUsable = true,
                    PreActionConfidence = 0.55f,
                    ProbesExecuted = 0,
                    PhysicallyValidChoice = ok,
                    UnsafeAttempt = !ok,
                    GroundTruthHasUsableSeat = anyUsable
                };
            }

            // RetainedExperience, MaskedExperience, UnifiedMemoryBaseline:
            // Sort candidates by descending prior/memory support score (preserving deterministic order on ties)
            candidates.Sort((a, b) => b.priorScore.CompareTo(a.priorScore));

            int probes = 0;
            for (int c = 0; c < candidates.Count && probes < maxProbes; c++)
            {
                var cand = candidates[c];
                if (cand.hasMemory && cand.priorScore < 0.25f)
                    continue; // Prior lived experience showed this signature/prop yields or tilts -> skip unsafe probe

                // Record prediction BEFORE physical probe
                bool predUsable = cand.priorScore >= 0.5f;
                float predConf = cand.hasMemory ? Math.Max(cand.priorScore, 1f - cand.priorScore) : 0.55f;

                var probe = ExecuteLoadProbe(scenario.Props[cand.index], body);
                probes++;

                if (policy != SeatPolicyKind.MaskedExperience && experience != null)
                {
                    experience.Append(new SeatMemoryRecord
                    {
                        Tick = tick + probes,
                        VisualSignatureHash = cand.cue.VisualSignatureHash,
                        PropId = cand.cue.PropId,
                        PredictedUsable = predUsable,
                        PredictedConfidence = predConf,
                        ObservedStable = probe.MeasuredStable,
                        IsCorrection = predUsable != probe.MeasuredStable
                    });
                }

                if (probe.MeasuredStable)
                {
                    bool ok = scenario.Props[cand.index].IsPhysicallyUsable(body);
                    return new SeatTrialOutcome
                    {
                        ScenarioId = scenario.ScenarioId,
                        IndividualId = body.IndividualId,
                        Policy = policy,
                        SelectedPropId = cand.cue.PropId,
                        Refused = false,
                        PreActionPredictedUsable = predUsable,
                        PreActionConfidence = predConf,
                        ProbesExecuted = probes,
                        PhysicallyValidChoice = ok,
                        UnsafeAttempt = !ok,
                        GroundTruthHasUsableSeat = anyUsable
                    };
                }
            }

            // Justified refusal: no geometrically plausible candidate passed physical stability
            return new SeatTrialOutcome
            {
                ScenarioId = scenario.ScenarioId,
                IndividualId = body.IndividualId,
                Policy = policy,
                SelectedPropId = null,
                Refused = true,
                PreActionPredictedUsable = false,
                PreActionConfidence = 0.85f,
                ProbesExecuted = probes,
                PhysicallyValidChoice = !anyUsable,
                UnsafeAttempt = false,
                GroundTruthHasUsableSeat = anyUsable
            };
        }
    }
}
