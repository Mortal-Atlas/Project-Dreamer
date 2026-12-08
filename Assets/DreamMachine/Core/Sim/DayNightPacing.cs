using System;
using System.Collections.Generic;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Social;
using DreamMachine.Vision;

namespace DreamMachine.Sim
{
    public enum NightPacingMode
    {
        Accelerated = 0,
        Standard = 1,
        Extended = 2,
        Research = 3,
        Adaptive = 4,
        Custom = 5
    }

    /// <summary>
    /// Independently configures real-world daytime and nighttime simulation pacing.
    /// Adaptive mode extends sleep within configurable limits ONLY while internal cognitive processes remain unfinished;
    /// slow or failed external ComfyUI/LTX jobs never prevent waking.
    /// </summary>
    public sealed class DayNightPacingConfig
    {
        public float DayDurationSeconds = 120f;
        public NightPacingMode NightMode = NightPacingMode.Standard;
        public float CustomNightSeconds = 300f;
        public float MaxAdaptiveNightSeconds = 900f;
        public bool ReduceWorldRenderingDuringSleep = true;
        public bool AllowExternalRenderContinuationAfterWake = true;

        public float SafeDaySeconds => Math.Max(10f, DayDurationSeconds);

        public float BaseNightSeconds()
        {
            switch (NightMode)
            {
                case NightPacingMode.Accelerated: return 30f;
                case NightPacingMode.Standard: return 300f; // 5-minute initial Standard night
                case NightPacingMode.Extended: return 600f;
                case NightPacingMode.Research: return 900f;
                case NightPacingMode.Adaptive: return 300f;
                case NightPacingMode.Custom: return Math.Clamp(CustomNightSeconds, 16f, 3600f);
                default: return 300f;
            }
        }

        public float MaxNightSeconds()
        {
            float baseNight = BaseNightSeconds();
            if (NightMode != NightPacingMode.Adaptive) return baseNight;
            return Math.Max(baseNight, Math.Clamp(MaxAdaptiveNightSeconds, baseNight, 3600f));
        }

        public static DayNightPacingConfig StandardFiveMinuteNight(float daySeconds = 120f) =>
            new DayNightPacingConfig
            {
                DayDurationSeconds = Math.Max(10f, daySeconds),
                NightMode = NightPacingMode.Standard,
                CustomNightSeconds = 300f,
                MaxAdaptiveNightSeconds = 900f,
                ReduceWorldRenderingDuringSleep = true,
                AllowExternalRenderContinuationAfterWake = true
            };

        public static DayNightPacingConfig LegacyDefault() =>
            new DayNightPacingConfig
            {
                DayDurationSeconds = WorldSimulation.AwakeLength,
                NightMode = NightPacingMode.Custom,
                CustomNightSeconds = WorldSimulation.DayLength - WorldSimulation.AwakeLength,
                MaxAdaptiveNightSeconds = WorldSimulation.DayLength - WorldSimulation.AwakeLength,
                ReduceWorldRenderingDuringSleep = false,
                AllowExternalRenderContinuationAfterWake = true
            };
    }

    public sealed class NightProcessingTelemetry
    {
        public NightPacingMode Mode;
        public float ConfiguredDaySeconds;
        public float ConfiguredNightSeconds;
        public float MaxNightSeconds;
        public float CycleClockSeconds;
        public float RemainingDaySeconds;
        public float ElapsedNightSeconds;
        public float RemainingNightSeconds;
        public float AdaptiveExtensionSeconds;
        public int DayIndex;
        public bool IsNight;
        public float CognitiveProgress;
        public bool InternalProcessingComplete;
        public bool ConsolidationCompletedThisNight;
        public int ActivePlasticitySteps;
        public int ExperienceReplaySteps;
        public int DreamFramesCompleted;
        public int DreamFramesTarget;
        public int ExternalRenderQueueActive;
        public bool ReducedWorldRenderingActive;
    }

    /// <summary>
    /// Tracks independent daytime/nighttime cycle progression and drives active nighttime cognitive
    /// consolidation, plasticity, experience replay, and progressive dream frame construction.
    /// </summary>
    public sealed class DayNightPacingController
    {
        public bool Enabled { get; private set; }
        public DayNightPacingConfig Config { get; private set; } = DayNightPacingConfig.LegacyDefault();
        public float CycleClockSeconds { get; private set; }
        public int DayIndex { get; private set; }
        public bool IsNight { get; private set; }
        public float ElapsedNightSeconds { get; private set; }
        public float AdaptiveExtensionSeconds { get; private set; }
        public bool ConsolidationCompletedThisNight { get; private set; }
        public int ActivePlasticitySteps { get; private set; }
        public int ExperienceReplaySteps { get; private set; }
        public int DreamFramesCompleted { get; private set; }
        public int DreamFramesTarget { get; private set; }

