using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using DreamMachine.Util;

namespace DreamMachine.Wetware
{
    public enum ConnectomeProvenanceKind : byte
    {
        RealFlyWireExport = 0,
        CanonicalMotifFixture = 1,
        DegreeMatchedRandomControl = 2
    }

    public enum NeurotransmitterKind : byte
    {
        Unknown = 0,
        Acetylcholine = 1,
        GABA = 2,
        Glutamate = 3,
        Dopamine = 4,
        Serotonin = 5,
        Octopamine = 6
    }

    public enum ConnectomeFunctionalRole : byte
    {
        SensoryInput = 0,
        AssociativeExpansion = 1,
        MemoryReadout = 2,
        SpatialRing = 3,
        Modulatory = 4,
        RecurrentInterneuron = 5,
        ActionSelection = 6
    }

    public sealed class ConnectomeManifest
    {
        public string DatasetName = "";
        public string DatasetVersion = "";
        public string Sha256 = "";
        public ConnectomeProvenanceKind ProvenanceKind = ConnectomeProvenanceKind.CanonicalMotifFixture;
        public string Attribution = "";
        public string SourceRegions = "";
        public List<string> KnownAssumptions = new List<string>();
        public List<string> UnknownParameters = new List<string>();

        public ConnectomeManifest Clone()
        {
            return new ConnectomeManifest
            {
                DatasetName = DatasetName ?? "",
                DatasetVersion = DatasetVersion ?? "",
                Sha256 = Sha256 ?? "",
                ProvenanceKind = ProvenanceKind,
                Attribution = Attribution ?? "",
                SourceRegions = SourceRegions ?? "",
                KnownAssumptions = new List<string>(KnownAssumptions ?? new List<string>()),
                UnknownParameters = new List<string>(UnknownParameters ?? new List<string>())
            };
        }
    }

    public sealed class ConnectomeNeuron
    {
        public long ExternalRootId;
        public int LocalIndex;
        public string Region = "";
        public string CellClass = "";
        public NeurotransmitterKind Neurotransmitter;
        public sbyte Sign;
        public ConnectomeFunctionalRole FunctionalRole;
        public int HumanoidInputChannel = -1;
        public int HumanoidOutputChannel = -1;

        public ConnectomeNeuron Clone()
        {
            return new ConnectomeNeuron
            {
                ExternalRootId = ExternalRootId,
                LocalIndex = LocalIndex,
                Region = Region ?? "",
                CellClass = CellClass ?? "",
                Neurotransmitter = Neurotransmitter,
                Sign = Sign,
                FunctionalRole = FunctionalRole,
                HumanoidInputChannel = HumanoidInputChannel,
                HumanoidOutputChannel = HumanoidOutputChannel
            };
        }
    }

    public sealed class ConnectomeEdge
    {
        public int PreIndex;
        public int PostIndex;
        public int SynapseCount;
        public NeurotransmitterKind Neurotransmitter;
        public sbyte Sign;
        public float BaseWeight;
        public bool IsOriginalBiological = true;

        public ConnectomeEdge Clone()
        {
            return new ConnectomeEdge
            {
                PreIndex = PreIndex,
                PostIndex = PostIndex,
                SynapseCount = SynapseCount,
                Neurotransmitter = Neurotransmitter,
                Sign = Sign,
                BaseWeight = BaseWeight,
                IsOriginalBiological = IsOriginalBiological
            };
        }
    }

    /// <summary>
    /// Immutable structural connectome graph used either as a raw biological reference,
    /// a degree-matched randomized control, or a species-independent humanoid-adapted scaffold.
    /// </summary>
    public sealed class ConnectomeGraph
    {
        public ConnectomeManifest Manifest { get; }
        public IReadOnlyList<ConnectomeNeuron> Neurons => _neurons;
        public IReadOnlyList<ConnectomeEdge> Edges => _edges;
        public bool IsSpeciesAdapted { get; }
        public IReadOnlyList<string> StrippedSpeciesSpecificLabels => _strippedSpeciesSpecificLabels;

        readonly List<ConnectomeNeuron> _neurons;
        readonly List<ConnectomeEdge> _edges;
        readonly List<string> _strippedSpeciesSpecificLabels;

        public ConnectomeGraph(
            ConnectomeManifest manifest,
            IEnumerable<ConnectomeNeuron> neurons,
            IEnumerable<ConnectomeEdge> edges,
            bool isSpeciesAdapted = false,
            IEnumerable<string> strippedLabels = null)
        {
            Manifest = (manifest ?? new ConnectomeManifest()).Clone();
            _neurons = new List<ConnectomeNeuron>();
            if (neurons != null)
            {
                foreach (ConnectomeNeuron n in neurons)
                    _neurons.Add(n.Clone());
            }

            _edges = new List<ConnectomeEdge>();
            if (edges != null)
            {
                foreach (ConnectomeEdge e in edges)
                    _edges.Add(e.Clone());
            }

            IsSpeciesAdapted = isSpeciesAdapted;
            _strippedSpeciesSpecificLabels = strippedLabels != null
                ? new List<string>(strippedLabels)
                : new List<string>();
        }

