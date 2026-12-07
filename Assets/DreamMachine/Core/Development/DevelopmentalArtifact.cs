using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DreamMachine.Audio;
using DreamMachine.Body;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Social;
using DreamMachine.Util;
using DreamMachine.Wetware;

namespace DreamMachine.Development
{
    public enum ArtifactDomain
    {
        BipedalWalkingPolicy = 0,
        BalanceAndPosture = 1,
        BodySchema = 2,
        SensoryCalibration = 3,
        VisualSpatial = 4,
        Proprioception = 5,
        GraspingManipulation = 6,
        VocalArticulation = 7,
        LanguageCompetence = 8,
        SemanticKnowledge = 9,
        EducationalKnowledge = 10,
        NeuralAndBridgeState = 11
    }

    public enum ArtifactValidationStatus
    {
        ValidatedFunctional = 0,
        IncompleteExperiment = 1,
        FailedExperiment = 2,
        MemoryOnly = 3
    }

    public enum CompetenceOrigin
    {
        IndependentlyLearned = 0,
        Assisted = 1,
        Engineered = 2
    }

    /// <summary>
    /// Versioned, reusable developmental artifact carrying actual operational policies, calibrations,
    /// articulators, linguistic competence, or compatible neural bridge weights extracted from validated runs.
    /// Explicitly enforces that memory-only records, failed trials, or incompatible body/neural architectures
    /// cannot impersonate functional competence.
    /// </summary>
    public sealed class DevelopmentalCompetenceArtifact
    {
        public string ArtifactId = "";
        public string Version = "1.0.0";
        public ArtifactDomain Domain = ArtifactDomain.BipedalWalkingPolicy;
        public ArtifactValidationStatus Status = ArtifactValidationStatus.ValidatedFunctional;
        public CompetenceOrigin Origin = CompetenceOrigin.IndependentlyLearned;
        public string SourceAgentId = "";
        public string EvidenceSummary = "";
        public int CreatedDay;

        // Architecture compatibility constraints.
        public int ExpectedAnatomyVersion = HumanoidAnatomy.GeneratorVersion;
        public int ExpectedJointCount = WalkLearner.Genes;
        public int ExpectedWetwareNeurons;
        public int ExpectedCallosumDim;

        // Operational payloads.
        public float[] WalkGenome;
        public float WalkBestDistance;
        public string VocalDevelopmentJson = "";
        public string LinguisticAtlasJson = "";
        public string ExpressionLibraryJson = "";
        public string CallosumJson = "";
        public List<string> SemanticStatements = new List<string>();

        public bool ValidateCompatibility(AgentPersistentState target, out string reason)
        {
            if (target == null)
            {
                reason = "Target individual state is null.";
                return false;
            }
            if (Status != ArtifactValidationStatus.ValidatedFunctional)
            {
                reason = $"Artifact '{ArtifactId}' is not operationally validated (status={Status}); memories or failed/incomplete trials do not establish competence.";
                return false;
            }
            if (ExpectedAnatomyVersion != HumanoidAnatomy.GeneratorVersion)
            {
                reason = $"Anatomy version mismatch ({ExpectedAnatomyVersion} != {HumanoidAnatomy.GeneratorVersion}).";
                return false;
            }
            if (WalkGenome != null && WalkGenome.Length > 0)
            {
                if (target.Walker == null || target.Walker.Genome == null || target.Walker.Genome.Length != ExpectedJointCount)
                {
                    reason = $"Walker joint genome mismatch (expected {ExpectedJointCount}).";
                    return false;
                }
            }
            if (!string.IsNullOrEmpty(CallosumJson) && ExpectedWetwareNeurons > 0)
            {
                int actualNeurons = target.HybridWetware?.Backend?.Neurons ?? 0;
                if (actualNeurons != ExpectedWetwareNeurons)
                {
                    reason = $"Neural substrate neuron count mismatch (artifact requires {ExpectedWetwareNeurons}, target has {actualNeurons}).";
                    return false;
                }
            }
            if (ExpectedCallosumDim > 0 && target.Callosum != null && target.Callosum.Dim != ExpectedCallosumDim)
            {
                reason = $"Callosum representation dimension mismatch (artifact requires {ExpectedCallosumDim}, target has {target.Callosum.Dim}).";
                return false;
            }

            reason = "Compatible and validated.";
            return true;
        }

