using System;
using System.Text;
using DreamMachine.Interfaces;
using DreamMachine.Sim;
using DreamMachine.Social;

namespace DreamMachine.Vision
{
    /// <summary>
    /// Text for the in-game research hub. Cognitive content comes only from AgentInterfaceReader.
    /// Outing probe numbers are the director's recorded scores.
    /// </summary>
    public static class ResearchHubReadout
    {
        public static string Page(string page, IndividualMindView mind, ContentImage image, PlayRateReport rate,
            string preset, bool backendReachable, string backendNote, string query, HouseholdOutingDirector outing,
            System.Collections.Generic.IReadOnlyList<DreamRenderJob> jobs = null,
            NightProcessingTelemetry night = null, VisualPerceptionSettings visualSettings = null,
            VisualPerformanceGovernor visualGovernor = null, string observatoryLabel = "",
            DreamRenderQueue renderQueue = null)
        {
            var sb = new StringBuilder(1600);
            sb.Append(mind == null ? "(no individual)" : mind.AgentId);
            sb.Append("  sim ms ").Append(mind == null ? 0 : mind.SimMs).Append('\n');
            switch (page)
            {
                case "Vision": Vision(sb, mind, visualSettings, visualGovernor, observatoryLabel, night); break;
                case "Libraries": Libraries(sb, mind, query); break;
                case "Canvas": Canvas(sb, mind); break;
                case "Bridge": Bridge(sb, mind); break;
                case "Performance": Performance(sb, rate); break;
                case "Atlas":
                case "Experiments":
                case "Practice":
                case "Diagnostics":
                case "Wetware":
                    sb.AppendLine(HouseholdShellText.Workstation(page));
                    break;
                case "Chain": Chain(sb, mind, image, outing); break;
                default: Dream(sb, mind, image, preset, backendReachable, backendNote); break;
            }
            if (page == "Dream" || page == "Vision" || page == "Performance")
                AppendNightTelemetry(sb, night);
            if (page == "Dream" || page == "Performance")
                AppendJobs(sb, mind, jobs, backendReachable, renderQueue);
            if (page == "Performance") sb.AppendLine(EyeRenderBudget.CostNote);
            return sb.ToString();
        }

        static void AppendNightTelemetry(StringBuilder sb, NightProcessingTelemetry night)
        {
            if (night == null) return;
            sb.Append("Day/Night pacing: mode=").Append(night.Mode)
              .Append(" day#").Append(night.DayIndex + 1)
              .Append(night.IsNight ? " [NIGHT/SLEEP]" : " [DAY/AWAKE]")
              .Append(" dayDur=").Append(night.ConfiguredDaySeconds.ToString("0"))
              .Append("s nightDur=").Append(night.ConfiguredNightSeconds.ToString("0"))
              .Append("s");
            if (night.MaxNightSeconds > night.ConfiguredNightSeconds + 0.5f)
                sb.Append(" (max adaptive ").Append(night.MaxNightSeconds.ToString("0")).Append("s)");
            sb.Append('\n');
            if (night.IsNight)
            {
                sb.Append("Sleep elapsed ").Append(night.ElapsedNightSeconds.ToString("0.0"))
                  .Append("s  remaining ").Append(night.RemainingNightSeconds.ToString("0.0"))
                  .Append("s  cognition ").Append((night.CognitiveProgress * 100f).ToString("0"))
                  .Append("%  internalComplete=").Append(night.InternalProcessingComplete)
                  .Append("  reducedWorldRender=").Append(night.ReducedWorldRenderingActive)
                  .Append('\n');
                sb.Append("Night work: consolidation=").Append(night.ConsolidationCompletedThisNight)
                  .Append("  plasticitySteps=").Append(night.ActivePlasticitySteps)
                  .Append("  replaySteps=").Append(night.ExperienceReplaySteps)
                  .Append("  dreamFrames=").Append(night.DreamFramesCompleted).Append('/').Append(night.DreamFramesTarget)
                  .Append('\n');
            }
            else
            {
                sb.Append("Day remaining ").Append(night.RemainingDaySeconds.ToString("0.0"))
                  .Append("s  external render queue active=").Append(night.ExternalRenderQueueActive)
                  .Append(" (continues asynchronously after wake; never blocks waking)\n");
            }
        }