        public void ComputeInOutDegrees(out int[] inDegrees, out int[] outDegrees)
        {
            int count = _neurons.Count;
            inDegrees = new int[count];
            outDegrees = new int[count];
            for (int i = 0; i < _edges.Count; i++)
            {
                ConnectomeEdge edge = _edges[i];
                if (edge.PreIndex >= 0 && edge.PreIndex < count &&
                    edge.PostIndex >= 0 && edge.PostIndex < count)
                {
                    outDegrees[edge.PreIndex]++;
                    inDegrees[edge.PostIndex]++;
                }
            }
        }

        public ConnectomeGraph Clone()
        {
            return new ConnectomeGraph(Manifest, _neurons, _edges, IsSpeciesAdapted, _strippedSpeciesSpecificLabels);
        }
    }

    /// <summary>
    /// Parses FlyWire-format TSV/CSV exports with cryptographic SHA-256 verification and provenance tracking,
    /// supplies an explicitly labeled canonical MB+CX structural motif fixture when no raw export is bundled,
    /// and constructs degree-matched randomized network controls.
    /// </summary>
    public static class FlyWireConnectomeImporter
    {
        public static string ComputeSha256Hex(string text)
        {
            string normalized = (text ?? "").Replace("\r\n", "\n");
            byte[] bytes = Encoding.UTF8.GetBytes(normalized);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public static string ComputeTableBundleSha256Hex(string edgesCsvOrTsv, string neuronsCsvOrTsv)
        {
            if (string.IsNullOrEmpty(neuronsCsvOrTsv))
                return ComputeSha256Hex(edgesCsvOrTsv ?? "");
            string combined = (edgesCsvOrTsv ?? "").Replace("\r\n", "\n") + "\n" +
                              neuronsCsvOrTsv.Replace("\r\n", "\n");
            return ComputeSha256Hex(combined);
        }

        public static ConnectomeGraph ImportFromTables(
            string edgesCsvOrTsv,
            string neuronsCsvOrTsv,
            string datasetName,
            string datasetVersion,
            string attribution,
            string expectedSha256 = null)
        {
            if (string.IsNullOrWhiteSpace(edgesCsvOrTsv))
                throw new ArgumentException("Edges CSV/TSV payload is required.", nameof(edgesCsvOrTsv));

            string actualSha = ComputeTableBundleSha256Hex(edgesCsvOrTsv, neuronsCsvOrTsv);
            if (!string.IsNullOrWhiteSpace(expectedSha256) &&
                !string.Equals(actualSha, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    "FlyWire table SHA-256 mismatch: expected " + expectedSha256 + ", got " + actualSha + ".");
            }

            var neurons = new List<ConnectomeNeuron>();
            var rootToLocal = new Dictionary<long, int>();
            var regionsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(neuronsCsvOrTsv))
                ParseNeuronsTable(neuronsCsvOrTsv, neurons, rootToLocal, regionsSeen);

            var aggregatedEdges = new Dictionary<long, ConnectomeEdge>();
            ParseEdgesTable(edgesCsvOrTsv, neurons, rootToLocal, aggregatedEdges, regionsSeen);

            if (neurons.Count == 0 || aggregatedEdges.Count == 0)
                throw new InvalidDataException("Imported FlyWire table produced zero valid neurons or edges.");

            var edges = new List<ConnectomeEdge>(aggregatedEdges.Values);
            edges.Sort((a, b) =>
            {
                int cmp = a.PreIndex.CompareTo(b.PreIndex);
                return cmp != 0 ? cmp : a.PostIndex.CompareTo(b.PostIndex);
            });

            var manifest = new ConnectomeManifest
            {
                DatasetName = string.IsNullOrWhiteSpace(datasetName) ? "FlyWire Connectome Subnetwork" : datasetName,
                DatasetVersion = string.IsNullOrWhiteSpace(datasetVersion) ? "flywire-fafb-v783" : datasetVersion,
                Sha256 = actualSha,
                ProvenanceKind = ConnectomeProvenanceKind.RealFlyWireExport,
                Attribution = string.IsNullOrWhiteSpace(attribution) ? "FlyWire Connectome (CC BY 4.0)" : attribution,
                SourceRegions = string.Join(", ", regionsSeen),
                KnownAssumptions = new List<string>
                {
                    "Synapse contact counts log-compressed via 0.08 + 0.14 * ln(1 + syn_count) clamped to [0.06, 0.85].",
                    "Acetylcholine treated as excitatory (+1); GABA and Glutamate treated as inhibitory (-1 in insect CNS convention).",
                    "Monoamines (DA/SER/OCT) treated as modulatory (sign 0) influencing eligibility scaling rather than fast PSPs."
                },
                UnknownParameters = new List<string>
                {
                    "Cellular membrane capacitance, leak conductance, and resting/threshold potentials are not present in connectivity tables.",
                    "Postsynaptic receptor kinetics, axonal conduction delays, and dendritic electrotonic attenuation are unmeasured.",
                    "Basal neuromodulator concentration and glial/metabolic homeostatic setpoints are unobserved."
                }
            };

            return new ConnectomeGraph(manifest, neurons, edges, isSpeciesAdapted: false);
        }