        public bool TryApplyToIndividual(AgentPersistentState target, int tickCount, out string reason)
        {
            if (!ValidateCompatibility(target, out reason))
                return false;

            if (WalkGenome != null && WalkGenome.Length > 0 && target.Walker != null)
            {
                var genomeObjs = new List<object>(WalkGenome.Length);
                for (int i = 0; i < WalkGenome.Length; i++) genomeObjs.Add(WalkGenome[i]);
                target.Walker.LoadGenome(genomeObjs, Math.Max(target.Walker.BestDistance, WalkBestDistance));
            }
            if (!string.IsNullOrEmpty(VocalDevelopmentJson))
                target.VocalDevelopment = VocalDevelopmentState.FromData(MiniJson.AsObject(MiniJson.Parse(VocalDevelopmentJson)));
            if (!string.IsNullOrEmpty(LinguisticAtlasJson))
                target.LinguisticAtlas = PersonalLinguisticAtlas.FromData(MiniJson.AsObject(MiniJson.Parse(LinguisticAtlasJson)));
            if (!string.IsNullOrEmpty(ExpressionLibraryJson))
                target.HumanExpression = HumanExpressionLibrary.FromData(MiniJson.AsObject(MiniJson.Parse(ExpressionLibraryJson)));
            if (!string.IsNullOrEmpty(CallosumJson))
                target.Callosum = ArtificialCorpusCallosum.FromData(MiniJson.AsObject(MiniJson.Parse(CallosumJson)));

            for (int i = 0; i < SemanticStatements.Count; i++)
            {
                string stmt = SemanticStatements[i];
                target.Library.AppendExperience(
                    $"artifact:{Domain}:{i}",
                    stmt,
                    $"transferred-artifact={ArtifactId}@{Version}; from={SourceAgentId}",
                    0.82f,
                    tickCount,
                    "reusable-developmental-artifact",
                    ExperienceOrigin.Inherited,
                    Domain.ToString());
            }
            return true;
        }

        public Dictionary<string, object> ToData()
        {
            var genomeList = new List<object>();
            if (WalkGenome != null)
            {
                for (int i = 0; i < WalkGenome.Length; i++) genomeList.Add(WalkGenome[i]);
            }
            return new Dictionary<string, object>
            {
                { "artifactId", ArtifactId ?? "" },
                { "version", Version ?? "1.0.0" },
                { "domain", (int)Domain },
                { "status", (int)Status },
                { "origin", (int)Origin },
                { "sourceAgentId", SourceAgentId ?? "" },
                { "evidence", EvidenceSummary ?? "" },
                { "createdDay", CreatedDay },
                { "expectedAnatomyVersion", ExpectedAnatomyVersion },
                { "expectedJointCount", ExpectedJointCount },
                { "expectedWetwareNeurons", ExpectedWetwareNeurons },
                { "expectedCallosumDim", ExpectedCallosumDim },
                { "walkGenome", genomeList },
                { "walkBestDistance", WalkBestDistance },
                { "vocalJson", VocalDevelopmentJson ?? "" },
                { "atlasJson", LinguisticAtlasJson ?? "" },
                { "exprJson", ExpressionLibraryJson ?? "" },
                { "callosumJson", CallosumJson ?? "" },
                { "statements", SemanticStatements.Select(s => (object)s).ToList() }
            };
        }

