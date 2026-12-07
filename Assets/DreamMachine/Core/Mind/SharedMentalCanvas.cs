using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DreamMachine.Util;

namespace DreamMachine.Mind
{
    public enum CanvasSourceKind : byte
    {
        ObservedReality = 0,
        RememberedLived = 1,
        ComposedHistory = 2,
        CounterfactualPossibility = 3,
        Imagination = 4,
        InternalSpeech = 5,
        MusicalImagination = 6,
        Dream = 7,
        ProceduralRehearsal = 8
    }

    /// <summary>
    /// Grounded numeric multimodal sensory payload carried by SharedMentalCanvas nodes/frames
    /// (visual 4x4 luminance/feature patch, auditory spectrum, spatial occupancy, tactile forces,
    /// proprioceptive joint posture, and semantic feature vector) — never relying on text labels alone.
    /// </summary>
    public sealed class SensoryCanvasPayload
    {
        public float[] VisualPatch = new float[16];
        public float[] AuditorySpectrum = new float[8];
        public float[] SpatialOccupancy = new float[8];
        public float[] TactileForces = new float[8];
        public float[] ProprioceptivePose = new float[10];
        public float[] SemanticSignature = new float[8];

        public bool HasStructuredContent
        {
            get
            {
                return SumAbs(VisualPatch) > 1e-5f
                    || SumAbs(AuditorySpectrum) > 1e-5f
                    || SumAbs(SpatialOccupancy) > 1e-5f
                    || SumAbs(TactileForces) > 1e-5f
                    || SumAbs(ProprioceptivePose) > 1e-5f
                    || SumAbs(SemanticSignature) > 1e-5f;
            }
        }

        static float SumAbs(float[] arr)
        {
            if (arr == null) return 0f;
            float s = 0f;
            for (int i = 0; i < arr.Length; i++) s += Math.Abs(arr[i]);
            return s;
        }

        public SensoryCanvasPayload Clone()
        {
            var copy = new SensoryCanvasPayload();
            CopyBounded(VisualPatch, copy.VisualPatch);
            CopyBounded(AuditorySpectrum, copy.AuditorySpectrum);
            CopyBounded(SpatialOccupancy, copy.SpatialOccupancy);
            CopyBounded(TactileForces, copy.TactileForces);
            CopyBounded(ProprioceptivePose, copy.ProprioceptivePose);
            CopyBounded(SemanticSignature, copy.SemanticSignature);
            return copy;
        }

        public Dictionary<string, object> ToData()
        {
            var d = new Dictionary<string, object>();
            if (SumAbs(VisualPatch) > 1e-5f) d["vis"] = ToList(VisualPatch);
            if (SumAbs(AuditorySpectrum) > 1e-5f) d["aud"] = ToList(AuditorySpectrum);
            if (SumAbs(SpatialOccupancy) > 1e-5f) d["spa"] = ToList(SpatialOccupancy);
            if (SumAbs(TactileForces) > 1e-5f) d["tac"] = ToList(TactileForces);
            if (SumAbs(ProprioceptivePose) > 1e-5f) d["prop"] = ToList(ProprioceptivePose);
            if (SumAbs(SemanticSignature) > 1e-5f) d["sem"] = ToList(SemanticSignature);
            return d;
        }

        public static SensoryCanvasPayload FromData(Dictionary<string, object> d)
        {
            var p = new SensoryCanvasPayload();
            if (d == null) return p;
            LoadList(d, "vis", p.VisualPatch);
            LoadList(d, "aud", p.AuditorySpectrum);
            LoadList(d, "spa", p.SpatialOccupancy);
            LoadList(d, "tac", p.TactileForces);
            LoadList(d, "prop", p.ProprioceptivePose);
            LoadList(d, "sem", p.SemanticSignature);
            return p;
        }

        internal static void CopyBounded(float[] src, float[] dst)
        {
            if (src == null || dst == null) return;
            Array.Copy(src, 0, dst, 0, Math.Min(src.Length, dst.Length));
        }

        static List<object> ToList(float[] arr)
        {
            var list = new List<object>(arr.Length);
            for (int i = 0; i < arr.Length; i++) list.Add(arr[i]);
            return list;
        }

        static void LoadList(Dictionary<string, object> d, string key, float[] dst)
        {
            if (!d.TryGetValue(key, out var raw) || raw == null) return;
            var arr = MiniJson.AsArray(raw);
            for (int i = 0; i < Math.Min(dst.Length, arr.Count); i++)
                dst[i] = MiniJson.AsFloat(arr[i]);
        }
    }