        /// <summary>
        /// Builds a deterministic 96-neuron canonical Mushroom Body + Central Complex structural motif
        /// fixture strictly tagged as CanonicalMotifFixture (never claimed as a raw FlyWire v783 export).
        /// </summary>
        public static ConnectomeGraph BuildMushroomBodyCentralComplexFixture(int seed = 783)
        {
            var rng = new SeededRandom(seed);
            var neurons = new List<ConnectomeNeuron>(96);
            long baseRootId = 720575940600000000L + (uint)seed;

            // 12 Projection/Sensory relay neurons (neurons 0..11)
            for (int i = 0; i < 12; i++)
            {
                neurons.Add(new ConnectomeNeuron
                {
                    ExternalRootId = baseRootId + i,
                    LocalIndex = i,
                    Region = i < 6 ? "AL_olfactory_gl" : "CX_mechanosensory_relay",
                    CellClass = i < 6 ? "olfactory_pn" : "antennal_mechanosensory",
                    Neurotransmitter = NeurotransmitterKind.Acetylcholine,
                    Sign = 1,
                    FunctionalRole = ConnectomeFunctionalRole.SensoryInput
                });
            }

            // 32 Mushroom Body Kenyon-like associative expansion neurons (neurons 12..43)
            for (int i = 0; i < 32; i++)
            {
                neurons.Add(new ConnectomeNeuron
                {
                    ExternalRootId = baseRootId + 12 + i,
                    LocalIndex = 12 + i,
                    Region = "MB_CA",
                    CellClass = "KC_associative",
                    Neurotransmitter = NeurotransmitterKind.Acetylcholine,
                    Sign = 1,
                    FunctionalRole = ConnectomeFunctionalRole.AssociativeExpansion
                });
            }

            // 8 Mushroom Body Output-like readout neurons (neurons 44..51)
            for (int i = 0; i < 8; i++)
            {
                bool inhibitory = i % 2 == 1;
                neurons.Add(new ConnectomeNeuron
                {
                    ExternalRootId = baseRootId + 44 + i,
                    LocalIndex = 44 + i,
                    Region = "MB_ML",
                    CellClass = "MBON_readout",
                    Neurotransmitter = inhibitory ? NeurotransmitterKind.GABA : NeurotransmitterKind.Acetylcholine,
                    Sign = (sbyte)(inhibitory ? -1 : 1),
                    FunctionalRole = ConnectomeFunctionalRole.MemoryReadout
                });
            }

            // 8 Dopaminergic modulatory neurons (neurons 52..59)
            for (int i = 0; i < 8; i++)
            {
                neurons.Add(new ConnectomeNeuron
                {
                    ExternalRootId = baseRootId + 52 + i,
                    LocalIndex = 52 + i,
                    Region = "MB_DAN",
                    CellClass = "PAM_PPL_modulatory",
                    Neurotransmitter = NeurotransmitterKind.Dopamine,
                    Sign = 0,
                    FunctionalRole = ConnectomeFunctionalRole.Modulatory
                });
            }

            // 16 Central Complex EPG-like spatial ring neurons (neurons 60..75)
            for (int i = 0; i < 16; i++)
            {
                neurons.Add(new ConnectomeNeuron
                {
                    ExternalRootId = baseRootId + 60 + i,
                    LocalIndex = 60 + i,
                    Region = "CX_EB",
                    CellClass = "EPG_compass_ring",
                    Neurotransmitter = NeurotransmitterKind.Acetylcholine,
                    Sign = 1,
                    FunctionalRole = ConnectomeFunctionalRole.SpatialRing
                });
            }

            // 8 GABA/Glutamate recurrent opponent interneurons (CX Delta7 & MB APL motifs, neurons 76..83)
            for (int i = 0; i < 8; i++)
            {
                neurons.Add(new ConnectomeNeuron
                {
                    ExternalRootId = baseRootId + 76 + i,
                    LocalIndex = 76 + i,
                    Region = i < 4 ? "CX_PB" : "MB_APL",
                    CellClass = i < 4 ? "Delta7_opponent" : "APL_gain_control",
                    Neurotransmitter = i % 2 == 0 ? NeurotransmitterKind.GABA : NeurotransmitterKind.Glutamate,
                    Sign = -1,
                    FunctionalRole = ConnectomeFunctionalRole.RecurrentInterneuron
                });
            }

            // 12 Central Complex PFL-like action-selection neurons (neurons 84..95)
            for (int i = 0; i < 12; i++)
            {
                neurons.Add(new ConnectomeNeuron
                {
                    ExternalRootId = baseRootId + 84 + i,
                    LocalIndex = 84 + i,
                    Region = "CX_FB",
                    CellClass = i < 6 ? "PFL_wing_steering_premotor" : "PFL_proboscis_approach",
                    Neurotransmitter = NeurotransmitterKind.Acetylcholine,
                    Sign = 1,
                    FunctionalRole = ConnectomeFunctionalRole.ActionSelection
                });
            }

            var edgeMap = new Dictionary<long, ConnectomeEdge>();

            void AddEdge(int pre, int post, int synCount)
            {
                if (pre == post) return;
                long key = ((long)pre << 32) | (uint)post;
                if (edgeMap.ContainsKey(key)) return;
                ConnectomeNeuron src = neurons[pre];
                float weight = SynapseCountToWeight(synCount);
                edgeMap[key] = new ConnectomeEdge
                {
                    PreIndex = pre,
                    PostIndex = post,
                    SynapseCount = synCount,
                    Neurotransmitter = src.Neurotransmitter,
                    Sign = src.Sign,
                    BaseWeight = weight,
                    IsOriginalBiological = true
                };
            }

            // 1. SensoryInput (0..11) -> sparse divergent Kenyon cells (12..43)
            for (int kc = 12; kc < 44; kc++)
            {
                for (int k = 0; k < 5; k++)
                {
                    int pn = (kc * 3 + k * 5 + rng.NextInt(3)) % 12;
                    AddEdge(pn, kc, 4 + rng.NextInt(9));
                }
            }

            // 2. AssociativeExpansion (12..43) -> MemoryReadout (44..51)
            for (int mbon = 44; mbon < 52; mbon++)
            {
                int mbonLocal = mbon - 44;
                for (int kc = 12; kc < 44; kc++)
                {
                    if ((kc + mbonLocal) % 2 == 0 || rng.NextInt(4) == 0)
                        AddEdge(kc, mbon, 3 + rng.NextInt(10));
                }
            }

            // 3. Feedback & Modulatory loops: MemoryReadout -> Modulatory -> Associative/Readout + ActionSelection
            for (int mbon = 44; mbon < 52; mbon++)
            {
                int dan = 52 + (mbon - 44);
                AddEdge(mbon, dan, 5 + rng.NextInt(6));
                AddEdge(dan, mbon, 4 + rng.NextInt(5));
                AddEdge(dan, 12 + ((mbon - 44) * 4) % 32, 3 + rng.NextInt(5));
                AddEdge(mbon, 84 + ((mbon - 44) * 3) % 12, 4 + rng.NextInt(8));
                AddEdge(mbon, 84 + ((mbon - 44) * 3 + 1) % 12, 3 + rng.NextInt(7));
            }

            // 4. MB_APL global gain control (80..83) <-> AssociativeExpansion (12..43)
            for (int apl = 80; apl < 84; apl++)
            {
                for (int kc = 12; kc < 44; kc++)
                {
                    if ((kc + apl) % 3 == 0)
                    {
                        AddEdge(kc, apl, 2 + rng.NextInt(5));
                        AddEdge(apl, kc, 3 + rng.NextInt(6));
                    }
                }
            }

            // 5. Sensory -> SpatialRing (60..75) + ring-attractor local excitation + Delta7 (76..79) opponent inhibition
            for (int ring = 0; ring < 16; ring++)
            {
                int idx = 60 + ring;
                AddEdge(ring % 12, idx, 4 + rng.NextInt(7));
                AddEdge(idx, 60 + (ring + 1) % 16, 6 + rng.NextInt(8));
                AddEdge(idx, 60 + (ring + 15) % 16, 6 + rng.NextInt(8));

                int delta = 76 + (ring % 4);
                AddEdge(idx, delta, 4 + rng.NextInt(5));
                AddEdge(delta, 60 + (ring + 8) % 16, 5 + rng.NextInt(6));

                // SpatialRing -> ActionSelection (84..95)
                AddEdge(idx, 84 + (ring * 3) % 12, 4 + rng.NextInt(8));
            }

            // 6. ActionSelection cross-integration back to SpatialRing & Modulatory
            for (int act = 84; act < 96; act++)
            {
                AddEdge(act, 60 + (act - 84) % 16, 3 + rng.NextInt(4));
                AddEdge(act, 52 + (act - 84) % 8, 2 + rng.NextInt(4));
            }

            var edgeList = new List<ConnectomeEdge>(edgeMap.Values);
            edgeList.Sort((a, b) =>
            {
                int cmp = a.PreIndex.CompareTo(b.PreIndex);
                return cmp != 0 ? cmp : a.PostIndex.CompareTo(b.PostIndex);
            });

            var payloadSummary = new StringBuilder();
            for (int i = 0; i < edgeList.Count; i++)
            {
                ConnectomeEdge e = edgeList[i];
                payloadSummary.Append(e.PreIndex).Append('>')
                    .Append(e.PostIndex).Append(':')
                    .Append(e.SynapseCount).Append(';');
            }

            var manifest = new ConnectomeManifest
            {
                DatasetName = "Canonical MB+CX Structural Motif Fixture (Not Raw FlyWire Export)",
                DatasetVersion = "motif-mb-cx-96-v1",
                Sha256 = ComputeSha256Hex(payloadSummary.ToString()),
                ProvenanceKind = ConnectomeProvenanceKind.CanonicalMotifFixture,
                Attribution = "Published Drosophila MB+CX structural motif specification (Li et al. 2020; Hulse et al. 2021); awaiting local FlyWire v783 CSV import",
                SourceRegions = "AL_olfactory_gl, MB_CA, MB_ML, MB_DAN, MB_APL, CX_EB, CX_PB, CX_FB",
                KnownAssumptions = new List<string>
                {
                    "Representative 96-neuron MB+CX motif fixture constructed deterministically for controlled engineering benchmarks when no external FlyWire v783 export file is supplied.",
                    "Acetylcholine (+1), GABA (-1), Glutamate (-1), and Dopamine (0 modulatory) follow canonical insect connectome transmitter polarity."
                },
                UnknownParameters = new List<string>
                {
                    "Individual biological synaptic strengths from electron microscopy vary continuously and are represented via bounded log-compressed priors.",
                    "Single-neuron biophysical time constants and unmodeled neuropeptide signaling are omitted."
                }
            };

            return new ConnectomeGraph(manifest, neurons, edgeList, isSpeciesAdapted: false);
        }