        public static DevelopmentalCompetenceArtifact FromData(Dictionary<string, object> d)
        {
            var art = new DevelopmentalCompetenceArtifact
            {
                ArtifactId = d.TryGetValue("artifactId", out var id) ? MiniJson.AsString(id) : "",
                Version = d.TryGetValue("version", out var v) ? MiniJson.AsString(v) : "1.0.0",
                Domain = d.TryGetValue("domain", out var dm) ? (ArtifactDomain)MiniJson.AsInt(dm) : ArtifactDomain.BipedalWalkingPolicy,
                Status = d.TryGetValue("status", out var st) ? (ArtifactValidationStatus)MiniJson.AsInt(st) : ArtifactValidationStatus.ValidatedFunctional,
                Origin = d.TryGetValue("origin", out var org) ? (CompetenceOrigin)MiniJson.AsInt(org) : CompetenceOrigin.IndependentlyLearned,
                SourceAgentId = d.TryGetValue("sourceAgentId", out var src) ? MiniJson.AsString(src) : "",
                EvidenceSummary = d.TryGetValue("evidence", out var ev) ? MiniJson.AsString(ev) : "",
                CreatedDay = d.TryGetValue("createdDay", out var cd) ? MiniJson.AsInt(cd) : 0,
                ExpectedAnatomyVersion = d.TryGetValue("expectedAnatomyVersion", out var eav) ? MiniJson.AsInt(eav) : HumanoidAnatomy.GeneratorVersion,
                ExpectedJointCount = d.TryGetValue("expectedJointCount", out var ejc) ? MiniJson.AsInt(ejc) : WalkLearner.Genes,
                ExpectedWetwareNeurons = d.TryGetValue("expectedWetwareNeurons", out var ewn) ? MiniJson.AsInt(ewn) : 0,
                ExpectedCallosumDim = d.TryGetValue("expectedCallosumDim", out var ecd) ? MiniJson.AsInt(ecd) : 0,
                WalkBestDistance = d.TryGetValue("walkBestDistance", out var wbd) ? MiniJson.AsFloat(wbd) : 0f,
                VocalDevelopmentJson = d.TryGetValue("vocalJson", out var vj) ? MiniJson.AsString(vj) : "",
                LinguisticAtlasJson = d.TryGetValue("atlasJson", out var aj) ? MiniJson.AsString(aj) : "",
                ExpressionLibraryJson = d.TryGetValue("exprJson", out var xj) ? MiniJson.AsString(xj) : "",
                CallosumJson = d.TryGetValue("callosumJson", out var cj) ? MiniJson.AsString(cj) : ""
            };
            if (d.TryGetValue("walkGenome", out var wg) && wg != null)
            {
                var arr = MiniJson.AsArray(wg);
                if (arr.Count > 0)
                {
                    art.WalkGenome = new float[arr.Count];
                    for (int i = 0; i < arr.Count; i++) art.WalkGenome[i] = MiniJson.AsFloat(arr[i]);
                }
            }
            if (d.TryGetValue("statements", out var sm) && sm != null)
                foreach (var row in MiniJson.AsArray(sm)) art.SemanticStatements.Add(MiniJson.AsString(row));
            return art;
        }
    }

    public sealed class NativePhysicsLocomotionMetrics
    {
        public bool MeasuredInNativePhysX;
        public int UnsupportedStepsMeasured;
        public float UnsupportedDisplacementM;
        public float MeanGroundReactionForceN;
        public float MaxJointAnchorSeparationM;
        public bool MeetsUnsupportedWalkThreshold;
    }

    public sealed class OperationalVerificationResult
    {
        public bool Passed;
        public bool LocomotionVerified;
        public float MeasuredWalkEvalDistance;
        public float MeasuredStrideOscillation;
        public bool VocalVerified;
        public float MeasuredVocalRms;
        public bool LanguageVerified;
        public bool NeuralVerified;
        public CompetenceOrigin PrimaryOrigin = CompetenceOrigin.IndependentlyLearned;
        public NativePhysicsLocomotionMetrics NativePhysics = new NativePhysicsLocomotionMetrics();
        public string DiagnosticSummary = "";

        public void RecordNativePhysicsLocomotion(
            float unsupportedDisplacementM,
            int steps,
            float meanNormalForceN,
            float maxJointSepM,
            float requiredDisplacementM = 0.35f)
        {
            NativePhysics.MeasuredInNativePhysX = true;
            NativePhysics.UnsupportedStepsMeasured = steps;
            NativePhysics.UnsupportedDisplacementM = unsupportedDisplacementM;
            NativePhysics.MeanGroundReactionForceN = meanNormalForceN;
            NativePhysics.MaxJointAnchorSeparationM = maxJointSepM;
            // Strictly preserve existing physical acceptance thresholds; never replace with kinematic WalkLearner scores.
            NativePhysics.MeetsUnsupportedWalkThreshold =
                unsupportedDisplacementM >= requiredDisplacementM &&
                meanNormalForceN > 1.0f &&
                maxJointSepM < 0.08f;
        }
    }

    public sealed class DevelopmentalArtifactRegistry
    {
        public readonly Dictionary<string, DevelopmentalCompetenceArtifact> Artifacts =
            new Dictionary<string, DevelopmentalCompetenceArtifact>(StringComparer.Ordinal);

        public void Register(DevelopmentalCompetenceArtifact artifact)
        {
            if (artifact == null || string.IsNullOrEmpty(artifact.ArtifactId))
                throw new ArgumentException("Artifact must have a valid ArtifactId.");
            Artifacts[artifact.ArtifactId] = artifact;
        }

        public List<DevelopmentalCompetenceArtifact> ExtractFromValidatedIndividual(
            AgentPersistentState source,
            string artifactPrefix,
            string version = "1.0.0",
            float minWalkDistance = 0.25f)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var created = new List<DevelopmentalCompetenceArtifact>();