        static void Vision(StringBuilder sb, IndividualMindView mind, VisualPerceptionSettings visualSettings,
            VisualPerformanceGovernor visualGovernor, string observatoryLabel, NightProcessingTelemetry night)
        {
            sb.AppendLine("Visual Perception Observatory — channels are strictly separated by provenance:");
            sb.Append("Active channel: ").Append(string.IsNullOrEmpty(observatoryLabel) ? "LeftEye" : observatoryLabel).Append('\n');
            if (visualSettings != null)
            {
                VisualQualityProfiles.Dimensions(visualSettings.RequestedProfile, out int rw, out int rh);
                sb.Append("Requested profile: ").Append(visualSettings.RequestedProfile).Append(" (").Append(rw).Append('x').Append(rh).Append(')')
                  .Append("  interval=").Append(visualSettings.RequestedSamplingIntervalSeconds.ToString("0.00")).Append("s\n");
            }
            if (visualGovernor != null)
            {
                VisualQualityProfiles.Dimensions(visualGovernor.EffectiveProfile, out int ew, out int eh);
                sb.Append("Effective profile: ").Append(visualGovernor.EffectiveProfile).Append(" (").Append(ew).Append('x').Append(eh).Append(')')
                  .Append("  interval=").Append(visualGovernor.EffectiveSamplingIntervalSeconds.ToString("0.00")).Append("s")
                  .Append("  degraded=").Append(visualGovernor.AdaptiveDegraded)
                  .Append("  sleepConserve=").Append(visualGovernor.SleepReducedRendering)
                  .Append('\n');
                sb.Append("Governor status: ").Append(visualGovernor.DegradationReason)
                  .Append("  camMs=").Append(visualGovernor.LastCameraRenderMs.ToString("0.00"))
                  .Append("  wallMs=").Append(visualGovernor.LastWallFrameMs.ToString("0.0"))
                  .Append('\n');
            }
            if (mind != null)
            {
                sb.Append("Canvas entities=").Append(mind.Entities.Count)
                  .Append("  frames=").Append(mind.SensoryFrames.Count)
                  .Append("  LibraryIII rows=").Append(mind.Memories.Count)
                  .Append('\n');
            }
            sb.AppendLine("Note: Object-ID camera is FilterMode.Point diagnostic only and never enters learner cognition.");
        }