        /// <summary>
        /// Constructs a degree-matched randomized network control via directed double-edge swaps,
        /// preserving every neuron's exact in-degree and out-degree and the edge sign/weight multiset
        /// while breaking biological circuit topology.
        /// </summary>
        public static ConnectomeGraph CreateDegreeMatchedRandomizedControl(
            ConnectomeGraph source,
            int seed,
            int swapIterations = 4000)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            var neurons = new List<ConnectomeNeuron>(source.Neurons.Count);
            for (int i = 0; i < source.Neurons.Count; i++)
                neurons.Add(source.Neurons[i].Clone());

            var edges = new List<ConnectomeEdge>(source.Edges.Count);
            var existingKeys = new HashSet<long>();
            for (int i = 0; i < source.Edges.Count; i++)
            {
                ConnectomeEdge clone = source.Edges[i].Clone();
                clone.IsOriginalBiological = false;
                long key = ((long)clone.PreIndex << 32) | (uint)clone.PostIndex;
                if (clone.PreIndex != clone.PostIndex && existingKeys.Add(key))
                    edges.Add(clone);
            }

            if (edges.Count >= 4)
            {
                var rng = new SeededRandom(seed);
                int attempts = Math.Max(swapIterations, edges.Count * 8);
                for (int it = 0; it < attempts; it++)
                {
                    int i = rng.NextInt(edges.Count);
                    int j = rng.NextInt(edges.Count);
                    if (i == j) continue;

                    ConnectomeEdge e1 = edges[i];
                    ConnectomeEdge e2 = edges[j];
                    int u = e1.PreIndex;
                    int v = e1.PostIndex;
                    int x = e2.PreIndex;
                    int y = e2.PostIndex;

                    if (u == y || x == v || u == x || v == y) continue;

                    long k1New = ((long)u << 32) | (uint)y;
                    long k2New = ((long)x << 32) | (uint)v;
                    if (existingKeys.Contains(k1New) || existingKeys.Contains(k2New)) continue;

                    long k1Old = ((long)u << 32) | (uint)v;
                    long k2Old = ((long)x << 32) | (uint)y;
                    existingKeys.Remove(k1Old);
                    existingKeys.Remove(k2Old);
                    existingKeys.Add(k1New);
                    existingKeys.Add(k2New);

                    e1.PostIndex = y;
                    e2.PostIndex = v;
                }
            }