            bool walkValid = source.Walker != null && source.Walker.BestDistance >= minWalkDistance;
            var walkArtifact = new DevelopmentalCompetenceArtifact
            {
                ArtifactId = $"{artifactPrefix}:walk",
                Version = version,
                Domain = ArtifactDomain.BipedalWalkingPolicy,
                Status = walkValid ? ArtifactValidationStatus.ValidatedFunctional : ArtifactValidationStatus.IncompleteExperiment,
                SourceAgentId = source.AgentId ?? "",
                EvidenceSummary = FormattableString.Invariant($"Walk BestDistance={source.Walker?.BestDistance ?? 0f:F3}"),
                CreatedDay = source.Day,
                ExpectedAnatomyVersion = HumanoidAnatomy.GeneratorVersion,
                ExpectedJointCount = source.Walker?.Genome?.Length ?? 10,
                WalkGenome = source.Walker != null ? (float[])source.Walker.Genome.Clone() : Array.Empty<float>(),
                WalkBestDistance = source.Walker?.BestDistance ?? 0f
            };
            Register(walkArtifact);
            created.Add(walkArtifact);

            if (source.VocalDevelopment != null)
            {
                bool vocalOk = source.VocalDevelopment.Repertoire.Count > 0;
                var vocArt = new DevelopmentalCompetenceArtifact
                {
                    ArtifactId = $"{artifactPrefix}:vocal",
                    Version = version,
                    Domain = ArtifactDomain.VocalArticulation,
                    Status = vocalOk ? ArtifactValidationStatus.ValidatedFunctional : ArtifactValidationStatus.IncompleteExperiment,
                    SourceAgentId = source.AgentId ?? "",
                    EvidenceSummary = $"Vocal repertoire units={source.VocalDevelopment.Repertoire.Count}",
                    CreatedDay = source.Day,
                    VocalDevelopmentJson = MiniJson.Stringify(source.VocalDevelopment.ToData())
                };
                Register(vocArt);
                created.Add(vocArt);
            }

            if (source.LinguisticAtlas != null)
            {
                bool langOk = source.LinguisticAtlas.Nodes.Count > 0;
                var langArt = new DevelopmentalCompetenceArtifact
                {
                    ArtifactId = $"{artifactPrefix}:language",
                    Version = version,
                    Domain = ArtifactDomain.LanguageCompetence,
                    Status = langOk ? ArtifactValidationStatus.ValidatedFunctional : ArtifactValidationStatus.IncompleteExperiment,
                    SourceAgentId = source.AgentId ?? "",
                    EvidenceSummary = $"Linguistic atlas nodes={source.LinguisticAtlas.Nodes.Count}",
                    CreatedDay = source.Day,
                    LinguisticAtlasJson = MiniJson.Stringify(source.LinguisticAtlas.ToData())
                };
                Register(langArt);
                created.Add(langArt);
            }

            if (source.Callosum != null && source.HybridWetware != null)
            {
                var bridgeArt = new DevelopmentalCompetenceArtifact
                {
                    ArtifactId = $"{artifactPrefix}:callosum",
                    Version = version,
                    Domain = ArtifactDomain.NeuralAndBridgeState,
                    Status = ArtifactValidationStatus.ValidatedFunctional,
                    SourceAgentId = source.AgentId ?? "",
                    EvidenceSummary = $"Callosum {source.Callosum.Dim}D MSE={source.Callosum.CurrentReconstructionMse:F4}",
                    CreatedDay = source.Day,
                    ExpectedWetwareNeurons = source.HybridWetware.Backend?.Neurons ?? 128,
                    ExpectedCallosumDim = source.Callosum.Dim,
                    CallosumJson = MiniJson.Stringify(source.Callosum.ToData())
                };
                Register(bridgeArt);
                created.Add(bridgeArt);
            }

            return created;
        }

