using System;
using System.Collections.Generic;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Vision;

namespace DreamMachine.Interfaces
{
    public sealed class SensoryFrameView
    {
        public int Index;
        public long TimestampMs;
        public string Source = "";
        public string Summary = "";
        public string Audio = "";
        public string Touch = "";
        public string Proprioception = "";
        public float Valence;
        public readonly List<string> Missing = new List<string>();
    }

    public sealed class ExperienceItemView
    {
        public long TimestampMs;
        public string Kind = "";
        public string Summary = "";
        public string Provenance = "";
        public float Progress;
    }

    public sealed class CallosumActivityView
    {
        public bool Present;
        public int PacketsSent;
        public int PacketsCompleted;
        public int InFlight;
        public float SiliconCompleteness;
        public float WetwareCompleteness;
        public float ReconstructionMse;
        public long WetwareSpikes;
        public int PlasticityUpdates;
        public readonly List<string> Missing = new List<string>();
    }

    public sealed class MemoryProvenanceView
    {
        public string Library = "";
        public string Id = "";
        public string Origin = "";
        public string Statement = "";
        public string Attribution = "";
    }

    public sealed class DreamFrameView
    {
        public int Index;
        public long TimestampMs;
        public long AvailableAtMs;
        public string Summary = "";
        public string Audio = "";
        public string Touch = "";
        public string Proprioception = "";
        public readonly List<string> SourceMemoryIds = new List<string>();
        public readonly List<string> Missing = new List<string>();
    }

    public sealed class DreamConstructionView
    {
        public bool Active;
        public bool Complete;
        public string RenderStatus = "unavailable";
        public int FrameCount;
        public int TargetFrames;
        public readonly List<DreamFrameView> Frames = new List<DreamFrameView>();
        public readonly List<string> Missing = new List<string>();
    }

    public sealed class CheckpointCognitiveView
    {
        public bool Callosum;
        public bool Canvas;
        public bool ExperienceBuffer;
        public bool MindCloud;
        public bool ActiveDream;
        public bool Physiology;
        public bool LibraryOne;
        public bool LibraryTwo;
        public bool LibraryThree;
    }

    public sealed class IndividualMindView
    {
        public string AgentId = "";
        public long SimMs;
        public readonly List<SensoryFrameView> SensoryFrames = new List<SensoryFrameView>();
        public readonly List<ExperienceItemView> ExperienceTimeline = new List<ExperienceItemView>();
        public CallosumActivityView Callosum = new CallosumActivityView();
        public readonly List<MemoryProvenanceView> Memories = new List<MemoryProvenanceView>();
        public DreamConstructionView Dream = new DreamConstructionView();
        public CheckpointCognitiveView Checkpoint = new CheckpointCognitiveView();
    }

