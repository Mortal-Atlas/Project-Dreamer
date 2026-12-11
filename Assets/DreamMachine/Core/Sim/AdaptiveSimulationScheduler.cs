using System;

namespace DreamMachine.Sim
{
    public sealed class SchedulerDecision
    {
        public double TargetSpeedMultiplier;
        public double EffectiveSpeedMultiplier;
        public int RequestedTicks;
        public int AllowedTicks;
        public double FrameBudgetMs;
        public double EstimatedTickCostMs;
        public bool BackpressureActive;
        public bool BiologicalTimeUnaltered = true;
        public long AuthoritativeSimTimeMs;
        public long BackpressureEventsCount;
        public double QueuePressure;
    }

    /// <summary>
    /// Adaptive wall-clock simulation scheduler with strict distinction between computational
    /// backpressure throttling and biological/authoritative simulated time (Dt = 0.05s per tick).
    /// When causally necessary computation exceeds FrameBudgetMs, wall-clock acceleration slows
    /// automatically without skipping ticks, coarsening physics, or altering aging rates.
    /// </summary>
    public sealed class AdaptiveSimulationScheduler
    {
        public const double FixedTickSeconds = 0.05;

        public double TargetSpeedMultiplier { get; set; } = 1.0;
        public double EffectiveSpeedMultiplier { get; private set; } = 1.0;
        public double FrameBudgetMs { get; set; } = 16.667;
        public int MaxWorkers { get; set; } = Math.Max(1, Math.Min(4, Environment.ProcessorCount));
        public CognitiveExecutionMode ExecutionMode { get; set; } = CognitiveExecutionMode.SingleThreadedReference;
        public bool AsyncObserverVideoEnabled { get; set; } = true;
        public bool GpuRenderPausedUnderBackpressure { get; set; } = true;
        public double ThermalThrottleFactor { get; set; } = 1.0;
        public double MemoryPressure { get; private set; }
        public double ThermalPressure { get; private set; }
        public long DeferredOptionalWorkCount { get; private set; }
        public string LastGovernorNote { get; private set; } = "Nominal";
        public bool BackpressureActive { get; private set; }
        public long BackpressureEventsCount { get; private set; }
        public double SmoothedWallMsPerTick { get; private set; } = 0.15;
        public bool AllowAsyncGpuRenderNow =>
            AsyncObserverVideoEnabled &&
            (!GpuRenderPausedUnderBackpressure || (!BackpressureActive && ThermalPressure < 0.70 && MemoryPressure < 0.90));

        public void EvaluateResourceGovernor(
            long managedBytes,
            long softManagedLimitBytes,
            float gpuTempCelsius,
            float thermalSoftC = 78f,
            float thermalHardC = 86f)
        {
            long limit = Math.Max(64L * 1024L * 1024L, softManagedLimitBytes);
            MemoryPressure = Math.Clamp((double)Math.Max(0L, managedBytes) / limit, 0.0, 1.0);

            if (gpuTempCelsius > 0f)
            {
                float span = Math.Max(1f, thermalHardC - thermalSoftC);
                ThermalPressure = Math.Clamp((gpuTempCelsius - thermalSoftC) / span, 0.0, 1.0);
            }
            else
            {
                ThermalPressure = 0.0;
            }

            double memThrottle = MemoryPressure > 0.85 ? (MemoryPressure - 0.85) * 3.0 : 0.0;
            double thermThrottle = ThermalPressure * 0.65;
            ThermalThrottleFactor = Math.Clamp(1.0 - Math.Max(memThrottle, thermThrottle), 0.25, 1.0);

            if (!AllowAsyncGpuRenderNow)
                LastGovernorNote = $"Conserving (mem={MemoryPressure:P0}, thermal={ThermalPressure:P0}, backpressure={BackpressureActive})";
            else
                LastGovernorNote = "Nominal";
        }

        public void RecordDeferredOptionalWork(string reason = null)
        {
            DeferredOptionalWorkCount++;
            if (!string.IsNullOrEmpty(reason)) LastGovernorNote = reason;
        }

        double _partialTickCredit;

        public SchedulerDecision ComputeTickBudget(
            double deltaRealSeconds,
            double lastMeasuredWallMsPerTick,
            int activeQueueDepth,
            int queueCapacity,
            long authoritativeSimTimeMs)
        {
            double clampedSpeed = Math.Clamp(TargetSpeedMultiplier, 0.0, 1000.0);
            if (lastMeasuredWallMsPerTick > 0.0 && double.IsFinite(lastMeasuredWallMsPerTick))
                SmoothedWallMsPerTick = SmoothedWallMsPerTick * 0.65 + lastMeasuredWallMsPerTick * 0.35;

            double queuePressure = queueCapacity > 0
                ? Math.Clamp((double)activeQueueDepth / queueCapacity, 0.0, 1.0)
                : 0.0;

            double tickCostMs = Math.Max(0.01, SmoothedWallMsPerTick * (1.0 + queuePressure * 0.5));
            double thermal = Math.Clamp(ThermalThrottleFactor, 0.25, 1.0);
            double budgetMs = Math.Max(1.0, FrameBudgetMs * thermal);

            _partialTickCredit += Math.Max(0.0, deltaRealSeconds) * clampedSpeed / FixedTickSeconds;
            int requested = (int)Math.Floor(_partialTickCredit + 1e-9);
            int maxByBudget = Math.Max(1, (int)Math.Floor(budgetMs / tickCostMs));

            bool backpressure = requested > maxByBudget && clampedSpeed > 0.0;
            int allowed = clampedSpeed <= 0.0 ? 0 : Math.Min(requested, maxByBudget);

            if (allowed > 0) _partialTickCredit = Math.Max(0.0, _partialTickCredit - allowed);
            if (backpressure)
            {
                BackpressureEventsCount++;
                // Discard excess accumulated real-time credit above 1 tick so backpressure holds smoothly without run-on spiral of death.
                _partialTickCredit = Math.Min(_partialTickCredit, 1.0);
            }

            EffectiveSpeedMultiplier = requested > 0 && backpressure
                ? clampedSpeed * ((double)allowed / requested)
                : clampedSpeed;
            BackpressureActive = backpressure;

            return new SchedulerDecision
            {
                TargetSpeedMultiplier = clampedSpeed,
                EffectiveSpeedMultiplier = EffectiveSpeedMultiplier,
                RequestedTicks = requested,
                AllowedTicks = allowed,
                FrameBudgetMs = budgetMs,
                EstimatedTickCostMs = tickCostMs,
                BackpressureActive = backpressure,
                BiologicalTimeUnaltered = true,
                AuthoritativeSimTimeMs = authoritativeSimTimeMs,
                BackpressureEventsCount = BackpressureEventsCount,
                QueuePressure = queuePressure
            };
        }
    }
}
