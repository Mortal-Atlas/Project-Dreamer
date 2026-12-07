using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace DreamMachine.Sim
{
    public enum CognitiveExecutionMode
    {
        SingleThreadedReference = 0,
        BoundedParallel = 1
    }

    public sealed class CognitiveSubsystemTimings
    {
        public double SensoryMs;
        public double RetrievalMs;
        public double CanvasMs;
        public double WetwareCallosumMs;
        public double ConsolidationMs;
    }

    public sealed class CognitiveExecutionTelemetry
    {
        public CognitiveExecutionMode Mode;
        public int RequestedWorkers;
        public int EffectiveWorkers;
        public int QueueDepth;
        public double QueuePressure;
        public int ItemsProcessed;
        public double WallMs;
        public double CpuWorkMs;
        public double EstimatedCpuUtilization;
        public double ThroughputPerSec;
        public long ManagedMemoryDeltaBytes;
        public CognitiveSubsystemTimings Subsystems = new CognitiveSubsystemTimings();
        public string[] CommitOrder = Array.Empty<string>();
    }

    /// <summary>
    /// Bounded worker pool executor for independent per-individual cognitive/wetware/callosum steps.
    /// Guarantees bit-for-bit identical results vs SingleThreadedReference by sorting work items by AgentId,
    /// storing task outputs in isolated pre-allocated slots, and committing sequentially in deterministic order.
    /// </summary>
    public sealed class ParallelCognitiveExecutor
    {
        public CognitiveExecutionMode Mode { get; set; } = CognitiveExecutionMode.SingleThreadedReference;
        public int MaxWorkers { get; set; } = Math.Max(1, Math.Min(4, Environment.ProcessorCount));
        public CognitiveExecutionTelemetry LastTelemetry { get; private set; } = new CognitiveExecutionTelemetry();

        public static int ClampWorkers(int requested)
        {
            int maxAllowed = Math.Max(1, Environment.ProcessorCount);
            if (requested <= 0) return 1;
            return Math.Min(requested, maxAllowed);
        }

        public CognitiveExecutionTelemetry ExecuteBatch<TItem, TOutcome>(
            IReadOnlyList<TItem> items,
            Func<TItem, string> idSelector,
            Func<TItem, TOutcome> computeTask,
            Action<TItem, TOutcome> commitResult)
        {
            return ExecuteBatch(items, idSelector, computeTask, commitResult, Mode, MaxWorkers);
        }

        public CognitiveExecutionTelemetry ExecuteBatch<TItem, TOutcome>(
            IReadOnlyList<TItem> items,
            Func<TItem, string> idSelector,
            Func<TItem, TOutcome> computeTask,
            Action<TItem, TOutcome> commitResult,
            CognitiveExecutionMode mode,
            int requestedWorkers)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (idSelector == null) throw new ArgumentNullException(nameof(idSelector));
            if (computeTask == null) throw new ArgumentNullException(nameof(computeTask));
            if (commitResult == null) throw new ArgumentNullException(nameof(commitResult));

            int count = items.Count;
            if (count == 0)
            {
                LastTelemetry = new CognitiveExecutionTelemetry
                {
                    Mode = mode,
                    RequestedWorkers = requestedWorkers,
                    EffectiveWorkers = mode == CognitiveExecutionMode.SingleThreadedReference ? 1 : ClampWorkers(requestedWorkers),
                    QueueDepth = 0,
                    ItemsProcessed = 0
                };
                return LastTelemetry;
            }

            // Build deterministic ordinal-sorted index array by AgentId.
            int[] sortedIndices = new int[count];
            string[] ids = new string[count];
            for (int i = 0; i < count; i++)
            {
                sortedIndices[i] = i;
                ids[i] = idSelector(items[i]) ?? "";
            }
            Array.Sort(sortedIndices, (a, b) => string.CompareOrdinal(ids[a], ids[b]));

            string[] orderedIds = new string[count];
            TOutcome[] results = new TOutcome[count];
            for (int s = 0; s < count; s++)
                orderedIds[s] = ids[sortedIndices[s]];

            int workers = mode == CognitiveExecutionMode.SingleThreadedReference
                ? 1
                : ClampWorkers(requestedWorkers);

            long memBefore = GC.GetTotalMemory(false);
            var wallSw = Stopwatch.StartNew();
            long cpuTicksAccum = 0L;

            if (mode == CognitiveExecutionMode.SingleThreadedReference || workers <= 1 || count == 1)
            {
                for (int s = 0; s < count; s++)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    results[s] = computeTask(items[sortedIndices[s]]);
                    cpuTicksAccum += Stopwatch.GetTimestamp() - t0;
                }
            }
            else
            {
                var options = new ParallelOptions { MaxDegreeOfParallelism = workers };
                Parallel.For(0, count, options, s =>
                {
                    long t0 = Stopwatch.GetTimestamp();
                    TOutcome res = computeTask(items[sortedIndices[s]]);
                    results[s] = res;
                    long dt = Stopwatch.GetTimestamp() - t0;
                    Interlocked.Add(ref cpuTicksAccum, dt);
                });
            }

            // Deterministic commit phase strictly in sorted AgentId order at authoritative simulation time.
            for (int s = 0; s < count; s++)
                commitResult(items[sortedIndices[s]], results[s]);

            wallSw.Stop();
            long memAfter = GC.GetTotalMemory(false);
            double wallMs = wallSw.Elapsed.TotalMilliseconds;
            double cpuMs = (double)cpuTicksAccum * 1000.0 / Stopwatch.Frequency;
            double throughput = wallMs > 1e-6 ? count / (wallMs / 1000.0) : count * 1000000.0;
            double estCpuUtil = wallMs > 1e-6 ? Math.Min(1.0, cpuMs / (wallMs * Math.Max(1, workers))) : 0.0;
            double queuePressure = Math.Min(1.0, count / Math.Max(1.0, (double)workers * 2.0));

            LastTelemetry = new CognitiveExecutionTelemetry
            {
                Mode = mode,
                RequestedWorkers = requestedWorkers,
                EffectiveWorkers = workers,
                QueueDepth = count,
                QueuePressure = queuePressure,
                ItemsProcessed = count,
                WallMs = wallMs,
                CpuWorkMs = cpuMs,
                EstimatedCpuUtilization = estCpuUtil,
                ThroughputPerSec = throughput,
                ManagedMemoryDeltaBytes = Math.Max(0L, memAfter - memBefore),
                CommitOrder = orderedIds
            };
            return LastTelemetry;
        }
    }
}