        static void AppendJobs(StringBuilder sb, IndividualMindView mind, System.Collections.Generic.IReadOnlyList<DreamRenderJob> jobs,
            bool backendReachable, DreamRenderQueue renderQueue)
        {
            int cognitiveGenerated = mind?.Dream?.Episodes?.Count ?? 0;
            int consolidated = 0;
            if (mind?.Dream?.Episodes != null)
            {
                for (int i = 0; i < mind.Dream.Episodes.Count; i++)
                    if (!string.Equals(mind.Dream.Episodes[i].RenderStatus, "stale-rejected", StringComparison.OrdinalIgnoreCase))
                        consolidated++;
            }

            int deferred = renderQueue?.DeferredCount ?? 0;
            int queued = renderQueue?.QueuedCount ?? 0;
            int active = renderQueue?.ProcessingCount ?? 0;
            int complete = renderQueue?.CompletedCount ?? 0;
            int failed = renderQueue?.FailedCount ?? 0;
            int duplicatesPrevented = renderQueue?.DuplicateSubmissionsPrevented ?? 0;
            int totalRetries = renderQueue?.TotalRetries ?? 0;

            if (renderQueue == null && jobs != null)
            {
                for (int i = 0; i < jobs.Count; i++)
                {
                    var st = jobs[i].State;
                    if (st == DreamRenderJobState.Deferred || jobs[i].Phase == "deferred") deferred++;
                    else if (st == DreamRenderJobState.Queued || jobs[i].Phase == "queued") queued++;
                    else if (st == DreamRenderJobState.Processing || jobs[i].Phase == "submitted" || jobs[i].Phase == "progress" || jobs[i].Phase == "retry-wait" || jobs[i].Phase == "processing") active++;
                    else if (st == DreamRenderJobState.Completed || jobs[i].Phase == "complete") complete++;
                    else if (st == DreamRenderJobState.Failed || jobs[i].Phase == "failed") failed++;
                    totalRetries += jobs[i].Retries;
                }
            }

            int uniqueJobs = jobs?.Count ?? 0;
            sb.Append("Cognitive dreams: generated=").Append(cognitiveGenerated)
              .Append(" consolidated=").Append(consolidated)
              .Append(" | Render jobs unique=").Append(uniqueJobs)
              .Append(" deferred=").Append(deferred)
              .Append(" queued=").Append(queued)
              .Append(" processing=").Append(active)
              .Append(" complete=").Append(complete)
              .Append(" failed=").Append(failed)
              .Append(" | dupPrevented=").Append(duplicatesPrevented)
              .Append(" retries=").Append(totalRetries)
              .Append(" backend=").Append(backendReachable ? "online" : "offline")
              .Append('\n');

            if (jobs != null && jobs.Count > 0)
            {
                int start = Math.Max(0, jobs.Count - 6);
                if (start > 0)
                    sb.Append("  (").Append(start).Append(" earlier unique jobs omitted for clarity)\n");
                for (int i = start; i < jobs.Count; i++)
                {
                    DreamRenderJob job = jobs[i];
                    sb.Append("  [").Append(job.State).Append("] ").Append(job.EpisodeId)
                      .Append(' ').Append((job.Progress * 100f).ToString("0")).Append("% retries=").Append(job.Retries);
                    if (job.Diagnostic) sb.Append(" diagnostic");
                    if (!string.IsNullOrEmpty(job.Error)) sb.Append(" — ").Append(job.Error);
                    sb.Append('\n');
                }
            }

            string cause = DreamRenderQueue.UnavailableCause(backendReachable, queued + active, complete);
            if (cause.Length > 0) sb.AppendLine(cause);
        }

        public static string FormatTransfer(float experimental, float control)
        {
            if (float.IsNaN(experimental) || float.IsNaN(control))
                return "transfer not measured";
            float delta = experimental - control;
            string verdict = Math.Abs(delta) < 0.02f ? "null transfer" : "delta " + delta.ToString("0.00");
            return "exp " + experimental.ToString("0.00") + " control " + control.ToString("0.00") + " " + verdict;
        }

