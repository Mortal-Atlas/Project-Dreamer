using System.Collections.Generic;
using System.IO;
using System.Text;
using DreamMachine.Affect;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Experiment;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Social;
using DreamMachine.Util;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using DreamMachine.Sim;
using DreamMachine.World;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Builds the yard at play time: 6 babies, 6 mentors, objects, day and night, vision.
    /// The scored learning lives in the pure C# core. This class only shows it and feeds it
    /// what the bodies and cameras can actually sense.
    /// </summary>
    public sealed partial class DreamMachineApp : MonoBehaviour
    {
        const float AwakeSeconds = 36f;
        const float NightSeconds = 16f;

        sealed class Actor
        {
            public PersonSpec Spec;
            public AppearanceProfile Look;
            public SegmentedBody Body;
            public AgentPersistentState State;
            public AgentMind Mind;
            public PoseMapper Mapper;
            public HebbianWetware Wetware;
            public float[] Smoothed;
            public Vector3 Pos;
            public float Yaw;
            public float GaitDistance;
            public float NextPractice;
            public float NextEncounter;
            public bool LocalAvatarChecked;
            public HouseholdAvatar LocalAvatar;
            public OcularState EyeState;
            public Vector3 EyeHeadAngles;
            public Vector3 ReachViewPosition;
            public Quaternion ReachViewRotation;
            public int ReachViewTick = -1;
            public byte[] ReachRetina;
            public byte[] CapturedLeftEye, CapturedRightEye;
            public int CapturedEyeTick = -1;
            public bool CapturedLeftOpen, CapturedRightOpen;
            public Vector3 CapturedEyeOrigin, CapturedHeadForward, CapturedGaze;
            public (GraspPoint Palm, Vector3 LocalPoint, int StartTick) TactileCue;
            public int LastObjectContactTick = -100;
            public bool OrientingToTouch;
            public Vector3 ReachViewOrigin;
            public Vector3 WorkshopSightPoint;
            public int WorkshopSightTick = -1;
            public int EyeTick;
            public readonly List<PoseFrame> Seen = new List<PoseFrame>();
        }

        PopulationConfig _pop;
        GroupMind _groups;
        HiddenRuleWorld _world;
        List<ObjectInstance> _pool;
        readonly Dictionary<string, Actor> _actors = new Dictionary<string, Actor>();
        readonly List<Actor> _babies = new List<Actor>();
        readonly Dictionary<string, Transform> _props = new Dictionary<string, Transform>();
        readonly List<GameObject> _dreams = new List<GameObject>();
        readonly List<GrowthSample> _growth = new List<GrowthSample>();
        readonly Vector3[] _anchors = { new Vector3(-4f, 0f, 0f), new Vector3(4f, 0f, 0f) };

        MobileHud _hud;
        Camera _eye;
        Camera _seg;
        RenderTexture _eyeRt;
        RenderTexture _segRt;
        Light _sun;
        Material _unlit;
        Shader _idShader;
        Font _font;
        Transform _dreamAnchor;
        TextMesh _banner;
        string _startupFailure;
        bool _archiveHouseholdBaseline;
        bool _awaitingLifeChoice;
        bool _startedNewLife;
        bool _preservedPreviousSave;
        GameObject _lifeChoiceOverlay;
        Transform _peopleRoot;

        public static DreamMachineApp Active { get; private set; }
        public WorldSimulation Simulation => _sim;
        public bool Paused => _governor.Paused;
        public bool AwaitingLifeChoice => _awaitingLifeChoice;

        int _focus;
        int _day;
        int _encounters;
        float _clock;
        double _observedPhysicsTime = -1;
        float _visionTimer;
        Texture2D _dreamKeyframe;
        float _orbitYaw = 35f;
        float _orbitPitch = 28f;
        float _zoom = 8f;
        Vector3 _lastPointer;
        bool _night;
        bool _performance = true;
        bool _ruleAnnounced;
        bool _ready;
        int _replayRows;
        WorldSimulation _sim;
        double _lastTickWallMs = 0.2;
        const string SimulationTrayId = "simulation";
        TrayWorkspace _workspace;
        float _nextTrayRefresh;
        TimeGovernor _governor = new TimeGovernor();
        QualityPreset _preset = QualityPreset.Phone;
        float _achieved = 1f;
        float _ticksPerSec;
        float[] _poseBuf = new float[10];
        readonly System.Collections.Generic.List<GameObject> _elementMarks = new System.Collections.Generic.List<GameObject>();
        int _markFrame;
        RemoteView _remote;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoBoot()
        {
            if (Application.isBatchMode) return;
            if (Object.FindAnyObjectByType<ElbowLabView>() != null) return;
            if (Object.FindAnyObjectByType<LowerBodyLabView>() != null) return;
            if (Object.FindAnyObjectByType<HandLabView>() != null) return;
#if UNITY_2023_1_OR_NEWER
            if (Object.FindAnyObjectByType<DreamMachineApp>() != null) return;
#else
            if (Object.FindObjectOfType<DreamMachineApp>() != null) return;
#endif
            var go = new GameObject("DreamMachine");
            go.AddComponent<DreamMachineApp>();
        }

        void Start()
        {
            Active = this;
            TextAsset familyFile = Resources.Load<TextAsset>("family");
            _pop = familyFile != null ? PopulationConfig.FromJson(familyFile.text) : PopulationConfig.CreateDefault();
            try
            {
                // Never silently load old checkpoints or agent saves on startup:
                // initialize a clean Day 1, tick 0 world and let the user choose New Life or Continue Life.
                _sim = CreateFreshNewLifeSimulation();
                _pop = _sim.Population;
                _preset = _sim.Preset;
                _night = _sim.IsNight;
                _day = _sim.DayIndex;
                _startedNewLife = true;
                _awaitingLifeChoice = !Application.isBatchMode;
                _governor.Paused = _awaitingLifeChoice;
            }
            catch (System.Exception error) when (error is IOException || error is InvalidDataException ||
                error is System.UnauthorizedAccessException)
            {
                _startupFailure = "Simulation paused. Initial household could not be created.\n" + error.Message
                    + "\n" + Application.persistentDataPath;
                Debug.LogError(_startupFailure, this);
                return;
            }

            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            EnsureEventSystem();
            EnsureSun();
            Shader visible = Shader.Find("DreamMachine/Toon");
            if (visible == null) visible = Shader.Find("DreamMachine/ColorUnlit");
            if (visible == null) visible = Shader.Find("Unlit/Color");
            _unlit = new Material(visible);
            BuildGround();
            _idShader = Shader.Find("DreamMachine/IdColor");
            _groups = new GroupMind();
            _groups.Step(0, 0, 7);
            _world = new HiddenRuleWorld { ShiftAt = 18 };
            _pool = HiddenRuleWorld.StandardPool();
            var looks = LoadLooks();
            if (_sim.Home == null) BuildProps();
            else BuildLivingRoom();
            BuildPeople(looks);
            BuildCameras();
            BuildHud();
            BuildResearchHub();
            _dreamAnchor = new GameObject("DreamAnchor").transform;
            _banner = CreateBanner();
            if (_sim.Home != null) _banner.text = "";
            TextAsset replay = Resources.Load<TextAsset>("Wetware/brian2_replay");
            if (replay != null)
            {
                var wet = new ReplayFileWetware();
                wet.LoadText(replay.text);
                _replayRows = wet.Rows.Count;
            }
            BuildHome();
            _ready = true;
            ShowFamilyRigs();
            SelectBaby(0);
            _workspace = new TrayWorkspace("DreamMachine.Workspace.v1.");
            var clockLayout = DefaultSimulationTray();
            if (_sim.Home != null) clockLayout.Visible = false;
            _workspace.Register(SimulationTrayId, "Simulation controls", new Vector2(540, 118), clockLayout,
                BuildSimulationControls, () => _timeLabel = null, RefreshSimulationControls);
            RegisterAudioTray();
            if (_sim.Home != null) { RegisterLivingTray(); RegisterPracticeTray(); }
            _workspace.RestoreVisibility();
            if (_sim.Home != null)
            {
                RestoreHouseholdBodies();
                DrawLiving(0.1f);
                BuildHouseholdShell();
            }
            if (_awaitingLifeChoice) BuildLifeChoiceOverlay();
            var arguments = System.Environment.GetCommandLineArgs();
            bool lowRendering = System.Array.IndexOf(arguments, "-dreamer-low-rendering") >= 0;
            if (lowRendering || System.Array.IndexOf(arguments, "-dreamer-native-clock") >= 0)
                ConfigureNativeClock(true, lowRendering);
            int dreamSpool = System.Array.IndexOf(arguments, "-dreamer-night-spool");
            if (dreamSpool >= 0 && dreamSpool + 1 < arguments.Length && !arguments[dreamSpool + 1].StartsWith("-"))
                _nightSpool = arguments[dreamSpool + 1];
        }

        void OnGUI()
        {
            if (string.IsNullOrEmpty(_startupFailure)) return;
            var style = new GUIStyle(GUI.skin.label) { wordWrap = true };
            GUI.Label(new Rect(16, 16, Mathf.Max(16, Screen.width - 32), 180), _startupFailure, style);
        }

        void Update()
        {
            if (!_ready || _sim == null) return;
            float real = Time.unscaledDeltaTime;
            if (real > 0.1f) real = 0.1f;
            double fixedNow = Time.fixedTimeAsDouble;
            float elapsedPhysics = _observedPhysicsTime < 0 ? 0f : (float)(fixedNow - _observedPhysicsTime);
            _observedPhysicsTime = fixedNow;
            HandleTimeKeys();
            bool scriptClock = OwnNativeClock();
            SyncEmbodimentPauseState();
            if (!scriptClock) ObserveHouseholdBodies();
            UpdatePracticeReplay();
            if (_workspace != null && Time.unscaledTime >= _nextTrayRefresh)
            {
                _nextTrayRefresh = Time.unscaledTime + 0.2f;
                _workspace.RefreshVisible();
            }
            if (_remote != null && _remote.Active && _remote.Latest != null && _remote.Latest.Length > 0)
            {
                if (!_governor.Paused)
                {
                    ApplyRemote(_remote.Latest);
                    _night = _sim.IsNight;
                    StepActors(Mathf.Min(0.05f, real));
                }
                OrbitCamera();
                BillboardLabels();
                RefreshHud();
                if (_timeLabel != null) _timeLabel.text = _remote.Status + "  " + _remote.Latest;
                return;
            }
            int budget = _preset == QualityPreset.Phone ? 40 : _preset == QualityPreset.Laptop ? 140 : 500;
            float budgetMs = _preset == QualityPreset.Phone ? 8f : _preset == QualityPreset.Laptop ? 14f : 22f;
            bool nativeHousehold = _sim.Home != null;
            if (nativeHousehold) _sim.Conversation.NativeSpeechPosition ??= NativeSpeechPosition;
            int beforeTick = _sim.TickCount;
            int nativePlan = nativeHousehold && !scriptClock ? _governor.PlanNative(real, WorldSimulation.Dt, elapsedPhysics) : 0;
            int ran = 0;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (scriptClock) ran = AdvanceNativeFrame(Time.unscaledDeltaTime, budgetMs);
            else if (_governor.TakeSingleStep())
            {
                AdvanceHouseholdTick();
                ran = 1;
            }
            else if (_governor.CatchingUp && !_governor.Paused)
            {
                float goal = WorldSimulation.AgeOf(_governor.CatchStage);
                int limit = nativeHousehold ? nativePlan : budget;
                while (!_governor.Paused && ran < limit && watch.Elapsed.TotalMilliseconds < budgetMs && _sim.MinAgeDays() < goal)
                {
                    AdvanceHouseholdTick();
                    ran++;
                }
                if (_sim.MinAgeDays() >= goal)
                {
                    _governor.CatchingUp = false;
                    _governor.TargetScale = 1f;
                }
            }
            else
            {
                int queueDepth = 0;
                for (int i = 0; i < _sim.Children.Count; i++)
                {
                    var childState = _sim.Children[i].State;
                    if (childState?.ExperienceQueue != null) queueDepth += childState.ExperienceQueue.PendingQueue.Count;
                    if (childState?.Callosum != null) queueDepth += childState.Callosum.InFlightCount;
                }
                _sim.Scheduler.TargetSpeedMultiplier = _governor.TargetScale;
                _sim.Scheduler.FrameBudgetMs = budgetMs;
                SchedulerDecision sched = _sim.Scheduler.ComputeTickBudget(
                    real, _lastTickWallMs, queueDepth, 96, _sim.CoordinateMilliseconds);

                int want = nativeHousehold ? nativePlan : _governor.Plan(real, WorldSimulation.Dt, budget);
                if (!nativeHousehold && sched.BackpressureActive && sched.AllowedTicks > 0)
                    want = System.Math.Min(want, System.Math.Max(1, sched.AllowedTicks));
                while (!_governor.Paused && ran < want && watch.Elapsed.TotalMilliseconds < budgetMs)
                {
                    AdvanceHouseholdTick();
                    ran++;
                }
                if (!nativeHousehold) _governor.Accumulator += (want - ran) * WorldSimulation.Dt;
            }
            watch.Stop();
            if (ran > 0)
                _lastTickWallMs = watch.Elapsed.TotalMilliseconds / ran;
            float wall = scriptClock ? Time.unscaledDeltaTime : real;
            bool budgetHit = watch.Elapsed.TotalMilliseconds >= budgetMs - 0.05 || (scriptClock && _nativeFrameLimited);
            ObservePlayRate(ran, wall, scriptClock, budgetHit);
            ServiceDreamRenders();
            float dt = Mathf.Min(.1f, ran * WorldSimulation.Dt);
            if (!scriptClock)
            {
                RefreshSimulationTime();
                if (ran > 0) StepActors(dt, real);
                else if (nativeHousehold && !_governor.Paused && !_awaitingLifeChoice)
                    StepActors(Mathf.Min(.05f, real));
                ObserveNativeMotion();
                bool livedTick = nativeHousehold && _sim.TickCount > beforeTick;
                UpdateShelfPlayback(livedTick);
                if (livedTick) StepLearnerEyes();
                if (livedTick && !_sim.IsNight && _sim.TickCount % 20 == 0)
                    CaptureDreamKeyframe();
            }
            OrbitCamera();
            ApplyShellCamera();
            ShellClick();
            if (_shellClock != null && Time.unscaledTime >= _nextHubRefresh)
                RefreshHouseholdShell();
            BillboardLabels();
            _visionTimer += dt;
            EvaluateVisualGovernor(Time.smoothDeltaTime);
            float visionEvery = VisualGovernor.EffectiveSamplingIntervalSeconds;
            if ((_sim.Home == null || _researchPresentation || (_hub != null && _hub.Visible)) &&
                _achieved < 12f && _visionTimer >= visionEvery)
            {
                _visionTimer = 0f;
                if (!VisualGovernor.SleepReducedRendering)
                    CaptureVision();
            }
            if (_achieved < 20f || (_markFrame++ % 5) == 0) RefreshElementMarks();
            RefreshHud();
            if (_hub != null && _hub.Visible && Time.unscaledTime >= _nextHubRefresh)
            {
                _nextHubRefresh = Time.unscaledTime + 0.2f;
                RefreshResearchHub();
            }
            if (_sun != null)
            {
                _sun.intensity = _night ? 0.12f : 1.05f;
                _sun.color = _night ? new Color(0.55f, 0.65f, 0.95f) : new Color(1f, 0.96f, 0.88f);
                bool sleepReduce = _night && _sim.DayNightPacing.Enabled && _sim.DayNightPacing.Config.ReduceWorldRenderingDuringSleep;
                _sun.shadows = (_performance || sleepReduce) ? LightShadows.None : LightShadows.Soft;
            }
            var camera = Camera.main;
            if (camera != null)
                camera.backgroundColor = _night
                    ? new Color(0.04f, 0.06f, 0.12f)
                    : new Color(0.62f, 0.78f, 0.90f);
            RefreshFamilyRigs();
        }

        void RefreshSimulationTime()
        {
            bool wasNight = _night;
            int prevDay = _day;
            _night = _sim.IsNight;
            _day = _sim.DayIndex;
            _clock = _sim.DayNightPacing.Enabled
                ? _sim.DayNightPacing.CycleClockSeconds
                : (_sim.SimSeconds % WorldSimulation.DayLength);
            if (_day > prevDay && !_night && !wasNight)
            {
                BeginNight();
                EndNight();
            }
            if (_night && !wasNight) BeginNight();
            if (!_night && wasNight) EndNight();
        }

        void StepActors(float dt, float motionDt = 0f)
        {
            if (_sim.Home != null && (_remote == null || !_remote.Active)) { DrawLiving(dt, motionDt); return; }
            for (int g = 0; g < 2; g++)
            {
                MoveAnchor(g, dt);
            }
            foreach (Actor actor in _actors.Values)
            {
                actor.LocalAvatar?.SetVisible(false);
                actor.Body.ShowEarlyClothes(false);
                Vector3 before = actor.Pos;
                if (actor.Spec.Role == MemberRole.Baby) StepBaby(actor, dt);
                else StepMentor(actor, dt);
                Vector3 change = actor.Pos - before;
                float moved = change.magnitude;
                actor.GaitDistance += moved;
                float yaw = moved > 0.0001f ? Mathf.Atan2(change.x, change.z) * Mathf.Rad2Deg : actor.Yaw;
                actor.Body.ApplyGroundedGait(actor.GaitDistance, moved, yaw);
                actor.Body.transform.position = actor.Pos;
                if (actor.Spec.Role != MemberRole.Baby) RememberPose(actor);
            }
        }

        void MoveAnchor(int groupIndex, float dt)
        {
            Vector3 home = groupIndex == 0 ? new Vector3(-4.2f, 0f, 0f) : new Vector3(4.2f, 0f, 0f);
            if (PopulationConfig.RoutineAt(_sim.SimSeconds, WorldSimulation.DayLength, WorldSimulation.AwakeLength)
                != FamilyRoutine.Play) return;
            const float speed = 0.4f;
            float ang = _sim.SimSeconds * 0.18f + groupIndex;
            Vector3 desired = home + new Vector3(Mathf.Sin(ang) * 2.4f, 0f, Mathf.Cos(ang) * 2.4f);
            Vector3 dir = desired - _anchors[groupIndex];
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.05f)
            {
                _anchors[groupIndex] += dir.normalized * speed * dt;
            }
        }

        void StepMentor(Actor actor, float dt)
        {
            PersonSpec baby = _pop.Find(actor.Spec.PairedWithId);
            Actor babyActor;
            _actors.TryGetValue(baby.Id, out babyActor);
            Vector3 anchor = _anchors[actor.Spec.Group == GroupId.Boys ? 0 : 1];
            Vector3 babyPos = babyActor != null ? babyActor.Pos : anchor;
            float duty = SocialAttention.DutyToLeader(actor.Spec);
            Vector3 slot = anchor + Slot(actor.Spec);
            Vector3 goal = actor.Spec.IsLeader
                ? Vector3.Lerp(anchor, babyPos, 0.2f)
                : Vector3.Lerp(slot, babyPos, 0.45f + 0.2f * duty);
            goal.y = 0f;
            Vector3 delta = goal - actor.Pos;
            delta.y = 0f;
            if (PopulationConfig.RoutineAt(_sim.SimSeconds, WorldSimulation.DayLength, WorldSimulation.AwakeLength)
                == FamilyRoutine.Play && delta.sqrMagnitude > 0.0025f)
            {
                Vector3 change = Vector3.ClampMagnitude(delta, dt * 0.48f);
                float clear = YardClearance.MotionFraction(actor.Pos.x, actor.Pos.z, change.x, change.z, 0.18f);
                if (clear < 0.01f)
                {
                    // Retain a tangential component when the direct follow route hits a fixed obstacle.
                    var x = new Vector3(change.x, 0f, 0f);
                    var z = new Vector3(0f, 0f, change.z);
                    Vector3 stepX = x * YardClearance.MotionFraction(actor.Pos.x, actor.Pos.z, x.x, 0f, 0.18f);
                    Vector3 stepZ = z * YardClearance.MotionFraction(actor.Pos.x, actor.Pos.z, 0f, z.z, 0.18f);
                    change = stepX.sqrMagnitude >= stepZ.sqrMagnitude ? stepX : stepZ;
                }
                else change *= clear;
                actor.Pos += change;
                if (change.sqrMagnitude > 0.00000001f)
                    actor.Yaw = Mathf.Atan2(change.x, change.z) * Mathf.Rad2Deg;
            }
            MentorMotion.WriteAngles("idle", _sim.SimSeconds, actor.Spec.BirthSeed, _poseBuf);
            SmoothAndApply(actor, _poseBuf, dt);
        }

        void StepBaby(Actor actor, float dt)
        {
            actor.Body.ApplyDevelopmentAge(WorldSimulation.AnatomyAge(actor.State.Physiology.AgeDays));
            if (_sim != null)
            {
                SimChild child = _sim.Find(actor.Spec.Id);
                if (child != null)
                {
                    actor.Pos = new Vector3(child.X, 0f, child.Z);
                    actor.Yaw = child.Yaw;
                    MentorMotion.WriteAngles("idle", _sim.SimSeconds, actor.Spec.BirthSeed, _poseBuf);
                    SmoothAndApply(actor, _poseBuf, dt);
                    return;
                }
            }
            EmotionState mood = actor.State.Emotions;
            mood.Tick(dt);
            if (!_night) mood.Excite(0.02f * dt, 0f, 0f, 0f, 0.03f * dt);
            int groupIndex = actor.Spec.Group == GroupId.Boys ? 0 : 1;
            Vector3 home = _anchors[groupIndex] + Slot(actor.Spec);
            float learned = Mathf.Max(0f, actor.State.Walker.BestDistance) / 4f;
            if (learned > 0.55f) learned = 0.55f;
            if (_night) learned = 0f;
            Vector3 face = home - actor.Pos;
            face.y = 0f;
            if (face.sqrMagnitude > 0.05f)
            {
                actor.Yaw = Mathf.LerpAngle(actor.Yaw, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-dt * 2f));
            }
            Vector3 forward = Quaternion.Euler(0f, actor.Yaw, 0f) * Vector3.forward;
            actor.Pos += forward * learned * dt;
            if (actor.Pos.magnitude > 12f) actor.Pos = actor.Pos.normalized * 12f;
            actor.Pos.y = 0f;
            if (_night)
            {
                float[] rest = MentorMotion.PoseAngles("sit", 0f, 0);
                SmoothAndApply(actor, rest, dt);
            }
            else
            {
                BodyPose pose = actor.State.Walker.PoseAt(_sim != null ? _sim.SimSeconds : Time.time);
                SmoothAndApply(actor, pose.ToArray(), dt);
                actor.NextPractice -= dt;
                if (actor.NextPractice <= 0f)
                {
                    actor.NextPractice = _performance ? 2.4f : 1.3f;
                    Practice(actor);
                }
                actor.NextEncounter -= dt;
                if (actor.NextEncounter <= 0f)
                {
                    actor.NextEncounter = 4.5f;
                    EncounterNearest(actor);
                }
            }
            RememberPose(actor);
        }

        void Practice(Actor actor)
        {
            PoseTrace trace = ObserveSomeone(actor);
            float weight = 0.3f * actor.State.Emotions.LearningRate;
            var rng = new SeededRandom(actor.Spec.BirthSeed + _day * 97 + _encounters + 3);
            float before = actor.State.Walker.BestDistance;
            int iterations = _performance ? 2 : 4;
            actor.State.Walker.Practice(iterations, actor.State.Emotions.Exploration, rng, trace, weight);
            float gain = actor.State.Walker.BestDistance - before;
            if (gain > 0.02f) actor.State.Emotions.Excite(0f, 0f, 0.12f, -0.04f, 0.02f);
            else actor.State.Emotions.Excite(0.04f, 0.06f, 0f, 0.05f, 0.02f);
            if (actor.State.Walker.BestDistance < 0.05f) actor.State.Emotions.Excite(0f, 0.02f, 0f, 0.08f, 0f);
            actor.Wetware.Step(0.1f, new[]
            {
                actor.State.Walker.BestDistance,
                actor.State.Emotions.Curiosity,
                actor.State.Emotions.FearOfFalling,
                actor.State.Emotions.Fatigue
            });
            actor.Wetware.ApplyPlasticity(gain);
        }

        PoseTrace ObserveSomeone(Actor baby)
        {
            float total = 0f;
            foreach (Actor other in _actors.Values)
            {
                total += SocialAttention.AttentionWeight(baby.Spec, other.Spec);
            }
            var rng = new SeededRandom(baby.Spec.BirthSeed + Mathf.RoundToInt(Time.time * 10f) + 19);
            float pick = rng.NextFloat() * Mathf.Max(0.0001f, total);
            float run = 0f;
            Actor chosen = null;
            foreach (Actor other in _actors.Values)
            {
                run += SocialAttention.AttentionWeight(baby.Spec, other.Spec);
                if (run >= pick)
                {
                    chosen = other;
                    break;
                }
            }
            if (chosen == null || chosen.Seen.Count == 0)
            {
                PersonSpec leader = _pop.LeaderOf(baby.Spec.Group);
                Actor leaderActor;
                if (leader != null && _actors.TryGetValue(leader.Id, out leaderActor)) chosen = leaderActor;
            }
            if (chosen == null || chosen.Seen.Count == 0) return null;
            return CopyTrace(chosen, baby.Mapper);
        }

        void EncounterNearest(Actor actor)
        {
            ObjectInstance nearest = null;
            float best = 6f;
            for (int i = 0; i < _pool.Count; i++)
            {
                var p = new Vector3(_pool[i].WorldX, 0f, _pool[i].WorldZ);
                float d = Vector3.Distance(new Vector3(actor.Pos.x, 0f, actor.Pos.z), p);
                if (d < best)
                {
                    best = d;
                    nearest = _pool[i];
                }
            }
            if (nearest == null) nearest = _pool[_encounters % _pool.Count];
            TrialDecision decision = actor.Mind.Encounter(nearest, _encounters, _world);
            _encounters++;
            actor.State.BeliefsTried++;
            if (decision.Correct) actor.State.BeliefsCorrect++;
            if (!_ruleAnnounced && decision.Phase == 2)
            {
                _ruleAnnounced = true;
                _banner.text = "The yard changed its hidden rule.\nOld beliefs must be amended, not erased.";
            }
            actor.State.Observations.Add(new VisualObservation
            {
                ObjectId = nearest.Id,
                Category = nearest.CategoryLabel,
                Color = nearest.Color,
                Shape = nearest.Shape,
                Day = _day,
                Trial = _encounters,
                WorldX = nearest.WorldX,
                WorldY = nearest.WorldY,
                WorldZ = nearest.WorldZ,
                Appearance = nearest.CategoryLabel
            });
            Trim(actor);
            if (!decision.Correct) actor.State.Emotions.Excite(0.03f, 0.07f, 0f, 0f, 0f);
            else actor.State.Emotions.Excite(0f, 0f, 0.06f, 0f, 0f);
        }

        string _nightSpool;

        void BeginNight()
        {
            _night = true;
            if (_sim.Home != null)
            {
                _sim.ConsolidateNightLearning();
                if (!string.IsNullOrEmpty(_nightSpool))
                {
                    try { LocalDreamSpool.Request(_sim, _sim.DayIndex + 1, _nightSpool); }
                    catch (System.Exception error) when (error is System.IO.IOException || error is System.UnauthorizedAccessException)
                    {
                        Debug.LogWarning("The local dream spool could not accept the night snapshot. " + error.Message);
                    }
                }
                _banner.text = "";
                return;
            }
            _banner.text = "Night. They dream what they saw, and amend what they believe.";
            for (int i = 0; i < _babies.Count; i++)
            {
                Actor baby = _babies[i];
                var rng = new SeededRandom(baby.Spec.BirthSeed + _day * 13 + 5);
                List<DreamProp> props = new DreamRecombinator().Remix(baby.State.Observations, new LibraryTwo(), rng);
                if (i == _focus) ShowDream(baby, props);
                LogGrowth(baby, "night");
            }
        }

        void EndNight()
        {
            for (int i = 0; i < _dreams.Count; i++) Destroy(_dreams[i]);
            _dreams.Clear();
            _night = false;
            _clock = 0f;
            if (_sim.Home != null)
            {
                _sim.OnMorningWake();
                OnLivingMorningWake();
            }
            _banner.text = _sim.Home == null ? "Day " + (_day + 1) + ". Awake. Touch the world and try the legs again." : "";
            for (int i = 0; i < _babies.Count; i++) LogGrowth(_babies[i], "awake");
            if (_sim.Home == null) SaveAll();
        }

        void ShowDream(Actor baby, List<DreamProp> props)
        {
            for (int i = 0; i < _dreams.Count; i++) Destroy(_dreams[i]);
            _dreams.Clear();
            _dreamAnchor.position = baby.Pos + Quaternion.Euler(0f, baby.Yaw, 0f) * Vector3.forward * 1.6f;
            for (int i = 0; i < props.Count; i++)
            {
                DreamProp prop = props[i];
                PrimitiveType type = prop.Shape == "Sphere" ? PrimitiveType.Sphere
                    : prop.Shape == "Capsule" ? PrimitiveType.Capsule
                    : prop.Shape == "Cylinder" ? PrimitiveType.Cylinder
                    : PrimitiveType.Cube;
                var go = GameObject.CreatePrimitive(type);
                go.name = "Dream " + prop.SourceObjectId;
                var collider = go.GetComponent<Collider>();
                if (collider != null) Destroy(collider);
                go.transform.position = _dreamAnchor.position + new Vector3((i % 4) * 0.55f - 0.8f, 0.45f, (i / 4) * 0.55f);
                go.transform.localScale = Vector3.one * 0.35f;
                go.GetComponent<Renderer>().sharedMaterial = CharacterFactory.MakeMaterial(_unlit, CharacterFactory.Hex(ColorHex(prop.Color)), 0);
                _dreams.Add(go);
            }
        }

        void CaptureDreamKeyframe()
        {
            if (_babies.Count > 0)
                CaptureBinocular(_babies[(_sim.TickCount / 20 - 1) % _babies.Count], remember: true);
        }

        void CaptureVision()
        {
            if (_babies.Count == 0) return;
            Actor learner = _babies[_focus];
            if (!RenderEye(learner)) return;
            CaptureBinocular(learner, remember: false, recordWaking: false, reuseExistingNaturalRender: true);
            OcularPreview(learner);
            if (_hud != null)
                _hud.SetPreviews(NaturalPreviewForHud(learner), _segRt, VisionCaption());
        }

        bool RenderEye(Actor baby, bool renderObjectIds = true)
        {
            if (_eye == null || _rightEye == null || _seg == null) return false;
            if (!TryEyeRig(baby, out Transform head, out Transform left, out Transform right)) return false;
            EnsureNaturalVisualTargets();
            OcularState state = baby.State?.Ocular;
            ApplyEyes(state, left, right);
            AimEye(_eye, left, head);
            AimEye(_rightEye, right, head);
            _seg.transform.SetPositionAndRotation(_eye.transform.position, _eye.transform.rotation);
            // Hide ONLY the viewer's own head/hair meshes AND all debug/UI markers ("Intent", "Element", "Dream")
            // during first-person capture so Squires never perceive debug geometry while keeping world occlusion intact.
            var hidden = HideSelfHeadRenderers(baby);
            var hiddenDebug = HideDebugMarkersForSquireVision();
            var camSw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                RenderEyeCameraOrClear(_eye, _leftNaturalRt, state?.LeftOpen ?? true);
                RenderEyeCameraOrClear(_rightEye, _rightNaturalRt, state?.RightOpen ?? true);
                BlitSideBySideStereo(_leftNaturalRt, _rightNaturalRt, _binocularCompareRt);
                if (renderObjectIds && _idShader != null) _seg.Render();
            }
            finally
            {
                camSw.Stop();
                _lastEyeCameraRenderMs = camSw.Elapsed.TotalMilliseconds;
                RestoreDebugMarkers(hiddenDebug);
                RestoreRenderers(hidden, baby);
            }
            return true;
        }

        List<GameObject> HideDebugMarkersForSquireVision()
        {
            var hidden = new List<GameObject>();
            foreach (Actor actor in _actors.Values)
            {
                if (actor?.Body == null) continue;
                Transform intent = actor.Body.transform.Find("Intent");
                if (intent != null && intent.gameObject.activeSelf)
                {
                    intent.gameObject.SetActive(false);
                    hidden.Add(intent.gameObject);
                }
                Transform dream = actor.Body.transform.Find("Dream");
                if (dream != null && dream.gameObject.activeSelf)
                {
                    dream.gameObject.SetActive(false);
                    hidden.Add(dream.gameObject);
                }
            }
            for (int i = 0; i < _elementMarks.Count; i++)
            {
                if (_elementMarks[i] != null && _elementMarks[i].activeSelf)
                {
                    _elementMarks[i].SetActive(false);
                    hidden.Add(_elementMarks[i]);
                }
            }
            return hidden;
        }

        static void RestoreDebugMarkers(List<GameObject> hidden)
        {
            for (int i = 0; i < hidden.Count; i++)
                if (hidden[i] != null) hidden[i].SetActive(true);
        }

        public RenderTexture EyeRenderTexture => _eyeRt;
        public Camera EyeCamera => _eye;

        public bool CaptureFirstPersonEyeNow()
        {
            if (_eye == null || _babies.Count == 0) return false;
            CaptureVision();
            return true;
        }

        static List<Renderer> HideSelfHeadRenderers(Actor actor)
        {
            var hidden = new List<Renderer>();
            Transform label = actor.Body.transform.Find("Label");
            if (label != null)
            {
                var lr = label.GetComponent<Renderer>();
                if (lr != null && lr.enabled) { lr.enabled = false; hidden.Add(lr); }
            }
            if (actor.LocalAvatar != null && actor.LocalAvatar.IsVisible)
            {
                actor.LocalAvatar.SetSelfHeadVisible(false);
                return hidden;
            }
            Transform head = actor.Body.RigPivot("head");
            if (head != null)
            {
                foreach (var r in head.GetComponentsInChildren<Renderer>(true))
                {
                    if (r != null && r.enabled)
                    {
                        r.enabled = false;
                        hidden.Add(r);
                    }
                }
            }
            return hidden;
        }

        static void RestoreRenderers(List<Renderer> hidden, Actor actor)
        {
            if (actor.LocalAvatar != null && actor.LocalAvatar.IsVisible)
                actor.LocalAvatar.SetSelfHeadVisible(true);
            for (int i = 0; i < hidden.Count; i++)
                if (hidden[i] != null) hidden[i].enabled = true;
        }

        void SmoothAndApply(Actor actor, float[] target, float dt)
        {
            if (actor.Smoothed == null || actor.Smoothed.Length != target.Length)
            {
                actor.Smoothed = (float[])target.Clone();
            }
            float blend = 1f - Mathf.Exp(-dt * 8f);
            for (int i = 0; i < target.Length; i++)
            {
                actor.Smoothed[i] = Mathf.Lerp(actor.Smoothed[i], target[i], blend);
            }
            actor.Body.Apply(actor.Smoothed, actor.Yaw);
        }

        void RememberPose(Actor actor)
        {
            float[] measured = actor.Body.Measure();
            actor.Seen.Add(new PoseFrame { SourceId = actor.Spec.Id, Time = _sim.SimSeconds, Angles = measured });
            if (actor.Seen.Count > 18) actor.Seen.RemoveAt(0);
        }

        static PoseTrace CopyTrace(Actor source, PoseMapper mapper)
        {
            var trace = new PoseTrace { SourceId = source.Spec.Id };
            if (source.Seen.Count == 0) return trace;
            float origin = source.Seen[0].Time;
            for (int i = 0; i < source.Seen.Count; i++)
            {
                float[] angles = source.Seen[i].Angles;
                if (mapper != null) angles = mapper.MapToSelf(angles);
                trace.Frames.Add(new PoseFrame
                {
                    SourceId = source.Spec.Id,
                    Time = source.Seen[i].Time - origin,
                    Angles = angles
                });
            }
            return trace;
        }

        void BuildPeople(Dictionary<string, AppearanceProfile> looks)
        {
            var parent = new GameObject("People").transform;
            parent.SetParent(transform, worldPositionStays: true);
            for (int i = 0; i < _pop.People.Count; i++)
            {
                PersonSpec spec = _pop.People[i];
                AppearanceProfile look;
                if (!looks.TryGetValue(spec.Id, out look)) look = AppearanceCatalog.For(spec);
                if (_sim.Home != null) look.DisplayName = LivingName(spec);
                SimChild child = _sim.Find(spec.Id);
                HumanoidAnatomy anatomy = child == null ? new HumanoidAnatomy(spec.BirthSeed) : child.State.Anatomy;
                float developmentAge = child == null ? HumanoidAnatomy.AdultAgeDays : WorldSimulation.AnatomyAge(child.Body.AgeDays);
                SegmentedBody body = CharacterFactory.Build(parent, look, _unlit, anatomy, developmentAge);
                var actor = new Actor
                {
                    Spec = spec,
                    Look = look,
                    Body = body,
                    Mapper = new PoseMapper(spec.BirthSeed),
                    Yaw = spec.Group == GroupId.Boys ? 20f : -20f
                };
                int groupIndex = spec.Group == GroupId.Boys ? 0 : 1;
                actor.Pos = _anchors[groupIndex] + Slot(spec);
                if (child != null)
                {
                    BindChild(actor, child);
                    actor.Pos = new Vector3(child.X, 0f, child.Z);
                    actor.Yaw = child.Yaw;
                    actor.NextPractice = 0.4f * _babies.Count;
                    actor.NextEncounter = 1.5f + _babies.Count;
                    _babies.Add(actor);
                }
                body.transform.position = actor.Pos;
                body.ApplyGroundedGait(0f, 0f, actor.Yaw);
                _actors[spec.Id] = actor;
            }
        }

        static void BindChild(Actor actor, SimChild child)
        {
            actor.State = child.State;
            actor.Mind = child.Mind;
            actor.Wetware = child.Wetware;
        }

        void BuildProps()
        {
            var parent = new GameObject("Yard").transform;
            for (int i = 0; i < _pool.Count; i++)
            {
                ObjectInstance obj = _pool[i];
                PrimitiveType type = obj.Shape == "Sphere" ? PrimitiveType.Sphere
                    : obj.Shape == "Capsule" ? PrimitiveType.Capsule
                    : obj.Shape == "Cylinder" ? PrimitiveType.Cylinder
                    : PrimitiveType.Cube;
                var go = GameObject.CreatePrimitive(type);
                go.name = obj.Id + " " + obj.CategoryLabel;
                go.transform.SetParent(parent, false);
                float scale = type == PrimitiveType.Capsule ? 0.55f : 0.42f;
                float supportHeight = type == PrimitiveType.Capsule || type == PrimitiveType.Cylinder ? scale : scale * 0.5f;
                go.transform.position = new Vector3(obj.WorldX, supportHeight, obj.WorldZ);
                go.transform.localScale = Vector3.one * scale;
                int numeric = i + 1;
                var renderer = go.GetComponent<Renderer>();
                renderer.sharedMaterial = CharacterFactory.MakeMaterial(_unlit, CharacterFactory.Hex(ColorHex(obj.Color)), numeric);
                if (obj.Mark == "Spot")
                {
                    CharacterFactory.Primitive(go.transform, PrimitiveType.Sphere, _unlit, Color.black, new Vector3(0.2f, 0.4f, 0.2f), Vector3.one * 0.35f, numeric);
                }
                else if (obj.Mark == "Stripe")
                {
                    CharacterFactory.Primitive(go.transform, PrimitiveType.Cube, _unlit, new Color(0.95f, 0.95f, 0.9f), Vector3.up * 0.2f, new Vector3(1.1f, 0.18f, 1.1f), numeric);
                }
                _props[obj.Id] = go.transform;
            }
        }

        void BuildGround()
        {
            bool household = _sim.Home != null;
            var ground = GameObject.CreatePrimitive(household ? PrimitiveType.Cube : PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(transform, false);
            ground.transform.localPosition = household ? Vector3.down * .10f : Vector3.zero;
            ground.transform.localScale = household ? new Vector3(32f, .20f, 32f) : new Vector3(3.2f, 1f, 3.2f);
            var renderer = ground.GetComponent<Renderer>();
            renderer.enabled = !household;
            renderer.sharedMaterial = CharacterFactory.MakeMaterial(_unlit, new Color(0.36f, 0.48f, 0.33f), 0);
        }

        void BuildCameras()
        {
            if (Camera.main == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            Camera.main.clearFlags = CameraClearFlags.SolidColor;
            Camera.main.nearClipPlane = 0.05f;
            Camera.main.farClipPlane = 80f;
            _eye = new GameObject("Baby Eye").AddComponent<Camera>();
            _eye.clearFlags = CameraClearFlags.SolidColor;
            _eye.backgroundColor = new Color(0.62f, 0.78f, 0.90f);
            _eye.nearClipPlane = 0.02f;
            _eye.farClipPlane = 50f;
            _eye.fieldOfView = 72f;
            _eye.enabled = false;
            _rightEye = new GameObject("Baby Right Eye").AddComponent<Camera>();
            _rightEye.transform.SetParent(transform, false);
            _rightEye.CopyFrom(_eye);
            _rightEye.targetTexture = null;
            _rightEye.enabled = false;
            _seg = new GameObject("Baby Segmentation").AddComponent<Camera>();
            _seg.clearFlags = CameraClearFlags.SolidColor;
            _seg.backgroundColor = Color.black;
            _seg.nearClipPlane = 0.02f;
            _seg.farClipPlane = 50f;
            _seg.fieldOfView = 72f;
            _seg.enabled = false;
            if (_idShader != null) _seg.SetReplacementShader(_idShader, "");
            EnsureNaturalVisualTargets();
        }

        void BuildHud()
        {
            var hudGo = new GameObject("MobileHud");
            _hud = hudGo.AddComponent<MobileHud>();
            _hud.Build(_font);
            for (int i = 0; i < _babies.Count; i++)
            {
                int index = i;
                _hud.AddPersonButton(_babies[i].Look.DisplayName, delegate { SelectBaby(index); });
            }
            _hud.AddActionButton("Experiment", RunShortExperiment);
            _hud.AddSimulationEntryPoints(ToggleSimulationTray, ResetSimulationLayout);
            if (_sim.Home != null)
            {
                _hud.AddLivingEntryPoints(() => _workspace.Toggle(LifeTray), ToggleResearchPresentation, OpenPracticeTray, ToggleAudioTray, ToggleResearchHub);
                _hud.ShowResearch(false);
            }
            _hud.AddActionButton(_performance ? "Detail" : "Fast", TogglePerformance);
            _hud.AddActionButton("Reset", ResetBabies);
            _hud.AddActionButton("Quality", CyclePreset);
            _hud.AddActionButton("Save age", SaveAge);
            _hud.AddActionButton("Remote", ConnectRemote);
            _hud.SetResult("Tap Experiment for a short logged comparison of the three minds. Drag the view to look around. The sliders are live feelings, 0 to 1.");
        }

        void SelectBaby(int index)
        {
            if (_babies.Count == 0) return;
            _focus = index % _babies.Count;
            if (_focus < 0) _focus += _babies.Count;
            _hud.HighlightPerson(_babies[_focus].Spec.DisplayName);
        }

        void TogglePerformance()
        {
            _performance = !_performance;
            VisualSettings.RequestedProfile = _performance ? VisualQualityProfile.Standard : VisualQualityProfile.High;
            EvaluateVisualGovernor(Time.unscaledDeltaTime);
            EnsureNaturalVisualTargets();
            if (_sun != null) _sun.shadows = _performance ? LightShadows.None : LightShadows.Soft;
        }

        void RunShortExperiment()
        {
            _hud.SetResult("Running 6 seeds, 60 trials, three conditions...");
            ExperimentConfig config = ExperimentConfig.Short();
            ExperimentReport report = new BeliefExperiment().Run(config);
            string dir = Application.persistentDataPath;
            report.WriteCsv(Path.Combine(dir, "belief_trials_short.csv"));
            report.WriteSummary(Path.Combine(dir, "belief_summary.csv"));
            if (Application.isEditor)
            {
                string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ExperimentOutput"));
                report.WriteCsv(Path.Combine(project, "belief_trials_short.csv"));
                report.WriteSummary(Path.Combine(project, "belief_summary.csv"));
            }
            float a = report.MeanAccuracy(MindCondition.LibraryOneOnly, 45, 60);
            float b = report.MeanAccuracy(MindCondition.LibraryOneAndTwo, 45, 60);
            float c = report.MeanAccuracy(MindCondition.Full, 45, 60);
            _hud.SetResult(report.Verdict()
                + "\n\nLate window accuracy"
                + "\nA  prior only     " + a.ToString("0.000")
                + "\nB  prior + ideas  " + b.ToString("0.000")
                + "\nC  lived amendments " + c.ToString("0.000")
                + "\n\nCSV folder:\n" + dir);
        }

        public void SaveAll()
        {
            try
            {
                if (_remote != null && _remote.Active) return;
                if (_careAssignments[0].BedTransfer || _careAssignments[1].BedTransfer)
                {
                    _practiceStatus = "Save after the current bed transfer is finished.";
                    RefreshPractice();
                    return;
                }
                SaveWorldOutingState();
                if (_sim.Home?.BallTransferRunning == true || _sim.Home?.ActiveLookRunning == true || _sim.PhysicalPractice?.AttemptRunning == true ||
                    _sim.PhysicalPractice?.Active == true && _practiceHand != null && !_practiceHand.Settled)
                {
                    _practiceStatus = "Save after the physical interaction settles.";
                    RefreshPractice();
                    return;
                }
                if (_archiveHouseholdBaseline)
                {
                    string source = WorldPath(), archive = source + ".pre-household";
                    if (File.Exists(source) && !File.Exists(archive)) File.Copy(source, archive);
                    _archiveHouseholdBaseline = false;
                }
                PreserveExistingSaveBeforeOverwrite();
                ObserveHouseholdBodies();
                CaptureLivePhysicalSnapshots();
                _sim.SaveCheckpoint(WorldPath());
                WriteGrowth();
                _practiceStatus = "Saved at a settled boundary.";
            }
            catch (System.Exception error) when (error is IOException || error is InvalidDataException ||
                error is System.UnauthorizedAccessException)
            {
                _banner.text = "Save interrupted. See the console for the affected file.";
                Debug.LogError(error, this);
            }
        }

        void CaptureLivePhysicalSnapshots()
        {
            if (_sim == null) return;
            if (_sim.Home != null)
            {
                for (int seat = 0; seat < 2; seat++)
                {
                    Actor mentorActor = _livingActors[seat];
                    MentorEmbodiment mentor = mentorActor?.Body?.GetComponent<MentorEmbodiment>();
                    if (mentor != null)
                        _sim.MentorSnapshots[seat] = mentor.CaptureSnapshot();
                }
            }
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                string id = seat == FamilySeats.Son ? "son" : "daughter";
                if (!_actors.TryGetValue(id, out Actor babyActor) || babyActor?.Body == null) continue;
                EmbodimentDriver driver = babyActor.Body.GetComponent<EmbodimentDriver>();
                InfantState infant = _sim.GetInfantState(id);
                if (driver != null && infant != null)
                {
                    int holder = GetActiveCaregiverSeatForInfant(id);
                    InfantPhysicalSnapshot snap = driver.CapturePhysicalSnapshot(holder);
                    infant.PhysicalSnapshot = snap;
                    if (snap.Valid)
                    {
                        infant.LastPhysicalPosX = snap.RootPosX;
                        infant.LastPhysicalPosZ = snap.RootPosZ;
                        infant.LastPhysicalYawDeg = driver.WorldYawDeg;
                        infant.HasSavedPhysicalPose = true;
                    }
                }
            }
        }

        public void PauseSimulation()
        {
            _governor.Paused = true;
            System.Array.Clear(_motionBaseline, 0, _motionBaseline.Length);
            SyncEmbodimentPauseState();
        }

        public void ResumeSimulation()
        {
            _awaitingLifeChoice = false;
            HideLifeChoiceOverlay();
            _governor.Paused = false;
            SyncEmbodimentPauseState();
        }

        void SyncEmbodimentPauseState()
        {
            bool paused = _governor.Paused || _awaitingLifeChoice;
            SetHouseholdBodiesPaused(paused);
            foreach (Actor actor in _actors.Values)
            {
                if (actor?.Body == null) continue;
                var driver = actor.Body.GetComponent<EmbodimentDriver>();
                if (driver != null) driver.SetPaused(paused);
            }
        }

        static string WorldPath() => Path.Combine(Application.persistentDataPath, "world.checkpoint");

        public void RestoreWorld()
        {
            if (_remote != null && _remote.Active) return;
            if (_sim.Home?.BallTransferRunning == true || _sim.Home?.ActiveLookRunning == true || _sim.PhysicalPractice?.AttemptRunning == true)
            {
                _practiceStatus = "Finish the physical interaction before restoring.";
                RefreshPractice();
                return;
            }
            try
            {
                WorldSimulation restored = WorldSimulation.LoadCheckpoint(WorldPath());
                if (restored == null) throw new InvalidDataException("No world checkpoint exists.");
                if (restored.Population.People.Count != _actors.Count)
                    throw new InvalidDataException("The checkpoint roster differs from this scene.");
                foreach (PersonSpec person in restored.Population.People)
                {
                    if (!_actors.TryGetValue(person.Id, out Actor actor) ||
                        person.BirthSeed != actor.Spec.BirthSeed || person.Role != actor.Spec.Role)
                        throw new InvalidDataException("The checkpoint roster differs from this scene.");
                }
                ClearPracticeNative();
                _sim = restored;
                EnableLivingPresentation();
                _pop = restored.Population;
                _preset = restored.Preset;
                _day = restored.DayIndex;
                _night = restored.IsNight;
                _clock = restored.SimSeconds % WorldSimulation.DayLength;
                _awaitingLifeChoice = false;
                HideLifeChoiceOverlay();
                ResetCaregivingState();
                _governor = new TimeGovernor { Paused = true, TargetScale = 1f };
                RebindSceneToCurrentSimulation(resetBodiesToNewborn: false);
                if (_sim.Home == null) StepActors(WorldSimulation.Dt);
                PauseSimulation();
                _banner.text = _sim.Home == null ? "World restored. Simulation paused." : "";
                _practiceStatus = "World restored cleanly (paused).";
                RefreshLife();
            }
            catch (System.Exception error) when (error is IOException || error is InvalidDataException ||
                error is System.UnauthorizedAccessException)
            {
                _banner.text = "Restore failed. The current world is still active.";
                Debug.LogError(error, this);
            }
        }

        void ResetBabies()
        {
            if (_remote != null && _remote.Active) return;
            if (_sim.Home?.BallTransferRunning == true || _sim.PhysicalPractice?.Active == true)
            {
                _practiceStatus = "Return to Living before resetting.";
                RefreshPractice();
                return;
            }
            for (int i = 0; i < _babies.Count; i++)
            {
                Actor baby = _babies[i];
                BindChild(baby, _sim.ResetLearnerForResearch(baby.Spec.Id, "Reset requested in the Unity HUD."));
            }
            _encounters = 0;
            _ruleAnnounced = false;
            _banner.text = "Newborns. Same seeds, empty memory. Generation 0.";
            SaveAll();
        }

        void RefreshHud()
        {
            if (_sim.Home != null && !_researchPresentation) return;
            if (_babies.Count == 0) return;
            Actor baby = _babies[_focus];
            EmotionState mood = baby.State.Emotions;
            string phase = _night ? "Night / dream" : "Awake";
            PersonSpec model = _pop.PrimaryRoleModel(baby.Spec);
            string leader = model != null ? model.DisplayName : "";
            float age = baby.State.Physiology != null ? baby.State.Physiology.AgeDays : 0f;
            float hr = baby.State.Physiology != null ? baby.State.Physiology.HeartRate : 0f;
            _hud.SetStatus(
                baby.Look.DisplayName + "  ·  " + baby.Spec.Sex + "  ·  gen " + baby.State.Generation,
                "Day " + (_day + 1) + "  " + phase
                + "   age " + age.ToString("0.00") + " d"
                + "   role model " + leader
                + "   " + SpeedLabel()
                + "\nhr " + hr.ToString("0")
                + "   walk " + baby.State.Walker.BestDistance.ToString("0.00")
                + "   beliefs " + baby.State.Library.Count
                + "   appendices " + baby.State.Library.AppendixCount
                + "   vision " + (_performance ? "fast" : "detail")
                + "   wetware replay rows " + _replayRows
                + (_idShader == null ? "   (no ID shader)" : ""));
            _hud.SetEmotions(mood.Curiosity, mood.Frustration, mood.Satisfaction, mood.FearOfFalling, mood.Fatigue, mood.Valence, mood.Arousal, mood.SleepPressure);
            _hud.SetBeliefs(BeliefText(baby));
            _hud.HighlightPerson(baby.Look.DisplayName);
        }

        static string BeliefText(Actor baby)
        {
            var sb = new StringBuilder();
            List<BeliefRecord> beliefs = baby.State.Library.All();
            int shown = 0;
            for (int i = beliefs.Count - 1; i >= 0 && shown < 8; i--)
            {
                BeliefRecord belief = beliefs[i];
                sb.Append(belief.Kind);
                if (belief.Retired) sb.Append(" retired");
                sb.Append("  ");
                sb.Append(belief.Confidence.ToString("0.00"));
                sb.Append("  ");
                sb.Append(belief.FullStatement);
                sb.Append("\n");
                int start = belief.Appendices.Count - 2;
                if (start < 0) start = 0;
                for (int a = start; a < belief.Appendices.Count; a++)
                {
                    AppendixEntry entry = belief.Appendices[a];
                    sb.Append("  app ");
                    sb.Append(entry.Timestamp);
                    sb.Append(" ");
                    sb.Append(entry.Reason);
                    sb.Append(": ");
                    sb.Append(entry.OldStatement);
                    sb.Append(" -> ");
                    sb.Append(entry.NewStatement);
                    sb.Append("\n");
                }
                shown++;
            }
            if (shown == 0) sb.Append("No lived beliefs yet. The baby is still using the general prior.");
            MotorMemory walk = baby.State.Muscles.GetOrNull("walk-sequence");
            if (walk != null)
            {
                sb.Append("\nMuscle memory: ");
                sb.Append(walk.Statement);
                sb.Append("  (");
                sb.Append(walk.Appendices.Count);
                sb.Append(" notes)");
            }
            return sb.ToString();
        }

        void LogGrowth(Actor baby, string phase)
        {
            EmotionState mood = baby.State.Emotions;
            float similarity = 0f;
            PersonSpec leader = _pop.LeaderOf(baby.Spec.Group);
            Actor leaderActor;
            if (leader != null && _actors.TryGetValue(leader.Id, out leaderActor) && leaderActor.Seen.Count > 0)
            {
                similarity = baby.State.Walker.Similarity(CopyTrace(leaderActor, baby.Mapper));
            }
            _growth.Add(new GrowthSample
            {
                Day = _day,
                AgentId = baby.Spec.Id,
                Generation = baby.State.Generation,
                MotorDistance = baby.State.Walker.BestDistance,
                RomCoverage = baby.State.Muscles.RomCoverage(),
                BeliefAccuracy = baby.State.BeliefAccuracy,
                GaitSimilarity = similarity,
                Curiosity = mood.Curiosity,
                Frustration = mood.Frustration,
                Satisfaction = mood.Satisfaction,
                Fear = mood.FearOfFalling,
                Fatigue = mood.Fatigue,
                Valence = mood.Valence,
                Arousal = mood.Arousal,
                SleepPressure = mood.SleepPressure,
                Phase = phase
            });
        }

        void WriteGrowth()
        {
            var header = new List<string>
            {
                "day", "agent_id", "generation", "phase", "motor_distance", "rom_coverage",
                "belief_accuracy", "gait_similarity", "curiosity", "frustration", "satisfaction",
                "fear", "fatigue", "valence", "arousal", "sleep_pressure"
            };
            var rows = new List<IList<string>>();
            for (int i = 0; i < _growth.Count; i++)
            {
                GrowthSample g = _growth[i];
                rows.Add(new List<string>
                {
                    g.Day.ToString(), g.AgentId, g.Generation.ToString(), g.Phase,
                    CsvTable.Format(g.MotorDistance), CsvTable.Format(g.RomCoverage),
                    CsvTable.Format(g.BeliefAccuracy), CsvTable.Format(g.GaitSimilarity),
                    CsvTable.Format(g.Curiosity), CsvTable.Format(g.Frustration),
                    CsvTable.Format(g.Satisfaction), CsvTable.Format(g.Fear),
                    CsvTable.Format(g.Fatigue), CsvTable.Format(g.Valence),
                    CsvTable.Format(g.Arousal), CsvTable.Format(g.SleepPressure)
                });
            }
            CsvTable.Write(Path.Combine(Application.persistentDataPath, "growth_days.csv"), header, rows);
        }

        void OrbitCamera()
        {
            if (Camera.main == null || _babies.Count == 0) return;
            DreamInput.Sample();
            if (_shellClock != null && (_shellCamera == "Free" || _shellCamera == "Eyes")) return;
            bool overUi = false;
            if (EventSystem.current != null)
            {
                overUi = EventSystem.current.IsPointerOverGameObject();
            }
            if (!overUi && DreamInput.TouchCount == 1)
            {
                _orbitYaw += DreamInput.PointerDelta.x * 0.15f;
                _orbitPitch -= DreamInput.PointerDelta.y * 0.1f;
            }
            else if (!overUi && DreamInput.PointerHeld)
            {
                Vector3 delta = (Vector3)DreamInput.PointerPosition - _lastPointer;
                if (DreamInput.PointerPressed) delta = Vector3.zero;
                _orbitYaw += delta.x * 0.2f;
                _orbitPitch -= delta.y * 0.12f;
            }
            _lastPointer = DreamInput.PointerPosition;
            float scroll = DreamInput.ScrollY;
            if (Mathf.Abs(scroll) > 0.01f) _zoom -= scroll * 0.02f;
            _orbitPitch = Mathf.Clamp(_orbitPitch, 12f, 70f);
            bool practiceView = _practiceRoot != null && _practiceRoot.gameObject.activeSelf;
            _zoom = Mathf.Clamp(_zoom, 2.2f, 16f);
            Transform target = _babies[_focus].Body.transform;
            Vector3 look = target.position + Vector3.up * 0.9f;
            if (_sim.Home != null && !_researchPresentation) look = new Vector3(0f, .63f, 1.27f);
            if (_demoCameraOverride) look = _demoCameraLook;
            Quaternion orbit = Quaternion.Euler(_orbitPitch, _orbitYaw, 0f);
            if (practiceView) look = _practiceRoot.position + Vector3.up * .08f + orbit * Vector3.right * .22f;
            if (practiceView && _ballTab) look = _practiceRoot.position + new Vector3(-.13f, .23f, -.26f) + orbit * Vector3.right * .20f;
            bool impactView = _activeLookRoot != null && _practiceText != null;
            if (impactView) look = _activeLookRoot.position + new Vector3(-.13f, .32f, -.14f) + orbit * Vector3.right * .40f;
            float distance = impactView ? 2.05f : practiceView ? (_ballTab ? 2.05f : 1.30f) : _zoom;
            Vector3 offset = orbit * (Vector3.back * distance);
            Camera.main.transform.position = look + offset;
            Camera.main.transform.LookAt(look);
        }

        void BillboardLabels()
        {
            Camera camera = Camera.main;
            if (camera == null) return;
            if (_banner != null) _banner.transform.rotation = camera.transform.rotation;
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (Actor actor in _actors.Values)
            {
                Transform label = actor.Body.transform.Find("Label");
                if (label == null) continue;
                var text = label.GetComponent<TextMesh>();
                string name = text != null ? text.text : actor.Spec.Id;
                if (_shellClock != null || !seen.Add(name))
                {
                    label.gameObject.SetActive(false);
                    continue;
                }
                label.gameObject.SetActive(true);
                label.rotation = camera.transform.rotation;
            }
        }

        Dictionary<string, AppearanceProfile> LoadLooks()
        {
            var map = new Dictionary<string, AppearanceProfile>();
            TextAsset asset = Resources.Load<TextAsset>("appearances");
            if (asset == null) return map;
            try
            {
                List<AppearanceProfile> list = AppearanceCatalog.FromJson(asset.text);
                for (int i = 0; i < list.Count; i++) map[list[i].Id] = list[i];
            }
            catch (System.Exception)
            {
                // The built-in catalog still dresses everyone if the file is edited badly.
            }
            return map;
        }

        static Vector3 Slot(PersonSpec spec)
        {
            if (spec.Id == "father") return new Vector3(-0.55f, 0f, -0.4f);
            if (spec.Id == "mother") return new Vector3(0.55f, 0f, -0.4f);
            if (spec.Id == "son") return new Vector3(-0.45f, 0f, 0.55f);
            if (spec.Id == "daughter") return new Vector3(0.45f, 0f, 0.55f);
            return new Vector3(spec.Role == MemberRole.Baby ? 0.8f : 0f, 0f, 0f);
        }

        static string ColorHex(string name)
        {
            if (name == "Red") return "#C44536";
            if (name == "Blue") return "#3D6F9A";
            if (name == "Green") return "#3E7A55";
            if (name == "Yellow") return "#E1A322";
            return "#888888";
        }

        static string AgentPath(string id)
        {
            return Path.Combine(Application.persistentDataPath, "agents", id + ".json");
        }

        static void Trim(Actor actor)
        {
            while (actor.State.Observations.Count > 64)
            {
                actor.State.Observations.RemoveAt(0);
            }
        }

        void EnsureSun()
        {
#if UNITY_2023_1_OR_NEWER
            _sun = Object.FindAnyObjectByType<Light>();
#else
            _sun = Object.FindObjectOfType<Light>();
#endif
            if (_sun == null)
            {
                var go = new GameObject("Sun");
                _sun = go.AddComponent<Light>();
                _sun.type = LightType.Directional;
                go.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
            }
            _sun.shadows = LightShadows.Soft;
            _sun.shadowStrength = 0.65f;
            _sun.color = new Color(1f, 0.93f, 0.78f);
            _sun.intensity = 1.15f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.64f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.48f, 0.42f, 0.36f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.2f, 0.16f);
        }

        void EnsureEventSystem()
        {
#if UNITY_2023_1_OR_NEWER
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
#else
            if (Object.FindObjectOfType<EventSystem>() != null) return;
#endif
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }

        void ConnectRemote()
        {
            if (_remote == null) _remote = gameObject.AddComponent<RemoteView>();
            _remote.Connect("127.0.0.1", 4077);
        }

        void ApplyRemote(string line)
        {
            string[] parts = line.Split(',');
            if (parts.Length < 3 || _sim == null) return;
            float simSeconds;
            if (float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out simSeconds))
            {
                _sim.SimSeconds = simSeconds;
            }
            _night = parts[2] == "1";
            for (int i = 3; i + 4 < parts.Length; i += 5)
            {
                SimChild child = _sim.Find(parts[i]);
                if (child == null) continue;
                float x, z, age, hr;
                if (!float.TryParse(parts[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)) continue;
                if (!float.TryParse(parts[i + 2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z)) continue;
                if (!float.TryParse(parts[i + 3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out age)) continue;
                if (!float.TryParse(parts[i + 4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hr)) continue;
                child.X = x;
                child.Z = z;
                child.Body.AgeDays = age;
                child.Body.HeartRate = hr;
            }
        }

        void CyclePreset()
        {
            if (_preset == QualityPreset.Phone) _preset = QualityPreset.Laptop;
            else if (_preset == QualityPreset.Laptop) _preset = QualityPreset.Beefy;
            else _preset = QualityPreset.Phone;
        }

        void SaveAge()
        {
            if (_sim == null) return;
            if (_sim.Home?.ActiveLookRunning == true)
            {
                _hud?.SetResult("Save after the impact investigation ends.");
                return;
            }
            string stage = "age";
            float age = _sim.MinAgeDays();
            if (age >= WorldSimulation.AgeOf(LifeStage.Adult)) stage = "adult";
            else if (age >= WorldSimulation.AgeOf(LifeStage.Teen)) stage = "teen";
            else if (age >= WorldSimulation.AgeOf(LifeStage.Child)) stage = "child";
            else if (age >= WorldSimulation.AgeOf(LifeStage.Toddler)) stage = "toddler";
            else stage = "newborn";
            string dir = Path.Combine(Application.persistentDataPath, "stages", stage);
            try
            {
                _sim.SaveCheckpoint(Path.Combine(dir, "world.checkpoint"));
                if (_hud != null) _hud.SetResult("Saved stage " + stage + " (" + _sim.TickCount + " ticks) to " + dir);
            }
            catch (System.Exception error) when (error is IOException || error is InvalidDataException ||
                error is System.UnauthorizedAccessException)
            {
                if (_hud != null) _hud.SetResult("Stage save failed. See the console.");
                Debug.LogError(error, this);
            }
        }

        void BuildHome()
        {
            var home = GameObject.CreatePrimitive(PrimitiveType.Cube);
            home.name = "Home";
            home.transform.position = new Vector3(0f, 0.7f, YardClearance.HouseZ);
            home.transform.localScale = new Vector3(2f * YardClearance.HouseHalfX, 1.4f, 2f * YardClearance.HouseHalfZ);
            home.GetComponent<Renderer>().sharedMaterial = CharacterFactory.MakeMaterial(_unlit, new Color(0.55f, 0.42f, 0.32f), 0);
            var roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.name = "Roof";
            roof.transform.position = new Vector3(0f, 1.55f, -1.4f);
            roof.transform.localScale = new Vector3(2.7f, 0.28f, 1.9f);
            roof.GetComponent<Renderer>().sharedMaterial = CharacterFactory.MakeMaterial(_unlit, new Color(0.45f, 0.22f, 0.18f), 0);
            if (_sim != null && _sim.Home != null)
            {
                // Living mode builds its own interior room; keep the legacy yard exterior visual non-blocking.
                var hc = home.GetComponent<Collider>(); if (hc != null) Destroy(hc);
                var rc = roof.GetComponent<Collider>(); if (rc != null) Destroy(rc);
                home.SetActive(false);
                roof.SetActive(false);
            }
        }

        void OnDestroy()
        {
            ReleaseNativeClock();
            StopShelfPlayback();
            if (_dreamKeyframe != null) Destroy(_dreamKeyframe);
            if (_ocularPreview != null) Destroy(_ocularPreview);
            if (_ocularDream != null) Destroy(_ocularDream);
            if (Active == this) Active = null;
            _ready = false;
            HideLifeChoiceOverlay();
            _workspace?.Dispose();
            ClearPracticeNative();
            ReleasePreviewTextures();
            if (_ballSeamMesh != null) Destroy(_ballSeamMesh);
            if (_householdWood != null) Destroy(_householdWood);
            if (_householdRubber != null) Destroy(_householdRubber);
        }

        void ReleasePreviewTextures()
        {
            if (_eye != null) _eye.targetTexture = null;
            if (_rightEye != null) _rightEye.targetTexture = null;
            if (_seg != null) _seg.targetTexture = null;
            ReleaseRt(ref _leftNaturalRt);
            ReleaseRt(ref _rightNaturalRt);
            ReleaseRt(ref _binocularCompareRt);
            ReleaseRt(ref _segRt);
            ReleaseRt(ref _stereoBlitRt);
            ReleaseRt(ref _cognitiveThumbRt);
            _eyeRt = null;
            if (_cognitiveThumbTex != null) { Destroy(_cognitiveThumbTex); _cognitiveThumbTex = null; }
            if (_recalledKeyframeTex != null) { Destroy(_recalledKeyframeTex); _recalledKeyframeTex = null; }
            if (_imaginedPreviewTex != null) { Destroy(_imaginedPreviewTex); _imaginedPreviewTex = null; }
        }

        static void ReleaseRt(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            Destroy(rt);
            rt = null;
        }

        void ToggleSimulationTray() => _workspace?.Toggle(SimulationTrayId);

        static TrayWorkspace.Layout DefaultSimulationTray() => new TrayWorkspace.Layout
        {
            AnchorMin = new Vector2(0.02f, 0.74f),
            AnchorMax = new Vector2(Screen.width >= Screen.height ? 0.62f : 0.98f, 0.90f),
            Visible = true
        };

        void ResetSimulationLayout() => _workspace?.SetLayout(SimulationTrayId, DefaultSimulationTray());

        void BuildSimulationControls(RectTransform bar)
        {
            _timeLabel = NewLabel(bar, "Clock", 18);
            var clock = _timeLabel.rectTransform;
            clock.anchorMin = new Vector2(0.02f, 0.50f);
            clock.anchorMax = new Vector2(0.98f, 0.98f);
            clock.offsetMin = clock.offsetMax = Vector2.zero;
            AddTimeButton(bar, "Pause", 0.00f, 0.08f, PauseSimulation);
            AddTimeButton(bar, "Resume", 0.08f, 0.16f, ResumeSimulation);
            AddTimeButton(bar, "Step", 0.16f, 0.22f, RequestLocalStep);
            AddTimeButton(bar, "New Life", 0.22f, 0.32f, StartNewLife);
            AddTimeButton(bar, "Load Save", 0.32f, 0.42f, () => ContinueSavedLife());
            AddTimeButton(bar, "Slower", 0.42f, 0.50f, () => ChangeClockRate(-1));
            AddTimeButton(bar, "Faster", 0.50f, 0.58f, () => ChangeClockRate(1));
            AddTimeButton(bar, "Save", 0.58f, 0.65f, SaveAll);
            AddTimeButton(bar, "Restore", 0.65f, 0.74f, RestoreWorld);
            AddTimeButton(bar, "Intent", 0.74f, 0.79f, () => ShowIntentionMarkers = !ShowIntentionMarkers);
            AddTimeButton(bar, "Native", 0.79f, 0.83f, () => ConfigureNativeClock(!_nativeClockRequested));
            AddTimeButton(bar, "Audio", 0.83f, 0.92f, ToggleAudioTray);
            AddTimeButton(bar, "Close", 0.92f, 1.00f, ToggleSimulationTray);
        }

        Text _timeLabel;

        void AddTimeButton(Transform parent, string name, float x0, float x1, UnityEngine.Events.UnityAction act)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(x0, 0.02f);
            rect.anchorMax = new Vector2(x1, 0.48f);
            rect.offsetMin = new Vector2(2f, 2f);
            rect.offsetMax = new Vector2(-2f, -2f);
            go.AddComponent<Image>().color = new Color(0.2f, 0.24f, 0.3f, 1f);
            var button = go.AddComponent<Button>();
            button.onClick.AddListener(act);
            var label = NewLabel(go.transform, "T", 18);
            label.text = name;
            label.alignment = TextAnchor.MiddleCenter;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 10;
            label.resizeTextMaxSize = 18;
            var lr = label.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = Vector2.one;
            lr.offsetMin = Vector2.zero;
            lr.offsetMax = Vector2.zero;
        }

        Text NewLabel(Transform parent, string name, int size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var text = go.AddComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        static readonly float[] ClockRates = { .1f, .2f, .5f, 1f, 2f, 5f, 10f, 25f, 50f, 100f, 250f, 500f, 1000f };

        void ChangeClockRate(int direction)
        {
            int at = System.Array.BinarySearch(ClockRates, _governor.TargetScale);
            int next = at >= 0 ? at + direction : ~at - (direction < 0 ? 1 : 0);
            SetSimulationSpeed(ClockRates[Mathf.Clamp(next, 0, ClockRates.Length - 1)]);
        }

        public void SetSimulationSpeed(float scale) => SetSimulationSpeed(scale, coordinatedNative: true);

        public void SetSimulationSpeed(float scale, bool coordinatedNative)
        {
            if (!coordinatedNative) ConfigureNativeClock(false);
            else if (scale > 1f && !_nativeClockRequested) ConfigureNativeClock(true);
            _governor.CatchingUp = false;
            _governor.TargetScale = Mathf.Clamp(scale, .1f, 1000f);
            _nativeDemand = 0;
            _governor.Accumulator = 0f;
        }

        void RequestLocalStep()
        {
            if (_remote != null && _remote.Active) return;
            if (!_nativeClockRequested && _sim?.Home != null) ConfigureNativeClock(true);
            _governor.RequestSingleStep();
        }

        void HandleTimeKeys()
        {
            if (DreamInput.WasPressed(KeyCode.N)) RequestLocalStep();
            if (DreamInput.WasPressed(KeyCode.F10)) DeployHouseholdPushWalker();
            if (DreamInput.WasPressed(KeyCode.F8)) ConfigureNativeClock(!_nativeClockRequested);
            if (DreamInput.WasPressed(KeyCode.F9)) ConfigureNativeClock(true, UnityEngine.Rendering.OnDemandRendering.renderFrameInterval == 1);
            if (DreamInput.WasPressed(KeyCode.F6)) ToggleSimulationTray();
            if (DreamInput.WasPressed(KeyCode.F7)) ResetSimulationLayout();
            if (DreamInput.WasPressed(KeyCode.Space))
            {
                if (_governor.Paused) ResumeSimulation();
                else PauseSimulation();
            }
            if (DreamInput.WasPressed(KeyCode.M))
            {
                DreamAudioRig rig = DreamAudioRig.Ensure();
                rig.SetMuted(!rig.Muted);
                RefreshAudioControls();
            }
            if (DreamInput.WasPressed(KeyCode.Escape)) EndFamilyRun();
            if (DreamInput.WasPressed(KeyCode.Comma)) ChangeClockRate(-1);
            if (DreamInput.WasPressed(KeyCode.Period)) ChangeClockRate(1);
            if (DreamInput.WasPressed(KeyCode.Alpha1)) SetSimulationSpeed(1f);
            if (DreamInput.WasPressed(KeyCode.F1)) JumpTo(LifeStage.Newborn);
            if (DreamInput.WasPressed(KeyCode.F2)) JumpTo(LifeStage.Toddler);
            if (DreamInput.WasPressed(KeyCode.F3)) JumpTo(LifeStage.Child);
            if (DreamInput.WasPressed(KeyCode.F4)) JumpTo(LifeStage.Teen);
            if (DreamInput.WasPressed(KeyCode.F5)) JumpTo(LifeStage.Adult);
        }

        void JumpTo(LifeStage stage)
        {
            if (stage == LifeStage.Newborn) return;
            _governor.CatchStage = stage;
            _governor.CatchingUp = true;
            _governor.Paused = false;
        }

        string SpeedLabel()
        {
            string mode = _governor.Paused ? "paused (" + _governor.TargetScale.ToString("0.##") + "x)" : _governor.CatchingUp ? "full-sim to " + _governor.CatchStage : _governor.TargetScale.ToString("0.##") + "x asked";
            PlayRateReport rate = _playRateReport;
            string measured = rate == null
                ? "achieved " + _achieved.ToString("0.0") + "x  " + _ticksPerSec.ToString("0.0") + " ticks/s"
                : "achieved " + rate.AchievedScale.ToString("0.00") + "x  " + rate.WorldTicksPerSecond.ToString("0.0") + " ticks/s  "
                    + rate.PhysicsStepsPerSecond.ToString("0") + " physics/s  " + rate.Fps.ToString("0") + " fps";
            string native = _nativeClockOwner == this
                ? "  " + _nativeWorkMs.ToString("0.0") + " ms (" + _nativeSolverMs.ToString("0.0") + " PhysX)" + (_nativeFrameLimited ? " step budget" : "")
                : "  " + _preset;
            string why = rate == null ? "" : "\n" + rate.ThrottleReason;
            return mode + "  " + measured + native + why;
        }

        void RefreshElementMarks()
        {
            if (_sim == null || _unlit == null) return;
            if (_preset == QualityPreset.Beefy) ColorizeGrid();
            // In indoor Living mode, keep legacy outdoor element spheres hidden by default unless debug markers are toggled on.
            if (_sim.Home != null && !_showIntentionMarkers)
            {
                for (int i = 0; i < _elementMarks.Count; i++)
                    if (_elementMarks[i] != null) _elementMarks[i].SetActive(false);
                return;
            }
            int shown = 0;
            int n = _sim.Elements.Temperature.Length;
            for (int i = 0; i < n && shown < 36; i++)
            {
                bool hot = _sim.Elements.Burning[i] != 0 || _sim.Elements.Temperature[i] > 120f;
                bool wet = _sim.Elements.Water[i] > 0.2f;
                bool smoke = _sim.Elements.Smoke[i] > 0.12f;
                if (!hot && !wet && !smoke) continue;
                while (_elementMarks.Count <= shown)
                {
                    var mark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    mark.name = "Element";
                    var col = mark.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    _elementMarks.Add(mark);
                }
                int x = i % _sim.Elements.Width;
                int y = i / _sim.Elements.Width;
                float wx = (x + 0.5f) / _sim.Elements.Width * 16f - 8f;
                float wz = (y + 0.5f) / _sim.Elements.Height * 16f - 8f;
                Transform markTransform = _elementMarks[shown].transform;
                markTransform.gameObject.SetActive(true);
                markTransform.position = new Vector3(wx, hot ? 0.45f : 0.18f, wz);
                float s = hot ? 0.35f : wet ? 0.28f : 0.22f;
                markTransform.localScale = Vector3.one * s;
                Color color = hot ? new Color(1f, 0.35f, 0.05f) : wet ? new Color(0.2f, 0.45f, 0.9f) : new Color(0.7f, 0.7f, 0.72f);
                _elementMarks[shown].GetComponent<Renderer>().sharedMaterial = CharacterFactory.MakeMaterial(_unlit, color, 0);
                shown++;
            }
            for (int i = shown; i < _elementMarks.Count; i++) _elementMarks[i].SetActive(false);
        }

        void RefreshSimulationControls()
        {
            _timeLabel.text = "Day " + (_sim.DayIndex + 1)
                + "   tick " + _sim.TickCount + "   " + _sim.SimSeconds.ToString("0.00") + " sim s   "
                + SpeedLabel();
            if (_sim.Skeleton != null) _timeLabel.text += "\n" + _sim.Skeleton.Status;
        }

        void ColorizeGrid()
        {
            int n = _sim.Elements.Temperature.Length;
            var temp = new NativeArray<float>(_sim.Elements.Temperature, Allocator.TempJob);
            var water = new NativeArray<float>(_sim.Elements.Water, Allocator.TempJob);
            var smoke = new NativeArray<float>(_sim.Elements.Smoke, Allocator.TempJob);
            var output = new NativeArray<GridPixel>(n, Allocator.TempJob);
            try
            {
                var job = new GridColorJob
                {
                    Temperature = temp,
                    Water = water,
                    Smoke = smoke,
                    Output = output
                };
                job.Schedule(n, 32).Complete();
            }
            finally
            {
                if (temp.IsCreated) temp.Dispose();
                if (water.IsCreated) water.Dispose();
                if (smoke.IsCreated) smoke.Dispose();
                if (output.IsCreated) output.Dispose();
            }
        }

        TextMesh CreateBanner()
        {
            var go = new GameObject("Banner");
            go.transform.position = new Vector3(0f, 2.05f, YardClearance.HouseZ);
            var text = go.AddComponent<TextMesh>();
            text.characterSize = 0.025f;
            text.fontSize = 48;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(1f, 0.96f, 0.86f);
            text.text = "Day " + (_day + 1) + " · " + (_night ? "Night" : "Awake");
            return text;
        }

    }
}