            edges.Sort((a, b) =>
            {
                int cmp = a.PreIndex.CompareTo(b.PreIndex);
                return cmp != 0 ? cmp : a.PostIndex.CompareTo(b.PostIndex);
            });

            ConnectomeManifest manifest = source.Manifest.Clone();
            manifest.DatasetName = source.Manifest.DatasetName + " [Degree-Matched Random Control]";
            manifest.ProvenanceKind = ConnectomeProvenanceKind.DegreeMatchedRandomControl;
            manifest.KnownAssumptions.Add("Topology randomized via directed double-edge swaps preserving exact in/out degree per neuron and edge sign multiset.");

            return new ConnectomeGraph(manifest, neurons, edges, source.IsSpeciesAdapted, source.StrippedSpeciesSpecificLabels);
        }

        static void ParseNeuronsTable(
            string neuronsCsvOrTsv,
            List<ConnectomeNeuron> neurons,
            Dictionary<long, int> rootToLocal,
            HashSet<string> regionsSeen)
        {
            string[] lines = neuronsCsvOrTsv.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2) return;

            char sep = DetectDelimiter(lines[0]);
            string[] headers = SplitDelimited(lines[0], sep);
            int colRoot = FindColumn(headers, "root_id", "neuron_id", "id");
            int colRegion = FindColumn(headers, "neuropil", "region", "super_class");
            int colClass = FindColumn(headers, "cell_type", "super_class", "class");
            int colNt = FindColumn(headers, "nt_type", "neurotransmitter", "nt");
            if (colRoot < 0) return;