        static void Chain(StringBuilder sb, IndividualMindView mind, ContentImage image, HouseholdOutingDirector outing)
        {
            sb.AppendLine("Household chain. Empty lines are not run, not success.");
            if (outing == null)
            {
                sb.AppendLine("No outing director.");
                return;
            }
            sb.Append("Condition plasticity=").Append(outing.PlasticityEnabled);
            sb.Append(" dream=").Append(outing.DreamConsolidationEnabled);
            sb.Append(" mentorAssist=").Append(outing.MentorAssist.ToString("0.00")).Append('\n');
            Line(sb, "perceive", outing.TracePerceive);
            Line(sb, "canvas", outing.TraceCanvas);
            Line(sb, "callosum", outing.TraceCallosum);
            Line(sb, "library I", outing.TraceLibraryI);
            Line(sb, "library II", outing.TraceLibraryII);
            Line(sb, "remember", outing.TraceLibraryIII);
            Line(sb, "act/control", outing.TraceControl);
            Line(sb, "sleep/reconstruct", outing.TraceDream);
            Line(sb, "wake/apply", outing.TraceWake);
            sb.Append("plasticity exp ").Append(outing.ExperimentalPlasticity);
            sb.Append(" control ").Append(outing.ControlPlasticity);
            sb.Append(" decoderDelta exp ").Append(outing.ExperimentalDecoderDelta.ToString("0.000"));
            sb.Append(" control ").Append(outing.ControlDecoderDelta.ToString("0.000")).Append('\n');
            sb.Append("unfamiliar probe: ").Append(FormatTransfer(outing.ExperimentalProbeScore, outing.ControlProbeScore)).Append('\n');
            sb.Append("feature map: ");
            if (image != null && image.HasVisualFeatures) sb.AppendLine(image.Note);
            else sb.AppendLine(image == null ? "missing visual-features" : image.Note);
            if (mind != null && mind.Dream != null)
            {
                sb.Append("dream frames ").Append(mind.Dream.FrameCount);
                sb.Append(" archive ").Append(mind.Dream.RenderStatus);
                sb.Append(" episodes ").Append(mind.Dream.Episodes.Count).Append('\n');
                if (mind.Dream.Missing.Count > 0)
                    sb.Append("dream missing: ").Append(string.Join(", ", mind.Dream.Missing)).Append('\n');
            }
            sb.AppendLine("A relevance score is not a successful action. A null transfer is not a hidden gain.");
        }

        static void Line(StringBuilder sb, string name, string value)
        {
            sb.Append(name).Append(": ");
            sb.AppendLine(string.IsNullOrEmpty(value) ? "(not recorded)" : value);
        }

        static void Dream(StringBuilder sb, IndividualMindView mind, ContentImage image, string preset, bool backendReachable, string backendNote)
        {
            sb.AppendLine("Claims");
            sb.AppendLine("1. Internal reconstruction is the dream frames and VisualFeatures below.");
            sb.Append("2. Researcher visualization: ");
            if (image != null && image.HasVisualFeatures) sb.AppendLine(image.Note);
            else sb.AppendLine("unavailable. " + (image == null ? "visual-features missing." : image.Note));
            sb.AppendLine("3. Learning aid is the chain page probe, not this picture.");
            if (mind == null || mind.Dream == null) return;
            sb.Append("Archive render status: ").Append(mind.Dream.RenderStatus).Append('\n');
            if (mind.Dream.Missing.Count > 0)
                sb.Append("Dream missing: ").Append(string.Join(", ", mind.Dream.Missing)).Append('\n');
            sb.Append("Active ").Append(mind.Dream.Active).Append(" complete ").Append(mind.Dream.Complete);
            sb.Append(" frames ").Append(mind.Dream.FrameCount).Append('/').Append(mind.Dream.TargetFrames).Append('\n');
            for (int i = 0; i < mind.Dream.Frames.Count; i++)
            {
                DreamFrameView frame = mind.Dream.Frames[i];
                sb.Append("Frame ").Append(frame.Index).Append(" visual ").Append(frame.VisualFeatures.Length);
                sb.Append(" spectrum ").Append(frame.AuditorySpectrum.Length);
                sb.Append(" joints ").Append(frame.JointAngles.Length).Append('\n');
                sb.Append(frame.Summary).Append('\n');
                if (frame.Missing.Count > 0)
                    sb.Append("missing: ").Append(string.Join(", ", frame.Missing)).Append('\n');
                if (frame.SourceMemoryIds.Count > 0)
                    sb.Append("sources: ").Append(string.Join(", ", frame.SourceMemoryIds)).Append('\n');
            }
            for (int i = 0; i < mind.Dream.Episodes.Count; i++)
            {
                DreamEpisodeContentView ep = mind.Dream.Episodes[i];
                sb.Append("Episode ").Append(ep.EpisodeId.Length == 0 ? "(missing id)" : ep.EpisodeId);
                sb.Append(" archive=").Append(ep.RenderStatus);
                sb.Append(" video=").Append(VideoStatus(ep)).Append('\n');
                if (ep.ProceduralRgbaBase64 != null && ep.ProceduralRgbaBase64.Length > 0)
                    sb.AppendLine("  procedural RGBA is stored and is not shown as the dream picture.");
                if (ep.Missing.Count > 0)
                    sb.Append("  missing: ").Append(string.Join(", ", ep.Missing)).Append('\n');
                for (int m = 0; m < ep.Media.Count; m++)
                    sb.Append("  media ").Append(ep.Media[m].MediaKind).Append(' ').Append(ep.Media[m].RelativePath).Append('\n');
            }
            sb.Append("ComfyUI/LTX: ").Append(backendReachable ? "reachable" : "unavailable");
            if (!string.IsNullOrEmpty(backendNote)) sb.Append(" — ").Append(backendNote);
            sb.Append('\n');
            sb.AppendLine(DreamRenderPresets.ExternalJobNote(preset, DreamContentImage.AllowsExternalConditioning(image)));
        }

