using System;
using System.Collections.Generic;
using System.IO;
using DreamMachine.Util;

namespace DreamMachine.Wetware
{
    public sealed class LiveSynapse
    {
        public int PreIndex;
        public int PostIndex;
        public int SynapseCount;
        public NeurotransmitterKind Neurotransmitter;
        public sbyte Sign;
        public float Weight;
        public float Eligibility;
        public long LastEligibilityMs;
        public bool IsOriginalBiological;
        public bool IsSprouted;
        public bool IsPruned;
        public int LowActivitySteps;
    }

    /// <summary>
    /// Developmentally plastic spiking connectome backend implementing INeuralSubstrateBackend.
    /// Supports unmodified biological reference subnetworks, degree-matched randomized controls,
    /// species-independent humanoid-adapted scaffolds, and experience-dependent synaptic
    /// strengthening, weakening, pruning, sprouting, and homeostatic adaptation.
    /// </summary>
    public sealed class ConnectomeSubstrateBackend : INeuralSubstrateBackend
    {
        const uint MagicHeader = 0x4D544E43u; // "CNTM"
        const int BinaryVersion = 1;
        const float TargetFiringRate = 0.08f;

        readonly int _seed;
        readonly ConnectomeManifest _manifest;
        readonly ConnectomeNeuron[] _neurons;
        readonly List<string> _strippedLabels;
        readonly List<LiveSynapse> _synapses;
        readonly List<int>[] _outgoingByPre;
        readonly HashSet<long> _activeEdgeKeys;

        readonly float[] _voltage;
        readonly float[] _rateEma;
        readonly float[] _homeostaticBias;
        readonly float[] _current;
        readonly byte[] _refractory;
        int[] _previousSpikes;
        int[] _nextSpikes;
        int _previousSpikeCount;
        float _modulatoryDrive;
        int _plasticityCycleCount;

        public int Neurons => _neurons.Length;
        public int Connections
        {
            get
            {
                int active = 0;
                for (int i = 0; i < _synapses.Count; i++)
                {
                    if (!_synapses[i].IsPruned) active++;
                }
                return active;
            }
        }
        public long ElapsedMilliseconds { get; private set; }
        public int SpikesLastStep => _previousSpikeCount;
        public bool Plastic { get; }
        public bool IsSpeciesAdapted { get; }
        public bool DevelopmentalPlasticityEnabled { get; }
        public ConnectomeManifest Manifest => _manifest;
        public IReadOnlyList<string> StrippedSpeciesSpecificLabels => _strippedLabels;
        public int OriginalBiologicalEdgeCount { get; }
        public int PrunedEdgeCount { get; private set; }
        public int SproutedEdgeCount { get; private set; }
        public int PlasticityCycleCount => _plasticityCycleCount;