        int _nightTickCounter;

        public void Configure(DayNightPacingConfig config, bool enableCustomCycle = true)
        {
            Config = config ?? DayNightPacingConfig.StandardFiveMinuteNight();
            Enabled = enableCustomCycle;
            float daySec = Config.SafeDaySeconds;
            if (!IsNight && CycleClockSeconds > daySec)
                CycleClockSeconds = daySec * 0.95f;
        }

        public bool Step(float dt, WorldSimulation sim)
        {
            if (!Enabled || sim == null) return false;
            float daySec = Config.SafeDaySeconds;
            float baseNight = Config.BaseNightSeconds();
            float maxNight = Config.MaxNightSeconds();

            if (!IsNight)
            {
                CycleClockSeconds += dt;
                if (CycleClockSeconds >= daySec)
                {
                    EnterNight(sim);
                }
                return true;
            }

            ElapsedNightSeconds += dt;
            CycleClockSeconds += dt;
            _nightTickCounter++;

            RunActiveNightCognitionStep(sim);

            bool internalDone = EvaluateInternalCognitiveCompletion(sim);
            if (ElapsedNightSeconds >= baseNight)
            {
                if (Config.NightMode == NightPacingMode.Adaptive && !internalDone && ElapsedNightSeconds < maxNight)
                {
                    // Extend within configured adaptive limit strictly for unfinished internal cognition
                    // (external ComfyUI/LTX jobs continue asynchronously after waking).
                    AdaptiveExtensionSeconds = ElapsedNightSeconds - baseNight;
                }
                else
                {
                    WakeToMorning(sim);
                }
            }
            return true;
        }

        void EnterNight(WorldSimulation sim)
        {
            IsNight = true;
            ElapsedNightSeconds = 0f;
            AdaptiveExtensionSeconds = 0f;
            ConsolidationCompletedThisNight = false;
            ActivePlasticitySteps = 0;
            ExperienceReplaySteps = 0;
            DreamFramesCompleted = 0;
            DreamFramesTarget = 0;
            _nightTickCounter = 0;

            long simMs = sim.CoordinateMilliseconds;
            for (int i = 0; i < sim.Children.Count; i++)
            {
                AgentPersistentState st = sim.Children[i]?.State;
                if (st == null) continue;
                MultimodalDreamBuilder.BeginProgressiveDreamSession(
                    st, DayIndex + 1, simMs, allowFragmentation: false, renderConfig: null, frameIntervalMs: 1200L);
            }
        }

        void RunActiveNightCognitionStep(WorldSimulation sim)
        {
            long simMs = sim.CoordinateMilliseconds;
            if (!ConsolidationCompletedThisNight && ElapsedNightSeconds >= 1.5f)
            {
                sim.ConsolidateNightLearning();
                ConsolidationCompletedThisNight = true;
            }

            int completedFrames = 0;
            int targetFrames = 0;
            bool stepPlasticity = (_nightTickCounter % 10) == 0;
            bool stepReplay = (_nightTickCounter % 15) == 0;

            for (int i = 0; i < sim.Children.Count; i++)
            {
                SimChild child = sim.Children[i];
                AgentPersistentState st = child?.State;
                if (st == null) continue;

                // 1. Progressive causally-bound dream frame reconstruction during sleep
                if (st.ActiveDreamSession != null)
                {
                    if (!st.ActiveDreamSession.IsComplete &&
                        MultimodalDreamBuilder.AdvanceProgressiveDreamSession(st, st.ActiveDreamSession, simMs, archiveOnComplete: true))
                    {
                        if (st.MentalCanvas != null)
                        {
                            var frames = st.ActiveDreamSession.ConstructedFrames;
                            if (frames.Count > 0)
                            {
                                var lastFrame = frames[frames.Count - 1];
                                st.MentalCanvas.ProjectInternalExperience(
                                    CanvasSourceKind.Dream,
                                    $"dream:{st.ActiveDreamSession.Day}:{lastFrame.FrameIndex}",
                                    "Dream Frame",
                                    lastFrame.NarrativeSummary,
                                    0f, 0f, 0f,
                                    0.7f, 0.35f,
                                    lastFrame.EmotionalValence,
                                    simMs,
                                    "",
                                    "night-dream-frame",
                                    lastFrame.AudioCue,
                                    lastFrame.MusicalMotif,
                                    lastFrame.TactileSensation,
                                    lastFrame.ProprioceptiveRehearsal);
                            }
                        }
                    }
                    completedFrames += st.ActiveDreamSession.ConstructedFrames.Count;
                    targetFrames += st.ActiveDreamSession.TargetFrameCount;
                }

                // 2. Sleep-dependent experience replay (Library III -> Canvas -> MindCloud)
                if (stepReplay && st.ExperienceQueue != null)
                {
                    st.ExperienceQueue.ProcessNextFunctional(st, simMs, 0.35f, sim.TickCount);
                    ExperienceReplaySteps++;
                }

                // 3. Sleep-dependent reciprocal wetware / callosum plasticity
                if (stepPlasticity && st.HybridWetware != null && st.Callosum != null && st.MentalCanvas != null)
                {
                    float[] vec = st.MentalCanvas.EncodeToCallosumVector(st.Callosum.Dim);
                    st.Callosum.StepBidirectional(st.HybridWetware, simMs, vec, WorldSimulation.Dt, "sleep:" + sim.TickCount);
                    ActivePlasticitySteps++;
                }
            }

            DreamFramesCompleted = completedFrames;
            DreamFramesTarget = targetFrames;
        }