        static string VideoStatus(DreamEpisodeContentView episode)
        {
            if (episode.RenderStatus == "failed") return "failed";
            if (episode.RenderStatus == "pending") return "pending";
            for (int i = 0; i < episode.Media.Count; i++)
            {
                if (Playable(episode.Media[i].MediaKind, episode.Media[i].RelativePath) && episode.RenderStatus == "complete")
                    return "complete";
            }
            return "unavailable";
        }

        static bool Playable(string kind, string path)
        {
            string k = (kind ?? "").ToLowerInvariant();
            string p = (path ?? "").ToLowerInvariant();
            if (k.Contains("procedural")) return false;
            if (k.Contains("video") || k.Contains("apng") || k.Contains("mp4")) return true;
            return p.EndsWith(".mp4") || p.EndsWith(".webm") || p.EndsWith(".apng");
        }

        static void Libraries(StringBuilder sb, IndividualMindView mind, string query)
        {
            if (mind == null) return;
            string q = query ?? "";
            sb.AppendLine("Library I attribution, Library II possibilities and evaluations, Library III provenance.");
            sb.AppendLine("A relevance score is not an outcome.");
            int shown = 0;
            for (int i = 0; i < mind.Memories.Count; i++)
            {
                MemoryProvenanceView row = mind.Memories[i];
                if (!Hits(q, row.Library, row.Id, row.Statement, row.Attribution, row.Origin)) continue;
                sb.Append(row.Library).Append("  ").Append(row.Id).Append("  ").Append(row.Origin);
                sb.Append("  ").Append(row.Attribution).Append('\n').Append(row.Statement).Append('\n');
                if (++shown >= 40) break;
            }
            if (shown == 0) sb.AppendLine("(no library rows match)");
            int possibilities = 0;
            for (int i = 0; i < mind.Possibilities.Count; i++)
            {
                PossibilityEvaluationView row = mind.Possibilities[i];
                if (!Hits(q, row.Statement, row.RejectionReason)) continue;
                sb.Append("II seq ").Append(row.Sequence).Append(row.Selected ? " selected" : " alternative");
                sb.Append(" relevance ").Append(row.RelevanceScore.ToString("0.00"));
                if (row.Rejected) sb.Append(" rejected ").Append(row.RejectionReason);
                sb.Append('\n').Append(row.Statement).Append('\n');
                if (++possibilities >= 20) break;
            }
            if (mind.Possibilities.Count == 0) sb.AppendLine("Library II evaluations: none stored.");
        }