    /// <summary>
    /// Read-only projection of one individual's existing mind. Not a second simulation.
    /// </summary>
    public static class AgentInterfaceReader
    {
        public static IndividualMindView Read(AgentPersistentState state, long simMs)
        {
            var view = new IndividualMindView
            {
                AgentId = state == null ? "" : (state.AgentId ?? ""),
                SimMs = simMs
            };
            if (state == null)
            {
                view.Dream.Missing.Add("agent");
                view.Callosum.Missing.Add("agent");
                return view;
            }

            if (state.MentalCanvas != null)
            {
                var canvas = state.MentalCanvas.CaptureReadOnlySnapshot();
                for (int i = 0; i < canvas.Frames.Count; i++)
                {
                    var frame = canvas.Frames[i];
                    var row = new SensoryFrameView
                    {
                        Index = frame.SequenceIndex,
                        TimestampMs = frame.TimestampMs,
                        Source = frame.SourceKind.ToString(),
                        Summary = frame.Summary ?? "",
                        Audio = frame.AudioCue ?? "",
                        Touch = frame.TactileCue ?? "",
                        Proprioception = frame.ProprioceptiveCue ?? "",
                        Valence = frame.EmotionalValence
                    };
                    if (row.Audio.Length == 0) row.Missing.Add("audio");
                    if (row.Touch.Length == 0) row.Missing.Add("touch");
                    if (row.Proprioception.Length == 0) row.Missing.Add("proprioception");
                    view.SensoryFrames.Add(row);
                }
            }
            else view.Callosum.Missing.Add("canvas");

            if (state.ExperienceQueue != null)
            {
                var buffer = state.ExperienceQueue.CaptureReadOnlySnapshot();
                for (int i = 0; i < buffer.ChronologicalTimeline.Count; i++)
                {
                    var item = buffer.ChronologicalTimeline[i];
                    view.ExperienceTimeline.Add(new ExperienceItemView
                    {
                        TimestampMs = item.TimestampMs,
                        Kind = item.Kind.ToString(),
                        Summary = item.Summary ?? "",
                        Provenance = item.SourceKind.ToString(),
                        Progress = item.ProcessingProgress
                    });
                }
            }

            view.Callosum.Present = state.Callosum != null;
            if (state.Callosum != null)
            {
                view.Callosum.PacketsSent = state.Callosum.TotalPacketsSent;
                view.Callosum.PacketsCompleted = state.Callosum.TotalPacketsCompleted;
                view.Callosum.InFlight = state.Callosum.InFlightCount;
                view.Callosum.SiliconCompleteness = state.Callosum.LastSiliconCompleteness;
                view.Callosum.WetwareCompleteness = state.Callosum.LastWetwareCompleteness;
                view.Callosum.ReconstructionMse = state.Callosum.CurrentReconstructionMse;
            }
            else view.Callosum.Missing.Add("callosum");
            if (state.HybridWetware != null)
            {
                view.Callosum.WetwareSpikes = state.HybridWetware.TotalSpikes;
                view.Callosum.PlasticityUpdates = state.HybridWetware.TotalPlasticityUpdates;
            }
            else view.Callosum.Missing.Add("wetware");

            if (state.HumanExpression != null)
            {
                var entries = state.HumanExpression.Entries;
                for (int i = 0; i < entries.Count && i < 8; i++)
                {
                    view.Memories.Add(new MemoryProvenanceView
                    {
                        Library = "I",
                        Id = entries[i].Id ?? "",
                        Origin = entries[i].Provenance.ToString(),
                        Statement = entries[i].Statement ?? "",
                        Attribution = entries[i].Attribution ?? ""
                    });
                }
            }
            if (state.Library != null)
            {
                foreach (BeliefRecord record in state.Library.All())
                {
                    if (view.Memories.Count >= 24) break;
                    view.Memories.Add(new MemoryProvenanceView
                    {
                        Library = record.Origin == ExperienceOrigin.ExternalCommunicated ? "I-tag" : "III",
                        Id = record.Id ?? "",
                        Origin = record.Origin.ToString(),
                        Statement = record.Statement ?? "",
                        Attribution = record.Source ?? ""
                    });
                }
            }

            if (state.ActiveDreamSession == null)
                view.Dream.Missing.Add("active-dream");
            else
            {
                var session = state.ActiveDreamSession;
                view.Dream.Active = !session.IsComplete;
                view.Dream.Complete = session.IsComplete;
                view.Dream.TargetFrames = session.TargetFrameCount;
                view.Dream.FrameCount = session.ConstructedFrames.Count;
                view.Dream.RenderStatus = session.IsComplete ? "pending" : "pending";
                for (int i = 0; i < session.ConstructedFrames.Count; i++)
                    view.Dream.Frames.Add(FrameOf(session.ConstructedFrames[i]));
            }
            if (state.Dreams != null)
            {
                for (int i = 0; i < state.Dreams.Episodes.Count; i++)
                {
                    var episode = state.Dreams.Episodes[i];
                    view.Dream.RenderStatus = MapRender(episode.RenderStatus);
                }
            }

            view.Checkpoint = new CheckpointCognitiveView
            {
                Callosum = state.Callosum != null,
                Canvas = state.MentalCanvas != null,
                ExperienceBuffer = state.ExperienceQueue != null,
                MindCloud = state.MindCloud != null,
                ActiveDream = state.ActiveDreamSession != null,
                Physiology = state.Physiology != null,
                LibraryOne = state.HumanExpression != null,
                LibraryTwo = state.Navigation != null,
                LibraryThree = state.Library != null
            };
            return view;
        }

        static DreamFrameView FrameOf(DreamSequenceFrame frame)
        {
            var row = new DreamFrameView
            {
                Index = frame.FrameIndex,
                TimestampMs = frame.TimestampMs,
                AvailableAtMs = frame.AvailableAtMs,
                Summary = frame.NarrativeSummary ?? "",
                Audio = frame.AudioCue ?? "",
                Touch = frame.TactileSensation ?? "",
                Proprioception = frame.ProprioceptiveRehearsal ?? ""
            };
            if (frame.SourceMemoryIds != null)
                row.SourceMemoryIds.AddRange(frame.SourceMemoryIds);
            if (row.Summary.Length == 0) row.Missing.Add("summary");
            if (row.Audio.Length == 0) row.Missing.Add("audio");
            if (row.Touch.Length == 0) row.Missing.Add("touch");
            if (row.SourceMemoryIds.Count == 0) row.Missing.Add("source-memory");
            return row;
        }

        public static string MapRender(DreamRenderStatus status)
        {
            switch (status)
            {
                case DreamRenderStatus.Queued: return "pending";
                case DreamRenderStatus.Completed: return "complete";
                case DreamRenderStatus.Failed: return "failed";
                default: return "unavailable";
            }
        }
    }
}
