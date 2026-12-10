using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using DreamMachine.Social;
using DreamMachine.Util;

namespace DreamMachine.Sim
{
    public enum SupervisorHealthState
    {
        ResponsiveProgressing = 0,
        ResponsiveStalled = 1,
        PausedIntentionally = 2,
        Unresponsive = 3,
        TimedOut = 4,
        MonitoringDisconnected = 5,
        Completed = 6,
        Failed = 7
    }

    public sealed class SupervisorStageSpec
    {
        public string Id = "";
        public string Name = "";
        public string EntryCondition = "";
        public string ExpectedBehavior = "";
        public string CompletionCondition = "";
        public double TimeoutSeconds = 60.0;
    }

    public sealed class SupervisorStageResult
    {
        public string StageId = "";
        public string Name = "";
        public string EntryCondition = "";
        public string ExpectedBehavior = "";
        public string CompletionCondition = "";
        public string ActualState = "";
        public string Status = "Pending";
        public bool Passed;
        public bool TimedOut;
        public double TimeoutSeconds;
        public double DurationSec;
        public int StartTick;
        public int EndTick;
        public int TicksAdvanced;
        public double StartSimSeconds;
        public double EndSimSeconds;
        public string EnteredUtc = "";
        public string FinishedUtc = "";
        public string FailureReason = "";
        public string RecoveryInstructions = "";
        public string Details = "";
    }

    public sealed class SupervisorHeartbeat
    {
        public string RunId = "";
        public string TimestampUtc = "";
        public double ElapsedWallSec;
        public string StageId = "";
        public double StageElapsedSec;
        public double StageTimeoutSec;
        public int SimTick;
        public int SimDay;
        public double SimSeconds;
        public int FrameCount;
        public bool Paused;
        public SupervisorHealthState HealthState = SupervisorHealthState.ResponsiveProgressing;
        public string LastTransition = "";
        public string LastObservedCondition = "";
        public string ExpectedCompletionCondition = "";
        public int SpeechQueueDepth;
        public int DreamQueueDepth;
        public int CognitiveBacklog;
        public int LastCheckpointGen;
        public string RecoveryInstructions = "";
    }

    public sealed class SupervisorRunManifest
    {
        public string RunId = "";
        public string EvidenceDir = "";
        public string StartedUtc = "";
        public readonly List<string> Scenarios = new List<string>();
        public double SoakSeconds;
        public double AccelSeconds;
        public double MaxGpuTempC = 85.0;
        public double MinFreeRamMb = 250.0;
        public double HeartbeatIntervalSec = 2.0;
        public double TelemetryIntervalSec = 15.0;
        public double StallTickTimeoutSec = 30.0;
    }

    public sealed class SupervisorTelemetryRow
    {
        public string TimestampUtc = "";
        public double ElapsedWallSec;
        public string StageId = "";
        public int SimTick;
        public int SimDay;
        public double SimSeconds;
        public float AchievedScale;
        public float RequestedScale;
        public float Fps;
        public int SpeechQueueDepth;
        public int DreamQueueDepth;
        public int DreamDeferredCount;
        public int CognitiveBacklog;
        public float HeapMb;
        public int CheckpointGen;
        public bool Paused;
        public string ActorPositionsSummary = "";
    }

    /// <summary>
    /// Classifies runtime and monitoring liveness into unambiguous diagnostic states
    /// without auto-restarting failed simulations.
    /// </summary>
    public static class SupervisorWatchdogClassifier
    {
        public static SupervisorHealthState Classify(
            bool processAlive,
            bool completed,
            bool failed,
            bool timedOut,
            bool paused,
            double heartbeatAgeSec,
            double tickStallAgeSec,
            double frameStallAgeSec,
            double maxHeartbeatStaleSec = 15.0,
            double maxTickStallSec = 30.0)
        {
            if (completed) return SupervisorHealthState.Completed;
            if (timedOut) return SupervisorHealthState.TimedOut;
            if (failed) return SupervisorHealthState.Failed;
            if (!processAlive) return SupervisorHealthState.Unresponsive;

            if (heartbeatAgeSec > maxHeartbeatStaleSec)
            {
                return frameStallAgeSec > maxHeartbeatStaleSec
                    ? SupervisorHealthState.Unresponsive
                    : SupervisorHealthState.MonitoringDisconnected;
            }

            if (paused) return SupervisorHealthState.PausedIntentionally;
            if (tickStallAgeSec > maxTickStallSec) return SupervisorHealthState.ResponsiveStalled;
            return SupervisorHealthState.ResponsiveProgressing;
        }
    }

    /// <summary>
    /// Process-independent evidence persistence for long-running autonomous Play Mode
    /// acceptance and sustained soak runs. Uses atomic backup-preserving writes for JSON
    /// state snapshots and append-only CSV/JSONL streams for time-series evidence.
    /// </summary>
    public sealed class SupervisorEvidenceStore
    {
        public string EvidenceDir { get; }

