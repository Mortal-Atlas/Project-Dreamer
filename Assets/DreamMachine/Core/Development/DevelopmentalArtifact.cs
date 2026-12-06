using System;
using System.Collections.Generic;
using System.Globalization;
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
        public string SourceAgentId = "";
        public string EvidenceSummary = "";
        public int CreatedDay;

        // Architecture compatibility constraints.
        public int ExpectedAnatomyVersion = HumanoidAnatomy.GeneratorVersion;
        public int ExpectedJointCount = 10;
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
    }
}
