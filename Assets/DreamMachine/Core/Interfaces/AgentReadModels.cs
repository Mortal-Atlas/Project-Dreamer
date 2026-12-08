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
        public string EntityId = "";
        public string SourceRecordId = "";
        public float[] VisualFeatures = System.Array.Empty<float>();
        public float[] AuditorySpectrum = System.Array.Empty<float>();
        public float[] SpatialOccupancy = System.Array.Empty<float>();
        public float[] TactileForces = System.Array.Empty<float>();
        public float[] JointAngles = System.Array.Empty<float>();
        public readonly List<string> Missing = new List<string>();
    }

    public sealed class EntityIdentityView
    {
        public string EntityId = "";
        public string SourceRecordId = "";
        public string Source = "";
        public float X;
        public float Y;
        public float Z;
        public float[] VisualFeatures = System.Array.Empty<float>();
        public float[] AuditorySpectrum = System.Array.Empty<float>();
        public float[] TactileForces = System.Array.Empty<float>();
        public float[] JointAngles = System.Array.Empty<float>();
        public readonly List<string> Missing = new List<string>();
    }

    public sealed class SpatialRelationView
    {
        public string SubjectId = "";
        public string ObjectId = "";
        public string Predicate = "";
        public float DistanceMeters;
        public float Confidence;
    }

    public sealed class ExperienceItemView
    {
        public long TimestampMs;
        public string Kind = "";
        public string Summary = "";
        public string Provenance = "";
        public float Progress;
        public string SourceRecordId = "";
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
        public float[] SiliconToWetware = System.Array.Empty<float>();
        public float[] WetwareToSilicon = System.Array.Empty<float>();
        public readonly List<string> Missing = new List<string>();
    }

    public sealed class PossibilityEvaluationView
    {
        public int Sequence;
        public string Statement = "";
        public float RelevanceScore;
        public bool Selected;
        public bool Rejected;
        public string RejectionReason = "";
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
        public float[] VisualFeatures = System.Array.Empty<float>();
        public float[] AuditorySpectrum = System.Array.Empty<float>();
        public float[] TactileForces = System.Array.Empty<float>();
        public float[] JointAngles = System.Array.Empty<float>();
        public readonly List<string> SourceMemoryIds = new List<string>();
        public readonly List<string> Missing = new List<string>();
    }

    public sealed class DreamMediaView
    {
        public string ContentSha256 = "";
        public string RelativePath = "";
        public string MediaKind = "";
        public long ByteSize;
        public readonly List<string> Missing = new List<string>();
    }

    public sealed class DreamEpisodeContentView
    {
        public string EpisodeId = "";
        public string RenderStatus = "unavailable";
        public string ProceduralRgbaBase64 = "";
        public readonly List<string> SourceMemoryIds = new List<string>();
        public readonly List<DreamMediaView> Media = new List<DreamMediaView>();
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
        public readonly List<DreamEpisodeContentView> Episodes = new List<DreamEpisodeContentView>();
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

    public sealed class PerceivedPatchView
    {
        public string ObjectId = "";
        public string Source = "";
        public float BoundX;
        public float BoundY;
        public float BoundW;
        public float BoundH;
        public float WorldX;
        public float WorldY;
        public float WorldZ;
        public bool HasColor;
        public byte R;
        public byte G;
        public byte B;
        public readonly List<string> Missing = new List<string>();
    }

    public sealed class IndividualMindView
    {
        public string AgentId = "";
        public long SimMs;
        public readonly List<PerceivedPatchView> PerceivedPatches = new List<PerceivedPatchView>();
        public readonly List<SensoryFrameView> SensoryFrames = new List<SensoryFrameView>();
        public readonly List<EntityIdentityView> Entities = new List<EntityIdentityView>();
        public readonly List<SpatialRelationView> SpatialRelations = new List<SpatialRelationView>();
        public readonly List<ExperienceItemView> ExperienceTimeline = new List<ExperienceItemView>();
        public CallosumActivityView Callosum = new CallosumActivityView();
        public readonly List<MemoryProvenanceView> Memories = new List<MemoryProvenanceView>();
        public readonly List<PossibilityEvaluationView> Possibilities = new List<PossibilityEvaluationView>();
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
                        Valence = frame.EmotionalValence,
                        EntityId = frame.EntityId ?? "",
                        SourceRecordId = frame.EntityId ?? ""
                    };
                    CopyPayload(frame.Sensory, row.Missing, out row.VisualFeatures, out row.AuditorySpectrum,
                        out row.SpatialOccupancy, out row.TactileForces, out row.JointAngles);
                    if (row.Audio.Length == 0 && row.AuditorySpectrum.Length == 0) row.Missing.Add("audio");
                    if (row.Touch.Length == 0 && row.TactileForces.Length == 0) row.Missing.Add("touch");
                    if (row.Proprioception.Length == 0 && row.JointAngles.Length == 0) row.Missing.Add("proprioception");
                    view.SensoryFrames.Add(row);
                }
                for (int i = 0; i < canvas.Entities.Count; i++)
                {
                    var entity = canvas.Entities[i];
                    var row = new EntityIdentityView
                    {
                        EntityId = entity.EntityId ?? "",
                        SourceRecordId = entity.OriginalRecordId ?? "",
                        Source = entity.SourceKind.ToString(),
                        X = entity.X,
                        Y = entity.Y,
                        Z = entity.Z
                    };
                    CopyPayload(entity.Sensory, row.Missing, out row.VisualFeatures, out row.AuditorySpectrum,
                        out _, out row.TactileForces, out row.JointAngles);
                    if (row.EntityId.Length == 0) row.Missing.Add("entity-id");
                    if (row.SourceRecordId.Length == 0) row.Missing.Add("source-record");
                    view.Entities.Add(row);
                }
                for (int i = 0; i < canvas.Relations.Count; i++)
                {
                    var rel = canvas.Relations[i];
                    view.SpatialRelations.Add(new SpatialRelationView
                    {
                        SubjectId = rel.SubjectEntityId ?? "",
                        ObjectId = rel.ObjectEntityId ?? "",
                        Predicate = rel.Predicate ?? "",
                        DistanceMeters = rel.DistanceMeters,
                        Confidence = rel.Confidence
                    });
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
                        Progress = item.ProcessingProgress,
                        SourceRecordId = item.OriginalRecordId ?? ""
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
                view.Callosum.SiliconToWetware = state.Callosum.ReadActiveSiliconToWetwareCopy() ?? System.Array.Empty<float>();
                view.Callosum.WetwareToSilicon = state.Callosum.ReadActiveWetwareToSiliconCopy() ?? System.Array.Empty<float>();
                if (view.Callosum.SiliconToWetware.Length == 0) view.Callosum.Missing.Add("silicon-to-wetware");
                if (view.Callosum.WetwareToSilicon.Length == 0) view.Callosum.Missing.Add("wetware-to-silicon");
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

            if (state.Navigation != null)
            {
                var traces = state.Navigation.RecentTraces;
                for (int t = 0; t < traces.Count; t++)
                {
                    var trace = traces[t];
                    for (int c = 0; c < trace.Candidates.Count; c++)
                    {
                        var cand = trace.Candidates[c];
                        view.Possibilities.Add(new PossibilityEvaluationView
                        {
                            Sequence = trace.Sequence,
                            Statement = cand.Statement ?? "",
                            RelevanceScore = cand.RelevanceScore,
                            Selected = c == trace.SelectedCandidateIndex,
                            Rejected = cand.Rejected,
                            RejectionReason = cand.RejectionReason ?? ""
                        });
                    }
                }
            }
            else view.Dream.Missing.Add("library-II-traces");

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
                    view.Dream.Frames.Add(FrameOf(session.ConstructedFrames[i], state));
            }
            if (state.Dreams != null)
            {
                for (int i = 0; i < state.Dreams.Episodes.Count; i++)
                {
                    var episode = state.Dreams.Episodes[i];
                    view.Dream.RenderStatus = MapRender(episode.RenderStatus);
                    var ep = new DreamEpisodeContentView
                    {
                        EpisodeId = episode.EpisodeId ?? "",
                        RenderStatus = MapRender(episode.RenderStatus),
                        ProceduralRgbaBase64 = episode.ProceduralRgbaBase64 ?? ""
                    };
                    if (episode.SourceMemoryIds != null) ep.SourceMemoryIds.AddRange(episode.SourceMemoryIds);
                    if (ep.EpisodeId.Length == 0) ep.Missing.Add("episode-id");
                    if (ep.SourceMemoryIds.Count == 0) ep.Missing.Add("source-memory");
                    if (ep.ProceduralRgbaBase64.Length == 0) ep.Missing.Add("visual-image");
                    if (episode.Media != null)
                    {
                        for (int m = 0; m < episode.Media.Count; m++)
                        {
                            var media = episode.Media[m];
                            var row = new DreamMediaView
                            {
                                ContentSha256 = media.ContentSha256 ?? "",
                                RelativePath = media.RelativePath ?? "",
                                MediaKind = media.MediaKind ?? "",
                                ByteSize = media.ByteSize
                            };
                            if (row.ContentSha256.Length == 0) row.Missing.Add("sha256");
                            if (row.RelativePath.Length == 0) row.Missing.Add("path");
                            ep.Media.Add(row);
                        }
                    }
                    if (ep.Media.Count == 0) ep.Missing.Add("media");
                    view.Dream.Episodes.Add(ep);
                }
            }

            if (state.Observations != null)
            {
                for (int i = 0; i < state.Observations.Count && view.PerceivedPatches.Count < 24; i++)
                {
                    VisualObservation obs = state.Observations[i];
                    if (obs == null) continue;
                    var patch = new PerceivedPatchView
                    {
                        ObjectId = obs.ObjectId ?? "",
                        Source = obs.Source ?? "",
                        BoundX = obs.BoundX,
                        BoundY = obs.BoundY,
                        BoundW = obs.BoundW,
                        BoundH = obs.BoundH,
                        WorldX = obs.WorldX,
                        WorldY = obs.WorldY,
                        WorldZ = obs.WorldZ
                    };
                    if (TryRgb(obs.Color, out byte rr, out byte gg, out byte bb))
                    {
                        patch.HasColor = true;
                        patch.R = rr;
                        patch.G = gg;
                        patch.B = bb;
                    }
                    else patch.Missing.Add("perceived-color");
                    if (patch.BoundW <= 0f || patch.BoundH <= 0f) patch.Missing.Add("perceived-bounds");
                    view.PerceivedPatches.Add(patch);
                }
            }
            else view.Dream.Missing.Add("perceived-frames");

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

        static DreamFrameView FrameOf(DreamSequenceFrame frame, AgentPersistentState state)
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
            if (state.MentalCanvas != null)
            {
                var canvas = state.MentalCanvas.CaptureReadOnlySnapshot();
                for (int i = 0; i < canvas.Frames.Count; i++)
                {
                    var src = canvas.Frames[i];
                    if (src.SourceKind != Mind.CanvasSourceKind.Dream) continue;
                    if (src.TimestampMs != frame.TimestampMs && src.SequenceIndex != frame.FrameIndex) continue;
                    CopyPayload(src.Sensory, row.Missing, out row.VisualFeatures, out row.AuditorySpectrum,
                        out _, out row.TactileForces, out row.JointAngles);
                    break;
                }
            }
            if (row.VisualFeatures.Length == 0) row.Missing.Add("visual-features");
            if (row.Summary.Length == 0) row.Missing.Add("summary");
            if (row.Audio.Length == 0 && row.AuditorySpectrum.Length == 0) row.Missing.Add("audio");
            if (row.Touch.Length == 0 && row.TactileForces.Length == 0) row.Missing.Add("touch");
            if (row.SourceMemoryIds.Count == 0) row.Missing.Add("source-memory");
            return row;
        }

        static void CopyPayload(Mind.SensoryCanvasPayload sensory, List<string> missing,
            out float[] visual, out float[] auditory, out float[] spatial, out float[] tactile, out float[] joints)
        {
            visual = CopyOrEmpty(sensory == null ? null : sensory.VisualPatch);
            auditory = CopyOrEmpty(sensory == null ? null : sensory.AuditorySpectrum);
            spatial = CopyOrEmpty(sensory == null ? null : sensory.SpatialOccupancy);
            tactile = CopyOrEmpty(sensory == null ? null : sensory.TactileForces);
            joints = CopyOrEmpty(sensory == null ? null : sensory.ProprioceptivePose);
            if (visual.Length == 0) missing.Add("visual-features");
            if (auditory.Length == 0) missing.Add("auditory-spectrum");
            if (spatial.Length == 0) missing.Add("spatial-occupancy");
            if (tactile.Length == 0) missing.Add("tactile-forces");
            if (joints.Length == 0) missing.Add("joint-angles");
        }

        static float[] CopyOrEmpty(float[] src)
        {
            if (src == null) return System.Array.Empty<float>();
            float sum = 0f;
            for (int i = 0; i < src.Length; i++) sum += Math.Abs(src[i]);
            if (sum <= 1e-5f) return System.Array.Empty<float>();
            var copy = new float[src.Length];
            System.Array.Copy(src, copy, src.Length);
            return copy;
        }

        static bool TryRgb(string hex, out byte r, out byte g, out byte b)
        {
            r = g = b = 0;
            if (hex == null || hex.Length != 7 || hex[0] != '#') return false;
            if (!int.TryParse(hex.Substring(1), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out int rgb))
                return false;
            r = (byte)(rgb >> 16);
            g = (byte)(rgb >> 8);
            b = (byte)rgb;
            return true;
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