        public string ManifestPath => Path.Combine(EvidenceDir, "run_manifest.json");
        public string HeartbeatPath => Path.Combine(EvidenceDir, "heartbeat.json");
        public string StageResultsPath => Path.Combine(EvidenceDir, "stage_results.json");
        public string TelemetryCsvPath => Path.Combine(EvidenceDir, "runtime_telemetry.csv");
        public string EventsJsonlPath => Path.Combine(EvidenceDir, "runtime_events.jsonl");
        public string FailureReportPath => Path.Combine(EvidenceDir, "failure_report.json");
        public string FinalSummaryPath => Path.Combine(EvidenceDir, "final_summary.json");
        public string ThermalAbortFlagPath => Path.Combine(EvidenceDir, "thermal_abort.flag");

        public SupervisorEvidenceStore(string evidenceDir)
        {
            if (string.IsNullOrWhiteSpace(evidenceDir))
                throw new ArgumentException("Evidence directory is required.", nameof(evidenceDir));
            EvidenceDir = evidenceDir;
            Directory.CreateDirectory(EvidenceDir);
        }

        public void WriteRunManifest(SupervisorRunManifest manifest)
        {
            var scenarios = new List<object>();
            for (int i = 0; i < manifest.Scenarios.Count; i++) scenarios.Add(manifest.Scenarios[i]);
            var d = new Dictionary<string, object>
            {
                { "runId", manifest.RunId },
                { "evidenceDir", manifest.EvidenceDir },
                { "startedUtc", manifest.StartedUtc },
                { "scenarios", scenarios },
                { "soakSeconds", manifest.SoakSeconds },
                { "accelSeconds", manifest.AccelSeconds },
                { "maxGpuTempC", manifest.MaxGpuTempC },
                { "minFreeRamMb", manifest.MinFreeRamMb },
                { "heartbeatIntervalSec", manifest.HeartbeatIntervalSec },
                { "telemetryIntervalSec", manifest.TelemetryIntervalSec },
                { "stallTickTimeoutSec", manifest.StallTickTimeoutSec }
            };
            WorldCheckpointCodec.AtomicWriteWithBackup(ManifestPath, MiniJson.Stringify(d));
        }

        public void WriteHeartbeat(SupervisorHeartbeat hb)
        {
            var d = new Dictionary<string, object>
            {
                { "runId", hb.RunId },
                { "timestampUtc", hb.TimestampUtc },
                { "elapsedWallSec", Math.Round(hb.ElapsedWallSec, 2) },
                { "stageId", hb.StageId },
                { "stageElapsedSec", Math.Round(hb.StageElapsedSec, 2) },
                { "stageTimeoutSec", Math.Round(hb.StageTimeoutSec, 2) },
                { "simTick", hb.SimTick },
                { "simDay", hb.SimDay },
                { "simSeconds", Math.Round(hb.SimSeconds, 2) },
                { "frameCount", hb.FrameCount },
                { "paused", hb.Paused },
                { "healthState", hb.HealthState.ToString() },
                { "lastTransition", hb.LastTransition },
                { "lastObservedCondition", hb.LastObservedCondition },
                { "expectedCompletionCondition", hb.ExpectedCompletionCondition },
                { "speechQueueDepth", hb.SpeechQueueDepth },
                { "dreamQueueDepth", hb.DreamQueueDepth },
                { "cognitiveBacklog", hb.CognitiveBacklog },
                { "lastCheckpointGen", hb.LastCheckpointGen },
                { "recoveryInstructions", hb.RecoveryInstructions }
            };
            WorldCheckpointCodec.AtomicWriteWithBackup(HeartbeatPath, MiniJson.Stringify(d));
        }

        public void WriteStageResults(string runId, IReadOnlyList<SupervisorStageResult> results)
        {
            var arr = new List<object>(results.Count);
            int passed = 0, failed = 0, timedOut = 0;
            for (int i = 0; i < results.Count; i++)
            {
                var r = results[i];
                if (r.Passed) passed++;
                else if (r.TimedOut) timedOut++;
                else if (r.Status == "Failed") failed++;
                arr.Add(StageResultToDict(r));
            }
            var root = new Dictionary<string, object>
            {
                { "runId", runId },
                { "updatedUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
                { "totalStages", results.Count },
                { "passedCount", passed },
                { "failedCount", failed },
                { "timedOutCount", timedOut },
                { "stages", arr }
            };
            WorldCheckpointCodec.AtomicWriteWithBackup(StageResultsPath, MiniJson.Stringify(root));
        }

        public void AppendTelemetryRow(SupervisorTelemetryRow row)
        {
            const string header = "timestamp_utc,elapsed_wall_sec,stage_id,sim_tick,sim_day,sim_seconds,achieved_scale,requested_scale,fps,speech_queue_depth,dream_queue_depth,dream_deferred_count,cognitive_backlog,heap_mb,checkpoint_gen,paused,actor_positions\n";
            if (!File.Exists(TelemetryCsvPath))
                File.WriteAllText(TelemetryCsvPath, header, Encoding.UTF8);

            string safePos = (row.ActorPositionsSummary ?? "").Replace("\"", "\"\"");
            string safeStage = (row.StageId ?? "").Replace("\"", "\"\"");
            string line = string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1:F2},\"{2}\",{3},{4},{5:F2},{6:F3},{7:F3},{8:F1},{9},{10},{11},{12},{13:F2},{14},{15},\"{16}\"\n",
                row.TimestampUtc,
                row.ElapsedWallSec,
                safeStage,
                row.SimTick,
                row.SimDay,
                row.SimSeconds,
                row.AchievedScale,
                row.RequestedScale,
                row.Fps,
                row.SpeechQueueDepth,
                row.DreamQueueDepth,
                row.DreamDeferredCount,
                row.CognitiveBacklog,
                row.HeapMb,
                row.CheckpointGen,
                row.Paused ? "true" : "false",
                safePos);
            File.AppendAllText(TelemetryCsvPath, line, Encoding.UTF8);
        }