        static void Canvas(StringBuilder sb, IndividualMindView mind)
        {
            if (mind == null) return;
            sb.Append("Entities ").Append(mind.Entities.Count).Append("  relations ").Append(mind.SpatialRelations.Count);
            sb.Append("  sensory frames ").Append(mind.SensoryFrames.Count).Append('\n');
            for (int i = 0; i < mind.Entities.Count && i < 12; i++)
            {
                EntityIdentityView e = mind.Entities[i];
                sb.Append(e.EntityId).Append(" (").Append(e.X.ToString("0.00")).Append(',').Append(e.Y.ToString("0.00")).Append(',').Append(e.Z.ToString("0.00")).Append(") source ");
                sb.Append(e.SourceRecordId.Length == 0 ? "missing" : e.SourceRecordId);
                sb.Append(" visual ").Append(e.VisualFeatures.Length).Append(" spectrum ").Append(e.AuditorySpectrum.Length);
                sb.Append(" tactile ").Append(e.TactileForces.Length).Append(" joints ").Append(e.JointAngles.Length).Append('\n');
                if (e.Missing.Count > 0) sb.Append("  missing: ").Append(string.Join(", ", e.Missing)).Append('\n');
            }
            for (int i = 0; i < mind.SpatialRelations.Count && i < 8; i++)
            {
                SpatialRelationView r = mind.SpatialRelations[i];
                sb.Append(r.SubjectId).Append(' ').Append(r.Predicate).Append(' ').Append(r.ObjectId);
                sb.Append("  ").Append(r.DistanceMeters.ToString("0.00")).Append(" m\n");
            }
        }

        static void Bridge(StringBuilder sb, IndividualMindView mind)
        {
            if (mind == null) return;
            CallosumActivityView c = mind.Callosum;
            sb.Append("Present ").Append(c.Present).Append(" packets ").Append(c.PacketsCompleted).Append('/').Append(c.PacketsSent);
            sb.Append(" in flight ").Append(c.InFlight).Append('\n');
            sb.Append("completeness silicon ").Append(c.SiliconCompleteness.ToString("0.00"));
            sb.Append(" wetware ").Append(c.WetwareCompleteness.ToString("0.00"));
            sb.Append(" mse ").Append(c.ReconstructionMse.ToString("0.000")).Append('\n');
            sb.Append("spikes ").Append(c.WetwareSpikes).Append(" plasticity updates ").Append(c.PlasticityUpdates).Append('\n');
            sb.Append("silicon->wetware ").Append(c.SiliconToWetware.Length);
            sb.Append(" wetware->silicon ").Append(c.WetwareToSilicon.Length).Append('\n');
            if (c.Missing.Count > 0) sb.Append("Missing: ").Append(string.Join(", ", c.Missing)).Append('\n');
            sb.AppendLine("Neural timestamps are not advanced by this page.");
        }

        static void Performance(StringBuilder sb, PlayRateReport rate)
        {
            if (rate == null)
            {
                sb.AppendLine("No play-rate sample yet.");
                return;
            }
            sb.Append("Requested ").Append(rate.RequestedScale.ToString("0.##")).Append("x  achieved ").Append(rate.AchievedScale.ToString("0.00")).Append("x\n");
            sb.Append("World ").Append(rate.WorldTicksPerSecond.ToString("0.0")).Append(" ticks/s  physics ").Append(rate.PhysicsStepsPerSecond.ToString("0"));
            sb.Append(" steps/s  fps ").Append(rate.Fps.ToString("0")).Append('\n');
            sb.Append("Neural packets/s ").Append(rate.NeuralPacketsPerSecond.ToString("0.0"));
            sb.Append("  queue ").Append(rate.QueueDepth).Append("  dream renders pending ").Append(rate.PendingDreamRenders).Append('\n');
            sb.Append("Managed bytes ").Append(rate.ManagedBytes).Append('\n');
            if (!string.IsNullOrEmpty(rate.HardwareNote)) sb.Append(rate.HardwareNote).Append('\n');
            sb.Append(rate.ThrottleReason).Append('\n');
            sb.AppendLine("Numbers are the 0.5s window. They are not raised to match the request.");
        }

        static bool Hits(string query, params string[] parts)
        {
            if (string.IsNullOrEmpty(query)) return true;
            for (int i = 0; i < parts.Length; i++)
                if (parts[i] != null && parts[i].IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }
    }
}