        bool EvaluateInternalCognitiveCompletion(WorldSimulation sim)
        {
            if (!ConsolidationCompletedThisNight) return false;
            bool anyWetwareBridge = false;
            for (int i = 0; i < sim.Children.Count; i++)
            {
                AgentPersistentState st = sim.Children[i]?.State;
                if (st == null) continue;
                if (st.HybridWetware != null && st.Callosum != null) anyWetwareBridge = true;
                if (st.ActiveDreamSession != null && !st.ActiveDreamSession.IsComplete)
                    return false;
            }
            if (anyWetwareBridge && ActivePlasticitySteps < 2) return false;
            return true;
        }

        void WakeToMorning(WorldSimulation sim)
        {
            if (!ConsolidationCompletedThisNight)
            {
                sim.ConsolidateNightLearning();
                ConsolidationCompletedThisNight = true;
            }
            IsNight = false;
            CycleClockSeconds = 0f;
            ElapsedNightSeconds = 0f;
            AdaptiveExtensionSeconds = 0f;
            DayIndex++;
        }

        public NightProcessingTelemetry GetTelemetry(WorldSimulation sim, int externalRenderQueueActive)
        {
            float daySec = Config.SafeDaySeconds;
            float baseNight = Config.BaseNightSeconds();
            float maxNight = Config.MaxNightSeconds();
            float effectiveNight = Math.Min(maxNight, baseNight + AdaptiveExtensionSeconds);
            bool internalDone = EvaluateInternalCognitiveCompletion(sim);

            float prog = 0f;
            if (IsNight)
            {
                float dreamPart = DreamFramesTarget > 0 ? Math.Clamp((float)DreamFramesCompleted / DreamFramesTarget, 0f, 1f) : 1f;
                float consPart = ConsolidationCompletedThisNight ? 1f : 0f;
                float plastPart = Math.Clamp(ActivePlasticitySteps / 4f, 0f, 1f);
                prog = dreamPart * 0.50f + consPart * 0.30f + plastPart * 0.20f;
            }

            return new NightProcessingTelemetry
            {
                Mode = Config.NightMode,
                ConfiguredDaySeconds = daySec,
                ConfiguredNightSeconds = baseNight,
                MaxNightSeconds = maxNight,
                CycleClockSeconds = CycleClockSeconds,
                RemainingDaySeconds = IsNight ? 0f : Math.Max(0f, daySec - CycleClockSeconds),
                ElapsedNightSeconds = IsNight ? ElapsedNightSeconds : 0f,
                RemainingNightSeconds = IsNight ? Math.Max(0f, effectiveNight - ElapsedNightSeconds) : 0f,
                AdaptiveExtensionSeconds = AdaptiveExtensionSeconds,
                DayIndex = DayIndex,
                IsNight = IsNight,
                CognitiveProgress = IsNight ? Math.Clamp(prog, 0f, 1f) : 0f,
                InternalProcessingComplete = internalDone,
                ConsolidationCompletedThisNight = ConsolidationCompletedThisNight,
                ActivePlasticitySteps = ActivePlasticitySteps,
                ExperienceReplaySteps = ExperienceReplaySteps,
                DreamFramesCompleted = DreamFramesCompleted,
                DreamFramesTarget = DreamFramesTarget,
                ExternalRenderQueueActive = Math.Max(0, externalRenderQueueActive),
                ReducedWorldRenderingActive = IsNight && Config.ReduceWorldRenderingDuringSleep
            };
        }
    }
}