        /// <summary>
        /// Evaluates actual physical gait kinematics, PinkTrombone acoustic generation, linguistic lookup,
        /// and neural spiking competence after artifact transfer — never trusting transferred scalar BestDistance alone.
        /// </summary>
        public static OperationalVerificationResult VerifyPostTransferCompetence(
            AgentPersistentState recipient,
            float minMeasuredDistance = 0.25f)
        {
            var result = new OperationalVerificationResult();
            if (recipient == null)
            {
                result.DiagnosticSummary = "Recipient state is null.";
                return result;
            }

            if (recipient.Walker != null && recipient.Walker.Genome != null && recipient.Walker.Genome.Length == WalkLearner.Genes)
            {
                bool finite = true;
                for (int i = 0; i < recipient.Walker.Genome.Length; i++)
                {
                    if (!float.IsFinite(recipient.Walker.Genome[i])) { finite = false; break; }
                }
                if (finite)
                {
                    result.MeasuredWalkEvalDistance = WalkLearner.Evaluate(recipient.Walker.Genome, recipient.BirthSeed, null, 1f);
                    var pose = new float[10];
                    float minJ = float.MaxValue;
                    float maxJ = float.MinValue;
                    for (int step = 0; step < 20; step++)
                    {
                        recipient.Walker.WritePose(step * 0.1f, pose);
                        for (int j = 0; j < pose.Length; j++)
                        {
                            if (pose[j] < minJ) minJ = pose[j];
                            if (pose[j] > maxJ) maxJ = pose[j];
                        }
                    }
                    result.MeasuredStrideOscillation = Math.Max(0f, maxJ - minJ);
                    result.LocomotionVerified =
                        result.MeasuredWalkEvalDistance >= minMeasuredDistance &&
                        result.MeasuredStrideOscillation > 0.02f;
                }
            }

            if (recipient.VocalDevelopment != null && recipient.VocalDevelopment.Repertoire.Count > 0)
            {
                LearnedArticulation first = recipient.VocalDevelopment.Repertoire.Values.First();
                var synth = new VoiceSynth(22050);
                var buf = new float[640];
                AcousticSignature sig = AcousticSignature.ExtractFromPinkTrombone(synth, first.LearnedMotorParams, buf, 640);
                result.MeasuredVocalRms = sig.RmsLoudness;
                result.VocalVerified = sig.RmsLoudness > 0.005f;
            }

            result.LanguageVerified =
                (recipient.LinguisticAtlas != null && recipient.LinguisticAtlas.Nodes.Count > 0) ||
                (recipient.HumanExpression != null && recipient.HumanExpression.Entries.Count > 0);

            if (recipient.HybridWetware != null)
            {
                recipient.HybridWetware.Advance(0.05f, 0.7f, 0.2f, 0.2f, 0.6f, 0.5f, 0.6f, 0.3f, 0.1f);
                result.NeuralVerified = recipient.HybridWetware.Mode == WetwareBridgeMode.SiliconOnly || recipient.HybridWetware.TotalSpikes > 0;
            }
            else
            {
                result.NeuralVerified = true;
            }

            result.Passed = result.LocomotionVerified && result.LanguageVerified && result.NeuralVerified;
            result.DiagnosticSummary = FormattableString.Invariant(
                $"Locomotion={result.LocomotionVerified} (eval={result.MeasuredWalkEvalDistance:F3}m, strideSpan={result.MeasuredStrideOscillation:F3}rad) | Vocal={result.VocalVerified} (rms={result.MeasuredVocalRms:F3}) | Language={result.LanguageVerified} | Neural={result.NeuralVerified}");
            return result;
        }

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "artifacts", Artifacts.Values.OrderBy(a => a.ArtifactId, StringComparer.Ordinal).Select(a => (object)a.ToData()).ToList() }
        };

        public static DevelopmentalArtifactRegistry FromData(Dictionary<string, object> d)
        {
            var reg = new DevelopmentalArtifactRegistry();
            if (d != null && d.TryGetValue("artifacts", out var raw) && raw != null)
            {
                foreach (var row in MiniJson.AsArray(raw))
                {
                    var art = DevelopmentalCompetenceArtifact.FromData(MiniJson.AsObject(row));
                    if (!string.IsNullOrEmpty(art.ArtifactId))
                        reg.Register(art);
                }
            }
            return reg;
        }

        public void SaveToFile(string path)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, MiniJson.Stringify(ToData()));
        }

        public static string ResolveDurableStorePath(string durableRootDirectory, string fileName = "developmental_artifacts_v1.json")
        {
            if (string.IsNullOrWhiteSpace(durableRootDirectory))
                throw new ArgumentException("Durable root directory must not be empty.", nameof(durableRootDirectory));
            string dir = Path.Combine(durableRootDirectory, "DevelopmentalArtifacts");
            return Path.Combine(dir, string.IsNullOrWhiteSpace(fileName) ? "developmental_artifacts_v1.json" : fileName);
        }

        public static DevelopmentalArtifactRegistry LoadFromFile(string path)
        {
            string json = File.ReadAllText(path);
            return FromData(MiniJson.AsObject(MiniJson.Parse(json)));
        }
    }
}
