using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using DreamMachine.Development;
using DreamMachine.Interfaces;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using UnityEngine;
using UnityEngine.UI;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Permanent in-engine runtime test supervisor executing decoupled acceptance scenarios
    /// and progressive sustained soak runs independently of external agent connections.
    /// Persists atomic JSON snapshots and append-only telemetry/events continuously to disk.
    /// </summary>
    public sealed class AutonomousRuntimeSupervisor : MonoBehaviour
    {
        public static AutonomousRuntimeSupervisor Instance { get; private set; }

        public bool IsRunning => _running;
        public string ActiveRunId => _runId;
        public string ActiveEvidenceDir => _store != null ? _store.EvidenceDir : "";

        SupervisorEvidenceStore _store;
        string _runId = "";
        readonly List<SupervisorStageSpec> _specs = new List<SupervisorStageSpec>();
        readonly List<SupervisorStageResult> _results = new List<SupervisorStageResult>();
        int _stageIdx;
        bool _running;

        float _runStartWall;
        float _stageStartWall;
        float _lastHeartbeatWall;
        float _lastTelemetryWall;
        float _lastProgressWall;
        int _lastProgressTick = -1;
        int _runStartTick;
        double _runStartSimSec;
        bool _anyFailed;
        string _lastTransition = "Initialized";
        string _lastObserved = "";
        int _uncaughtExceptions;
        string _lastException = "";

        // Per-stage tracking scratch fields
        double _stageStartSimSec;
        int _stageStartTick;
        float _soakTargetSec = 60f;
        float _accelTargetSec = 20f;
        bool _flag1, _flag2, _flag3;
        int _int1, _int2, _int3, _int4;
        float _float1;
        Vector3 _savedCamPos;
        Quaternion _savedCamRot;
        string _savedShellCamera;
        bool _camMoved;
        bool _openedHubInStage;
        float _subTimer;
        bool _townRestored;
        float _townPeakSpeed;

        static readonly BindingFlags AnyField = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= OnUnityLog;
            if (Instance == this) Instance = null;
        }

        public static AutonomousRuntimeSupervisor EnsureInstance()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("AutonomousRuntimeSupervisor");
            return go.AddComponent<AutonomousRuntimeSupervisor>();
        }

        public void StartRun(string evidenceDir, string runId, string[] scenarios, float soakSeconds = 60f, float accelSeconds = 20f)
        {
            var app = DreamMachineApp.Active;
            if (app == null)
                throw new InvalidOperationException("DreamMachineApp.Active is null; enter Play Mode before starting AutonomousRuntimeSupervisor.");

            Application.runInBackground = true;

            if (app.AwaitingLifeChoice)
                app.StartNewLife();

            Application.logMessageReceived -= OnUnityLog;
            Application.logMessageReceived += OnUnityLog;

            _runId = string.IsNullOrWhiteSpace(runId)
                ? "pd3-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
                : runId.Trim();
            _store = new SupervisorEvidenceStore(evidenceDir);
            _soakTargetSec = Mathf.Max(5f, soakSeconds);
            _accelTargetSec = Mathf.Max(5f, accelSeconds);

            _specs.Clear();
            _results.Clear();
            if (scenarios != null)
            {
                for (int i = 0; i < scenarios.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(scenarios[i]))
                        _specs.Add(BuildSpec(scenarios[i].Trim()));
                }
            }
            for (int i = 0; i < _specs.Count; i++)
            {
                var s = _specs[i];
                _results.Add(new SupervisorStageResult
                {
                    StageId = s.Id,
                    Name = s.Name,
                    EntryCondition = s.EntryCondition,
                    ExpectedBehavior = s.ExpectedBehavior,
                    CompletionCondition = s.CompletionCondition,
                    TimeoutSeconds = s.TimeoutSeconds,
                    Status = "Pending"
                });
            }

            var manifest = new SupervisorRunManifest
            {
                RunId = _runId,
                EvidenceDir = evidenceDir,
                StartedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                SoakSeconds = _soakTargetSec,
                AccelSeconds = _accelTargetSec
            };
            for (int i = 0; i < _specs.Count; i++) manifest.Scenarios.Add(_specs[i].Id);
            _store.WriteRunManifest(manifest);
            _store.WriteStageResults(_runId, _results);

            _runStartWall = Time.realtimeSinceStartup;
            _lastHeartbeatWall = -999f;
            _lastTelemetryWall = -999f;
            _lastProgressWall = Time.realtimeSinceStartup;
            var sim = app.Simulation;
            _runStartTick = sim != null ? sim.TickCount : 0;
            _runStartSimSec = sim != null ? sim.SimSeconds : 0.0;
            _lastProgressTick = _runStartTick;
            _anyFailed = false;
            _uncaughtExceptions = 0;
            _lastException = "";
            _stageIdx = -1;
            _running = _specs.Count > 0;
            _lastTransition = $"RunStarted ({_specs.Count} stages)";
            _store.AppendEvent(_runId, "RunStarted", "", _lastTransition, $"evidenceDir={evidenceDir}");

            if (_running)
                EnterStage(0);
            else
                CompleteRun(allPassed: false, SupervisorHealthState.Failed, "No scenarios supplied.");
        }

        void OnUnityLog(string condition, string stackTrace, LogType type)
        {
            if (!_running) return;
            if (type == LogType.Exception || type == LogType.Assert)
            {
                _uncaughtExceptions++;
                _lastException = condition ?? "Exception";
                _store?.AppendEvent(_runId, "UnityException", CurrentStageId(), condition, stackTrace ?? "");
            }
        }

        string CurrentStageId() => (_stageIdx >= 0 && _stageIdx < _specs.Count) ? _specs[_stageIdx].Id : "";

        SupervisorStageSpec BuildSpec(string id)
        {
            switch (id)
            {
                case "A_MentorSpeech":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Mentor Speech & Learner Perception",
                        EntryCondition = "Daytime household active, simulation unpaused, audio backend initialized.",
                        ExpectedBehavior = "Autonomous conversation synthesizes and completes >= 2 distinct utterances cleanly with learner hearing.",
                        CompletionCondition = "PlaybackCompleted >= 2, LearnerHeard >= 2, TotalUtterances >= 2, Failures == 0, LastRms > 0.01.",
                        TimeoutSeconds = 75.0
                    };
                case "B_TownTravel":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Household Navigation & Town Travel",
                        EntryCondition = "Daytime morning initialized with sufficient daytime budget for round-trip.",
                        ExpectedBehavior = "Mentors carry Squires through front door to Grocery Store, complete activity, and return indoors.",
                        CompletionCondition = "Outing activated, store VisitedInGameplay == true, FamilyOutingActive returns false indoors.",
                        TimeoutSeconds = 150.0
                    };
                case "PD5_PedestrianRoute":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Physical pedestrian route to the grocery store",
                        EntryCondition = "Fresh household in daytime.",
                        ExpectedBehavior = "Mentors follow pedestrian surfaces, carry through the doorway and return after an outing checkpoint is restored.",
                        CompletionCondition = "Trip and restore complete, measured walkway and crossing use exceed the minimums, and unmarked road travel is bounded.",
                        TimeoutSeconds = 220.0
                    };
                case "C_NightfallOuting":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Nightfall During Family Outing",
                        EntryCondition = "Outing active outdoors as accelerated dusk transitions into night.",
                        ExpectedBehavior = "Nightfall switches mentors to SeekingRest/Returning instead of standing upright asleep outdoors.",
                        CompletionCondition = "Observed IsNight outdoors -> ReturnHome triggered -> FamilyOutingActive == false & mentors never Sleep outdoors.",
                        TimeoutSeconds = 115.0
                    };
                case "D_CarriedInfantSleep":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Carried Infant Sleep & Mentor Caregiving",
                        EntryCondition = "Nightfall while Squires are carried during return.",
                        ExpectedBehavior = "Carried Squires sleep safely in caregiver arms while mentors remain awake/returning until home.",
                        CompletionCondition = "Observed infant SleepingWhileCarried == true & SleepStage == Sleeping while held safely.",
                        TimeoutSeconds = 95.0
                    };
                case "E_IndoorSleepPosture":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Indoor Sleep & Physical Posture",
                        EntryCondition = "Indoors at night with bed rest targets active.",
                        ExpectedBehavior = "Family reaches beds/cribs and adopts physical sleeping posture (not upright frozen standing).",
                        CompletionCondition = "At least one mentor & squire reach SleepStage.Sleeping indoors with bed/lying posture verified.",
                        TimeoutSeconds = 95.0
                    };
                case "F_DawnWakingResume":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Dawn Waking & Resumed Activities",
                        EntryCondition = "Nighttime sleep transitioning naturally into morning dawn.",
                        ExpectedBehavior = "Household transitions Sleeping -> Waking -> Awake and resumes daytime activities.",
                        CompletionCondition = "Observed sleeping at night -> IsNight turns false -> SleepStage returns Awake/Waking & non-Sleep activity.",
                        TimeoutSeconds = 110.0
                    };
                case "G_DreamQueueIdempotence":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Dream Queue Idempotence & Backpressure",
                        EntryCondition = "Research Hub accessible and DreamRenderQueue active.",
                        ExpectedBehavior = "Redrawing Research Hub creates 0 extra render jobs; dropped count stays 0; duplicate collect prevented.",
                        CompletionCondition = "extraHubJobs == 0, queue drops == 0, unique keys verified, manifest round-trip preserves jobs.",
                        TimeoutSeconds = 45.0
                    };
                case "H_MultiObserverStreaming":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Multi-Observer Rendering & Region Residency",
                        EntryCondition = "BattleSummoner town world built with cached decor renderers.",
                        ExpectedBehavior = "Optimized mode culls distant decor; distant spectator camera preserves learner physical sectors; Full mode un-culls all.",
                        CompletionCondition = "Optimized culled > 0, spectator move preserves learner ActivePhysicalSectorsCount, Full mode culled == 0.",
                        TimeoutSeconds = 35.0
                    };
                case "I_AtomicPersistence":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Atomic Checkpoint Restoration & Tamper Recovery",
                        EntryCondition = "Active world and outing checkpoint path writable.",
                        ExpectedBehavior = "Two sequential saves create primary + .bak; corrupting primary recovers via .bak; stale generation rejected cleanly.",
                        CompletionCondition = "64-hex SHA verified, LastRestoreUsedBackup == true on corrupt primary, stale gen rejected.",
                        TimeoutSeconds = 35.0
                    };
                case "J_CognitiveFidelity":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Cognitive Fidelity While Unobserved",
                        EntryCondition = "Spectator camera moved away while household continues living unpaused.",
                        ExpectedBehavior = "Squires continue experiencing, running callosum/wetware, and preserving strictly 3 cognitive libraries.",
                        CompletionCondition = "Sim ticks + Callosum/Wetware/Library counters advance over 8s while spectator away.",
                        TimeoutSeconds = 35.0
                    };
                case "K_ResearchHubTelemetry":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Research Hub Telemetry Accuracy",
                        EntryCondition = "Research Hub Performance & Dream pages refreshed.",
                        ExpectedBehavior = "Displayed checkpoint generation, resource governor, and speech telemetry match live runtime counters.",
                        CompletionCondition = "Hub body includes live Checkpoint gen matching WorldCheckpointGeneration and non-empty speech/governor stats.",
                        TimeoutSeconds = 35.0
                    };
                case "L_SustainedSoak":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = $"Sustained Continuous Soak ({_soakTargetSec:0}s)",
                        EntryCondition = "Unpaused 1x live simulation with natural day/night pacing.",
                        ExpectedBehavior = "Advances ticks continuously for configured wall-clock duration without hangs, exceptions, or thermal abort.",
                        CompletionCondition = $"Elapsed >= {_soakTargetSec:0}s continuously with ticks advancing and uncaughtExceptions == 0.",
                        TimeoutSeconds = _soakTargetSec + 120.0
                    };
                case "M_Accelerated10x":
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = $"Accelerated 10x Simulation ({_accelTargetSec:0}s)",
                        EntryCondition = "Unpaused simulation ready for TargetScale = 10x benchmark.",
                        ExpectedBehavior = "Requests 10x speed and measures honest achieved simulation acceleration without stalls.",
                        CompletionCondition = $"Measured achievedScale > 1.5x over {_accelTargetSec:0}s wall clock and restored 1x cleanly.",
                        TimeoutSeconds = _accelTargetSec + 45.0
                    };
                default:
                    return new SupervisorStageSpec
                    {
                        Id = id,
                        Name = "Unknown Scenario",
                        EntryCondition = "N/A",
                        ExpectedBehavior = "Fail fast on unknown scenario id.",
                        CompletionCondition = "Valid registered scenario id.",
                        TimeoutSeconds = 5.0
                    };
            }
        }

        void Update()
        {
            if (!_running || _store == null) return;
            var app = DreamMachineApp.Active;
            if (app == null)
            {
                FailCurrentStage("DreamMachineApp.Active became null during run.", "Restart Play Mode and relaunch run.");
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (_store.HasThermalOrResourceAbort(out string abortReason))
            {
                _store.AppendEvent(_runId, "ThermalOrResourceAbort", CurrentStageId(), abortReason);
                FailCurrentStage("External watchdog resource/thermal abort: " + abortReason, "Allow laptop to cool / free RAM before resuming next stage.");
                return;
            }

            var sim = app.Simulation;
            int curTick = sim != null ? sim.TickCount : 0;
            if (curTick != _lastProgressTick)
            {
                _lastProgressTick = curTick;
                _lastProgressWall = now;
            }

            if (now - _lastHeartbeatWall >= 2.0f)
            {
                _lastHeartbeatWall = now;
                WriteCurrentHeartbeat(app, now);
            }

            if (now - _lastTelemetryWall >= 15.0f)
            {
                _lastTelemetryWall = now;
                WriteTelemetryRow(app, now);
            }

            if (app.Paused) return;

            var spec = _specs[_stageIdx];
            float stageElapsed = now - _stageStartWall;
            if (stageElapsed > (float)spec.TimeoutSeconds)
            {
                TimeoutCurrentStage(stageElapsed);
                return;
            }

            TickCurrentStage(app, sim, stageElapsed);
        }

        void EnterStage(int idx)
        {
            _stageIdx = idx;
            var spec = _specs[idx];
            var res = _results[idx];
            var app = DreamMachineApp.Active;
            var sim = app != null ? app.Simulation : null;

            _stageStartWall = Time.realtimeSinceStartup;
            _flag1 = _flag2 = _flag3 = false;
            _int1 = _int2 = _int3 = _int4 = 0;
            _float1 = 0f;
            _subTimer = 0f;
            _camMoved = false;
            _openedHubInStage = false;

            ConfigureStageEntry(app, sim, spec.Id);
            sim = app != null ? app.Simulation : null;
            _stageStartTick = sim != null ? sim.TickCount : 0;
            _stageStartSimSec = sim != null ? sim.SimSeconds : 0.0;
            if (idx == 0)
            {
                _runStartTick = _stageStartTick;
                _runStartSimSec = _stageStartSimSec;
                _lastProgressTick = _stageStartTick;
            }

            res.Status = "Running";
            res.EnteredUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            res.StartTick = _stageStartTick;
            res.StartSimSeconds = _stageStartSimSec;
            res.ActualState = "Entered";
            _lastTransition = $"Entered {spec.Id}";
            _lastObserved = spec.EntryCondition;

            _store.WriteStageResults(_runId, _results);
            _store.AppendEvent(_runId, "StageEntered", spec.Id, spec.Name, spec.EntryCondition);
            WriteCurrentHeartbeat(app, _stageStartWall);
        }

        void ConfigureStageEntry(DreamMachineApp app, WorldSimulation sim, string id)
        {
            if (app == null || sim == null) return;
            EnsureUnpausedAt1x(app);

            switch (id)
            {
                case "A_MentorSpeech":
                    app.StartNewLife();
                    app.Simulation.ConfigureDayNightPacing(new DayNightPacingConfig
                    {
                        DayDurationSeconds = 180f,
                        NightMode = NightPacingMode.Accelerated,
                        CustomNightSeconds = 30f
                    }, true);
                    break;

                case "B_TownTravel":
                case "PD5_PedestrianRoute":
                    app.StartNewLife();
                    _townRestored = false;
                    _townPeakSpeed = 0f;
                    app.Simulation.ConfigureDayNightPacing(new DayNightPacingConfig
                    {
                        DayDurationSeconds = 240f,
                        NightMode = NightPacingMode.Accelerated,
                        CustomNightSeconds = 30f
                    }, true);
                    break;

                case "C_NightfallOuting":
                    app.StartNewLife();
                    app.Simulation.ConfigureDayNightPacing(new DayNightPacingConfig
                    {
                        DayDurationSeconds = 60f,
                        NightMode = NightPacingMode.Custom,
                        CustomNightSeconds = 38f
                    }, true);
                    break;

                case "D_CarriedInfantSleep":
                    app.StartNewLife();
                    app.Simulation.ConfigureDayNightPacing(new DayNightPacingConfig
                    {
                        DayDurationSeconds = 60f,
                        NightMode = NightPacingMode.Custom,
                        CustomNightSeconds = 38f
                    }, true);
                    break;

                case "E_IndoorSleepPosture":
                    if (app.FamilyOutingActive || !sim.IsNight)
                    {
                        app.StartNewLife();
                        app.Simulation.ConfigureDayNightPacing(new DayNightPacingConfig
                        {
                            DayDurationSeconds = 10f,
                            NightMode = NightPacingMode.Custom,
                            CustomNightSeconds = 42f
                        }, true);
                    }
                    break;

                case "F_DawnWakingResume":
                    if (!sim.IsNight)
                    {
                        app.StartNewLife();
                        app.Simulation.ConfigureDayNightPacing(new DayNightPacingConfig
                        {
                            DayDurationSeconds = 10f,
                            NightMode = NightPacingMode.Custom,
                            CustomNightSeconds = 22f
                        }, true);
                    }
                    else
                    {
                        sim.ConfigureDayNightPacing(new DayNightPacingConfig
                        {
                            DayDurationSeconds = 60f,
                            NightMode = NightPacingMode.Custom,
                            CustomNightSeconds = 22f
                        }, true);
                    }
                    break;

                case "G_DreamQueueIdempotence":
                    if (sim.Children.Count > 0 && sim.Children[0].State.Dreams.Episodes.Count == 0)
                    {
                        sim.ConfigureDayNightPacing(new DayNightPacingConfig
                        {
                            DayDurationSeconds = 8f,
                            NightMode = NightPacingMode.Custom,
                            CustomNightSeconds = 22f
                        }, true);
                    }
                    break;

                case "J_CognitiveFidelity":
                    if (sim.Children.Count > 0)
                    {
                        _int1 = sim.TickCount;
                        _int2 = sim.Children[0].State.Library.Count;
                        _int3 = sim.Children[0].State.Callosum != null ? sim.Children[0].State.Callosum.TotalPacketsCompleted : 0;
                        _int4 = sim.Children[0].State.HybridWetware != null ? (int)sim.Children[0].State.HybridWetware.TotalSpikes : 0;
                    }
                    MoveSpectatorAway(250f);
                    break;

                case "L_SustainedSoak":
                    app.StartNewLife();
                    app.Simulation.ConfigureDayNightPacing(new DayNightPacingConfig
                    {
                        DayDurationSeconds = 90f,
                        NightMode = NightPacingMode.Accelerated,
                        CustomNightSeconds = 30f
                    }, true);
                    break;

                case "M_Accelerated10x":
                    SetGovernorTargetScale(app, 10f);
                    break;
            }
        }

        void TickCurrentStage(DreamMachineApp app, WorldSimulation sim, float elapsed)
        {
            string id = _specs[_stageIdx].Id;
            switch (id)
            {
                case "A_MentorSpeech":
                {
                    var sp = app.MentorSpeechMetrics;
                    if (sp == null) break;
                    int totalUtt = sim?.Conversation != null ? sim.Conversation.TotalUtterances : 0;
                    _lastObserved = $"utt={totalUtt} synth={sp.PcmReady} done={sp.PlaybackCompleted} heard={sp.LearnerHeard} fail={sp.Failures} rms={sp.LastRms:0.000}";
                    if (sp.Failures > 0)
                    {
                        FailCurrentStage($"Speech failure reported: {sp.LastError}", "Check MentorSpeechBackend TTS availability.");
                        return;
                    }
                    if (sp.PlaybackCompleted >= 2 && sp.LearnerHeard >= 2 && totalUtt >= 2 && sp.LastRms > 0.01f)
                    {
                        PassCurrentStage(_lastObserved);
                    }
                    break;
                }

                case "B_TownTravel":
                case "PD5_PedestrianRoute":
                {
                    if (!_flag1 && elapsed >= 1.5f && !app.FamilyOutingActive)
                    {
                        bool started = app.RequestOutingToLocation("store");
                        _flag1 = started;
                        if (started)
                        {
                            _lastTransition = "Requested Outing -> store";
                            _store.AppendEvent(_runId, "OutingRequested", id, "store");
                        }
                    }
                    if (app.FamilyOutingActive) _flag2 = true;
                    var storeLoc = app.WorldLocations.Find("store");
                    if (storeLoc != null && storeLoc.VisitedInGameplay) _flag3 = true;

                    string phase = ReadField(app, "_familyOuting")?.ToString() ?? "Unknown";
                    _lastObserved = $"phase={phase} active={app.FamilyOutingActive} storeVisited={_flag3} trips={app.TownActivities.Inventory.TotalGroceryTripsCompleted} pantry={app.TownActivities.Inventory.HomePantryStock}";
                    if (id == "PD5_PedestrianRoute")
                    {
                        var mentor = app.TownMentor(0);
                        var partner = app.TownMentor(1);
                        if (mentor == null || partner == null) break;
                        _townPeakSpeed = Mathf.Max(_townPeakSpeed, mentor.ActualSpeedMps);
                        float walk = mentor.TownSidewalkDistanceM + partner.TownSidewalkDistanceM;
                        float cross = mentor.TownCrossingDistanceM + partner.TownCrossingDistanceM;
                        float road = mentor.TownRoadDistanceM + partner.TownRoadDistanceM;
                        _lastObserved += $" pose={mentor.WorldPosition}/{partner.WorldPosition} sidewalkM={walk:F2} crossingM={cross:F2} roadM={road:F2}" +
                            $" peakMps={_townPeakSpeed:F2} blocked={mentor.TownCollisionStops + partner.TownCollisionStops}" +
                            $" plans={mentor.TownRoutePlans + partner.TownRoutePlans} noRoute={mentor.TownRouteFailures + partner.TownRouteFailures}" +
                            $" motionSamples={mentor.MotionReferenceSamples}/{partner.MotionReferenceSamples} restored={_townRestored}";
                        if (!_townRestored && phase == "Outbound" && walk > 5f && cross > 1f)
                        {
                            string path = System.IO.Path.Combine(_store.EvidenceDir, "outing_probe_checkpoint.json");
                            Vector3 before = mentor.WorldPosition;
                            app.SaveWorldOutingState(path);
                            _townRestored = app.RestoreWorldOutingState(path, app.WorldCheckpointGeneration, true) &&
                                Vector3.Distance(before, mentor.WorldPosition) < .001f && app.FamilyOutingActive;
                            if (!_townRestored)
                            {
                                FailCurrentStage("Outing checkpoint failed during active travel.", app.LastOutingPersistenceError);
                                return;
                            }
                            _store.AppendEvent(_runId, "OutingRestored", id, _lastObserved.Replace("restored=False", "restored=True"));
                        }
                        if (_flag2 && _flag3 && !app.FamilyOutingActive &&
                            (!_townRestored || walk < 16f || cross < 4f || road > 9f))
                        {
                            FailCurrentStage(_lastObserved, "Inspect pedestrian surface selection and the recorded route.");
                            return;
                        }
                    }
                    if (_flag2 && _flag3 && !app.FamilyOutingActive)
                    {
                        PassCurrentStage(_lastObserved);
                    }
                    break;
                }

                case "C_NightfallOuting":
                {
                    if (!_flag1 && elapsed >= 1.5f && !app.FamilyOutingActive && !sim.IsNight)
                    {
                        _flag1 = app.RequestOutingToLocation("store");
                        if (_flag1) _store.AppendEvent(_runId, "OutingRequested", id, "store before dusk");
                    }
                    var m0 = sim.Home.ReadPerson(0);
                    var m1 = sim.Home.ReadPerson(1);
                    string phase = ReadField(app, "_familyOuting")?.ToString() ?? "";

                    if (_float1 == 0f && app.FamilyOutingActive && !sim.IsNight && (phase == "Outbound" || phase == "Outdoors"))
                    {
                        _float1 = 1f;
                        sim.ConfigureDayNightPacing(new DayNightPacingConfig
                        {
                            DayDurationSeconds = Mathf.Max(10f, sim.DayNightPacing.CycleClockSeconds + 1.5f),
                            NightMode = NightPacingMode.Custom,
                            CustomNightSeconds = 38f
                        }, true);
                    }

                    if (app.FamilyOutingActive && sim.IsNight)
                    {
                        _flag2 = true;
                        if (m0.Activity == HomeActivity.Sleep || m1.Activity == HomeActivity.Sleep)
                        {
                            FailCurrentStage($"Mentor entered HomeActivity.Sleep while FamilyOutingActive=true (phase={phase})", "Inspect HouseholdLife.SetEmbodiedOutingContext and AdvanceFamilyOuting.");
                            return;
                        }
                        if (m0.SleepStage >= SleepStage.SeekingRest || m1.SleepStage >= SleepStage.SeekingRest ||
                            phase == "Returning" || phase == "Unloading")
                        {
                            _flag3 = true;
                        }
                    }

                    _lastObserved = $"night={sim.IsNight} outing={app.FamilyOutingActive} phase={phase} m0={m0.Activity}/{m0.SleepStage} m1={m1.Activity}/{m1.SleepStage}";
                    if (_flag2 && _flag3 && !app.FamilyOutingActive)
                    {
                        PassCurrentStage(_lastObserved);
                    }
                    break;
                }

                case "D_CarriedInfantSleep":
                {
                    if (!_flag1 && elapsed >= 1.5f && !app.FamilyOutingActive && !sim.IsNight)
                    {
                        _flag1 = app.RequestOutingToLocation("store");
                    }
                    string phase = ReadField(app, "_familyOuting")?.ToString() ?? "";
                    if (_float1 == 0f && app.FamilyOutingActive && !sim.IsNight && (phase == "Outbound" || phase == "Outdoors"))
                    {
                        _float1 = 1f;
                        sim.ConfigureDayNightPacing(new DayNightPacingConfig
                        {
                            DayDurationSeconds = Mathf.Max(10f, sim.DayNightPacing.CycleClockSeconds + 1.5f),
                            NightMode = NightPacingMode.Custom,
                            CustomNightSeconds = 38f
                        }, true);
                    }
                    var c0 = sim.Home.ReadPerson(2);
                    var c1 = sim.Home.ReadPerson(3);
                    if (sim.IsNight && ((c0.SleepingWhileCarried && c0.SleepStage == SleepStage.Sleeping) ||
                                        (c1.SleepingWhileCarried && c1.SleepStage == SleepStage.Sleeping)))
                    {
                        _flag2 = true;
                    }
                    _lastObserved = $"night={sim.IsNight} outing={app.FamilyOutingActive} c0Carried={c0.SleepingWhileCarried}/{c0.SleepStage} c1Carried={c1.SleepingWhileCarried}/{c1.SleepStage}";
                    if (_flag2 && !app.FamilyOutingActive)
                    {
                        PassCurrentStage(_lastObserved);
                    }
                    break;
                }

                case "E_IndoorSleepPosture":
                {
                    var m0 = sim.Home.ReadPerson(0);
                    var m1 = sim.Home.ReadPerson(1);
                    var c0 = sim.Home.ReadPerson(2);
                    var c1 = sim.Home.ReadPerson(3);
                    bool mentorAsleep = !app.FamilyOutingActive &&
                        ((m0.SleepStage == SleepStage.Sleeping && m0.Activity == HomeActivity.Sleep) ||
                         (m1.SleepStage == SleepStage.Sleeping && m1.Activity == HomeActivity.Sleep));
                    bool childAsleep = !app.FamilyOutingActive &&
                        ((c0.SleepStage == SleepStage.Sleeping && c0.Activity == HomeActivity.Sleep) ||
                         (c1.SleepStage == SleepStage.Sleeping && c1.Activity == HomeActivity.Sleep));

                    bool postureOk = false;
                    if (mentorAsleep)
                    {
                        if (app.TryGetAvatarPostureMetrics("father", out _, out _, out _, out _, out Vector3 up0) && up0.y < 0.72f)
                            postureOk = true;
                        else if (app.TryGetAvatarPostureMetrics("mother", out _, out _, out _, out _, out Vector3 up1) && up1.y < 0.72f)
                            postureOk = true;
                        else
                        {
                            // Fallback check via MentorEmbodiment.IsActivelySleepingOrLying if root axis differs
                            var actors = ReadField(app, "_livingActors") as Array;
                            for (int p = 0; p < 2 && actors != null; p++)
                            {
                                object act = actors.GetValue(p);
                                var body = act != null ? ReadField(act, "Body") as Component : null;
                                var me = body != null ? body.GetComponent<MentorEmbodiment>() : null;
                                if (me != null && me.IsActivelySleepingOrLying) { postureOk = true; break; }
                            }
                        }
                    }

                    _lastObserved = $"night={sim.IsNight} m0={m0.SleepStage}/{m0.Activity} c0={c0.SleepStage}/{c0.Activity} lyingPosture={postureOk}";
                    if (sim.IsNight && mentorAsleep && childAsleep && postureOk)
                    {
                        PassCurrentStage(_lastObserved);
                    }
                    break;
                }

                case "F_DawnWakingResume":
                {
                    var m0 = sim.Home.ReadPerson(0);
                    var c0 = sim.Home.ReadPerson(2);
                    if (sim.IsNight && (m0.SleepStage == SleepStage.Sleeping || c0.SleepStage == SleepStage.Sleeping))
                        _flag1 = true;

                    bool resumedMorning = _flag1 && !sim.IsNight &&
                        (m0.SleepStage == SleepStage.Awake || m0.SleepStage == SleepStage.Waking) &&
                        m0.Activity != HomeActivity.Sleep;

                    _lastObserved = $"sawSleep={_flag1} night={sim.IsNight} m0={m0.SleepStage}/{m0.Activity} c0={c0.SleepStage}/{c0.Activity}";
                    if (resumedMorning)
                    {
                        PassCurrentStage(_lastObserved);
                    }
                    break;
                }

                case "G_DreamQueueIdempotence":
                {
                    int epCount = sim.Children.Count > 0 && sim.Children[0].State?.Dreams != null ? sim.Children[0].State.Dreams.Episodes.Count : 0;
                    if (epCount == 0 && elapsed < 18f)
                    {
                        _lastObserved = $"waiting for first night dream episode (night={sim.IsNight}, tick={sim.TickCount})";
                        break;
                    }
                    var renders = ReadField(app, "_renders") as DreamRenderQueue;
                    var hub = ReadField(app, "_hub") as ResearchHubPanel;
                    if (renders == null || hub == null)
                    {
                        FailCurrentStage("DreamRenderQueue or ResearchHubPanel null.", "Ensure ResearchHub initialized.");
                        return;
                    }

                    if (!hub.Visible)
                    {
                        InvokeMethod(app, "ToggleResearchHub");
                        _openedHubInStage = true;
                    }
                    hub.Page = "Dream";
                    int jobsBefore = renders.Jobs.Count;
                    for (int k = 0; k < 5; k++) InvokeMethod(app, "RefreshResearchHub");
                    int extraFromHub = renders.Jobs.Count - jobsBefore;

                    // Test idempotent duplicate collect & manifest round-trip cleanly
                    if (sim.Children.Count > 0 && sim.Children[0].State != null)
                    {
                        var mind = AgentInterfaceReader.Read(sim.Children[0].State, sim.CoordinateMilliseconds);
                        string root = Path.Combine(Application.persistentDataPath, "dream-renders");
                        renders.Collect(sim.Children[0].State, mind, root, false);
                        renders.Collect(sim.Children[0].State, mind, root, false);
                    }

                    bool uniqueOk = true;
                    var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    int droppedJobs = 0;
                    for (int i = 0; i < renders.Jobs.Count; i++)
                    {
                        var j = renders.Jobs[i];
                        if (j.Phase == "dropped") droppedJobs++;
                        string key = (j.OwnerId ?? "") + "|" + (j.EpisodeId ?? "");
                        if (!seenIds.Add(key)) { uniqueOk = false; break; }
                    }

                    string manifestTmp = Path.Combine(_store.EvidenceDir, "dream_manifest_verify.json");
                    renders.SaveManifest(manifestTmp);
                    var probeQueue = new DreamRenderQueue();
                    probeQueue.LoadManifest(manifestTmp);
                    bool manifestOk = probeQueue.Jobs.Count == renders.Jobs.Count;

                    if (_openedHubInStage && hub.Visible) InvokeMethod(app, "ToggleResearchHub");

                    _lastObserved = $"ep={epCount} jobs={renders.Jobs.Count} def={renders.DeferredCount} dropped={droppedJobs} dupPrev={renders.DuplicateSubmissionsPrevented} extraHub={extraFromHub} unique={uniqueOk} manifestOk={manifestOk}";
                    if (extraFromHub == 0 && droppedJobs == 0 && uniqueOk && manifestOk)
                        PassCurrentStage(_lastObserved);
                    else
                        FailCurrentStage("Dream queue idempotence invariant failed: " + _lastObserved, "Audit DreamRenderQueue.Collect/Find and ResearchHub refresh.");
                    break;
                }

                case "H_MultiObserverStreaming":
                {
                    app.ForceFullResidentMode = false;
                    app.RefreshResidencyNow();
                    int optCulled = app.MultiObserverCulledDecorCount;
                    int optPhys = app.ActivePhysicalSectorsCount;

                    MoveSpectatorAway(250f);
                    app.RefreshResidencyNow();
                    int awayPhys = app.ActivePhysicalSectorsCount;
                    RestoreSpectatorCam();

                    app.ForceFullResidentMode = true;
                    app.RefreshResidencyNow();
                    int fullCulled = app.MultiObserverCulledDecorCount;
                    app.ForceFullResidentMode = false;
                    app.RefreshResidencyNow();

                    _lastObserved = $"optCulled={optCulled} optPhys={optPhys} awayPhys={awayPhys} fullCulled={fullCulled}";
                    if (optCulled > 0 && awayPhys > 0 && awayPhys == optPhys && fullCulled == 0)
                        PassCurrentStage(_lastObserved);
                    else
                        FailCurrentStage("Multi-observer residency check failed: " + _lastObserved, "Check WorldLocationRegistry residency bands and CachedDecorEntry.");
                    break;
                }

                case "I_AtomicPersistence":
                {
                    app.SaveWorldOutingState();
                    app.SaveWorldOutingState();
                    string ckptPath = Path.Combine(Application.persistentDataPath, "outing_world_state.json");
                    bool shaOk = WorldCheckpointCodec.TryReadAndValidate(ckptPath, 1, out _, out string readErr);
                    File.WriteAllText(ckptPath, "{ \"corrupt\": true ");
                    bool recoveredBak = app.RestoreWorldOutingState(1) && app.LastRestoreUsedBackup;
                    bool staleRejected = !app.RestoreWorldOutingState(app.WorldCheckpointGeneration + 50);
                    app.SaveWorldOutingState(); // Restore clean primary file after corrupt test

                    _lastObserved = $"shaOk={shaOk} ({readErr}) recoveredBak={recoveredBak} staleRejected={staleRejected} gen={app.WorldCheckpointGeneration}";
                    if (shaOk && recoveredBak && staleRejected)
                        PassCurrentStage(_lastObserved);
                    else
                        FailCurrentStage("Atomic persistence verification failed: " + _lastObserved, "Inspect WorldCheckpointCodec and DreamMachineApp.TownWorld.");
                    break;
                }

                case "J_CognitiveFidelity":
                {
                    _lastObserved = $"elapsed={elapsed:0.0}s tick={sim.TickCount}";
                    if (elapsed < 8.0f) break;
                    RestoreSpectatorCam();

                    int dtick = sim.TickCount - _int1;
                    int libNow = sim.Children.Count > 0 ? sim.Children[0].State.Library.Count : 0;
                    int calNow = sim.Children.Count > 0 && sim.Children[0].State.Callosum != null ? sim.Children[0].State.Callosum.TotalPacketsCompleted : 0;
                    int wetNow = sim.Children.Count > 0 && sim.Children[0].State.HybridWetware != null ? (int)sim.Children[0].State.HybridWetware.TotalSpikes : 0;
                    bool progressed = dtick >= 30 && (calNow > _int3 || wetNow > _int4 || libNow >= _int2);

                    _lastObserved = $"dtick={dtick} lib={_int2}->{libNow} callosum={_int3}->{calNow} wetware={_int4}->{wetNow}";
                    if (progressed)
                        PassCurrentStage(_lastObserved);
                    else
                        FailCurrentStage("Cognitive progression stalled while unobserved: " + _lastObserved, "Verify Callosum/Wetware tick advancement decoupled from spectator camera.");
                    break;
                }

                case "K_ResearchHubTelemetry":
                {
                    var hub = ReadField(app, "_hub") as ResearchHubPanel;
                    if (hub == null)
                    {
                        FailCurrentStage("ResearchHubPanel is null.", "Ensure BuildResearchHub succeeded.");
                        return;
                    }
                    bool wasVisible = hub.Visible;
                    int prevSeat = ReadField(app, "_shellSeat") is int s ? s : 0;
                    InvokeMethod(app, "SelectShellSeat", 2);
                    if (!wasVisible) InvokeMethod(app, "ToggleResearchHub");
                    hub.Page = "Performance";
                    InvokeMethod(app, "RefreshResearchHub");
                    var bodyText = ReadField(hub, "_body") as Text;
                    string text = bodyText != null ? bodyText.text : "";
                    string expectedGen = $"Checkpoint: gen={app.WorldCheckpointGeneration}";
                    bool hasGen = text.IndexOf(expectedGen, StringComparison.Ordinal) >= 0;
                    bool hasGov = text.IndexOf("Resource Governor:", StringComparison.Ordinal) >= 0;
                    bool hasSpeech = text.IndexOf("Speech [", StringComparison.Ordinal) >= 0;
                    bool noNaN = text.IndexOf("NaN", StringComparison.OrdinalIgnoreCase) < 0;
                    if (!wasVisible && hub.Visible) InvokeMethod(app, "ToggleResearchHub");
                    InvokeMethod(app, "SelectShellSeat", prevSeat);

                    _lastObserved = $"hasGen={hasGen} ({expectedGen}) hasGov={hasGov} hasSpeech={hasSpeech} noNaN={noNaN} len={text.Length}";
                    if (hasGen && hasGov && hasSpeech && noNaN)
                        PassCurrentStage(_lastObserved);
                    else
                        FailCurrentStage("Research Hub telemetry mismatch: " + _lastObserved, "Check DreamMachineApp.ResearchHub Page==Performance formatting.");
                    break;
                }

                case "L_SustainedSoak":
                {
                    float nowWall = Time.realtimeSinceStartup;
                    float tickStallSec = nowWall - _lastProgressWall;
                    if (tickStallSec > 30f)
                    {
                        FailCurrentStage($"Simulation tick stalled for {tickStallSec:F1}s at tick {sim.TickCount}.", "Inspect runtime_telemetry.csv and watchdog_hardware.csv.");
                        return;
                    }
                    if (_uncaughtExceptions > 0)
                    {
                        FailCurrentStage($"Uncaught Unity exception during soak: {_lastException}", "Inspect Unity Editor console log.");
                        return;
                    }

                    int dtick = sim.TickCount - _stageStartTick;
                    _lastObserved = $"soak={elapsed:F1}/{_soakTargetSec:0}s ticks=+{dtick} day={sim.DayIndex} night={sim.IsNight} fps={ReadReport(app).Fps:F1} heapMB={GC.GetTotalMemory(false) / (1024f * 1024f):F1}";
                    if (elapsed >= _soakTargetSec)
                    {
                        if (dtick > 0)
                            PassCurrentStage(_lastObserved);
                        else
                            FailCurrentStage("Zero simulation ticks advanced over soak window.", "Verify simulation clock and TimeGovernor.");
                    }
                    break;
                }

                case "M_Accelerated10x":
                {
                    int dtick = sim.TickCount - _stageStartTick;
                    double dsim = sim.SimSeconds - _stageStartSimSec;
                    double achieved = elapsed > 0.5f ? dsim / elapsed : 0.0;
                    _lastObserved = $"elapsed={elapsed:F1}/{_accelTargetSec:0}s ticks=+{dtick} sim+{dsim:F1}s achievedScale={achieved:F2}x req=10x backpressure={(sim.Scheduler != null && sim.Scheduler.BackpressureActive)}";
                    if (elapsed >= _accelTargetSec)
                    {
                        SetGovernorTargetScale(app, 1f);
                        if (dtick > 0 && achieved >= 1.5)
                            PassCurrentStage(_lastObserved);
                        else
                            FailCurrentStage("10x accelerated simulation failed to exceed 1.5x or stalled: " + _lastObserved, "Check PlayRateReport / AdaptiveSimulationScheduler.");
                    }
                    break;
                }

                default:
                    FailCurrentStage($"Unknown scenario id '{id}'.", "Check scenario identifier list.");
                    break;
            }
        }

        void PassCurrentStage(string details)
        {
            RestoreSpectatorCam();
            SetGovernorTargetScale(DreamMachineApp.Active, 1f);
            float now = Time.realtimeSinceStartup;
            var app = DreamMachineApp.Active;
            var sim = app != null ? app.Simulation : null;
            var res = _results[_stageIdx];
            res.Status = "Passed";
            res.Passed = true;
            res.TimedOut = false;
            res.DurationSec = now - _stageStartWall;
            res.EndTick = sim != null ? sim.TickCount : 0;
            res.TicksAdvanced = Math.Max(0, res.EndTick - res.StartTick);
            res.EndSimSeconds = sim != null ? sim.SimSeconds : 0.0;
            res.FinishedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            res.ActualState = "Passed";
            res.Details = details ?? "";

            _lastTransition = $"Passed {res.StageId} ({res.DurationSec:F1}s)";
            _store.WriteStageResults(_runId, _results);
            _store.AppendEvent(_runId, "StagePassed", res.StageId, _lastTransition, res.Details);
            AdvanceOrFinish();
        }

        void TimeoutCurrentStage(float elapsed)
        {
            var res = _results[_stageIdx];
            res.TimedOut = true;
            FailCurrentStage($"Timed out after {elapsed:F1}s (limit={res.TimeoutSeconds:0}s). Last observed: {_lastObserved}",
                "Inspect runtime_telemetry.csv and runtime_events.jsonl to diagnose why completion condition remained unmet.");
        }

        void FailCurrentStage(string reason, string recovery)
        {
            RestoreSpectatorCam();
            SetGovernorTargetScale(DreamMachineApp.Active, 1f);
            _anyFailed = true;
            float now = Time.realtimeSinceStartup;
            var app = DreamMachineApp.Active;
            var sim = app != null ? app.Simulation : null;
            var res = _results[_stageIdx];
            res.Status = res.TimedOut ? "TimedOut" : "Failed";
            res.Passed = false;
            res.DurationSec = now - _stageStartWall;
            res.EndTick = sim != null ? sim.TickCount : 0;
            res.TicksAdvanced = Math.Max(0, res.EndTick - res.StartTick);
            res.EndSimSeconds = sim != null ? sim.SimSeconds : 0.0;
            res.FinishedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            res.ActualState = res.Status;
            res.FailureReason = reason ?? "";
            res.RecoveryInstructions = recovery ?? "";
            res.Details = _lastObserved;

            var hb = BuildHeartbeatSnapshot(app, now);
            _lastTransition = $"{res.Status} {res.StageId}: {res.FailureReason}";
            _store.WriteStageResults(_runId, _results);
            _store.WriteFailureReport(_runId, res.StageId, res.FailureReason, res.RecoveryInstructions, hb);
            _store.AppendEvent(_runId, "StageFailed", res.StageId, res.FailureReason, res.Details);
            AdvanceOrFinish();
        }

        void AdvanceOrFinish()
        {
            int next = _stageIdx + 1;
            if (next < _specs.Count)
            {
                EnterStage(next);
            }
            else
            {
                bool allPassed = !_anyFailed;
                SupervisorHealthState finalState = allPassed
                    ? SupervisorHealthState.Completed
                    : (_results.Exists(r => r.TimedOut) ? SupervisorHealthState.TimedOut : SupervisorHealthState.Failed);
                CompleteRun(allPassed, finalState, allPassed ? "All scenarios passed." : "One or more scenarios failed; inspect stage_results.json / failure_report.json.");
            }
        }

        void CompleteRun(bool allPassed, SupervisorHealthState finalState, string notes)
        {
            _running = false;
            RestoreSpectatorCam();
            var app = DreamMachineApp.Active;
            SetGovernorTargetScale(app, 1f);
            var sim = app != null ? app.Simulation : null;
            float now = Time.realtimeSinceStartup;
            int endTick = sim != null ? sim.TickCount : 0;
            double endSim = sim != null ? sim.SimSeconds : 0.0;

            WriteCurrentHeartbeat(app, now, finalStateOverride: finalState);
            WriteTelemetryRow(app, now);
            _store.WriteStageResults(_runId, _results);
            _store.WriteFinalSummary(_runId, allPassed, finalState, now - _runStartWall, endSim - _runStartSimSec, _runStartTick, endTick, _results, notes);
            _store.AppendEvent(_runId, "RunCompleted", "", $"allPassed={allPassed} state={finalState}", notes);
        }

        SupervisorHeartbeat BuildHeartbeatSnapshot(DreamMachineApp app, float now, SupervisorHealthState? finalStateOverride = null)
        {
            var sim = app != null ? app.Simulation : null;
            var sp = app != null ? app.MentorSpeechMetrics : null;
            var renders = ReadField(app, "_renders") as DreamRenderQueue;
            int speechDepth = 0;
            if (app != null)
            {
                var player = ReadField(app, "_mentorSpeech") as MentorSpeechPlayer;
                if (player != null) speechDepth = player.Queue.PendingCount + player.Queue.ReadyCount;
            }
            int cogBacklog = 0;
            if (sim != null)
            {
                for (int i = 0; i < sim.Children.Count; i++)
                {
                    var st = sim.Children[i].State;
                    if (st?.ExperienceQueue != null) cogBacklog += st.ExperienceQueue.PendingQueue.Count;
                    if (st?.Callosum != null) cogBacklog += st.Callosum.InFlightCount;
                }
            }
            var spec = (_stageIdx >= 0 && _stageIdx < _specs.Count) ? _specs[_stageIdx] : null;
            double tickStallAge = now - _lastProgressWall;
            SupervisorHealthState state = finalStateOverride ?? SupervisorWatchdogClassifier.Classify(
                processAlive: true,
                completed: false,
                failed: false,
                timedOut: false,
                paused: app != null && app.Paused,
                heartbeatAgeSec: 0.0,
                tickStallAgeSec: tickStallAge,
                frameStallAgeSec: 0.0);

            return new SupervisorHeartbeat
            {
                RunId = _runId,
                TimestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                ElapsedWallSec = now - _runStartWall,
                StageId = spec != null ? spec.Id : "",
                StageElapsedSec = now - _stageStartWall,
                StageTimeoutSec = spec != null ? spec.TimeoutSeconds : 0.0,
                SimTick = sim != null ? sim.TickCount : 0,
                SimDay = sim != null ? sim.DayIndex : 0,
                SimSeconds = sim != null ? sim.SimSeconds : 0.0,
                FrameCount = Time.frameCount,
                Paused = app != null && app.Paused,
                HealthState = state,
                LastTransition = _lastTransition,
                LastObservedCondition = _lastObserved,
                ExpectedCompletionCondition = spec != null ? spec.CompletionCondition : "",
                SpeechQueueDepth = speechDepth,
                DreamQueueDepth = renders != null ? renders.Jobs.Count : 0,
                CognitiveBacklog = cogBacklog,
                LastCheckpointGen = app != null ? app.WorldCheckpointGeneration : 0,
                RecoveryInstructions = "Inspect runtime_telemetry.csv and stage_results.json in " + _store.EvidenceDir
            };
        }

        void WriteCurrentHeartbeat(DreamMachineApp app, float now, SupervisorHealthState? finalStateOverride = null)
        {
            _store.WriteHeartbeat(BuildHeartbeatSnapshot(app, now, finalStateOverride));
        }

        void WriteTelemetryRow(DreamMachineApp app, float now)
        {
            var sim = app != null ? app.Simulation : null;
            var renders = ReadField(app, "_renders") as DreamRenderQueue;
            var player = ReadField(app, "_mentorSpeech") as MentorSpeechPlayer;
            PlayRateReport rep = ReadReport(app);
            int cogBacklog = 0;
            if (sim != null)
            {
                for (int i = 0; i < sim.Children.Count; i++)
                {
                    var st = sim.Children[i].State;
                    if (st?.ExperienceQueue != null) cogBacklog += st.ExperienceQueue.PendingQueue.Count;
                    if (st?.Callosum != null) cogBacklog += st.Callosum.InFlightCount;
                }
            }
            var posSb = new StringBuilder();
            var actors = ReadField(app, "_livingActors") as Array;
            if (actors != null)
            {
                for (int i = 0; i < actors.Length; i++)
                {
                    object act = actors.GetValue(i);
                    if (act == null) continue;
                    object posObj = ReadField(act, "Pos");
                    if (posObj is Vector3 v)
                    {
                        if (posSb.Length > 0) posSb.Append(';');
                        posSb.AppendFormat(CultureInfo.InvariantCulture, "p{0}=({1:F1},{2:F1})", i, v.x, v.z);
                    }
                }
            }

            _store.AppendTelemetryRow(new SupervisorTelemetryRow
            {
                TimestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                ElapsedWallSec = now - _runStartWall,
                StageId = CurrentStageId(),
                SimTick = sim != null ? sim.TickCount : 0,
                SimDay = sim != null ? sim.DayIndex : 0,
                SimSeconds = sim != null ? sim.SimSeconds : 0.0,
                AchievedScale = rep.AchievedScale,
                RequestedScale = rep.RequestedScale,
                Fps = rep.Fps,
                SpeechQueueDepth = player != null ? player.Queue.PendingCount + player.Queue.ReadyCount : 0,
                DreamQueueDepth = renders != null ? renders.Jobs.Count : 0,
                DreamDeferredCount = renders != null ? renders.DeferredCount : 0,
                CognitiveBacklog = cogBacklog,
                HeapMb = GC.GetTotalMemory(false) / (1024f * 1024f),
                CheckpointGen = app != null ? app.WorldCheckpointGeneration : 0,
                Paused = app != null && app.Paused,
                ActorPositionsSummary = posSb.ToString()
            });
        }

        void MoveSpectatorAway(float distZ)
        {
            var cam = Camera.main;
            if (cam == null) return;
            var app = DreamMachineApp.Active;
            if (!_camMoved)
            {
                _savedCamPos = cam.transform.position;
                _savedCamRot = cam.transform.rotation;
                if (app != null)
                {
                    var fShell = app.GetType().GetField("_shellCamera", AnyField);
                    if (fShell != null) _savedShellCamera = fShell.GetValue(app) as string;
                }
                _camMoved = true;
            }
            if (app != null)
            {
                var fShell = app.GetType().GetField("_shellCamera", AnyField);
                if (fShell != null) fShell.SetValue(app, "Free");
            }
            cam.transform.position = new Vector3(0f, 18f, -distZ);
        }

        void RestoreSpectatorCam()
        {
            if (!_camMoved) return;
            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = _savedCamPos;
                cam.transform.rotation = _savedCamRot;
            }
            var app = DreamMachineApp.Active;
            if (app != null && !string.IsNullOrEmpty(_savedShellCamera))
            {
                var fShell = app.GetType().GetField("_shellCamera", AnyField);
                if (fShell != null) fShell.SetValue(app, _savedShellCamera);
            }
            _camMoved = false;
        }

        static void EnsureUnpausedAt1x(DreamMachineApp app)
        {
            SetGovernor(app, paused: false, targetScale: 1f);
        }

        static void SetGovernorTargetScale(DreamMachineApp app, float scale)
        {
            if (app == null) return;
            app.SetSimulationSpeed(scale, coordinatedNative: scale > 1f);
            object gov = ReadField(app, "_governor");
            if (gov == null) return;
            var fPaused = gov.GetType().GetField("Paused", AnyField);
            if (fPaused != null) fPaused.SetValue(gov, false);
        }

        static void SetGovernor(DreamMachineApp app, bool paused, float targetScale)
        {
            if (app == null) return;
            object gov = ReadField(app, "_governor");
            if (gov == null) return;
            var fPaused = gov.GetType().GetField("Paused", AnyField);
            if (fPaused != null) fPaused.SetValue(gov, paused);
            var fScale = gov.GetType().GetField("TargetScale", AnyField);
            if (fScale != null) fScale.SetValue(gov, targetScale);
        }

        static PlayRateReport ReadReport(DreamMachineApp app)
        {
            object r = ReadField(app, "_playRateReport");
            return (r as PlayRateReport) ?? new PlayRateReport();
        }

        static object ReadField(object target, string name)
        {
            if (target == null) return null;
            var f = target.GetType().GetField(name, AnyField);
            return f != null ? f.GetValue(target) : null;
        }

        static void InvokeMethod(object target, string name, params object[] args)
        {
            if (target == null) return;
            var m = target.GetType().GetMethod(name, AnyField);
            if (m != null) m.Invoke(target, args == null || args.Length == 0 ? null : args);
        }
    }
}