            for (int r = 1; r < lines.Length; r++)
            {
                string[] cols = SplitDelimited(lines[r], sep);
                if (colRoot >= cols.Length) continue;
                if (!long.TryParse(cols[colRoot].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long rootId))
                    continue;
                if (rootToLocal.ContainsKey(rootId)) continue;

                string region = colRegion >= 0 && colRegion < cols.Length ? cols[colRegion].Trim() : "unknown";
                string cellClass = colClass >= 0 && colClass < cols.Length ? cols[colClass].Trim() : "unknown";
                string ntStr = colNt >= 0 && colNt < cols.Length ? cols[colNt].Trim() : "unknown";

                if (!string.IsNullOrEmpty(region)) regionsSeen.Add(region);
                NeurotransmitterKind nt = ParseNeurotransmitter(ntStr);
                int idx = neurons.Count;
                rootToLocal[rootId] = idx;
                neurons.Add(new ConnectomeNeuron
                {
                    ExternalRootId = rootId,
                    LocalIndex = idx,
                    Region = region,
                    CellClass = cellClass,
                    Neurotransmitter = nt,
                    Sign = NeurotransmitterSign(nt),
                    FunctionalRole = ClassifyRole(region, cellClass, nt)
                });
            }
        }

        static void ParseEdgesTable(
            string edgesCsvOrTsv,
            List<ConnectomeNeuron> neurons,
            Dictionary<long, int> rootToLocal,
            Dictionary<long, ConnectomeEdge> aggregatedEdges,
            HashSet<string> regionsSeen)
        {
            string[] lines = edgesCsvOrTsv.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2) return;

            char sep = DetectDelimiter(lines[0]);
            string[] headers = SplitDelimited(lines[0], sep);
            int colPre = FindColumn(headers, "pre_root_id", "pre", "source", "from_id");
            int colPost = FindColumn(headers, "post_root_id", "post", "target", "to_id");
            int colSyn = FindColumn(headers, "syn_count", "synapses", "weight", "count");
            int colNt = FindColumn(headers, "nt_type", "neurotransmitter", "nt");
            if (colPre < 0 || colPost < 0)
                throw new InvalidDataException("FlyWire edge table must contain pre_root_id and post_root_id columns.");

            for (int r = 1; r < lines.Length; r++)
            {
                string[] cols = SplitDelimited(lines[r], sep);
                if (colPre >= cols.Length || colPost >= cols.Length) continue;
                if (!long.TryParse(cols[colPre].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long preId)) continue;
                if (!long.TryParse(cols[colPost].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long postId)) continue;
                if (preId == postId) continue;

                int synCount = 1;
                if (colSyn >= 0 && colSyn < cols.Length &&
                    int.TryParse(cols[colSyn].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSyn))
                {
                    synCount = Math.Max(1, parsedSyn);
                }

                NeurotransmitterKind nt = colNt >= 0 && colNt < cols.Length
                    ? ParseNeurotransmitter(cols[colNt].Trim())
                    : NeurotransmitterKind.Unknown;

                int preIdx = EnsureNeuron(preId, nt, neurons, rootToLocal, regionsSeen);
                int postIdx = EnsureNeuron(postId, NeurotransmitterKind.Unknown, neurons, rootToLocal, regionsSeen);

                NeurotransmitterKind resolvedNt = nt != NeurotransmitterKind.Unknown
                    ? nt
                    : neurons[preIdx].Neurotransmitter;
                sbyte sign = resolvedNt != NeurotransmitterKind.Unknown
                    ? NeurotransmitterSign(resolvedNt)
                    : neurons[preIdx].Sign;
                if (sign == 0 && resolvedNt == NeurotransmitterKind.Unknown) sign = 1;

                long edgeKey = ((long)preIdx << 32) | (uint)postIdx;
                if (aggregatedEdges.TryGetValue(edgeKey, out ConnectomeEdge existing))
                {
                    existing.SynapseCount += synCount;
                    existing.BaseWeight = SynapseCountToWeight(existing.SynapseCount);
                }
                else
                {
                    aggregatedEdges[edgeKey] = new ConnectomeEdge
                    {
                        PreIndex = preIdx,
                        PostIndex = postIdx,
                        SynapseCount = synCount,
                        Neurotransmitter = resolvedNt,
                        Sign = sign,
                        BaseWeight = SynapseCountToWeight(synCount),
                        IsOriginalBiological = true
                    };
                }
            }
        }

        static int EnsureNeuron(
            long rootId,
            NeurotransmitterKind hintNt,
            List<ConnectomeNeuron> neurons,
            Dictionary<long, int> rootToLocal,
            HashSet<string> regionsSeen)
        {
            if (rootToLocal.TryGetValue(rootId, out int idx))
            {
                if (neurons[idx].Neurotransmitter == NeurotransmitterKind.Unknown && hintNt != NeurotransmitterKind.Unknown)
                {
                    neurons[idx].Neurotransmitter = hintNt;
                    neurons[idx].Sign = NeurotransmitterSign(hintNt);
                }
                return idx;
            }

            idx = neurons.Count;
            rootToLocal[rootId] = idx;
            regionsSeen.Add("inferred");
            neurons.Add(new ConnectomeNeuron
            {
                ExternalRootId = rootId,
                LocalIndex = idx,
                Region = "inferred",
                CellClass = "unclassified",
                Neurotransmitter = hintNt,
                Sign = hintNt == NeurotransmitterKind.Unknown ? (sbyte)1 : NeurotransmitterSign(hintNt),
                FunctionalRole = hintNt == NeurotransmitterKind.Dopamine || hintNt == NeurotransmitterKind.Serotonin || hintNt == NeurotransmitterKind.Octopamine
                    ? ConnectomeFunctionalRole.Modulatory
                    : ConnectomeFunctionalRole.RecurrentInterneuron
            });
            return idx;
        }

        public static NeurotransmitterKind ParseNeurotransmitter(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return NeurotransmitterKind.Unknown;
            string token = raw.Trim().ToUpperInvariant();
            if (token == "ACH" || token == "ACETYLCHOLINE") return NeurotransmitterKind.Acetylcholine;
            if (token == "GABA") return NeurotransmitterKind.GABA;
            if (token == "GLUT" || token == "GLUTAMATE") return NeurotransmitterKind.Glutamate;
            if (token == "DA" || token == "DOPAMINE") return NeurotransmitterKind.Dopamine;
            if (token == "SER" || token == "5HT" || token == "SEROTONIN") return NeurotransmitterKind.Serotonin;
            if (token == "OCT" || token == "OCTOPAMINE") return NeurotransmitterKind.Octopamine;
            return NeurotransmitterKind.Unknown;
        }

        public static sbyte NeurotransmitterSign(NeurotransmitterKind nt)
        {
            switch (nt)
            {
                case NeurotransmitterKind.Acetylcholine:
                    return 1;
                case NeurotransmitterKind.GABA:
                case NeurotransmitterKind.Glutamate:
                    return -1;
                case NeurotransmitterKind.Dopamine:
                case NeurotransmitterKind.Serotonin:
                case NeurotransmitterKind.Octopamine:
                    return 0;
                default:
                    return 1;
            }
        }

        static ConnectomeFunctionalRole ClassifyRole(string region, string cellClass, NeurotransmitterKind nt)
        {
            string combined = ((region ?? "") + " " + (cellClass ?? "")).ToUpperInvariant();
            if (nt == NeurotransmitterKind.Dopamine || nt == NeurotransmitterKind.Serotonin || nt == NeurotransmitterKind.Octopamine ||
                combined.Contains("DAN") || combined.Contains("PAM") || combined.Contains("PPL"))
                return ConnectomeFunctionalRole.Modulatory;
            if (combined.Contains("KC") || combined.Contains("MB_CA") || combined.Contains("KENYON"))
                return ConnectomeFunctionalRole.AssociativeExpansion;
            if (combined.Contains("MBON") || combined.Contains("MB_ML") || combined.Contains("READOUT"))
                return ConnectomeFunctionalRole.MemoryReadout;
            if (combined.Contains("EPG") || combined.Contains("CX_EB") || combined.Contains("COMPASS"))
                return ConnectomeFunctionalRole.SpatialRing;
            if (combined.Contains("PFL") || combined.Contains("DN") || combined.Contains("STEERING") || combined.Contains("ACTION"))
                return ConnectomeFunctionalRole.ActionSelection;
            if (combined.Contains("PN") || combined.Contains("ORN") || combined.Contains("SENSORY") || combined.Contains("AL"))
                return ConnectomeFunctionalRole.SensoryInput;
            return ConnectomeFunctionalRole.RecurrentInterneuron;
        }

        static float SynapseCountToWeight(int synCount)
        {
            double raw = 0.08 + 0.14 * Math.Log(1.0 + Math.Max(1, synCount));
            return (float)Math.Clamp(raw, 0.06, 0.85);
        }

        static char DetectDelimiter(string headerLine)
        {
            int tabs = 0, commas = 0;
            for (int i = 0; i < headerLine.Length; i++)
            {
                if (headerLine[i] == '\t') tabs++;
                else if (headerLine[i] == ',') commas++;
            }
            return tabs >= commas && tabs > 0 ? '\t' : ',';
        }

        static string[] SplitDelimited(string line, char sep)
        {
            string[] parts = line.Split(sep);
            for (int i = 0; i < parts.Length; i++)
                parts[i] = parts[i].Trim().Trim('"');
            return parts;
        }

        static int FindColumn(string[] headers, params string[] candidates)
        {
            for (int c = 0; c < candidates.Length; c++)
            {
                for (int i = 0; i < headers.Length; i++)
                {
                    if (string.Equals(headers[i], candidates[c], StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }
            return -1;
        }
    }

    /// <summary>
    /// Adapts a biological connectome subnetwork to species-independent humanoid Squire interfaces,
    /// stripping insect sensory/motor/drive semantics while preserving computational motifs.
    /// </summary>
    public static class ConnectomeAdapter
    {
        static readonly string[] SpeciesSpecificTokens =
        {
            "olfactory", "antennal", "proboscis", "wing", "haltere",
            "flight", "pheromone", "courtship", "feeding_reflex", "drosophila"
        };

        public static ConnectomeGraph AdaptForHumanoidSquire(ConnectomeGraph source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            var adaptedNeurons = new List<ConnectomeNeuron>(source.Neurons.Count);
            var strippedLabels = new HashSet<string>(source.StrippedSpeciesSpecificLabels, StringComparer.OrdinalIgnoreCase);

            int[] roleCounters = new int[7];
            for (int i = 0; i < source.Neurons.Count; i++)
            {
                ConnectomeNeuron n = source.Neurons[i].Clone();
                n.Region = StripSpeciesTokens(n.Region, strippedLabels, "AdaptedRegion");
                n.CellClass = StripSpeciesTokens(n.CellClass, strippedLabels, "NeutralCircuitUnit");

                int roleIdx = (int)n.FunctionalRole;
                int ordinal = roleCounters[roleIdx]++;

                switch (n.FunctionalRole)
                {
                    case ConnectomeFunctionalRole.SensoryInput:
                        // Map half to interoception/body (0) and half to exteroceptive sensory stream (1).
                        n.HumanoidInputChannel = ordinal % 2 == 0 ? 0 : 1;
                        n.HumanoidOutputChannel = 0;
                        break;
                    case ConnectomeFunctionalRole.AssociativeExpansion:
                        // Receive cultural/sensory integration (1 or 2); drive exploration readout (1).
                        n.HumanoidInputChannel = ordinal % 2 == 0 ? 1 : 2;
                        n.HumanoidOutputChannel = 1;
                        break;
                    case ConnectomeFunctionalRole.SpatialRing:
                        // Driven by body/spatial proprioception (0); contribute to exploration/verification (1 or 2).
                        n.HumanoidInputChannel = 0;
                        n.HumanoidOutputChannel = ordinal % 2 == 0 ? 1 : 2;
                        break;
                    case ConnectomeFunctionalRole.Modulatory:
                        // Driven by social/evaluative signal (3); modulate learning rather than direct motor readout.
                        n.HumanoidInputChannel = 3;
                        n.HumanoidOutputChannel = -1;
                        break;
                    case ConnectomeFunctionalRole.MemoryReadout:
                        // Purely internal network integration -> read out to readiness (0) and verification (2).
                        n.HumanoidInputChannel = -1;
                        n.HumanoidOutputChannel = ordinal % 2 == 0 ? 0 : 2;
                        break;
                    case ConnectomeFunctionalRole.RecurrentInterneuron:
                        // Opponent inhibitory control contributing softly to inhibition/restraint channel (3).
                        n.HumanoidInputChannel = -1;
                        n.HumanoidOutputChannel = 3;
                        break;
                    case ConnectomeFunctionalRole.ActionSelection:
                        // Integrative selection -> verification/restraint channels (2 or 3).
                        n.HumanoidInputChannel = 2;
                        n.HumanoidOutputChannel = ordinal % 2 == 0 ? 2 : 3;
                        break;
                }

                adaptedNeurons.Add(n);
            }

            var adaptedEdges = new List<ConnectomeEdge>(source.Edges.Count);
            for (int i = 0; i < source.Edges.Count; i++)
                adaptedEdges.Add(source.Edges[i].Clone());

            ConnectomeManifest manifest = source.Manifest.Clone();
            manifest.DatasetName = source.Manifest.DatasetName + " [Humanoid-Adapted Functional Scaffold]";
            manifest.KnownAssumptions.Add(
                "Species-specific insect sensory/motor tags stripped; computational motifs mapped onto Squire channels (body=0, sensory=1, cultural=2, social=3).");

            var strippedSorted = new List<string>(strippedLabels);
            strippedSorted.Sort(StringComparer.OrdinalIgnoreCase);

            return new ConnectomeGraph(manifest, adaptedNeurons, adaptedEdges, isSpeciesAdapted: true, strippedSorted);
        }

        static string StripSpeciesTokens(string label, HashSet<string> strippedLog, string fallbackPrefix)
        {
            if (string.IsNullOrWhiteSpace(label)) return fallbackPrefix;

            string result = label;
            bool strippedAny = false;
            for (int i = 0; i < SpeciesSpecificTokens.Length; i++)
            {
                string token = SpeciesSpecificTokens[i];
                int idx = result.IndexOf(token, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    strippedLog.Add(label);
                    strippedAny = true;
                    result = ReplaceIgnoreCase(result, token, "squire_neutral");
                }
            }
            return strippedAny ? result.Replace("__", "_").Trim('_') : result;
        }

        static string ReplaceIgnoreCase(string source, string oldValue, string newValue)
        {
            var sb = new StringBuilder();
            int index = 0;
            while (true)
            {
                int found = source.IndexOf(oldValue, index, StringComparison.OrdinalIgnoreCase);
                if (found < 0)
                {
                    sb.Append(source, index, source.Length - index);
                    break;
                }
                sb.Append(source, index, found - index);
                sb.Append(newValue);
                index = found + oldValue.Length;
            }
            return sb.ToString();
        }
    }
}