    public sealed class CanvasEntityNode
    {
        public string EntityId = "";
        public string Label = "";
        public string Category = "";
        public CanvasSourceKind SourceKind = CanvasSourceKind.ObservedReality;
        public string OriginalRecordId = "";
        public string ProvenanceNote = "";
        public float X;
        public float Y;
        public float Z;
        public float Familiarity;
        public float Salience;
        public float Uncertainty;
        public float EmotionalValence;
        public long TimestampMs;
        public SensoryCanvasPayload Sensory = new SensoryCanvasPayload();

        public CanvasEntityNode Clone()
        {
            return new CanvasEntityNode
            {
                EntityId = EntityId ?? "",
                Label = Label ?? "",
                Category = Category ?? "",
                SourceKind = SourceKind,
                OriginalRecordId = OriginalRecordId ?? "",
                ProvenanceNote = ProvenanceNote ?? "",
                X = X,
                Y = Y,
                Z = Z,
                Familiarity = Familiarity,
                Salience = Salience,
                Uncertainty = Uncertainty,
                EmotionalValence = EmotionalValence,
                TimestampMs = TimestampMs,
                Sensory = Sensory != null ? Sensory.Clone() : new SensoryCanvasPayload()
            };
        }

        public Dictionary<string, object> ToData()
        {
            var d = new Dictionary<string, object>
            {
                { "id", EntityId ?? "" },
                { "label", Label ?? "" },
                { "cat", Category ?? "" },
                { "src", (int)SourceKind },
                { "origId", OriginalRecordId ?? "" },
                { "prov", ProvenanceNote ?? "" },
                { "x", X }, { "y", Y }, { "z", Z },
                { "fam", Familiarity },
                { "sal", Salience },
                { "unc", Uncertainty },
                { "val", EmotionalValence },
                { "tsMs", TimestampMs }
            };
            if (Sensory != null && Sensory.HasStructuredContent) d["sensory"] = Sensory.ToData();
            return d;
        }

        public static CanvasEntityNode FromData(Dictionary<string, object> d)
        {
            return new CanvasEntityNode
            {
                EntityId = d.TryGetValue("id", out var id) ? MiniJson.AsString(id) : "",
                Label = d.TryGetValue("label", out var lb) ? MiniJson.AsString(lb) : "",
                Category = d.TryGetValue("cat", out var ct) ? MiniJson.AsString(ct) : "",
                SourceKind = d.TryGetValue("src", out var sr) ? (CanvasSourceKind)MiniJson.AsInt(sr) : CanvasSourceKind.ObservedReality,
                OriginalRecordId = d.TryGetValue("origId", out var oid) ? MiniJson.AsString(oid) : "",
                ProvenanceNote = d.TryGetValue("prov", out var pv) ? MiniJson.AsString(pv) : "",
                X = d.TryGetValue("x", out var x) ? MiniJson.AsFloat(x) : 0f,
                Y = d.TryGetValue("y", out var y) ? MiniJson.AsFloat(y) : 0f,
                Z = d.TryGetValue("z", out var z) ? MiniJson.AsFloat(z) : 0f,
                Familiarity = d.TryGetValue("fam", out var fm) ? MiniJson.AsFloat(fm) : 0f,
                Salience = d.TryGetValue("sal", out var sl) ? MiniJson.AsFloat(sl) : 0f,
                Uncertainty = d.TryGetValue("unc", out var un) ? MiniJson.AsFloat(un) : 0f,
                EmotionalValence = d.TryGetValue("val", out var vl) ? MiniJson.AsFloat(vl) : 0f,
                TimestampMs = d.TryGetValue("tsMs", out var ts) ? Convert.ToInt64(ts, CultureInfo.InvariantCulture) : 0L,
                Sensory = d.TryGetValue("sensory", out var sn) && sn != null ? SensoryCanvasPayload.FromData(MiniJson.AsObject(sn)) : new SensoryCanvasPayload()
            };
        }
    }

    public sealed class CanvasSpatialRelation
    {
        public string SubjectEntityId = "";
        public string Predicate = "";
        public string ObjectEntityId = "";
        public float DistanceMeters;
        public float Confidence;
        public CanvasSourceKind SourceKind = CanvasSourceKind.ObservedReality;

