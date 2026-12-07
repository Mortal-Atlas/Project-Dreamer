using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DreamMachine.Audio;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Live PlayMode host for S6.14 University Festival & Faulty Amplifier commissioning.
    /// Instantiates the venue via FunctionalUniverseSceneBuilder, loads session-persistent developmental artifacts,
    /// commissions ~18-year-old Arthur (plus Alice & Newborn fresh-memory control), runs unscripted
    /// decision/sleep/waking steps through UniverseCognitiveRunner + SharedMentalCanvas + Callosum,
    /// and exposes read-only snapshots to Unity Observatories.
    /// </summary>
    public sealed class FestivalPlayModeCommissioning : MonoBehaviour
    {
        public static FestivalPlayModeCommissioning Active { get; private set; }

        public float StepIntervalSeconds = 0.5f;
        public int AwakeStepsBeforeSleep = 6;
        public int PostWakeSteps = 4;

        public SceneDirectorSpec Spec { get; private set; }
        public FunctionalUniverseEngine Engine { get; private set; }
        public FunctionalUniverseSceneBuilder SceneBuilder { get; private set; }
        public ComposedHistoryReport ArthurHistoryReport { get; private set; }
        public OperationalVerificationResult ArthurVerification { get; private set; }
        public MultimodalDreamSequence ArthurDreamSequence { get; private set; }
        public string ArtifactStorePath { get; private set; } = "";
        public string PhaseLabel { get; private set; } = "Initializing";
        public int DecisionsExecuted { get; private set; }
        public bool AmplifierRepaired { get; private set; }

        readonly Dictionary<string, AgentPersistentState> _cast = new Dictionary<string, AgentPersistentState>(StringComparer.Ordinal);
        AgentPersistentState _newbornControl;
        float _timer;

        public IReadOnlyDictionary<string, AgentPersistentState> CastStates => _cast;
        public AgentPersistentState Arthur => _cast.TryGetValue("son", out var s) ? s : null;
        public AgentPersistentState NewbornControl => _newbornControl;

        void OnEnable()
        {
            Active = this;
        }

        void OnDisable()
        {
            if (Active == this) Active = null;
        }

        void Start()
        {
            InitializeFestival();
        }

        public void InitializeFestival(string customArtifactPath = null)
        {
            Spec = FunctionalScenarios.BuildUniversityFestivalSpec(enableHybridWetware: true);
            Engine = SceneWorldBuilder.BuildWorld(Spec, out var builtCast);
            _cast.Clear();
            foreach (var kv in builtCast)
                _cast[kv.Key] = kv.Value;

            SceneBuilder = GetComponent<FunctionalUniverseSceneBuilder>();
            if (SceneBuilder == null) SceneBuilder = gameObject.AddComponent<FunctionalUniverseSceneBuilder>();
            SceneBuilder.BuildFromWorldState(Engine.State);

            // Build or load session-persistent developmental artifacts (transferring mechanisms rather than repeating infancy).
            ArtifactStorePath = string.IsNullOrEmpty(customArtifactPath)
                ? Path.Combine(Application.temporaryCachePath, "s614_arthur_artifacts.json")
                : customArtifactPath;

            var registry = CreateOrLoadValidatedRegistry(ArtifactStorePath);
            var priorFoundation = BuildArthurPriorFoundation();

            AgentPersistentState arthur = _cast["son"];
            arthur.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8, CallosumRepresentationProfile.Multimodal40D);
            arthur.EnsureMentalCanvas();
            arthur.EnsureExperienceQueue();

            var histSpec = new HistoryRecontextualizationSpec
            {
                TargetAgentId = "son",
                TargetDisplayName = "Arthur",
                TargetAgeYears = 18.0,
                SourceLocationToken = "home",
                TargetLocationToken = "main-stage",
                Mentors = { "Merlin", "Dr. Vance" },
                Relationships = { "Alice" },
                EducationTopics = { "signal-continuity", "capacitor-safety", "acoustics" },
                CultureTags = { "university-festival", "ensemble" },
                KeyIdeals = { "Inspect and verify before replacing components" },
                Interests = { "engineering", "circuits", "audio-equipment" }
            };

            ArthurHistoryReport = SceneWorldBuilder.CommissionMatureIndividual(
                Spec, Engine, _cast, "son", priorFoundation, registry, histSpec);
            ArthurVerification = DevelopmentalArtifactRegistry.VerifyPostTransferCompetence(arthur);

            // Preserve fresh-memory newborn experimental control cleanly.
            var ctrlPop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            _newbornControl = AgentPersistentState.CreateNew(ctrlPop.Find("son"));
            _newbornControl.AgentId = "newborn_control";
            PhaseLabel = "Awake: University Festival Arrival";
        }

        static DevelopmentalArtifactRegistry CreateOrLoadValidatedRegistry(string filePath)
        {
            if (File.Exists(filePath))
                return DevelopmentalArtifactRegistry.LoadFromFile(filePath);

            var cfg = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            AgentPersistentState veteran = AgentPersistentState.CreateNew(cfg.Find("son"));
            veteran.Day = 365;
            veteran.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            veteran.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8, CallosumRepresentationProfile.Multimodal40D);

            // Run actual WalkLearner optimization on veteran so transferred WalkGenome passes physical kinematic verification.
            var rng = new DreamMachine.Util.SeededRandom(4141);
            veteran.Walker.Practice(24, 0.7f, rng, null, 0f, 1f);

            var synth = new VoiceSynth(22050);
            var vp = new VoiceParams
            {
                TonguePosition = 0.50f, TongueDiameter = 0.50f, LipOpening = 0.65f,
                Jaw = 0.50f, PitchHz = 140f, Tenseness = 0.6f, Glottal = 1f, Loudness = 0.75f,
                TractLength = 0.17f, BodySize = 1f
            };
            AcousticSignature sig = AcousticSignature.ExtractFromPinkTrombone(synth, vp, new float[640], 640);
            veteran.EnsureVocalDevelopment().PracticeTargetAcoustic("word:check", sig, 1.0f, iterations: 2, sampleCount: 640);
            veteran.EnsureLinguisticAtlas().ObserveWordOrUnit("word:check", "check", LinguisticUnitKind.Word, "audio", "inspect", "meter", true, 0.4f, ExperienceOrigin.Lived, 100);
            veteran.EnsureLinguisticAtlas().ObserveWordOrUnit("term:capacitor", "capacitor", LinguisticUnitKind.Word, "circuitry", "coupling", "part", true, 0.3f, ExperienceOrigin.Lived, 110);

            var reg = new DevelopmentalArtifactRegistry();
            reg.ExtractFromValidatedIndividual(veteran, "arthur_v1", "1.0.0", minWalkDistance: 0.25f);
            reg.SaveToFile(filePath);
            return reg;
        }

        static DevelopmentalFoundation BuildArthurPriorFoundation()
        {
            return new DevelopmentalFoundation(
                characterId: "arthur_v1",
                ageYears: 18.0,
                episodes: new[]
                {
                    new FoundationEpisode("ep_step", 1.2, FoundationSource.Lived, "sim_run_a", "Balanced and walked independently in the home hallway", "stable_gait", Array.Empty<string>()),
                    new FoundationEpisode("ep_speech", 3.5, FoundationSource.Lived, "sim_run_a", "Practiced clear vocal articulation in conversation at home", "clear_speech", new[] { "ep_step" }),
                    new FoundationEpisode("ep_amp", 15.0, FoundationSource.Lived, "sim_run_b", "Diagnosed a faulty amplifier jack and capacitor in the home workshop", "repaired_bench_amp", new[] { "ep_speech" })
                },
                competencies: new[]
                {
                    new FoundationCompetency("cmp_walk", FoundationDomain.Motor, "1.0.0", "ep_step"),
                    new FoundationCompetency("cmp_voice", FoundationDomain.Language, "1.0.0", "ep_speech"),
                    new FoundationCompetency("cmp_eng", FoundationDomain.PracticalJudgment, "1.0.0", "ep_amp")
                });
        }

        void Update()
        {
            if (Engine == null || Arthur == null) return;
            _timer += Time.unscaledDeltaTime;
            if (_timer < Math.Max(0.1f, StepIntervalSeconds)) return;
            _timer = 0f;
            StepFestivalCycle();
        }

        public void StepFestivalCycle()
        {
            if (Engine == null || Arthur == null) return;
            if (DecisionsExecuted < AwakeStepsBeforeSleep)
            {
                RunOneUnscriptedStep();
            }
            else if (DecisionsExecuted == AwakeStepsBeforeSleep && ArthurDreamSequence == null)
            {
                PhaseLabel = "Sleep: Multimodal Dream Construction";
                ArthurDreamSequence = MultimodalDreamBuilder.ConstructDreamSequence(
                    Arthur, day: 1, simMs: (long)Math.Round(Engine.State.Clock.CoordinateSeconds * 1000.0), allowFragmentation: false);
            }
            else if (DecisionsExecuted < AwakeStepsBeforeSleep + PostWakeSteps)
            {
                PhaseLabel = "Post-Sleep Waking Continuation";
                RunOneUnscriptedStep();
            }
            else
            {
                PhaseLabel = "Commissioning Cycle Complete";
            }
        }

        void RunOneUnscriptedStep()
        {
            Engine.AdvanceFixedStep(0.05);
            UniverseCognitiveRunner.StepSquireDecision(Arthur, Engine, goal: "diagnose-stage-amplifier", topic: "audio-equipment", searchBudget: 6);
            if (_cast.TryGetValue("daughter", out var alice))
                UniverseCognitiveRunner.StepSquireDecision(alice, Engine, goal: "check-stage-acoustics", topic: "music", searchBudget: 4);
            DecisionsExecuted++;

            SceneBuilder?.SyncVisuals(Engine.State);
            FunctionalObject amp = Engine.State.FindObject("stage-amplifier");
            if (amp != null && amp.ObservableAttributes.TryGetValue("status", out string st) && st == "healthy")
                AmplifierRepaired = true;
        }
    }
}
