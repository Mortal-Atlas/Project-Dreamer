using System;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Interfaces;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        ResearchHubPanel _hub;
        readonly PlayRateWindow _playRate = new PlayRateWindow();
        PlayRateReport _playRateReport;
        int _nativeStepsThisFrame;
        int _hubPerson;
        int _somaticStream;
        int _firstPersonChannel;
        readonly byte[] _somaticGraph = new byte[160 * 72 * 4];
        static readonly string[] SomaticPivots =
        {
            "head", "chest", "pelvis", "leftShoulder", "leftElbow", "leftHand", "rightShoulder", "rightElbow", "rightHand",
            "leftKnee", "leftAnkle", "rightKnee", "rightAnkle"
        };
        static readonly (int From, int To)[] SomaticLinks =
        {
            (0, 1), (1, 2), (1, 3), (3, 4), (4, 5), (1, 6), (6, 7), (7, 8), (2, 9), (9, 10), (2, 11), (11, 12)
        };
        readonly Vector2Int?[] _somaticRigPoints = new Vector2Int?[SomaticPivots.Length];
        float _nextHubRefresh;
        int _presetIndex;
        bool _backendReachable;
        bool _renderDiagnostic;
        string _backendNote = "not probed";
        string _renderRoot;
        float _nextRenderService;
        readonly DreamRenderQueue _renders = new DreamRenderQueue();
        readonly HttpComfyTransport _comfy = new HttpComfyTransport();
        readonly object _probeLock = new object();
        bool _probeInFlight;
        ComfyUiProbeResult _pendingProbeResult;
        const string RenderProbeUrl = "http://127.0.0.1:8197";

        void BuildResearchHub()
        {
            var go = new GameObject("ResearchHub");
            _hub = go.AddComponent<ResearchHubPanel>();
            _hub.Build(_font);
            _hub.Closed = () => _hub.SetVisible(false);
            _hub.NextPerson = () =>
            {
                if (_sim == null || _sim.Children.Count == 0) return;
                SelectShellSeat(_shellSeat == FamilySeats.Son ? FamilySeats.Daughter : FamilySeats.Son);
                RefreshResearchHub();
            };
            _hub.Probe = ProbeRenderBackend;
            _hub.NextPreset = () =>
            {
                _presetIndex = (_presetIndex + 1) % DreamRenderPresets.Names.Length;
                RefreshResearchHub();
            };
            _hub.PageSelected = page =>
            {
                if (page == "Practice" && _workspace != null)
                {
                    TrayWorkspace.Layout layout = _workspace.ReadLayout(PracticeTray);
                    if (!layout.Visible)
                    {
                        layout.Visible = true;
                        _workspace.SetLayout(PracticeTray, layout);
                    }
                }
                RefreshResearchHub();
            };
            _hub.QueryChanged = RefreshResearchHub;
            _hub.TestRender = () => _renderDiagnostic = true;
            _hub.PlayClip = () => _hub.Play();
            _hub.PauseClip = () => _hub.Pause();
            _hub.ReplayClip = () => _hub.Replay();
            _hub.NextVisualProfile = () =>
            {
                int next = ((int)VisualSettings.RequestedProfile + 1) % 4;
                SetVisualQualityProfile((VisualQualityProfile)next);
                RefreshResearchHub();
            };
            _hub.NextObservatoryChannel = () =>
            {
                if (_hub.Page == "First person")
                {
                    _firstPersonChannel = (_firstPersonChannel + 1) % 3;
                    RefreshResearchHub();
                    return;
                }
                if (_hub.Page == "Somatic")
                {
                    _somaticStream++;
                    RefreshResearchHub();
                    return;
                }
                int next = ((int)_observatoryChannel + 1) % 9;
                SelectObservatoryChannel((ObservatoryChannel)next);
                RefreshResearchHub();
            };
            _hub.NextNightMode = () =>
            {
                NightPacingMode cur = _sim != null ? _sim.DayNightPacing.Config.NightMode : NightPacingMode.Standard;
                int next = ((int)cur + 1) % 5; // Accelerated -> Standard -> Extended -> Research -> Adaptive
                SetNightPacingMode((NightPacingMode)next);
                RefreshResearchHub();
            };
            _renders.FindArchive = id => _sim != null && _sim.Find(id) != null ? _sim.Find(id).State.Dreams : null;
        }

        void ToggleResearchHub()
        {
            if (_hub == null) return;
            _hub.SetVisible(!_hub.Visible);
            if (_hub.Visible)
            {
                if (string.Equals(_backendNote, "not probed", StringComparison.Ordinal))
                    ProbeRenderBackend();
                else RefreshResearchHub();
            }
        }

        void ProbeRenderBackend()
        {
            lock (_probeLock)
            {
                if (_probeInFlight) return;
                _probeInFlight = true;
            }
            _backendNote = "probing...";
            string probeUrl = RenderProbeUrl;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                ComfyUiProbeResult res = DreamMediaVerifier.ProbeLocalComfyUiStatus(probeUrl, 3000);
                lock (_probeLock)
                {
                    _pendingProbeResult = res;
                    _probeInFlight = false;
                }
            });
            RefreshResearchHub();
        }

        bool PumpBackendProbe()
        {
            ComfyUiProbeResult res;
            lock (_probeLock)
            {
                res = _pendingProbeResult;
                _pendingProbeResult = null;
            }
            if (res == null) return false;
            _backendReachable = res.Reachable;
            _backendNote = res.Reachable ? res.DiagnosticMessage : "unavailable. " + res.DiagnosticMessage;
            return true;
        }

        void RefreshResearchHub()
        {
            if (_hub == null || !_hub.Visible || _sim == null) return;
            PumpBackendProbe();
            if (_sim.Children.Count == 0)
            {
                _hub.SetBody("Research hub", "No individuals in this world.");
                _hub.SetFeatureMap(null, 0, 0);
                return;
            }
            string selectedId = ShellIds[_shellSeat];
            var selectedSpec = _pop != null ? _pop.Find(selectedId) : null;
            string selectedName = selectedSpec != null ? LivingName(selectedSpec) : selectedId;
            SimChild child = _sim.Find(selectedId);
            if (_hub.Page == "First person")
            {
                RenderFirstPerson(selectedId, selectedName);
                return;
            }
            if (child == null)
            {
                _hub.SetBody("Research workstation\n" + HouseholdShellText.Heading(selectedName, "Workstation", 0, 0, _sim.TickCount, "view", "No data yet"),
                    "Libraries, dreams, and practice follow the selected Squire.\nSelect Arthur or Alice. Opening this view does not start an experiment.");
                _hub.SetFeatureMap(null, 0, 0, "No data yet");
                return;
            }
            for (int i = 0; i < _sim.Children.Count; i++)
                if (ReferenceEquals(_sim.Children[i], child)) _hubPerson = i;
            IndividualMindView mind = AgentInterfaceReader.Read(child.State, _sim.CoordinateMilliseconds);
            GroundedDreamSequence grounded = MemoryGroundedDream.Build(child.State.VisualKeyframes, mind, null);
            ContentImage image = grounded.Imagined.Count > 0
                ? new ContentImage { HasVisualFeatures = true, Width = grounded.Imagined[0].Width, Height = grounded.Imagined[0].Height, Rgba = grounded.Imagined[0].Rgba, Note = grounded.Diagnosis }
                : new ContentImage { Note = grounded.Diagnosis + " Low-fidelity rectangles are not shown." };
            string preset = DreamRenderPresets.Names[_presetIndex];
            string page = string.IsNullOrEmpty(_hub.Page) ? "Dream" : _hub.Page;
            if (page == "Somatic")
            {
                RenderSomaticTrace(child);
                return;
            }
            var outing = _sim.Skeleton != null ? _sim.Skeleton.Outing : null;
            // Read-only observer inspection: do NOT invoke ServiceDreamRenders() inside RefreshResearchHub().
            string body = ResearchHubReadout.Page(
                page, mind, image, _playRateReport, preset, _backendReachable, _backendNote,
                _hub.Query, outing, _renders.Jobs, GetNightTelemetry(), VisualSettings, VisualGovernor,
                ActiveObservatoryChannel.ToString(), _renders);
            if (page == "Practice")
            {
                int slot = _sim.Home != null ? _sim.Home.FindPerson(child.Spec.Id) - FamilySeats.Son : -1;
                body += FormattableString.Invariant(
                    $"\nBiological age {child.Body.AgeDays:0.00} days. World day {_sim.DayIndex + 1}. Energy {child.Body.Energy:P0}.");
                body += $"\nLived records {child.State.Library.Count}. Appendices {child.State.Library.AppendixCount}. " +
                    $"Dream episodes {child.State.Dreams?.Episodes.Count ?? 0}. Native independent practice attempts {child.State.Competence.IndependentAttempts}.";
                if (child.State.Moisture.ActivePatches > 0)
                    body += $" Wet skin patches {child.State.Moisture.ActivePatches}.";
                var attention = child.State.ObjectAttention;
                if (attention.Encoded > 0)
                {
                    bool current = !_sim.IsNight && _sim.TickCount - attention.LastTick <= 12;
                    body += $"\nObject attention {(current ? $"track {attention.Focus}" : "inactive")}. Samples {attention.Samples}. " +
                        $"Encoded observations {attention.Encoded}. Admitted action effects {attention.ObservedOutcomes}. Last source {attention.LastEvidence}.";
                    var percept = attention.Percept;
                    body += $"\nLatest sampled channels {percept.Senses}.";
                    var ocular = child.State.Ocular;
                    if (ocular != null && !_sim.IsNight)
                        body += FormattableString.Invariant($" Gaze {ocular.AttentionX:F2}, {ocular.AttentionY:F2}. Fixation {ocular.FixationConfidence:P0}.");
                    if ((percept.Senses & ObjectSenses.Visual) != 0)
                        body += FormattableString.Invariant($" RGB {percept.Visual.ColorR:F2}, {percept.Visual.ColorG:F2}, {percept.Visual.ColorB:F2}. Apparent size {percept.Visual.SizeBucket:F2}.");
                    if (attention.ObservedOutcomes > 0)
                        body += FormattableString.Invariant($"\nLatest effect forecast {attention.LastPrediction:P0}. Uncertainty {attention.LastUncertainty:P0}. Signed error {attention.LastOutcomeError:+0.00;-0.00;0}. Recalled evidence {attention.RecalledEvidence}.");
                    var contact = child.State.Library.GetOrNull(attention.LastTouchEvidence);
                    if (contact != null && contact.Appendices.Count > 0)
                        body += $"\nPalm evidence {contact.Appendices[contact.Appendices.Count - 1].Evidence}.";
                }
                body += $"\nAcoustic associations {child.State.Lexicon.VocabularyCount}";
                var expression = child.State.Expression;
                if (expression.HasEvidence)
                {
                    body += $"\nExpressive forms practiced {expression.PracticedForms}. Opportunities {expression.AttemptCount}. " +
                        $"Articulated {expression.ArticulatedCount}. Observed responses {expression.ReceivedFeedbackCount}." +
                        $"\nLatest intention source {expression.SourceMemoryId}. Disposition {expression.LastDisposition}.";
                    body += $"\nResponse evidence {expression.ResponseEvidence}. Visible audience samples {expression.VisibleResponseSamples}.";
                    var reflection = expression.Reflection;
                    if (reflection.Outcome != ResponseEvidence.None)
                    {
                        body += FormattableString.Invariant(
                            $"\nExchange strategy {reflection.Strategy}. Referent fit {reflection.ReferentFit:P0}. Expected matching response {reflection.PredictedMatch:P0} from {reflection.ComparableObservations} comparable observations.");
                        if (reflection.Evidence.Length > 0) body += $" Observed evidence {reflection.Evidence}.";
                        if (reflection.ScoredPredictions > 0)
                            body += FormattableString.Invariant(
                                $"\nMean squared response error {reflection.MeanSquaredError:0.000} across {reflection.ScoredPredictions} observed choices.");
                    }
                }
                var intention = child.State.Intention;
                var inquiry = child.State.MotionStudy;
                var education = child.State.Education;
                if (education.Exposures > 0)
                    body += $"\nMentor follow-up for {education.Concept}. Joint exposures {education.Exposures}. " +
                        $"Retention {education.CorrectRetention}/{education.RetentionChecks}. Transfer {education.CorrectTransfer}/{education.TransferChecks}. " +
                        $"Due day {education.DueDay + 1}{(education.PracticeDue ? " for further practice" : "")}.";
                if (inquiry.LastObservation >= 0)
                    body += FormattableString.Invariant(
                        $"\nMotion inquiry {inquiry.Progress}. Attempts {inquiry.Attempts}, changes of shape {inquiry.Comparisons}. Last forecast {inquiry.LastForecast:P0}.");
                if (intention.HasEvidence)
                    body += FormattableString.Invariant(
                        $"\nIndependent intention {intention.Selection}. Source {intention.Source}. Share {intention.SharePriority:0.00}, observe {intention.ObservePriority:0.00}, rest {intention.RestPriority:0.00}. Spontaneous emissions {intention.Emissions}, demonstrative reaches {intention.Gestures}, revisions {intention.Revisions}.");
                var sketch = child.State.Sketch;
                if (sketch.HasEvidence)
                    body += $"\nDrawing model {sketch.Stage}. Native marks {sketch.NativeMarks.Count}. Simulated marks {sketch.Marks.Count}. Revisions {sketch.Revisions}." +
                        $"\nObserved sources {sketch.FirstSource} · {sketch.SecondSource}.";
                if ((uint)slot < (uint)_referentReadouts.Length && ReferenceEquals(_referentWorlds[slot], _sim))
                    body += "\n" + _referentReadouts[slot];
            }
            if (page == "Performance")
            {
                var sched = _sim.Scheduler;
                var sp = _mentorSpeech != null ? _mentorSpeech.Telemetry : null;
                body += "\n--- PD3 Runtime Telemetry ---\n" +
                    GetResidencySummary() + "\n" +
                    $"Checkpoint: gen={WorldCheckpointGeneration} usedBak={LastRestoreUsedBackup}" +
                    (string.IsNullOrEmpty(LastOutingPersistenceError) ? "" : $" ({LastOutingPersistenceError})") + "\n" +
                    (sched != null
                        ? $"Resource Governor: {sched.LastGovernorNote} | throttle={sched.ThermalThrottleFactor:0.00} | deferred={sched.DeferredOptionalWorkCount} | memP={sched.MemoryPressure:0.00} | thermP={sched.ThermalPressure:0.00}\n"
                        : "") +
                    (sp != null
                        ? $"Speech [{sp.BackendKindLabel}]: intent={sp.IntentCreated} synth={sp.PcmReady} start={sp.AudioSourceStarted} done={sp.PlaybackCompleted} int={sp.PlaybackInterrupted} avail={sp.AcousticallyAvailable} heard={sp.LearnerHeard} comp={sp.LearnerComprehended} evicted={sp.PendingEvicted} stale={sp.StaleDiscarded}\n"
                        : "");
            }
            string name = selectedName;
            string phase = "";
            var jobs = _renders.Jobs;
            for (int j = 0; j < jobs.Count; j++)
                if (child.State != null && jobs[j].OwnerId == child.State.AgentId) { phase = jobs[j].Phase; break; }
            bool hasFrame = image != null && image.HasVisualFeatures;
            string status = HouseholdShellText.VisualStatus(hasFrame, _sim.IsNight, phase, _backendReachable);
            string heading = HouseholdShellText.Heading(name, page, image != null ? image.Width : 0, image != null ? image.Height : 0, _sim.TickCount, page == "Dream" ? "IMAGINED" : "view", status);
            _hub.SetBody("Research workstation\n" + heading, body);
            bool dreamPage = page == "Dream";
            bool visionPage = page == "Vision";
            bool nativeDrawing = child.State.Sketch.NativeMarks.Count > 0;
            bool drawingPage = page == "Practice" && (nativeDrawing || child.State.Sketch.Marks.Count > 0);
            _hub.SetDreamVisible(dreamPage || visionPage || drawingPage, allowPlayback: !drawingPage);
            if (visionPage)
            {
                if (ActiveObservatoryChannel == ObservatoryChannel.ExternalLtxDream)
                {
                    string clip = LatestClip(child);
                    if (!string.IsNullOrEmpty(clip)) _hub.LoadClip(clip);
                    else _hub.SetExternalTexture(null);
                }
                else
                {
                    if (_leftNaturalRt == null) CaptureVision();
                    var channel = GetObservatoryChannelTexture(ActiveObservatoryChannel);
                    _hub.SetExternalTexture(channel);
                    _hub.SetEmpty(channel == null ? status : "");
                }
                return;
            }
            if (!dreamPage)
            {
                if (drawingPage)
                    _hub.SetFeatureMap(child.State.Sketch.RenderPaper(144, 112, nativeDrawing), 144, 112);
                else _hub.SetFeatureMap(null, 0, 0);
                return;
            }
            GroundedDreamFrame imagined = null;
            for (int f = 0; f < grounded.Imagined.Count; f++)
                if (grounded.Imagined[f].Provenance == ImageProvenance.Imagined) { imagined = grounded.Imagined[f]; break; }
            _hub.SetProvenanceFrames(
                grounded.Recalled == null ? null : grounded.Recalled.Rgba, grounded.Recalled == null ? 0 : grounded.Recalled.Width, grounded.Recalled == null ? 0 : grounded.Recalled.Height,
                imagined == null ? null : imagined.Rgba, imagined == null ? 0 : imagined.Width, imagined == null ? 0 : imagined.Height);
            if (imagined != null) _hub.SetFeatureMap(imagined.Rgba, imagined.Width, imagined.Height);
            else if (grounded.Recalled != null) _hub.SetFeatureMap(grounded.Recalled.Rgba, grounded.Recalled.Width, grounded.Recalled.Height);
            else _hub.SetFeatureMap(null, 0, 0, status);
            _hub.LoadClip(LatestClip(child));
        }

        void RenderFirstPerson(string learnerId, string name)
        {
            _hub.SetDreamVisible(true, allowPlayback: false);
            string title = "First person · " + name;
            if (!_actors.TryGetValue(learnerId, out var actor) || actor.CapturedEyeTick < 0)
            {
                _hub.SetBody(title, "Select Arthur or Alice and let the simulation capture an eye sample.");
                _hub.SetFeatureMap(null, 0, 0, "No captured eye sample", replacePlayback: true);
                return;
            }
            bool open = _firstPersonChannel == 1 ? actor.CapturedLeftOpen : _firstPersonChannel == 2
                ? actor.CapturedRightOpen : actor.CapturedLeftOpen || actor.CapturedRightOpen;
            var pixels = _firstPersonChannel == 1 ? actor.CapturedLeftEye : _firstPersonChannel == 2
                ? actor.CapturedRightEye : actor.ReachViewTick == actor.CapturedEyeTick ? actor.ReachRetina : null;
            var eyes = actor.State.Ocular;
            var tracks = actor.State.CameraModel;
            string channel = _firstPersonChannel == 1 ? "Left optical capture" : _firstPersonChannel == 2
                ? "Right optical capture" : "Processed retinal input";
            float headElevation = Mathf.Asin(Mathf.Clamp(actor.CapturedHeadForward.y, -1f, 1f)) * Mathf.Rad2Deg;
            float gazeElevation = Mathf.Asin(Mathf.Clamp(actor.CapturedGaze.y, -1f, 1f)) * Mathf.Rad2Deg;
            float gazeYaw = Mathf.Atan2(actor.CapturedGaze.x, actor.CapturedGaze.z) * Mathf.Rad2Deg;
            int seat = _sim.Home?.FindPerson(learnerId) ?? -1;
            var attempt = seat >= FamilySeats.Son && seat < FamilySeats.Count
                ? _squireAttempts[seat - FamilySeats.Son] : null;
            var infant = _sim.GetInfantState(learnerId);
            var attention = actor.State.ObjectAttention;
            int selectionTicks = eyes == null || eyes.FixationStartTick < 0 ? 0 : eyes.LastSelectionTick - eyes.FixationStartTick;
            string action = _sim.IsNight ? "asleep" : infant?.BeingHeld == true ? "being held"
                : infant?.NeedsCaregiverAttention == true ? "care needed"
                : attempt != null ? $"motor intention {attempt.Plan.Intent}"
                : attention.Samples < 3 || _sim.TickCount - attention.LastTick > 12 ? "precise workshop reach awaiting sustained attention"
                : "workshop attention ready; reach still subject to native checks";
            string contact = actor.LastObjectContactTick >= 0
                ? FormattableString.Invariant($"{(_sim.TickCount - actor.LastObjectContactTick) * WorldSimulation.Dt:F2} s ago")
                : "none recorded";
            var effect = actor.State.Library.GetOrNull(attention.LastEffectEvidence);
            string experience = effect == null ? "" : FormattableString.Invariant(
                $"\nLast lived effect · {effect.ContextTag} · {effect.Statement}\nPrior {attention.LastPrediction:P0}, error {attention.LastOutcomeError:+0.00;-0.00;0.00} · {effect.Id}\nExpression intention {actor.State.Intention.Selection} · {actor.State.Intention.Source}");
            _hub.SetBody(title, FormattableString.Invariant(
                $"{channel}\nCaptured at {actor.CapturedEyeTick * WorldSimulation.Dt:F2} s · sample age {(_sim.TickCount - actor.CapturedEyeTick) * WorldSimulation.Dt:F2} s\nEyes L {(actor.CapturedLeftOpen ? "open" : "closed")} / R {(actor.CapturedRightOpen ? "open" : "closed")} at {actor.CapturedEyeOrigin.y:F3} m · head {headElevation:F1}° · gaze yaw {gazeYaw:F1}°, elev {gazeElevation:F1}°\nResearch readout (current state)\nImage tracks {tracks?.Tracks.Count ?? 0} · eye selection #{eyes?.FixatedTrack ?? -1} for {selectionTicks * WorldSimulation.Dt:F2} s at {eyes?.FixationConfidence ?? 0f:P0}\nObject focus #{attention.Focus}, {attention.Samples} samples · {(actor.OrientingToTouch ? "touch-guided orientation" : "no active touch orientation")} · object contact {contact}\n{action}{experience}"));
            _hub.SetFeatureMap(open ? pixels : null, BinocularVision.Width, BinocularVision.Height,
                open ? "No processed image admitted at this sample" : "Eye closed at this sample", replacePlayback: true);
        }

        void RenderSomaticTrace(SimChild child)
        {
            const int width = 160, height = 72;
            _hub.Pause();
            _hub.SetDreamVisible(true);
            var field = child.State.Somatic;
            var streams = field == null ? new System.Collections.Generic.List<SomaticSample>() :
                new System.Collections.Generic.List<SomaticSample>(field.Latest);
            string title = "Somatic activity · " + LivingName(child.Spec);
            if (streams.Count == 0)
            {
                _hub.SetBody(title, "No samples recorded for this individual.");
                _hub.SetFeatureMap(null, 0, 0, "No signal");
                return;
            }
            var key = streams[(int)((uint)_somaticStream % (uint)streams.Count)];
            var samples = field.Trace(key.Site, key.Channel, key.Origin);
            long start = samples[0].Milliseconds, end = samples[samples.Count - 1].Milliseconds;
            long time = start + (long)((end - start) * _hub.TraceCursor);
            int selected = 0;
            float min = key.Baseline, max = key.Baseline;
            for (int i = 0; i < samples.Count; i++)
            {
                min = Mathf.Min(min, samples[i].Value);
                max = Mathf.Max(max, samples[i].Value);
                if (samples[i].Milliseconds <= time) selected = i;
            }
            var sample = samples[selected];
            _hub.SetBody(title, FormattableString.Invariant(
                $"{SomaticSite.Describe(sample.Site)} · {sample.Channel} · {sample.Origin}\n{sample.Milliseconds / 1000d:F2} s   {sample.Value:F3} {sample.Unit}\nBaseline {sample.Baseline:F3}   Duration {sample.Duration:F3} s   Confidence {sample.Confidence:P0}\nSource {sample.Source}\n{start / 1000d:F2}–{end / 1000d:F2} simulation seconds\nUse Channel to switch streams."));
            for (int pixel = 0; pixel < _somaticGraph.Length; pixel += 4)
            {
                _somaticGraph[pixel] = 20;
                _somaticGraph[pixel + 1] = 28;
                _somaticGraph[pixel + 2] = 35;
                _somaticGraph[pixel + 3] = 255;
            }
            const int chartWidth = 107;
            int X(long ms) => 2 + (int)((chartWidth - 5) * (ms - start) / Math.Max(1L, end - start));
            int Y(float value) => 3 + Mathf.RoundToInt((height - 7) * (value - min) / Mathf.Max(.001f, max - min));
            for (int x = 0; x < chartWidth; x++) Put(x, Y(key.Baseline), 54, 68, 80);
            for (int y = 0; y < height; y++) Put(X(sample.Milliseconds), y, 92, 81, 51);
            for (int i = 0; i < samples.Count; i++)
            {
                int x = X(samples[i].Milliseconds), y = Y(samples[i].Value);
                int previousX = i == 0 ? x : X(samples[i - 1].Milliseconds);
                int previousY = i == 0 ? y : Y(samples[i - 1].Value);
                Line(new Vector2Int(previousX, previousY), new Vector2Int(x, y), 103, 214, 199);
            }
            if (_actors.TryGetValue(child.Spec.Id, out var actor) && actor.Body != null)
            {
                var rig = actor.Body;
                var pelvis = rig.RigPivot("pelvis");
                var head = rig.RigPivot("head");
                var shoulderA = rig.RigPivot("leftShoulder");
                var shoulderB = rig.RigPivot("rightShoulder");
                if (pelvis != null && head != null && shoulderA != null && shoulderB != null)
                {
                    Vector3 up = head.position - pelvis.position;
                    Vector3 side = shoulderB.position - shoulderA.position;
                    float scale = 20f / Mathf.Max(.075f, up.magnitude);
                    for (int i = 0; i < SomaticPivots.Length; i++)
                    {
                        var pivot = rig.RigPivot(SomaticPivots[i]);
                        _somaticRigPoints[i] = null;
                        if (pivot == null) continue;
                        Vector3 offset = pivot.position - pelvis.position;
                        _somaticRigPoints[i] = new Vector2Int(
                            Mathf.Clamp(133 + Mathf.RoundToInt(Vector3.Dot(offset, side.normalized) * scale), 110, 156),
                            Mathf.Clamp(32 + Mathf.RoundToInt(Vector3.Dot(offset, up.normalized) * scale), 3, 68));
                    }
                    foreach (var (from, to) in SomaticLinks)
                        if (_somaticRigPoints[from] is Vector2Int a && _somaticRigPoints[to] is Vector2Int b)
                            Line(a, b, 104, 118, 134);
                    int anchor = sample.Site < 64 ? 1 : (BodySegment)((sample.Site - 64) / 16) switch
                    {
                        BodySegment.LeftHand => 5, BodySegment.RightHand => 8,
                        BodySegment.LeftFoot => 10, BodySegment.RightFoot => 12,
                        _ => 1
                    };
                    if (_somaticRigPoints[anchor] is Vector2Int marker)
                        for (int x = -2; x <= 2; x++)
                        for (int y = -2; y <= 2; y++) Put(marker.x + x, marker.y + y, 103, 214, 199);
                }
            }
            _hub.SetFeatureMap(_somaticGraph, width, height);

            void Line(Vector2Int from, Vector2Int to, byte r, byte g, byte b)
            {
                int steps = Mathf.Max(1, Mathf.Max(Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y)));
                for (int step = 0; step <= steps; step++)
                    Put(from.x + (to.x - from.x) * step / steps, from.y + (to.y - from.y) * step / steps, r, g, b);
            }

            void Put(int x, int y, byte r, byte g, byte b)
            {
                int index = (x + y * width) * 4;
                _somaticGraph[index] = r;
                _somaticGraph[index + 1] = g;
                _somaticGraph[index + 2] = b;
            }
        }

        int CountActiveExternalRenders()
        {
            return _renders.ActiveDepth;
        }

        bool _renderManifestLoaded;
        int _lastManifestSignature = -1;

        void ServiceDreamRenders()
        {
            if (_sim == null) return;
            PumpBackendProbe();
            if (string.IsNullOrEmpty(_renderRoot))
                _renderRoot = System.IO.Path.Combine(Application.persistentDataPath, "dream-renders");
            string manifestPath = System.IO.Path.Combine(_renderRoot, "render_queue_manifest.json");
            if (!_renderManifestLoaded)
            {
                _renderManifestLoaded = true;
                _renders.LoadManifest(manifestPath);
            }

            _renders.Preset = DreamRenderPresets.Names[Math.Abs(_presetIndex) % DreamRenderPresets.Names.Length];
            bool governorAllows = true;
            if (_sim.Scheduler != null)
            {
                _sim.Scheduler.EvaluateResourceGovernor(GC.GetTotalMemory(false), 1200L * 1024L * 1024L, -1f);
                governorAllows = _sim.Scheduler.AllowAsyncGpuRenderNow;
            }
            _renders.BackendReachable = _backendReachable;
            _renders.ResourceGovernorDeferred = !governorAllows;

            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _renders.Pump(_renderRoot, now, null);
            if (Time.unscaledTime < _nextRenderService && !_renderDiagnostic) return;
            _nextRenderService = Time.unscaledTime + 0.5f;

            _renders.PromoteDeferredIfCapacity(_backendReachable && governorAllows, now);
            for (int i = 0; i < _sim.Children.Count; i++)
            {
                SimChild person = _sim.Children[i];
                if (person?.State == null) continue;
                IndividualMindView seen = AgentInterfaceReader.Read(person.State, _sim.CoordinateMilliseconds);
                _renders.Collect(person.State, seen, _renderRoot, _renderDiagnostic && i == _hubPerson);
            }
            _renderDiagnostic = false;

            int sig = (_renders.Jobs.Count * 397) ^ (_renders.CompletedCount * 31) ^ (_renders.FailedCount * 17) ^ (_renders.QueuedCount * 7) ^ (_renders.DeferredCount * 3);
            if (sig != _lastManifestSignature && _renders.Jobs.Count > 0)
            {
                _lastManifestSignature = sig;
                try { _renders.SaveManifest(manifestPath); } catch { }
            }

            if (!governorAllows)
            {
                _sim.Scheduler?.RecordDeferredOptionalWork("Optional LTX dream render deferred under resource pressure");
                return;
            }
            if (!_backendReachable) return;
            _renders.BeginStep(_comfy, RenderProbeUrl, now);
        }

        static string LatestClip(SimChild child)
        {
            DreamArchive dreams = child?.State?.Dreams;
            if (dreams == null) return "";
            for (int i = dreams.Episodes.Count - 1; i >= 0; i--)
            {
                var episode = dreams.Episodes[i];
                for (int m = episode.Media.Count - 1; m >= 0; m--)
                {
                    string kind = episode.Media[m].MediaKind ?? "";
                    string path = episode.Media[m].RelativePath ?? "";
                    if (kind.IndexOf("video", StringComparison.OrdinalIgnoreCase) >= 0 && System.IO.File.Exists(path))
                        return path;
                }
            }
            return "";
        }

        void ObservePlayRate(int worldTicks, float wallSeconds, bool scriptClock, bool budgetHit)
        {
            int queue = 0;
            int neural = 0;
            int renders = 0;
            for (int i = 0; i < _sim.Children.Count; i++)
            {
                AgentPersistentState state = _sim.Children[i].State;
                if (state == null) continue;
                if (state.ExperienceQueue != null) queue += state.ExperienceQueue.PendingQueue.Count;
                if (state.Callosum != null)
                {
                    queue += state.Callosum.InFlightCount;
                    neural += state.Callosum.TotalPacketsCompleted;
                }
                if (state.Dreams != null) renders += state.Dreams.PendingRequestCount;
            }
            string hardware = SystemInfo.graphicsDeviceName + " / " + SystemInfo.processorType;
            _playRateReport = _playRate.Observe(new PlayRateSample
            {
                WallSeconds = wallSeconds,
                WorldTicks = worldTicks,
                PhysicsSteps = scriptClock ? _nativeStepsThisFrame : 0,
                RequestedScale = _governor.TargetScale,
                Paused = _governor.Paused,
                FrameBudgetHit = budgetHit,
                NativeClock = scriptClock,
                SchedulerBackpressure = _sim.Scheduler != null && _sim.Scheduler.BackpressureActive,
                QueueDepth = queue,
                PendingDreamRenders = renders,
                NeuralPacketsCompleted = neural,
                ManagedBytes = GC.GetTotalMemory(false),
                HardwareNote = hardware
            });
            _ticksPerSec = _playRateReport.WorldTicksPerSecond;
            if (!_governor.Paused)
                _achieved = Mathf.Lerp(_achieved, _playRateReport.AchievedScale, 1f - Mathf.Exp(-6f * Mathf.Max(0.0001f, wallSeconds)));
        }

        string ImageryLine(AgentPersistentState state)
        {
            if (state == null) return "Recalled imagery: missing individual.";
            IndividualMindView mind = AgentInterfaceReader.Read(state, _sim != null ? _sim.CoordinateMilliseconds : 0L);
            int frames = state.VisualKeyframes == null ? 0 : state.VisualKeyframes.Keyframes.Count;
            return frames == 0 ? "No retained eye keyframes" : "RECALLED keyframes " + frames;
        }
    }
}