        public CanvasSpatialRelation Clone() => new CanvasSpatialRelation
        {
            SubjectEntityId = SubjectEntityId ?? "",
            Predicate = Predicate ?? "",
            ObjectEntityId = ObjectEntityId ?? "",
            DistanceMeters = DistanceMeters,
            Confidence = Confidence,
            SourceKind = SourceKind
        };

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "sub", SubjectEntityId ?? "" },
            { "pred", Predicate ?? "" },
            { "obj", ObjectEntityId ?? "" },
            { "dist", DistanceMeters },
            { "conf", Confidence },
            { "src", (int)SourceKind }
        };

        public static CanvasSpatialRelation FromData(Dictionary<string, object> d) => new CanvasSpatialRelation
        {
            SubjectEntityId = d.TryGetValue("sub", out var s) ? MiniJson.AsString(s) : "",
            Predicate = d.TryGetValue("pred", out var p) ? MiniJson.AsString(p) : "",
            ObjectEntityId = d.TryGetValue("obj", out var o) ? MiniJson.AsString(o) : "",
            DistanceMeters = d.TryGetValue("dist", out var ds) ? MiniJson.AsFloat(ds) : 0f,
            Confidence = d.TryGetValue("conf", out var c) ? MiniJson.AsFloat(c) : 0f,
            SourceKind = d.TryGetValue("src", out var sr) ? (CanvasSourceKind)MiniJson.AsInt(sr) : CanvasSourceKind.ObservedReality
        };
    }

    public sealed class CanvasTemporalFrame
    {
        public int SequenceIndex;
        public long TimestampMs;
        public CanvasSourceKind SourceKind = CanvasSourceKind.ObservedReality;
        public string EntityId = "";
        public string Summary = "";
        public string AudioCue = "";
        public string MusicalCue = "";
        public string TactileCue = "";
        public string ProprioceptiveCue = "";
        public float Uncertainty;
        public float EmotionalValence;
        public SensoryCanvasPayload Sensory = new SensoryCanvasPayload();

        public CanvasTemporalFrame Clone() => new CanvasTemporalFrame
        {
            SequenceIndex = SequenceIndex,
            TimestampMs = TimestampMs,
            SourceKind = SourceKind,
            EntityId = EntityId ?? "",
            Summary = Summary ?? "",
            AudioCue = AudioCue ?? "",
            MusicalCue = MusicalCue ?? "",
            TactileCue = TactileCue ?? "",
            ProprioceptiveCue = ProprioceptiveCue ?? "",
            Uncertainty = Uncertainty,
            EmotionalValence = EmotionalValence,
            Sensory = Sensory != null ? Sensory.Clone() : new SensoryCanvasPayload()
        };

        public Dictionary<string, object> ToData()
        {
            var d = new Dictionary<string, object>
            {
                { "seq", SequenceIndex },
                { "tsMs", TimestampMs },
                { "src", (int)SourceKind },
                { "ent", EntityId ?? "" },
                { "sum", Summary ?? "" },
                { "aud", AudioCue ?? "" },
                { "mus", MusicalCue ?? "" },
                { "tac", TactileCue ?? "" },
                { "prop", ProprioceptiveCue ?? "" },
                { "unc", Uncertainty },
                { "val", EmotionalValence }
            };
            if (Sensory != null && Sensory.HasStructuredContent) d["sensory"] = Sensory.ToData();
            return d;
        }

        public static CanvasTemporalFrame FromData(Dictionary<string, object> d) => new CanvasTemporalFrame
        {
            SequenceIndex = d.TryGetValue("seq", out var sq) ? MiniJson.AsInt(sq) : 0,
            TimestampMs = d.TryGetValue("tsMs", out var ts) ? Convert.ToInt64(ts, CultureInfo.InvariantCulture) : 0L,
            SourceKind = d.TryGetValue("src", out var sr) ? (CanvasSourceKind)MiniJson.AsInt(sr) : CanvasSourceKind.ObservedReality,
            EntityId = d.TryGetValue("ent", out var en) ? MiniJson.AsString(en) : "",
            Summary = d.TryGetValue("sum", out var sm) ? MiniJson.AsString(sm) : "",
            AudioCue = d.TryGetValue("aud", out var au) ? MiniJson.AsString(au) : "",
            MusicalCue = d.TryGetValue("mus", out var mu) ? MiniJson.AsString(mu) : "",
            TactileCue = d.TryGetValue("tac", out var ta) ? MiniJson.AsString(ta) : "",
            ProprioceptiveCue = d.TryGetValue("prop", out var pr) ? MiniJson.AsString(pr) : "",
            Uncertainty = d.TryGetValue("unc", out var un) ? MiniJson.AsFloat(un) : 0f,
            EmotionalValence = d.TryGetValue("val", out var vl) ? MiniJson.AsFloat(vl) : 0f,
            Sensory = d.TryGetValue("sensory", out var sn) && sn != null ? SensoryCanvasPayload.FromData(MiniJson.AsObject(sn)) : new SensoryCanvasPayload()
        };
    }

    public sealed class CanvasAssociationLink
    {
        public string FromKey = "";
        public string ToKey = "";
        public float Weight;
        public float Uncertainty;
        public CanvasSourceKind SourceKind = CanvasSourceKind.ObservedReality;

        public CanvasAssociationLink Clone() => new CanvasAssociationLink
        {
            FromKey = FromKey ?? "",
            ToKey = ToKey ?? "",
            Weight = Weight,
            Uncertainty = Uncertainty,
            SourceKind = SourceKind
        };

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "from", FromKey ?? "" },
            { "to", ToKey ?? "" },
            { "wt", Weight },
            { "unc", Uncertainty },
            { "src", (int)SourceKind }
        };

        public static CanvasAssociationLink FromData(Dictionary<string, object> d) => new CanvasAssociationLink
        {
            FromKey = d.TryGetValue("from", out var f) ? MiniJson.AsString(f) : "",
            ToKey = d.TryGetValue("to", out var t) ? MiniJson.AsString(t) : "",
            Weight = d.TryGetValue("wt", out var w) ? MiniJson.AsFloat(w) : 0f,
            Uncertainty = d.TryGetValue("unc", out var u) ? MiniJson.AsFloat(u) : 0f,
            SourceKind = d.TryGetValue("src", out var s) ? (CanvasSourceKind)MiniJson.AsInt(s) : CanvasSourceKind.ObservedReality
        };
    }

    public sealed class SharedMentalCanvasReadOnlySnapshot
    {
        public CanvasSourceKind FocusSourceKind;
        public int EntityCount;
        public int RelationCount;
        public int TemporalFrameCount;
        public int AssociationCount;
        public string LastCallosumRepresentationId = "";
        public float LastCallosumCompleteness;
        public float MeanUncertainty;
        public List<CanvasEntityNode> Entities = new List<CanvasEntityNode>();
        public List<CanvasSpatialRelation> Relations = new List<CanvasSpatialRelation>();
        public List<CanvasTemporalFrame> Frames = new List<CanvasTemporalFrame>();
        public List<CanvasAssociationLink> Associations = new List<CanvasAssociationLink>();
    }

    /// <summary>
    /// Common individually owned internal representational canvas used by waking perception,
    /// memory recollection, imagination, counterfactual reasoning, internal speech, musical imagination,
    /// dreaming, and procedural rehearsal.
    /// NOT a fourth cognitive library: Libraries I-III remain authoritative, while the canvas acts as a
    /// working representational workspace coupled between Silicon and Wetware strictly through the Artificial Corpus Callosum.
    /// </summary>
    public sealed class SharedMentalCanvas
    {
        public const int MaxEntities = 48;
        public const int MaxFrames = 64;
        public const int MaxRelations = 64;
        public const int MaxAssociations = 64;

        public CanvasSourceKind FocusSourceKind { get; set; } = CanvasSourceKind.ObservedReality;
        public string LastCallosumRepresentationId { get; private set; } = "";
        public float LastCallosumCompleteness { get; private set; }
        public long LastUpdatedMs { get; private set; }

        readonly List<CanvasEntityNode> _entities = new List<CanvasEntityNode>();
        readonly List<CanvasSpatialRelation> _relations = new List<CanvasSpatialRelation>();
        readonly List<CanvasTemporalFrame> _frames = new List<CanvasTemporalFrame>();
        readonly List<CanvasAssociationLink> _associations = new List<CanvasAssociationLink>();
        readonly float[] _wetwareModulation = new float[40];

        int _nextSeq = 1;

        public IReadOnlyList<CanvasEntityNode> Entities => _entities;
        public IReadOnlyList<CanvasSpatialRelation> Relations => _relations;
        public IReadOnlyList<CanvasTemporalFrame> Frames => _frames;
        public IReadOnlyList<CanvasAssociationLink> Associations => _associations;

        public void ObserveReality(
            string entityId,
            string label,
            string category,
            float x,
            float y,
            float z,
            float salience,
            float uncertainty,
            float valence,
            long simMs,
            string originalRecordId = "")
        {
            ObserveMultimodalReality(entityId, label, category, x, y, z, salience, uncertainty, valence, simMs, null, originalRecordId);
        }

        public void ObserveMultimodalReality(
            string entityId,
            string label,
            string category,
            float x,
            float y,
            float z,
            float salience,
            float uncertainty,
            float valence,
            long simMs,
            SensoryCanvasPayload sensory,
            string originalRecordId = "")
        {
            FocusSourceKind = CanvasSourceKind.ObservedReality;
            SensoryCanvasPayload cloned = sensory != null ? sensory.Clone() : BuildSpatialSensoryFallback(x, y, z, salience, valence);
            UpsertEntity(new CanvasEntityNode
            {
                EntityId = entityId ?? "",
                Label = label ?? entityId ?? "",
                Category = category ?? "object",
                SourceKind = CanvasSourceKind.ObservedReality,
                OriginalRecordId = originalRecordId ?? "",
                ProvenanceNote = "direct-waking-perception",
                X = x,
                Y = y,
                Z = z,
                Familiarity = Math.Clamp(1f - uncertainty, 0f, 1f),
                Salience = Math.Clamp(salience, 0f, 1f),
                Uncertainty = Math.Clamp(uncertainty, 0f, 1f),
                EmotionalValence = Math.Clamp(valence, -1f, 1f),
                TimestampMs = simMs,
                Sensory = cloned
            });
            AppendFrame(CanvasSourceKind.ObservedReality, entityId, $"Observed {label} ({category})", "", "", "", "", uncertainty, valence, simMs, cloned);
        }

        public void ProjectInternalExperience(
            CanvasSourceKind sourceKind,
            string entityId,
            string label,
            string summary,
            float x,
            float y,
            float z,
            float salience,
            float uncertainty,
            float valence,
            long simMs,
            string originalRecordId,
            string provenanceNote,
            string audioCue = "",
            string musicalCue = "",
            string tactileCue = "",
            string proprioceptiveCue = "",
            SensoryCanvasPayload sensory = null)
        {
            if (sourceKind == CanvasSourceKind.ObservedReality)
                throw new ArgumentException("Use ObserveReality for externally grounded waking observations.", nameof(sourceKind));

            FocusSourceKind = sourceKind;
            // Source-tag entity key so observed reality & internal reconstructions coexist distinctly without overwriting reality.
            string scopedId = $"{sourceKind}:{entityId}";
            SensoryCanvasPayload cloned = sensory != null ? sensory.Clone() : BuildSpatialSensoryFallback(x, y, z, salience, valence);
            UpsertEntity(new CanvasEntityNode
            {
                EntityId = scopedId,
                Label = label ?? entityId ?? "",
                Category = sourceKind.ToString(),
                SourceKind = sourceKind,
                OriginalRecordId = originalRecordId ?? "",
                ProvenanceNote = provenanceNote ?? sourceKind.ToString(),
                X = x,
                Y = y,
                Z = z,
                Familiarity = sourceKind == CanvasSourceKind.RememberedLived ? 0.8f : sourceKind == CanvasSourceKind.ComposedHistory ? 0.65f : 0.35f,
                Salience = Math.Clamp(salience, 0f, 1f),
                Uncertainty = Math.Clamp(uncertainty, 0f, 1f),
                EmotionalValence = Math.Clamp(valence, -1f, 1f),
                TimestampMs = simMs,
                Sensory = cloned
            });

            AppendFrame(sourceKind, scopedId, summary ?? label ?? "", audioCue, musicalCue, tactileCue, proprioceptiveCue, uncertainty, valence, simMs, cloned);
        }

        static SensoryCanvasPayload BuildSpatialSensoryFallback(float x, float y, float z, float salience, float valence)
        {
            var s = new SensoryCanvasPayload();
            float dist = (float)Math.Sqrt(x * x + y * y + z * z);
            s.SpatialOccupancy[0] = Math.Clamp((float)Math.Tanh(x * 0.25f), -1f, 1f);
            s.SpatialOccupancy[1] = Math.Clamp((float)Math.Tanh(y * 0.25f), -1f, 1f);
            s.SpatialOccupancy[2] = Math.Clamp((float)Math.Tanh(z * 0.25f), -1f, 1f);
            s.SpatialOccupancy[3] = Math.Clamp(dist * 0.1f, 0f, 1f);
            s.SemanticSignature[0] = Math.Clamp(salience, 0f, 1f);
            s.SemanticSignature[1] = Math.Clamp(valence, -1f, 1f);
            return s;
        }

        public void LinkSpatialRelation(string subjectId, string predicate, string objectId, float distanceM, float confidence, CanvasSourceKind sourceKind)
        {
            for (int i = 0; i < _relations.Count; i++)
            {
                var rel = _relations[i];
                if (rel.SubjectEntityId == subjectId && rel.Predicate == predicate && rel.ObjectEntityId == objectId && rel.SourceKind == sourceKind)
                {
                    rel.DistanceMeters = distanceM;
                    rel.Confidence = Math.Clamp(confidence, 0f, 1f);
                    return;
                }
            }
            if (_relations.Count >= MaxRelations) _relations.RemoveAt(0);
            _relations.Add(new CanvasSpatialRelation
            {
                SubjectEntityId = subjectId ?? "",
                Predicate = predicate ?? "near",
                ObjectEntityId = objectId ?? "",
                DistanceMeters = distanceM,
                Confidence = Math.Clamp(confidence, 0f, 1f),
                SourceKind = sourceKind
            });
        }

        public void LinkAssociation(string fromKey, string toKey, float weight, float uncertainty, CanvasSourceKind sourceKind)
        {
            for (int i = 0; i < _associations.Count; i++)
            {
                var a = _associations[i];
                if (a.FromKey == fromKey && a.ToKey == toKey && a.SourceKind == sourceKind)
                {
                    a.Weight = Math.Clamp(weight, -1f, 1f);
                    a.Uncertainty = Math.Clamp(uncertainty, 0f, 1f);
                    return;
                }
            }
            if (_associations.Count >= MaxAssociations) _associations.RemoveAt(0);
            _associations.Add(new CanvasAssociationLink
            {
                FromKey = fromKey ?? "",
                ToKey = toKey ?? "",
                Weight = Math.Clamp(weight, -1f, 1f),
                Uncertainty = Math.Clamp(uncertainty, 0f, 1f),
                SourceKind = sourceKind
            });
        }

        /// <summary>
        /// Encodes the current active Shared Mental Canvas into a bounded 16D or 40D vector
        /// to be transmitted through the ArtificialCorpusCallosum (no unrestricted bypass).
        /// </summary>
        public float[] EncodeToCallosumVector(int dimensions = 16)
        {
            int dim = dimensions >= 40 ? 40 : 16;
            var vec = new float[dim];

            float meanSal = 0f, meanUnc = 0f, meanVal = 0f, meanX = 0f, meanY = 0f, meanZ = 0f;
            int nEnt = _entities.Count;
            for (int i = 0; i < nEnt; i++)
            {
                var e = _entities[i];
                meanSal += e.Salience;
                meanUnc += e.Uncertainty;
                meanVal += e.EmotionalValence;
                meanX += e.X;
                meanY += e.Y;
                meanZ += e.Z;
            }
            if (nEnt > 0)
            {
                meanSal /= nEnt; meanUnc /= nEnt; meanVal /= nEnt;
                meanX /= nEnt; meanY /= nEnt; meanZ /= nEnt;
            }

            CanvasTemporalFrame latest = _frames.Count > 0 ? _frames[_frames.Count - 1] : null;
            float hasAud = latest != null && !string.IsNullOrEmpty(latest.AudioCue) ? 0.7f : 0f;
            float hasMus = latest != null && !string.IsNullOrEmpty(latest.MusicalCue) ? 0.7f : 0f;
            float hasTac = latest != null && !string.IsNullOrEmpty(latest.TactileCue) ? 0.7f : 0f;
            float hasProp = latest != null && !string.IsNullOrEmpty(latest.ProprioceptiveCue) ? 0.7f : 0f;
            float assocStrength = _associations.Count > 0 ? _associations[_associations.Count - 1].Weight : 0f;
            float srcNorm = ((int)FocusSourceKind) / 8f;

            if (dim == 16)
            {
                vec[0] = Math.Clamp(meanSal, -1f, 1f);
                vec[1] = Math.Clamp(hasTac, -1f, 1f);
                vec[2] = Math.Clamp((float)Math.Tanh(meanX * 0.25f), -1f, 1f);
                vec[3] = Math.Clamp((float)Math.Tanh(meanZ * 0.25f), -1f, 1f);
                vec[4] = Math.Clamp(assocStrength, -1f, 1f);
                vec[5] = Math.Clamp(nEnt / 16f, 0f, 1f);
                vec[6] = Math.Clamp(1f - meanUnc, 0f, 1f);
                vec[7] = Math.Clamp(meanUnc, 0f, 1f);
                vec[8] = Math.Clamp(hasAud, 0f, 1f);
                vec[9] = Math.Clamp(hasMus, 0f, 1f);
                vec[10] = Math.Clamp(meanVal, -1f, 1f);
                vec[11] = Math.Clamp(srcNorm, 0f, 1f);
                vec[12] = Math.Clamp(hasProp, 0f, 1f);
                vec[13] = Math.Clamp((float)Math.Tanh(meanY), -1f, 1f);
                vec[14] = Math.Clamp(_relations.Count / 16f, 0f, 1f);
                vec[15] = Math.Clamp(_wetwareModulation[15], -1f, 1f);
            }
            else
            {
                // 40D structured layout: Visual[0..7], Auditory[8..15], Spatial[16..23], Semantic[24..31], Sensorimotor[32..39]
                // Pack structured numeric SensoryCanvasPayload channels when available alongside contextual priors.
                SensoryCanvasPayload pay = latest?.Sensory ?? (_entities.Count > 0 ? _entities[_entities.Count - 1].Sensory : null);
                if (pay != null && pay.HasStructuredContent)
                {
                    for (int i = 0; i < 6; i++)
                        vec[i] = Math.Clamp((pay.VisualPatch[i * 2] + pay.VisualPatch[i * 2 + 1]) * 0.5f, -1f, 1f);
                    vec[6] = Math.Clamp(meanSal, -1f, 1f);
                    vec[7] = Math.Clamp(srcNorm, 0f, 1f);

                    for (int i = 0; i < 6; i++)
                        vec[8 + i] = Math.Clamp(pay.AuditorySpectrum[i], -1f, 1f);
                    vec[14] = Math.Clamp(hasAud, 0f, 1f);
                    vec[15] = Math.Clamp(hasMus, 0f, 1f);

                    for (int i = 0; i < 6; i++)
                        vec[16 + i] = Math.Clamp(pay.SpatialOccupancy[i], -1f, 1f);
                    vec[22] = Math.Clamp((float)Math.Tanh(meanX * 0.2f), -1f, 1f);
                    vec[23] = Math.Clamp((float)Math.Tanh(meanZ * 0.2f), -1f, 1f);

                    for (int i = 0; i < 6; i++)
                        vec[24 + i] = Math.Clamp(pay.SemanticSignature[i], -1f, 1f);
                    vec[30] = Math.Clamp(1f - meanUnc, 0f, 1f);
                    vec[31] = Math.Clamp(meanUnc, 0f, 1f);

                    for (int i = 0; i < 4; i++)
                    {
                        vec[32 + i] = Math.Clamp(pay.TactileForces[i], -1f, 1f);
                        vec[36 + i] = Math.Clamp(pay.ProprioceptivePose[i], -1f, 1f);
                    }
                }
                else
                {
                    vec[0] = Math.Clamp(meanSal, -1f, 1f);
                    vec[1] = Math.Clamp(nEnt / 16f, 0f, 1f);
                    vec[2] = Math.Clamp(srcNorm, 0f, 1f);
                    vec[8] = Math.Clamp(hasAud, 0f, 1f);
                    vec[9] = Math.Clamp(hasMus, 0f, 1f);
                    vec[10] = Math.Clamp(meanVal, -1f, 1f);
                    vec[16] = Math.Clamp((float)Math.Tanh(meanX * 0.2f), -1f, 1f);
                    vec[17] = Math.Clamp((float)Math.Tanh(meanY * 0.2f), -1f, 1f);
                    vec[18] = Math.Clamp((float)Math.Tanh(meanZ * 0.2f), -1f, 1f);
                    vec[19] = Math.Clamp(_relations.Count / 16f, 0f, 1f);
                    vec[24] = Math.Clamp(assocStrength, -1f, 1f);
                    vec[25] = Math.Clamp(1f - meanUnc, 0f, 1f);
                    vec[26] = Math.Clamp(meanUnc, 0f, 1f);
                    vec[32] = Math.Clamp(hasTac, 0f, 1f);
                    vec[33] = Math.Clamp(hasProp, 0f, 1f);
                }
            }
            return vec;
        }

        /// <summary>
        /// Incorporates only causally delivered decoded Wetware representation back into the canvas.
        /// Never accesses undelivered packets directly.
        /// </summary>
        public void ApplyWetwareCallosumFeedback(float[] wetwareDecoded, string representationId, float completeness, long simMs)
        {
            if (wetwareDecoded == null || completeness <= 0f) return;
            LastCallosumRepresentationId = representationId ?? "";
            LastCallosumCompleteness = Math.Clamp(completeness, 0f, 1f);
            LastUpdatedMs = simMs;

            int len = Math.Min(_wetwareModulation.Length, wetwareDecoded.Length);
            for (int i = 0; i < len; i++)
                _wetwareModulation[i] = wetwareDecoded[i];
        }

        public List<CanvasEntityNode> QueryBySourceKind(CanvasSourceKind kind)
            => _entities.Where(e => e.SourceKind == kind).Select(e => e.Clone()).ToList();

        void UpsertEntity(CanvasEntityNode node)
        {
            LastUpdatedMs = Math.Max(LastUpdatedMs, node.TimestampMs);
            for (int i = 0; i < _entities.Count; i++)
            {
                if (string.Equals(_entities[i].EntityId, node.EntityId, StringComparison.Ordinal))
                {
                    _entities[i] = node;
                    return;
                }
            }
            if (_entities.Count >= MaxEntities) _entities.RemoveAt(0);
            _entities.Add(node);
        }

        void AppendFrame(
            CanvasSourceKind src, string entId, string summary,
            string audioCue, string musicalCue, string tactileCue, string proprioceptiveCue,
            float uncertainty, float valence, long simMs, SensoryCanvasPayload sensory = null)
        {
            LastUpdatedMs = Math.Max(LastUpdatedMs, simMs);
            if (_frames.Count >= MaxFrames) _frames.RemoveAt(0);
            _frames.Add(new CanvasTemporalFrame
            {
                SequenceIndex = _nextSeq++,
                TimestampMs = simMs,
                SourceKind = src,
                EntityId = entId ?? "",
                Summary = summary ?? "",
                AudioCue = audioCue ?? "",
                MusicalCue = musicalCue ?? "",
                TactileCue = tactileCue ?? "",
                ProprioceptiveCue = proprioceptiveCue ?? "",
                Uncertainty = Math.Clamp(uncertainty, 0f, 1f),
                EmotionalValence = Math.Clamp(valence, -1f, 1f),
                Sensory = sensory != null ? sensory.Clone() : new SensoryCanvasPayload()
            });
        }

        public SharedMentalCanvasReadOnlySnapshot CaptureReadOnlySnapshot()
        {
            float sumUnc = 0f;
            for (int i = 0; i < _entities.Count; i++) sumUnc += _entities[i].Uncertainty;
            return new SharedMentalCanvasReadOnlySnapshot
            {
                FocusSourceKind = FocusSourceKind,
                EntityCount = _entities.Count,
                RelationCount = _relations.Count,
                TemporalFrameCount = _frames.Count,
                AssociationCount = _associations.Count,
                LastCallosumRepresentationId = LastCallosumRepresentationId ?? "",
                LastCallosumCompleteness = LastCallosumCompleteness,
                MeanUncertainty = _entities.Count > 0 ? sumUnc / _entities.Count : 0f,
                Entities = _entities.Select(e => e.Clone()).ToList(),
                Relations = _relations.Select(r => r.Clone()).ToList(),
                Frames = _frames.Select(f => f.Clone()).ToList(),
                Associations = _associations.Select(a => a.Clone()).ToList()
            };
        }

        public Dictionary<string, object> ToData()
        {
            var mod = new List<object>(40);
            for (int i = 0; i < _wetwareModulation.Length; i++) mod.Add(_wetwareModulation[i]);
            return new Dictionary<string, object>
            {
                { "focus", (int)FocusSourceKind },
                { "repId", LastCallosumRepresentationId ?? "" },
                { "comp", LastCallosumCompleteness },
                { "lastMs", LastUpdatedMs },
                { "nextSeq", _nextSeq },
                { "entities", _entities.Select(e => (object)e.ToData()).ToList() },
                { "relations", _relations.Select(r => (object)r.ToData()).ToList() },
                { "frames", _frames.Select(f => (object)f.ToData()).ToList() },
                { "associations", _associations.Select(a => (object)a.ToData()).ToList() },
                { "wetMod", mod }
            };
        }

        public static SharedMentalCanvas FromData(Dictionary<string, object> d)
        {
            var c = new SharedMentalCanvas
            {
                FocusSourceKind = d.TryGetValue("focus", out var f) ? (CanvasSourceKind)MiniJson.AsInt(f) : CanvasSourceKind.ObservedReality,
                LastCallosumRepresentationId = d.TryGetValue("repId", out var r) ? MiniJson.AsString(r) : "",
                LastCallosumCompleteness = d.TryGetValue("comp", out var cp) ? MiniJson.AsFloat(cp) : 0f,
                LastUpdatedMs = d.TryGetValue("lastMs", out var lm) ? Convert.ToInt64(lm, CultureInfo.InvariantCulture) : 0L,
                _nextSeq = d.TryGetValue("nextSeq", out var ns) ? MiniJson.AsInt(ns) : 1
            };
            if (d.TryGetValue("entities", out var ents) && ents != null)
                foreach (var row in MiniJson.AsArray(ents)) c._entities.Add(CanvasEntityNode.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("relations", out var rels) && rels != null)
                foreach (var row in MiniJson.AsArray(rels)) c._relations.Add(CanvasSpatialRelation.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("frames", out var frms) && frms != null)
                foreach (var row in MiniJson.AsArray(frms)) c._frames.Add(CanvasTemporalFrame.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("associations", out var assocs) && assocs != null)
                foreach (var row in MiniJson.AsArray(assocs)) c._associations.Add(CanvasAssociationLink.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("wetMod", out var wm) && wm != null)
            {
                var arr = MiniJson.AsArray(wm);
                for (int i = 0; i < Math.Min(c._wetwareModulation.Length, arr.Count); i++)
                    c._wetwareModulation[i] = MiniJson.AsFloat(arr[i]);
            }
            return c;
        }
    }
}
