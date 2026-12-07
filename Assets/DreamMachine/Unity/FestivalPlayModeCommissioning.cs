using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DreamMachine.Audio;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Physiology;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Persistent, continuous, physically embodied PlayMode runtime for S6.15 University Festival commissioning.
    /// Hosts visible articulated SegmentedBody + EmbodimentDriver humanoid bodies for 18y Arthur and Alice,
    /// drives embodied PhysX locomotion & sensory feedback into SharedMentalCanvas + ExperienceBuffer,
    /// executes unscripted cognitive & functional object decisions under AdaptiveSimulationScheduler +
    /// ParallelCognitiveExecutor, regulates sleep biologically with causal ProgressiveDreamSession frames,
    /// stores artifacts durably under Application.persistentDataPath, and supports resumable session checkpoints.
    /// </summary>
    public sealed class FestivalPlayModeCommissioning : MonoBehaviour
    {
        public static FestivalPlayModeCommissioning Active { get; private set; }

        [Header("Researcher Runtime Controls")]
        public bool IsPaused;
        public float StepIntervalSeconds = 0.25f;
        [Range(0.1f, 20.0f)]
        public double TargetSpeedMultiplier = 1.0;
        [Range(1, 4)]
        public int MaxWorkers = 2;
        [Range(0.25f, 1.0f)]
        public double ThermalThrottleFactor = 1.0;

        public SceneDirectorSpec Spec { get; private set; }
        public FunctionalUniverseEngine Engine { get; private set; }
        public FunctionalUniverseSceneBuilder SceneBuilder { get; private set; }
        public AdaptiveSimulationScheduler Scheduler { get; } = new AdaptiveSimulationScheduler();
        public ParallelCognitiveExecutor ParallelExecutor { get; } = new ParallelCognitiveExecutor();

        public ComposedHistoryReport ArthurHistoryReport { get; private set; }
        public OperationalVerificationResult ArthurVerification { get; private set; }
        public MultimodalDreamSequence ArthurDreamSequence { get; private set; }
        public string ArtifactStorePath { get; private set; } = "";
        public string PhaseLabel { get; private set; } = "Initializing";
        public int DecisionsExecuted { get; private set; }
        public long SimulationTicks { get; private set; }
        public bool AmplifierRepaired { get; private set; }

        public float ArthurGroundReactionN { get; private set; }
        public float ArthurNativeDisplacementM { get; private set; }
        public int ArthurPhysicalSteps { get; private set; }

        readonly Dictionary<string, AgentPersistentState> _cast = new Dictionary<string, AgentPersistentState>(StringComparer.Ordinal);
        readonly Dictionary<string, bool> _sleeping = new Dictionary<string, bool>(StringComparer.Ordinal);
        readonly Dictionary<string, SegmentedBody> _bodies = new Dictionary<string, SegmentedBody>(StringComparer.Ordinal);
        readonly Dictionary<string, EmbodimentDriver> _drivers = new Dictionary<string, EmbodimentDriver>(StringComparer.Ordinal);
        readonly Dictionary<string, SkinPainMap> _skins = new Dictionary<string, SkinPainMap>(StringComparer.Ordinal);

        AgentPersistentState _newbornControl;
        Material _bodyMaterial;
        float _timer;
        double _lastWallMs = 0.25;
        Vector3 _arthurSpawnPos;
        bool _loggedStartup;

        public IReadOnlyDictionary<string, AgentPersistentState> CastStates => _cast;
        public AgentPersistentState Arthur => _cast.TryGetValue("son", out var s) ? s : null;
        public AgentPersistentState Alice => _cast.TryGetValue("daughter", out var s) ? s : null;
        public AgentPersistentState NewbornControl => _newbornControl;
        public IReadOnlyDictionary<string, bool> SleepingStates => _sleeping;
        public IReadOnlyDictionary<string, EmbodimentDriver> EmbodiedDrivers => _drivers;

        void OnEnable()
        {
            Active = this;
            Application.runInBackground = true;
        }

        void OnDisable()
        {
            if (Active == this) Active = null;
        }

        void Start()
        {
            InitializeFestival();
        }

        public void InitializeFestival(string customDurableRoot = null)
        {
            Spec = FunctionalScenarios.BuildUniversityFestivalSpec(enableHybridWetware: true);
            Engine = SceneWorldBuilder.BuildWorld(Spec, out var builtCast);
            _cast.Clear();
            _sleeping.Clear();
            foreach (var kv in builtCast)
            {
                _cast[kv.Key] = kv.Value;
                _sleeping[kv.Key] = false;
            }

            SceneBuilder = GetComponent<FunctionalUniverseSceneBuilder>();
            if (SceneBuilder == null) SceneBuilder = gameObject.AddComponent<FunctionalUniverseSceneBuilder>();
            SceneBuilder.BuildFromWorldState(Engine.State);

            string durableRoot = string.IsNullOrEmpty(customDurableRoot) ? Application.persistentDataPath : customDurableRoot;
            ArtifactStorePath = DevelopmentalArtifactRegistry.ResolveDurableStorePath(durableRoot);

            DevelopmentalArtifactRegistry registry = CreateOrLoadValidatedRegistry(ArtifactStorePath);
            DevelopmentalFoundation priorFoundation = BuildArthurPriorFoundation();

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

            if (_cast.TryGetValue("daughter", out var alice))
            {
                alice.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8, CallosumRepresentationProfile.Multimodal40D);
                alice.EnsureMentalCanvas();
                alice.EnsureExperienceQueue();
            }

            // Instantiate visible, articulated mature bodies with EmbodimentDriver & SkinPainMap on stage.
            InstantiateEmbodiedBodies();

            // Matched fresh-memory newborn control cleanly isolated from mature artifact transfer.
            var ctrlPop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            _newbornControl = AgentPersistentState.CreateNew(ctrlPop.Find("son"));
            _newbornControl.AgentId = "newborn_control";
            PhaseLabel = "Continuous Awake: University Festival";

            if (!_loggedStartup)
            {
                _loggedStartup = true;
                Debug.Log($"[S6.15 Festival] Initialized continuous 18y Arthur & Alice on Unity PhysX | Bodies={_bodies.Count} | Objects={SceneBuilder.ObjectViews.Count} | WalkEval={ArthurVerification.MeasuredWalkEvalDistance:F2}m | ArtifactPath={ArtifactStorePath}");
            }
        }

        void InstantiateEmbodiedBodies()
        {
            foreach (var oldBody in _bodies.Values)
            {
                if (oldBody != null) Destroy(oldBody.gameObject);
            }
            _bodies.Clear();
            _drivers.Clear();
            _skins.Clear();

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (_bodyMaterial == null && shader != null) _bodyMaterial = new Material(shader);

            Transform stageRoot = SceneBuilder != null && SceneBuilder.LocationRoots.TryGetValue("main-stage", out Transform sr)
                ? sr
                : transform;

            int slotIdx = 0;
            foreach (var kv in _cast)
            {
                string id = kv.Key;
                AgentPersistentState st = kv.Value;
                var personSpec = new PersonSpec
                {
                    Id = id,
                    DisplayName = st.DisplayName ?? id,
                    Sex = string.Equals(st.Sex, "Female", StringComparison.OrdinalIgnoreCase) ? Sex.Female : Sex.Male,
                    Role = MemberRole.Baby,
                    BirthSeed = st.BirthSeed
                };
                var look = AppearanceCatalog.For(personSpec);
                var anatomy = new HumanoidAnatomy(personSpec.BirthSeed);
                SegmentedBody body = CharacterFactory.Build(transform, look, _bodyMaterial, anatomy, HumanoidAnatomy.AdultAgeDays);
                Vector3 spawnPos = stageRoot.position + new Vector3(-0.9f + slotIdx * 1.8f, 0f, -1.2f);
                body.transform.position = spawnPos;

                EmbodimentDriver driver = body.gameObject.GetComponent<EmbodimentDriver>() ?? body.gameObject.AddComponent<EmbodimentDriver>();
                var skin = new SkinPainMap();
                driver.BindSkinPainMap(skin);

                if (st.Walker != null && st.Walker.Genome != null && st.Walker.Genome.Length == WalkLearner.Genes)
                {
                    // Transfer validated locomotor policy into live physical body controller.
                    float cadence = 0.65f + (st.Walker.Genome[0] * 0.1f);
                    float stance = 0.45f;
                    driver.OfferLocomotorPolicy(cadence, stance, 1.0f);
                }

                Vector3 goalPos = stageRoot.position + new Vector3(-0.3f + slotIdx * 0.8f, 0f, 0.4f);
                var sample = new LocomotionSample
                {
                    Stage = MotorStage.Walk,
                    HeightScale = 1.0f,
                    Yaw = 0f,
                    HeadYaw = 0f,
                    HeadPitch = 0f,
                    Traveling = true,
                    Intent = true
                };
                driver.Offer(sample, goalPos, sleeping: false);

                _bodies[id] = body;
                _drivers[id] = driver;
                _skins[id] = skin;
                if (id == "son") _arthurSpawnPos = driver.WorldPosition;
                slotIdx++;
            }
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
            veteran.Walker.Practice(24, 0.7f, new DreamMachine.Util.SeededRandom(4141), null, 0f, 1f);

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

            foreach (var d in _drivers.Values)
            {
                if (d != null) d.SetPaused(IsPaused);
            }
            if (IsPaused) return;

            int activeQueueDepth = 0;
            foreach (var st in _cast.Values)
            {
                if (st?.ExperienceQueue != null) activeQueueDepth += st.ExperienceQueue.PendingQueue.Count;
                if (st?.Callosum != null) activeQueueDepth += st.Callosum.InFlightCount;
            }

            Scheduler.TargetSpeedMultiplier = TargetSpeedMultiplier;
            Scheduler.MaxWorkers = MaxWorkers;
            Scheduler.ThermalThrottleFactor = ThermalThrottleFactor;
            SchedulerDecision sched = Scheduler.ComputeTickBudget(
                Time.unscaledDeltaTime, _lastWallMs, activeQueueDepth, 96, Engine.State.Clock.CoordinateMilliseconds);

            _timer += Time.unscaledDeltaTime;
            if (_timer < Math.Max(0.1f, StepIntervalSeconds) || sched.AllowedTicks <= 0) return;
            _timer = 0f;

            var sw = System.Diagnostics.Stopwatch.StartNew();
            StepContinuousTick();
            sw.Stop();
            _lastWallMs = sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>
        /// Advances one authoritative continuous step across embodiment, sensors, biologically regulated
        /// sleep/dream progression, parallel cognitive workers, and unscripted functional universe decisions.
        /// </summary>
        public void StepContinuousTick()
        {
            if (Engine == null || Arthur == null) return;
            Engine.AdvanceFixedStep(AdaptiveSimulationScheduler.FixedTickSeconds);
            SimulationTicks++;

            long coordMs = Engine.State.Clock.CoordinateMilliseconds;
            var orderedIds = _cast.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

            // 1. Sample embodied physical sensors into each awake individual's SharedMentalCanvas without hidden fault leakage.
            for (int i = 0; i < orderedIds.Count; i++)
            {
                string id = orderedIds[i];
                AgentPersistentState st = _cast[id];
                bool asleep = _sleeping.TryGetValue(id, out bool sl) && sl;

                if (_drivers.TryGetValue(id, out EmbodimentDriver driver) && driver != null)
                {
                    if (id == "son")
                    {
                        ArthurGroundReactionN = driver.TotalGroundReactionForceN;
                        ArthurNativeDisplacementM = Mathf.Max(ArthurNativeDisplacementM, Vector3.Distance(_arthurSpawnPos, driver.WorldPosition));
                        ArthurPhysicalSteps = driver.StepCount;
                        ArthurVerification?.RecordNativePhysicsLocomotion(
                            ArthurNativeDisplacementM,
                            ArthurPhysicalSteps,
                            ArthurGroundReactionN,
                            driver.MeasureMaxJointAnchorSeparationM());
                    }

                    if (!asleep && _bodies.TryGetValue(id, out SegmentedBody body) && body != null && st.MentalCanvas != null)
                    {
                        float[] jointPose = body.Measure();
                        SampleEmbodiedSurroundingsIntoCanvas(st.MentalCanvas, driver, jointPose, coordMs);
                    }
                }
            }

            // 2. Biologically regulated sleep/wake state + progressive dream frame advancement.
            for (int i = 0; i < orderedIds.Count; i++)
            {
                string id = orderedIds[i];
                AgentPersistentState st = _cast[id];
                bool wasSleeping = _sleeping.TryGetValue(id, out bool sl) && sl;
                SceneWorldBuilder.BiologicalStepAndRegulateSleep(
                    st, Engine, (float)AdaptiveSimulationScheduler.FixedTickSeconds, wasSleeping, exertionActive: true, out bool nowSleeping);
                _sleeping[id] = nowSleeping;

                if (id == "son" && st.ActiveDreamSession != null && st.ActiveDreamSession.IsComplete)
                    ArthurDreamSequence = st.ActiveDreamSession.ToMultimodalSequence();
            }

            // 3. Unscripted decision steps across awake cast members via bounded parallel executor.
            var awakeIds = orderedIds.Where(id => !_sleeping.TryGetValue(id, out bool sl) || !sl).ToList();
            if (awakeIds.Count > 0)
            {
                ParallelExecutor.MaxWorkers = MaxWorkers;
                ParallelExecutor.ExecuteBatch(
                    awakeIds,
                    id => id,
                    id => id == "son" ? "diagnose-stage-amplifier" : "check-stage-acoustics",
                    (id, goal) =>
                    {
                        string topic = id == "son" ? "audio-equipment" : "music";
                        UniverseCognitiveRunner.StepSquireDecision(_cast[id], Engine, goal: goal, topic: topic, searchBudget: 6);
                        DecisionsExecuted++;
                    });
            }

            bool arthurSleeping = _sleeping.TryGetValue("son", out bool aslp) && aslp;
            PhaseLabel = arthurSleeping
                ? $"Sleep: Progressive Dream ({Arthur?.ActiveDreamSession?.ConstructedFrames.Count ?? 0}/{Arthur?.ActiveDreamSession?.TargetFrameCount ?? 0})"
                : Scheduler.BackpressureActive
                    ? $"Continuous Awake (Throttled {Scheduler.EffectiveSpeedMultiplier:F1}x)"
                    : "Continuous Awake: Embodied Existence";

            SceneBuilder?.SyncVisuals(Engine.State);
            FunctionalObject amp = Engine.State.FindObject("stage-amplifier");
            if (amp != null && amp.ObservableAttributes.TryGetValue("status", out string ampSt) && ampSt == "healthy")
                AmplifierRepaired = true;
        }

        void SampleEmbodiedSurroundingsIntoCanvas(SharedMentalCanvas canvas, EmbodimentDriver driver, float[] jointPose, long coordMs)
        {
            var sensory = new SensoryCanvasPayload();
            if (jointPose != null)
                Array.Copy(jointPose, sensory.ProprioceptivePose, Math.Min(jointPose.Length, sensory.ProprioceptivePose.Length));
            sensory.TactileForces[0] = Math.Clamp(driver.LeftFootReactionN / 400f, 0f, 1f);
            sensory.TactileForces[1] = Math.Clamp(driver.RightFootReactionN / 400f, 0f, 1f);
            sensory.TactileForces[2] = Math.Clamp(driver.ActiveSkinParesthesia, 0f, 1f);

            if (SceneBuilder == null) return;
            Vector3 me = driver.WorldPosition;
            foreach (var kv in SceneBuilder.ObjectViews)
            {
                FunctionalObjectView view = kv.Value;
                if (view == null) continue;
                Vector3 delta = view.transform.position - me;
                float dist = Math.Max(0.25f, delta.magnitude);
                float atten = 1f / (1f + 0.35f * dist * dist);

                sensory.SpatialOccupancy[0] = Math.Clamp(delta.x * 0.25f, -1f, 1f);
                sensory.SpatialOccupancy[1] = Math.Clamp(delta.y * 0.25f, -1f, 1f);
                sensory.SpatialOccupancy[2] = Math.Clamp(delta.z * 0.25f, -1f, 1f);
                sensory.SpatialOccupancy[3] = Math.Clamp(dist * 0.1f, 0f, 1f);
                sensory.VisualPatch[0] = atten;
                sensory.AuditorySpectrum[0] = view.LastObservableStatus.Contains("hum") ? 0.8f * atten : 0.15f * atten;

                canvas.ObserveMultimodalReality(
                    view.ObjectId, view.ObjectId, view.Category ?? "object",
                    delta.x, delta.y, delta.z, atten, 0.25f, 0f, coordMs, sensory);
            }
        }

        public void SaveFestivalCheckpoint(string path)
        {
            SceneWorldBuilder.SaveCommissionedSession(path, Engine, _cast, _sleeping);
        }

        public void LoadFestivalCheckpoint(string path)
        {
            Engine = SceneWorldBuilder.LoadCommissionedSession(path, out var loadedCast, out var loadedSleep);
            _cast.Clear();
            foreach (var kv in loadedCast) _cast[kv.Key] = kv.Value;
            _sleeping.Clear();
            foreach (var kv in loadedSleep) _sleeping[kv.Key] = kv.Value;
            SceneBuilder?.BuildFromWorldState(Engine.State);
            InstantiateEmbodiedBodies();
        }
    }
}