        public void AppendEvent(string runId, string eventType, string stageId, string message, string detail = "")
        {
            var d = new Dictionary<string, object>
            {
                { "runId", runId },
                { "timestampUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
                { "eventType", eventType },
                { "stageId", stageId },
                { "message", message ?? "" },
                { "detail", detail ?? "" }
            };
            File.AppendAllText(EventsJsonlPath, MiniJson.Stringify(d) + "\n", Encoding.UTF8);
        }

        public void WriteFailureReport(
            string runId,
            string stageId,
            string reason,
            string recoveryInstructions,
            SupervisorHeartbeat lastHeartbeat)
        {
            var d = new Dictionary<string, object>
            {
                { "runId", runId },
                { "timestampUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
                { "failedStageId", stageId ?? "" },
                { "reason", reason ?? "" },
                { "recoveryInstructions", recoveryInstructions ?? "" },
                { "simTickAtFailure", lastHeartbeat != null ? lastHeartbeat.SimTick : -1 },
                { "simDayAtFailure", lastHeartbeat != null ? lastHeartbeat.SimDay : -1 },
                { "lastObservedCondition", lastHeartbeat != null ? lastHeartbeat.LastObservedCondition : "" }
            };
            WorldCheckpointCodec.AtomicWriteWithBackup(FailureReportPath, MiniJson.Stringify(d));
        }

        public void WriteFinalSummary(
            string runId,
            bool allPassed,
            SupervisorHealthState finalState,
            double totalWallSec,
            double totalSimSec,
            int startTick,
            int endTick,
            IReadOnlyList<SupervisorStageResult> results,
            string notes)
        {
            var arr = new List<object>(results.Count);
            int passed = 0, failed = 0, timedOut = 0;
            for (int i = 0; i < results.Count; i++)
            {
                var r = results[i];
                if (r.Passed) passed++;
                else if (r.TimedOut) timedOut++;
                else if (r.Status == "Failed") failed++;
                arr.Add(StageResultToDict(r));
            }
            var d = new Dictionary<string, object>
            {
                { "runId", runId },
                { "finishedUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
                { "allPassed", allPassed },
                { "finalHealthState", finalState.ToString() },
                { "totalWallSec", Math.Round(totalWallSec, 2) },
                { "totalSimSec", Math.Round(totalSimSec, 2) },
                { "startTick", startTick },
                { "endTick", endTick },
                { "ticksAdvanced", Math.Max(0, endTick - startTick) },
                { "passedCount", passed },
                { "failedCount", failed },
                { "timedOutCount", timedOut },
                { "notes", notes ?? "" },
                { "stages", arr }
            };
            WorldCheckpointCodec.AtomicWriteWithBackup(FinalSummaryPath, MiniJson.Stringify(d));
        }

        public bool HasThermalOrResourceAbort(out string reason)
        {
            reason = "";
            if (!File.Exists(ThermalAbortFlagPath)) return false;
            try
            {
                reason = File.ReadAllText(ThermalAbortFlagPath, Encoding.UTF8).Trim();
                if (string.IsNullOrEmpty(reason)) reason = "External watchdog thermal/resource abort flag present.";
            }
            catch
            {
                reason = "External watchdog thermal/resource abort flag present.";
            }
            return true;
        }

        private static Dictionary<string, object> StageResultToDict(SupervisorStageResult r)
        {
            return new Dictionary<string, object>
            {
                { "stageId", r.StageId },
                { "name", r.Name },
                { "entryCondition", r.EntryCondition },
                { "expectedBehavior", r.ExpectedBehavior },
                { "completionCondition", r.CompletionCondition },
                { "actualState", r.ActualState },
                { "status", r.Status },
                { "passed", r.Passed },
                { "timedOut", r.TimedOut },
                { "timeoutSeconds", r.TimeoutSeconds },
                { "durationSec", Math.Round(r.DurationSec, 2) },
                { "startTick", r.StartTick },
                { "endTick", r.EndTick },
                { "ticksAdvanced", r.TicksAdvanced },
                { "startSimSeconds", Math.Round(r.StartSimSeconds, 2) },
                { "endSimSeconds", Math.Round(r.EndSimSeconds, 2) },
                { "enteredUtc", r.EnteredUtc },
                { "finishedUtc", r.FinishedUtc },
                { "failureReason", r.FailureReason },
                { "recoveryInstructions", r.RecoveryInstructions },
                { "details", r.Details }
            };
        }
    }
}