        public int OriginalBiologicalEdgesRemaining
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _synapses.Count; i++)
                {
                    LiveSynapse s = _synapses[i];
                    if (s.IsOriginalBiological && !s.IsPruned) count++;
                }
                return count;
            }
        }

        public float MeanActiveWeight
        {
            get
            {
                float sum = 0f;
                int count = 0;
                for (int i = 0; i < _synapses.Count; i++)
                {
                    if (!_synapses[i].IsPruned)
                    {
                        sum += _synapses[i].Weight;
                        count++;
                    }
                }
                return count == 0 ? 0f : sum / count;
            }
        }

        public ConnectomeSubstrateBackend(
            ConnectomeGraph sourceGraph,
            int seed,
            bool plastic,
            bool developmentalPlasticity)
        {
            if (sourceGraph == null) throw new ArgumentNullException(nameof(sourceGraph));
            if (sourceGraph.Neurons.Count == 0)
                throw new ArgumentException("Connectome graph must contain at least one neuron.", nameof(sourceGraph));

            _seed = seed;
            Plastic = plastic;
            IsSpeciesAdapted = sourceGraph.IsSpeciesAdapted;
            DevelopmentalPlasticityEnabled = plastic && developmentalPlasticity;
            _manifest = sourceGraph.Manifest.Clone();
            _strippedLabels = new List<string>(sourceGraph.StrippedSpeciesSpecificLabels);

            int nCount = sourceGraph.Neurons.Count;
            _neurons = new ConnectomeNeuron[nCount];
            _outgoingByPre = new List<int>[nCount];
            for (int i = 0; i < nCount; i++)
            {
                _neurons[i] = sourceGraph.Neurons[i].Clone();
                _neurons[i].LocalIndex = i;
                _outgoingByPre[i] = new List<int>();
            }

            _voltage = new float[nCount];
            _rateEma = new float[nCount];
            _homeostaticBias = new float[nCount];
            _current = new float[nCount];
            _refractory = new byte[nCount];
            _previousSpikes = new int[nCount];
            _nextSpikes = new int[nCount];

            _synapses = new List<LiveSynapse>(sourceGraph.Edges.Count);
            _activeEdgeKeys = new HashSet<long>();
            int origBio = 0;
            var jitterRng = new SeededRandom(seed ^ 0x22911F);

            for (int i = 0; i < sourceGraph.Edges.Count; i++)
            {
                ConnectomeEdge e = sourceGraph.Edges[i];
                if (e.PreIndex < 0 || e.PreIndex >= nCount || e.PostIndex < 0 || e.PostIndex >= nCount)
                    continue;
                if (e.PreIndex == e.PostIndex) continue;

                long key = MakeEdgeKey(e.PreIndex, e.PostIndex);
                if (!_activeEdgeKeys.Add(key)) continue;

                float initWeight = Math.Clamp(e.BaseWeight + jitterRng.Range(-0.015f, 0.015f), 0.05f, 1.5f);
                var syn = new LiveSynapse
                {
                    PreIndex = e.PreIndex,
                    PostIndex = e.PostIndex,
                    SynapseCount = e.SynapseCount,
                    Neurotransmitter = e.Neurotransmitter,
                    Sign = e.Sign,
                    Weight = initWeight,
                    Eligibility = 0f,
                    LastEligibilityMs = 0L,
                    IsOriginalBiological = e.IsOriginalBiological,
                    IsSprouted = false,
                    IsPruned = false,
                    LowActivitySteps = 0
                };
                int synIdx = _synapses.Count;
                _synapses.Add(syn);
                _outgoingByPre[e.PreIndex].Add(synIdx);
                if (e.IsOriginalBiological) origBio++;
            }

            OriginalBiologicalEdgeCount = origBio;
        }

        ConnectomeSubstrateBackend(
            int seed,
            bool plastic,
            bool isSpeciesAdapted,
            bool developmentalPlasticity,
            ConnectomeManifest manifest,
            List<string> strippedLabels,
            ConnectomeNeuron[] neurons,
            List<LiveSynapse> synapses,
            int originalBiologicalEdgeCount,
            int prunedEdgeCount,
            int sproutedEdgeCount,
            long elapsedMilliseconds,
            int spikesLastStep,
            int plasticityCycleCount,
            float modulatoryDrive,
            float[] voltage,
            float[] rateEma,
            float[] homeostaticBias,
            byte[] refractory,
            int[] previousSpikes)
        {
            _seed = seed;
            Plastic = plastic;
            IsSpeciesAdapted = isSpeciesAdapted;
            DevelopmentalPlasticityEnabled = developmentalPlasticity;
            _manifest = manifest;
            _strippedLabels = strippedLabels;
            _neurons = neurons;
            _synapses = synapses;
            OriginalBiologicalEdgeCount = originalBiologicalEdgeCount;
            PrunedEdgeCount = prunedEdgeCount;
            SproutedEdgeCount = sproutedEdgeCount;
            ElapsedMilliseconds = elapsedMilliseconds;
            _previousSpikeCount = spikesLastStep;
            _plasticityCycleCount = plasticityCycleCount;
            _modulatoryDrive = modulatoryDrive;
            _voltage = voltage;
            _rateEma = rateEma;
            _homeostaticBias = homeostaticBias;
            _refractory = refractory;
            _current = new float[neurons.Length];
            _previousSpikes = previousSpikes;
            _nextSpikes = new int[neurons.Length];

            _outgoingByPre = new List<int>[neurons.Length];
            for (int i = 0; i < neurons.Length; i++)
                _outgoingByPre[i] = new List<int>();
            _activeEdgeKeys = new HashSet<long>();
            for (int i = 0; i < _synapses.Count; i++)
            {
                LiveSynapse s = _synapses[i];
                _outgoingByPre[s.PreIndex].Add(i);
                if (!s.IsPruned)
                    _activeEdgeKeys.Add(MakeEdgeKey(s.PreIndex, s.PostIndex));
            }
        }

        public void StepMillisecond(float body, float sensory, float cultural, float social)
        {
            float c0 = ClampDrive(body);
            float c1 = ClampDrive(sensory);
            float c2 = ClampDrive(cultural);
            float c3 = ClampDrive(social);
            ElapsedMilliseconds = checked(ElapsedMilliseconds + 1L);

            float modulatorySpikes = 0f;
            int nCount = _neurons.Length;

            // Propagate previous millisecond spikes through active directed synapses.
            for (int i = 0; i < _previousSpikeCount; i++)
            {
                int pre = _previousSpikes[i];
                if (_neurons[pre].FunctionalRole == ConnectomeFunctionalRole.Modulatory)
                    modulatorySpikes += 1f;

                List<int> outEdges = _outgoingByPre[pre];
                for (int k = 0; k < outEdges.Count; k++)
                {
                    LiveSynapse syn = _synapses[outEdges[k]];
                    if (syn.IsPruned) continue;
                    if (syn.Sign != 0)
                    {
                        _current[syn.PostIndex] += syn.Sign * syn.Weight * 0.65f;
                    }
                    else
                    {
                        // Monoaminergic/modulatory projections adjust local membrane excitability gently.
                        _current[syn.PostIndex] += syn.Weight * 0.14f;
                    }
                }
            }

            _modulatoryDrive = _modulatoryDrive * 0.96f + Math.Clamp(modulatorySpikes * 0.15f + c3 * 0.04f, 0f, 1f);

            int nextCount = 0;
            for (int i = 0; i < nCount; i++)
            {
                ConnectomeNeuron n = _neurons[i];
                int inChan = IsSpeciesAdapted && n.HumanoidInputChannel >= 0
                    ? n.HumanoidInputChannel
                    : (!IsSpeciesAdapted ? (i * 4 / nCount) : -1);

                float drive;
                if (inChan == 0) drive = c0;
                else if (inChan == 1) drive = c1;
                else if (inChan == 2) drive = c2;
                else if (inChan == 3) drive = c3;
                else drive = 0.0f;

                float exogenous = inChan >= 0 ? drive * 0.21f : 0.032f;
                float arrival = _current[i];
                _current[i] = 0f;

                _rateEma[i] *= 0.985f;

                // Homeostatic firing-rate regulation bounds drift cleanly without external intervention.
                _homeostaticBias[i] = Math.Clamp(
                    _homeostaticBias[i] + 0.00045f * (_rateEma[i] - TargetFiringRate),
                    -0.24f,
                    0.34f);

                if (_refractory[i] > 0)
                {
                    _refractory[i]--;
                    continue;
                }

                _voltage[i] = Math.Max(-1.0f, _voltage[i] * 0.90f + exogenous + arrival);
                float threshold = 0.92f + _homeostaticBias[i] + _rateEma[i] * 0.35f;
                if (_voltage[i] < threshold)
                    continue;

                _nextSpikes[nextCount++] = i;
                _voltage[i] = 0f;
                _refractory[i] = 3;
                _rateEma[i] += 0.016f;
            }

            if (Plastic)
            {
                float modScale = 1f + Math.Clamp(_modulatoryDrive, 0f, 1.5f);
                for (int i = 0; i < _previousSpikeCount; i++)
                {
                    int pre = _previousSpikes[i];
                    List<int> outEdges = _outgoingByPre[pre];
                    for (int k = 0; k < outEdges.Count; k++)
                    {
                        LiveSynapse syn = _synapses[outEdges[k]];
                        if (syn.IsPruned) continue;
                        float decayed = DecayedEligibility(syn);
                        float postActivity = _rateEma[syn.PostIndex] + 0.05f;
                        syn.Eligibility = Math.Min(2.5f, decayed + postActivity * modScale);
                        syn.LastEligibilityMs = ElapsedMilliseconds;
                    }
                }
            }

            int[] tmp = _previousSpikes;
            _previousSpikes = _nextSpikes;
            _nextSpikes = tmp;
            _previousSpikeCount = nextCount;
        }

        public float PopulationRate(int population)
        {
            int targetChannel = population & 3;
            int nCount = _neurons.Length;
            float sum = 0f;
            int count = 0;

            if (IsSpeciesAdapted)
            {
                for (int i = 0; i < nCount; i++)
                {
                    if (_neurons[i].HumanoidOutputChannel == targetChannel)
                    {
                        sum += _rateEma[i];
                        count++;
                    }
                }
            }

            if (count == 0)
            {
                int start = targetChannel * nCount / 4;
                int end = (targetChannel + 1) * nCount / 4;
                for (int i = start; i < end; i++)
                {
                    sum += _rateEma[i];
                    count++;
                }
            }

            return count == 0 ? 0f : sum / count;
        }

        public void ApplyOutcome(float signedOutcome)
        {
            if (!Plastic || float.IsNaN(signedOutcome) || float.IsInfinity(signedOutcome))
                return;

            float delta = Math.Clamp(signedOutcome, -1f, 1f);
            float lr = 0.035f;
            float modBoost = 1f + Math.Clamp(_modulatoryDrive * 0.5f, 0f, 0.75f);

            for (int i = 0; i < _synapses.Count; i++)
            {
                LiveSynapse syn = _synapses[i];
                if (syn.IsPruned) continue;

                float elig = DecayedEligibility(syn);
                syn.Eligibility = elig;
                syn.LastEligibilityMs = ElapsedMilliseconds;

                if (elig > 0.001f)
                {
                    float wDelta = lr * delta * modBoost * Math.Min(1.5f, elig);
                    syn.Weight = Math.Clamp(syn.Weight + wDelta, 0.015f, 2.0f);
                    syn.LowActivitySteps = 0;
                }
                else
                {
                    if (DevelopmentalPlasticityEnabled)
                        syn.Weight = Math.Max(0.015f, syn.Weight - 0.009f);
                    syn.LowActivitySteps++;
                }
            }

            _plasticityCycleCount++;
            if (DevelopmentalPlasticityEnabled)
                ApplyStructuralPlasticity(delta);
        }

        void ApplyStructuralPlasticity(float signedOutcome)
        {
            // 1. Prune up to 2 persistently inactive / weakened synapses per cycle without isolating neurons.
            int[] outDegree = new int[_neurons.Length];
            int[] inDegree = new int[_neurons.Length];
            for (int i = 0; i < _synapses.Count; i++)
            {
                LiveSynapse s = _synapses[i];
                if (!s.IsPruned)
                {
                    outDegree[s.PreIndex]++;
                    inDegree[s.PostIndex]++;
                }
            }

            int prunedThisCycle = 0;
            for (int i = 0; i < _synapses.Count && prunedThisCycle < 2; i++)
            {
                int idx = (_plasticityCycleCount * 17 + i) % _synapses.Count;
                LiveSynapse s = _synapses[idx];
                if (s.IsPruned) continue;
                if (outDegree[s.PreIndex] <= 1 || inDegree[s.PostIndex] <= 1) continue;

                bool weak = s.Weight <= 0.075f || s.LowActivitySteps >= 3;
                if (!weak) continue;

                s.IsPruned = true;
                _activeEdgeKeys.Remove(MakeEdgeKey(s.PreIndex, s.PostIndex));
                outDegree[s.PreIndex]--;
                inDegree[s.PostIndex]--;
                PrunedEdgeCount++;
                prunedThisCycle++;
            }

            // 2. Sprout up to 2 activity-correlated connections within a bounded developmental budget.
            int maxTotalSynapses = Math.Max(OriginalBiologicalEdgeCount + 48, (int)(OriginalBiologicalEdgeCount * 1.45f));
            if (_synapses.Count >= maxTotalSynapses) return;

            int nCount = _neurons.Length;
            int sproutedThisCycle = 0;
            for (int attempt = 0; attempt < 24 && sproutedThisCycle < 2; attempt++)
            {
                int pre = Math.Abs((_seed * 31 + _plasticityCycleCount * 13 + attempt * 7) % nCount);
                int post = Math.Abs((_seed * 19 + _plasticityCycleCount * 29 + attempt * 11) % nCount);
                if (pre == post || outDegree[pre] >= 24) continue;

                long key = MakeEdgeKey(pre, post);
                if (_activeEdgeKeys.Contains(key)) continue;

                float coActivity = (_rateEma[pre] + 0.01f) * (_rateEma[post] + 0.01f);
                if (coActivity < 0.0005f && attempt < 16) continue;

                ConnectomeNeuron src = _neurons[pre];
                float initialWeight = Math.Clamp(0.14f + 0.06f * Math.Abs(signedOutcome) + coActivity * 0.5f, 0.10f, 0.35f);
                var sprout = new LiveSynapse
                {
                    PreIndex = pre,
                    PostIndex = post,
                    SynapseCount = 1,
                    Neurotransmitter = src.Neurotransmitter,
                    Sign = src.Sign,
                    Weight = initialWeight,
                    Eligibility = 0.05f,
                    LastEligibilityMs = ElapsedMilliseconds,
                    IsOriginalBiological = false,
                    IsSprouted = true,
                    IsPruned = false,
                    LowActivitySteps = 0
                };
                int synIdx = _synapses.Count;
                _synapses.Add(sprout);
                _outgoingByPre[pre].Add(synIdx);
                _activeEdgeKeys.Add(key);
                outDegree[pre]++;
                SproutedEdgeCount++;
                sproutedThisCycle++;
            }
        }

        public float StructuralDivergenceFrom(ConnectomeSubstrateBackend other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));

            var mapA = BuildActiveWeightMap();
            var mapB = other.BuildActiveWeightMap();
            float totalDiff = 0f;
            int union = 0;

            foreach (KeyValuePair<long, float> kv in mapA)
            {
                union++;
                if (mapB.TryGetValue(kv.Key, out float otherW))
                    totalDiff += Math.Abs(kv.Value - otherW);
                else
                    totalDiff += kv.Value;
            }

            foreach (KeyValuePair<long, float> kv in mapB)
            {
                if (!mapA.ContainsKey(kv.Key))
                {
                    union++;
                    totalDiff += kv.Value;
                }
            }

            return union == 0 ? 0f : totalDiff / union;
        }

        Dictionary<long, float> BuildActiveWeightMap()
        {
            var map = new Dictionary<long, float>(_synapses.Count);
            for (int i = 0; i < _synapses.Count; i++)
            {
                LiveSynapse s = _synapses[i];
                if (!s.IsPruned)
                    map[MakeEdgeKey(s.PreIndex, s.PostIndex)] = s.Weight;
            }
            return map;
        }

        public byte[] CaptureState()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(MagicHeader);
                w.Write(BinaryVersion);
                w.Write(_seed);
                w.Write(Plastic);
                w.Write(IsSpeciesAdapted);
                w.Write(DevelopmentalPlasticityEnabled);
                w.Write(OriginalBiologicalEdgeCount);
                w.Write(PrunedEdgeCount);
                w.Write(SproutedEdgeCount);
                w.Write(ElapsedMilliseconds);
                w.Write(_previousSpikeCount);
                w.Write(_plasticityCycleCount);
                w.Write(_modulatoryDrive);

                w.Write(_manifest.DatasetName ?? "");
                w.Write(_manifest.DatasetVersion ?? "");
                w.Write(_manifest.Sha256 ?? "");
                w.Write((byte)_manifest.ProvenanceKind);
                w.Write(_manifest.Attribution ?? "");
                w.Write(_manifest.SourceRegions ?? "");
                WriteStringList(w, _manifest.KnownAssumptions);
                WriteStringList(w, _manifest.UnknownParameters);
                WriteStringList(w, _strippedLabels);

                w.Write(_neurons.Length);
                for (int i = 0; i < _neurons.Length; i++)
                {
                    ConnectomeNeuron n = _neurons[i];
                    w.Write(n.ExternalRootId);
                    w.Write(n.Region ?? "");
                    w.Write(n.CellClass ?? "");
                    w.Write((byte)n.Neurotransmitter);
                    w.Write(n.Sign);
                    w.Write((byte)n.FunctionalRole);
                    w.Write(n.HumanoidInputChannel);
                    w.Write(n.HumanoidOutputChannel);
                    w.Write(_voltage[i]);
                    w.Write(_rateEma[i]);
                    w.Write(_homeostaticBias[i]);
                    w.Write(_refractory[i]);
                }

                for (int i = 0; i < _previousSpikeCount; i++)
                    w.Write(_previousSpikes[i]);

                w.Write(_synapses.Count);
                for (int i = 0; i < _synapses.Count; i++)
                {
                    LiveSynapse s = _synapses[i];
                    w.Write(s.PreIndex);
                    w.Write(s.PostIndex);
                    w.Write(s.SynapseCount);
                    w.Write((byte)s.Neurotransmitter);
                    w.Write(s.Sign);
                    w.Write(s.Weight);
                    w.Write(s.Eligibility);
                    w.Write(s.LastEligibilityMs);
                    w.Write(s.IsOriginalBiological);
                    w.Write(s.IsSprouted);
                    w.Write(s.IsPruned);
                    w.Write(s.LowActivitySteps);
                }

                w.Flush();
                return ms.ToArray();
            }
        }

        public static ConnectomeSubstrateBackend RestoreState(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                throw new InvalidDataException("Empty connectome substrate checkpoint.");

            using (var ms = new MemoryStream(bytes, writable: false))
            using (var r = new BinaryReader(ms))
            {
                uint magic = r.ReadUInt32();
                if (magic != MagicHeader)
                    throw new InvalidDataException("Invalid connectome substrate magic header.");
                int version = r.ReadInt32();
                if (version != BinaryVersion)
                    throw new InvalidDataException("Unsupported connectome substrate binary version.");

                int seed = r.ReadInt32();
                bool plastic = r.ReadBoolean();
                bool isSpeciesAdapted = r.ReadBoolean();
                bool devPlasticity = r.ReadBoolean();
                int origBioEdges = r.ReadInt32();
                int prunedCount = r.ReadInt32();
                int sproutedCount = r.ReadInt32();
                long elapsedMs = r.ReadInt64();
                int spikesLastStep = r.ReadInt32();
                int plasticityCycles = r.ReadInt32();
                float modulatoryDrive = r.ReadSingle();

                var manifest = new ConnectomeManifest
                {
                    DatasetName = r.ReadString(),
                    DatasetVersion = r.ReadString(),
                    Sha256 = r.ReadString(),
                    ProvenanceKind = (ConnectomeProvenanceKind)r.ReadByte(),
                    Attribution = r.ReadString(),
                    SourceRegions = r.ReadString(),
                    KnownAssumptions = ReadStringList(r),
                    UnknownParameters = ReadStringList(r)
                };
                List<string> strippedLabels = ReadStringList(r);

                int nCount = r.ReadInt32();
                if (nCount <= 0 || nCount > 200_000)
                    throw new InvalidDataException("Out-of-range connectome neuron count.");

                var neurons = new ConnectomeNeuron[nCount];
                var voltage = new float[nCount];
                var rateEma = new float[nCount];
                var homeoBias = new float[nCount];
                var refractory = new byte[nCount];

                for (int i = 0; i < nCount; i++)
                {
                    neurons[i] = new ConnectomeNeuron
                    {
                        ExternalRootId = r.ReadInt64(),
                        LocalIndex = i,
                        Region = r.ReadString(),
                        CellClass = r.ReadString(),
                        Neurotransmitter = (NeurotransmitterKind)r.ReadByte(),
                        Sign = r.ReadSByte(),
                        FunctionalRole = (ConnectomeFunctionalRole)r.ReadByte(),
                        HumanoidInputChannel = r.ReadInt32(),
                        HumanoidOutputChannel = r.ReadInt32()
                    };
                    voltage[i] = r.ReadSingle();
                    rateEma[i] = r.ReadSingle();
                    homeoBias[i] = r.ReadSingle();
                    refractory[i] = r.ReadByte();
                }

                if (spikesLastStep < 0 || spikesLastStep > nCount)
                    throw new InvalidDataException("Invalid connectome previous spike count.");
                var prevSpikes = new int[nCount];
                for (int i = 0; i < spikesLastStep; i++)
                    prevSpikes[i] = r.ReadInt32();

                int synCount = r.ReadInt32();
                if (synCount < 0 || synCount > 5_000_000)
                    throw new InvalidDataException("Out-of-range connectome synapse count.");

                var synapses = new List<LiveSynapse>(synCount);
                for (int i = 0; i < synCount; i++)
                {
                    synapses.Add(new LiveSynapse
                    {
                        PreIndex = r.ReadInt32(),
                        PostIndex = r.ReadInt32(),
                        SynapseCount = r.ReadInt32(),
                        Neurotransmitter = (NeurotransmitterKind)r.ReadByte(),
                        Sign = r.ReadSByte(),
                        Weight = r.ReadSingle(),
                        Eligibility = r.ReadSingle(),
                        LastEligibilityMs = r.ReadInt64(),
                        IsOriginalBiological = r.ReadBoolean(),
                        IsSprouted = r.ReadBoolean(),
                        IsPruned = r.ReadBoolean(),
                        LowActivitySteps = r.ReadInt32()
                    });
                }

                return new ConnectomeSubstrateBackend(
                    seed,
                    plastic,
                    isSpeciesAdapted,
                    devPlasticity,
                    manifest,
                    strippedLabels,
                    neurons,
                    synapses,
                    origBioEdges,
                    prunedCount,
                    sproutedCount,
                    elapsedMs,
                    spikesLastStep,
                    plasticityCycles,
                    modulatoryDrive,
                    voltage,
                    rateEma,
                    homeoBias,
                    refractory,
                    prevSpikes);
            }
        }

        float DecayedEligibility(LiveSynapse syn)
        {
            long elapsed = ElapsedMilliseconds - syn.LastEligibilityMs;
            if (elapsed <= 0L) return syn.Eligibility;
            if (elapsed >= 400L) return 0f;
            float factor = 1f;
            for (int i = 0; i < (int)elapsed; i++)
                factor *= 0.96f;
            return syn.Eligibility * factor;
        }

        static long MakeEdgeKey(int pre, int post) => ((long)pre << 32) | (uint)post;

        static float ClampDrive(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return 0f;
            return Math.Clamp(value, 0f, 1f);
        }

        static void WriteStringList(BinaryWriter w, List<string> list)
        {
            int count = list == null ? 0 : list.Count;
            w.Write(count);
            for (int i = 0; i < count; i++)
                w.Write(list[i] ?? "");
        }

        static List<string> ReadStringList(BinaryReader r)
        {
            int count = r.ReadInt32();
            if (count < 0 || count > 10000)
                throw new InvalidDataException("Invalid string list length in connectome state.");
            var list = new List<string>(count);
            for (int i = 0; i < count; i++)
                list.Add(r.ReadString());
            return list;
        }
    }
}
