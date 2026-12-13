using System;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Vision;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public enum LearnerVisionView { LeftEye, RightEye, Fused, Depth, Fixation, Reconstruction, Dream }

    public enum ObservatoryChannel
    {
        LeftEye = 0,
        RightEye = 1,
        BinocularStereo = 2,
        ObjectId = 3,
        DepthMap = 4,
        RecalledKeyframe = 5,
        ImaginedCanvas = 6,
        InternalDream = 7,
        ExternalLtxDream = 8
    }

    public sealed partial class DreamMachineApp
    {
        Camera _rightEye;
        readonly BinocularVision _stereo = new BinocularVision();
        readonly byte[] _leftRetina = new byte[BinocularVision.Width * BinocularVision.Height * 4];
        readonly byte[] _rightRetina = new byte[BinocularVision.Width * BinocularVision.Height * 4];
        readonly byte[] _leftDirect = new byte[BinocularVision.Width * BinocularVision.Height * 4];
        readonly byte[] _rightDirect = new byte[BinocularVision.Width * BinocularVision.Height * 4];
        readonly byte[] _processed = new byte[BinocularVision.Width * BinocularVision.Height * 4];
        readonly byte[] _previewPixels = new byte[BinocularVision.Width * BinocularVision.Height * 4];
        Texture2D _ocularPreview;
        Texture2D _ocularDream;
        LearnerVisionView _visionView;

        public readonly VisualPerceptionSettings VisualSettings = new VisualPerceptionSettings();
        public readonly VisualPerformanceGovernor VisualGovernor = new VisualPerformanceGovernor();
        RenderTexture _leftNaturalRt;
        RenderTexture _rightNaturalRt;
        RenderTexture _binocularCompareRt;
        RenderTexture _stereoBlitRt;
        RenderTexture _cognitiveThumbRt;
        Texture2D _cognitiveThumbTex;
        Texture2D _recalledKeyframeTex;
        Texture2D _imaginedPreviewTex;
        double _lastEyeCameraRenderMs;
        ObservatoryChannel _observatoryChannel = ObservatoryChannel.LeftEye;

        public Camera RightEyeCamera => _rightEye;
        public LearnerVisionView VisionView => _visionView;
        public ObservatoryChannel ActiveObservatoryChannel => _observatoryChannel;
        public Texture2D LearnerVisionImage => _visionView == LearnerVisionView.Dream ? _ocularDream : _ocularPreview;
        public RenderTexture LeftEyeNaturalRt => _leftNaturalRt;
        public RenderTexture RightEyeNaturalRt => _rightNaturalRt;
        public RenderTexture BinocularCompareRt => _binocularCompareRt;
        public RenderTexture ObjectIdSegRt => _segRt;
        public Texture2D RecalledKeyframeTexture => _recalledKeyframeTex;
        public Texture2D ImaginedCanvasTexture => _imaginedPreviewTex;
        public bool TryReadPreviewDepth(float x, float y, out float meters, out float confidence) =>
            _stereo.TryDepthAt(x, y, out meters, out confidence);
        float EyeProjectionTangent => Mathf.Tan(_eye.fieldOfView * .5f * Mathf.Deg2Rad);

        public void SelectObservatoryChannel(ObservatoryChannel channel)
        {
            _observatoryChannel = channel;
        }

        public void SetVisualQualityProfile(VisualQualityProfile profile)
        {
            VisualSettings.RequestedProfile = profile;
            EvaluateVisualGovernor(Time.unscaledDeltaTime);
            EnsureNaturalVisualTargets();
            CaptureVision();
        }

        public void SetVisualSamplingInterval(float seconds)
        {
            VisualSettings.RequestedSamplingIntervalSeconds = Mathf.Clamp(
                seconds,
                VisualSettings.MinSamplingIntervalSeconds,
                VisualSettings.MaxSamplingIntervalSeconds);
            EvaluateVisualGovernor(Time.unscaledDeltaTime);
        }

        public void SetNightPacingMode(NightPacingMode mode, float customNightSeconds = 300f)
        {
            if (_sim == null) return;
            DayNightPacingConfig cfg = _sim.DayNightPacing.Config ?? DayNightPacingConfig.StandardFiveMinuteNight();
            cfg.NightMode = mode;
            if (mode == NightPacingMode.Custom)
                cfg.CustomNightSeconds = Mathf.Clamp(customNightSeconds, 16f, 3600f);
            _sim.ConfigureDayNightPacing(cfg, enableCustomCycle: true);
        }

        public NightProcessingTelemetry GetNightTelemetry()
        {
            if (_sim == null) return null;
            return _sim.DayNightPacing.GetTelemetry(_sim, CountActiveExternalRenders());
        }

        void EvaluateVisualGovernor(float realDelta)
        {
            VisualQualityProfile prev = VisualGovernor.EffectiveProfile;
            bool ltxBusy = CountActiveExternalRenders() > 0;
            bool sleeping = AllLearnersSleeping();
            double wallMs = Mathf.Max(0.1f, realDelta * 1000f);
            VisualGovernor.Evaluate(VisualSettings, wallMs, _lastEyeCameraRenderMs, ltxBusy, sleeping);
            if (_leftNaturalRt != null && VisualGovernor.EffectiveProfile != prev)
                EnsureNaturalVisualTargets();
        }

        bool AllLearnersSleeping()
        {
            if (_sim == null || _sim.Children.Count == 0) return _night;
            if (!_night) return false;
            for (int i = 0; i < _sim.Children.Count; i++)
            {
                OcularState oc = _sim.Children[i]?.State?.Ocular;
                if (oc != null && (oc.LeftOpen || oc.RightOpen))
                    return false;
            }
            return true;
        }

        public void EnsureNaturalVisualTargets()
        {
            VisualQualityProfiles.Dimensions(VisualGovernor.EffectiveProfile, out int w, out int h);
            if (_leftNaturalRt != null && _leftNaturalRt.width == w && _leftNaturalRt.height == h &&
                _rightNaturalRt != null && _segRt != null && _binocularCompareRt != null)
            {
                return;
            }

            ReleaseRt(ref _leftNaturalRt);
            ReleaseRt(ref _rightNaturalRt);
            ReleaseRt(ref _binocularCompareRt);
            ReleaseRt(ref _segRt);

            _leftNaturalRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1
            };
            _leftNaturalRt.Create();

            _rightNaturalRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1
            };
            _rightNaturalRt.Create();

            _binocularCompareRt = new RenderTexture(w * 2, h, 0, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1
            };
            _binocularCompareRt.Create();

            // Diagnostic Object-ID camera MUST remain FilterMode.Point (no bilinear blending across IDs).
            _segRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1
            };
            _segRt.Create();

            _eyeRt = _leftNaturalRt;
            if (_eye != null) _eye.targetTexture = _leftNaturalRt;
            if (_rightEye != null) _rightEye.targetTexture = _rightNaturalRt;
            if (_seg != null) _seg.targetTexture = _segRt;

            if (_stereoBlitRt == null)
            {
                _stereoBlitRt = new RenderTexture(BinocularVision.Width, BinocularVision.Height, 0, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Bilinear,
                    antiAliasing = 1
                };
                _stereoBlitRt.Create();
            }

            if (_cognitiveThumbRt == null)
            {
                _cognitiveThumbRt = new RenderTexture(VisualKeyframeMemory.StoredThumbWidth, VisualKeyframeMemory.StoredThumbHeight, 0, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Bilinear,
                    antiAliasing = 1
                };
                _cognitiveThumbRt.Create();
            }

            if (_cognitiveThumbTex == null)
            {
                _cognitiveThumbTex = new Texture2D(VisualKeyframeMemory.StoredThumbWidth, VisualKeyframeMemory.StoredThumbHeight, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
            }
        }

        static void RenderEyeCameraOrClear(Camera camera, RenderTexture target, bool open)
        {
            if (camera == null || target == null) return;
            camera.targetTexture = target;
            if (open)
            {
                camera.Render();
                return;
            }
            var prev = RenderTexture.active;
            RenderTexture.active = target;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = prev;
        }

        static void BlitSideBySideStereo(RenderTexture left, RenderTexture right, RenderTexture combined)
        {
            if (left == null || right == null || combined == null) return;
            var prev = RenderTexture.active;
            RenderTexture.active = combined;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, combined.width, combined.height, 0f);
            GL.Clear(false, true, Color.black);
            Graphics.DrawTexture(new Rect(0f, 0f, combined.width * 0.5f, combined.height), left);
            Graphics.DrawTexture(new Rect(combined.width * 0.5f, 0f, combined.width * 0.5f, combined.height), right);
            GL.PopMatrix();
            RenderTexture.active = prev;
        }

        Texture NaturalPreviewForHud(Actor learner)
        {
            switch (_visionView)
            {
                case LearnerVisionView.LeftEye:
                    return _leftNaturalRt != null ? (Texture)_leftNaturalRt : _ocularPreview;
                case LearnerVisionView.RightEye:
                    return _rightNaturalRt != null ? (Texture)_rightNaturalRt : _ocularPreview;
                case LearnerVisionView.Fused when !_stereo.HasUnfusedViews:
                    return _binocularCompareRt != null ? (Texture)_binocularCompareRt : _ocularPreview;
                case LearnerVisionView.Dream:
                    return _ocularDream != null ? (Texture)_ocularDream : _ocularPreview;
                default:
                    return _ocularPreview != null ? (Texture)_ocularPreview : _leftNaturalRt;
            }
        }

        string VisionCaption() => _visionView switch
        {
            LearnerVisionView.LeftEye => "Left eye",
            LearnerVisionView.RightEye => "Right eye",
            LearnerVisionView.Fused => _stereo.HasUnfusedViews ? "Unfused double image" : "Binocular fusion",
            LearnerVisionView.Depth => "Estimated depth",
            LearnerVisionView.Fixation => "Attention and fixation",
            LearnerVisionView.Reconstruction => "Inferred reconstruction",
            _ => "Dream reconstruction"
        };

        public void SelectLearnerVisionView(LearnerVisionView view)
        {
            if ((uint)view > (uint)LearnerVisionView.Dream) return;
            _visionView = view;
            CaptureVision();
        }

        public bool SetLearnerOcularMode(string personId, OcularMode mode)
        {
            if ((uint)mode > (uint)OcularMode.Manual || !TryOcularState(personId, out var state)) return false;
            state.Mode = mode;
            return true;
        }

        public bool SetLearnerEyeTargets(string personId, float leftYaw, float leftPitch, float rightYaw, float rightPitch) =>
            TryOcularState(personId, out var state) && state.SetEyeTargets(leftYaw, leftPitch, rightYaw, rightPitch);

        bool TryOcularState(string personId, out OcularState state)
        {
            state = null;
            if (personId == null || !_actors.TryGetValue(personId, out var actor) ||
                actor.Spec.Role != DreamMachine.Social.MemberRole.Baby || actor.State == null) return false;
            state = actor.State.Ocular ??= new OcularState();
            return true;
        }

        void StepLearnerEyes()
        {
            foreach (Actor actor in _babies)
            {
                if (!TryEyeRig(actor, out Transform head, out Transform left, out Transform right) || actor.State == null) continue;
                OcularState state = actor.State.Ocular ??= new OcularState();
                if (actor.EyeState == state && actor.EyeTick == _sim.TickCount) continue;
                Vector3 angles = head.rotation.eulerAngles;
                bool continuing = actor.EyeState == state;
                float yaw = continuing ? Mathf.DeltaAngle(actor.EyeHeadAngles.y, angles.y) : 0f;
                float pitch = continuing ? Mathf.DeltaAngle(actor.EyeHeadAngles.x, angles.x) : 0f;
                actor.EyeHeadAngles = angles;
                actor.EyeState = state;
                actor.EyeTick = _sim.TickCount;
                var trial = actor.State.WakingViewTrial;
                if (trial?.Active == true)
                    trial.CheckAvailability(actor.State.Library, _sim.DayIndex, _sim.TickCount,
                        !_sim.IsNight && state.Mode == OcularMode.Adaptive && _sim.Find(actor.Spec.Id).Body.Energy >= .33f);
                var tactile = trial?.Command == null ? ReadTactileOrientation(actor, state, head) : null;
                if (tactile.HasValue && !actor.OrientingToTouch)
                    TraceInquiry(_sim.Home.FindPerson(actor.Spec.Id), InquiryGate.TactileOrientation,
                        details: System.FormattableString.Invariant($"yaw={tactile.Value.Yaw:F1} deg; pitch={tactile.Value.Pitch:F1} deg"));
                actor.OrientingToTouch = tactile.HasValue;
                state.Step(_sim.TickCount, actor.Spec.BirthSeed, _sim.IsNight, yaw, pitch,
                    _eye.fieldOfView * .5f, (float)BinocularVision.Width / BinocularVision.Height,
                    Vector3.Distance(left.position, right.position), trial?.Command, tactile);
                ApplyEyes(state, left, right);
                if (!_sim.IsNight)
                {
                    left.localScale = new Vector3(1f, state.LeftOpen ? 1f : .08f, 1f);
                    right.localScale = new Vector3(1f, state.RightOpen ? 1f : .08f, 1f);
                    if ((_sim.TickCount + actor.Spec.BirthSeed) % 6 == 0 &&
                        _sim.TickCount - actor.ReachViewTick >= 5 && IsNearWorkshop(head.position))
                        CaptureBinocular(actor, remember: true, recordWaking: false);
                }
            }
        }

        (float Yaw, float Pitch)? ReadTactileOrientation(Actor actor, OcularState eyes, Transform head)
        {
            var cue = actor.TactileCue;
            if (cue.Palm == null || _sim.TickCount - cue.StartTick > 6 || _sim.IsNight ||
                eyes.Mode != OcularMode.Adaptive || !actor.State.SomaticFeedbackEnabled ||
                _sim.GetInfantState(actor.Spec.Id) is not InfantState infant || infant.BeingHeld ||
                infant.NeedsCaregiverAttention || infant.PersistentCuriosity < .52f)
                return null;
            var attention = actor.State.ObjectAttention;
            if (attention.Samples >= 3 && _sim.TickCount - attention.LastTick <= 12 &&
                attention.Focus == eyes.FixatedTrack) return null;
            // Transform a measured point on the hand through the current body pose.
            Vector3 local = head.InverseTransformPoint(cue.Palm.transform.TransformPoint(cue.LocalPoint));
            if (local.z <= 0f) return null;
            float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(local.y, Mathf.Sqrt(local.x * local.x + local.z * local.z)) * Mathf.Rad2Deg;
            return (Mathf.Clamp(yaw, -32f, 32f), Mathf.Clamp(pitch, -23f, 23f));
        }

        static bool TryEyeRig(Actor actor, out Transform head, out Transform left, out Transform right)
        {
            head = actor.Body.RigPivot("head");
            left = actor.Body.RigPivot("leftEye");
            right = actor.Body.RigPivot("rightEye");
            return head != null && left != null && right != null;
        }

        static void ApplyEyes(OcularState state, Transform left, Transform right)
        {
            left.localRotation = Quaternion.Euler(state?.LeftPitch ?? 0f, state?.LeftYaw ?? 0f, 0f);
            right.localRotation = Quaternion.Euler(state?.RightPitch ?? 0f, state?.RightYaw ?? 0f, 0f);
        }

        static void AimEye(Camera camera, Transform eye, Transform head)
        {
            camera.transform.SetPositionAndRotation(eye.position + eye.forward * (.024f * head.lossyScale.x), eye.rotation);
        }

        bool CaptureBinocular(Actor actor, bool remember, bool recordWaking = true, bool reuseExistingNaturalRender = false)
        {
            int seat = remember && _traceInquiry && _sim?.Home != null ? _sim.Home.FindPerson(actor.Spec.Id) : -1;
            if (_rightEye == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                !TryEyeRig(actor, out Transform head, out Transform left, out Transform right))
            {
                TraceInquiry(seat, InquiryGate.MissingRetina);
                return false;
            }
            EnsureNaturalVisualTargets();
            OcularState state = actor.State?.Ocular;
            ApplyEyes(state, left, right);
            AimEye(_eye, left, head);
            AimEye(_rightEye, right, head);
            const int width = BinocularVision.Width, height = BinocularVision.Height;
            _dreamKeyframe ??= new Texture2D(width, height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            float tangent = EyeProjectionTangent;
            bool leftOpen = state?.LeftOpen ?? true;
            bool rightOpen = state?.RightOpen ?? true;

            if (!reuseExistingNaturalRender)
            {
                var hidden = HideSelfHeadRenderers(actor);
                var debug = HideDebugMarkersForSquireVision();
                var camSw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    RenderEyeCameraOrClear(_eye, _leftNaturalRt, leftOpen);
                    RenderEyeCameraOrClear(_rightEye, _rightNaturalRt, rightOpen);
                    BlitSideBySideStereo(_leftNaturalRt, _rightNaturalRt, _binocularCompareRt);
                }
                finally
                {
                    camSw.Stop();
                    _lastEyeCameraRenderMs = camSw.Elapsed.TotalMilliseconds;
                    RestoreDebugMarkers(debug);
                    RestoreRenderers(hidden, actor);
                }
            }

            try
            {
                ReadRetinaFromNaturalRt(_eye, _leftNaturalRt, _leftRetina, _leftDirect, head.rotation, tangent, _stereoBlitRt, leftOpen);
                ReadRetinaFromNaturalRt(_rightEye, _rightNaturalRt, _rightRetina, _rightDirect, head.rotation, tangent, _stereoBlitRt, rightOpen);
                if (remember && actor.CapturedEyeTick != _sim.TickCount)
                {
                    actor.CapturedEyeTick = _sim.TickCount;
                    actor.CapturedLeftOpen = leftOpen;
                    actor.CapturedRightOpen = rightOpen;
                    actor.CapturedEyeOrigin = (leftOpen ? _eye : _rightEye).transform.position;
                    actor.CapturedHeadForward = head.forward;
                    actor.CapturedGaze = leftOpen && rightOpen ? (_eye.transform.forward + _rightEye.transform.forward).normalized
                        : (leftOpen ? _eye : _rightEye).transform.forward;
                    actor.CapturedLeftEye ??= new byte[_leftDirect.Length];
                    actor.CapturedRightEye ??= new byte[_rightDirect.Length];
                    System.Array.Copy(_leftDirect, actor.CapturedLeftEye, _leftDirect.Length);
                    System.Array.Copy(_rightDirect, actor.CapturedRightEye, _rightDirect.Length);
                    if (leftOpen || rightOpen)
                        FeedNaturalPerceptionToCognition(actor, leftOpen ? _leftNaturalRt : _rightNaturalRt, state);
                }
            }
            finally
            {
                RenderTexture.active = previous;
            }
            float baseline = Vector3.Distance(left.position, right.position);
            _stereo.Observe(_leftRetina, _rightRetina, baseline, height / (2f * tangent), state?.CanFuse ?? true,
                preferRight: state != null && state.EyePreference > 0f);
            if (remember && state != null && (state.LeftOpen || state.RightOpen))
            {
                _stereo.ApplyOptics(_stereo.Fused, _processed, state, tangent);
                Vector3 forward = head.forward;
                float? heading = forward.x * forward.x + forward.z * forward.z >= .04f
                    ? head.eulerAngles.y : (float?)null;
                var memory = actor.State;
                if (recordWaking)
                {
                    if (actor.State.Culture != null) ObserveShelfImage(actor);
                    DreamRecombinator.ObserveCamera(_processed, width, height, _sim.TickCount, _sim.DayIndex,
                        memory.Observations, heading, respectRetinalMask: true);
                    SampleWakingViewExperiment(actor, head, left, right, state);
                    DreamRecombinator.CompareWakingCameraViews(memory.Observations, memory.Library, _sim.DayIndex);
                    NeuralDreamIntake.CheckAgainstWaking(memory.Observations, memory.Library, _sim.DayIndex);
                }
                memory.CameraModel ??= new CameraWorldModel();
                if (memory.CameraModel.LastObservedTick == _sim.TickCount) return true;
                System.Numerics.Quaternion? retinalRotation = actor.ReachViewTick == memory.CameraModel.LastObservedTick &&
                    actor.ReachViewTick >= 0 ? ToNumerics(Quaternion.Inverse(head.rotation) * actor.ReachViewRotation) : null;
                memory.CameraModel.Observe(_processed, width, height, _sim.TickCount, _stereo, retinalRotation, tangent);
                if (seat >= 2)
                {
                    TraceInquiry(seat, InquiryGate.Observation, details: System.FormattableString.Invariant(
                        $"reference={(_stereo.RightReference ? "right" : "left")}; eyesOpen={state.LeftOpen}/{state.RightOpen}; fusion={_stereo.FusionConfidence:F3}; eyeY={actor.CapturedEyeOrigin.y:F3}; gazeUp={actor.CapturedHeadForward.y:F3}; posture={_sim.GetInfantStateBySeat(seat)?.PostureMode}"));
                    if (memory.CameraModel.Tracks.Count == 0) TraceInquiry(seat, InquiryGate.NoTracks);
                    foreach (var track in memory.CameraModel.Tracks)
                    {
                        if (track.Tick != _sim.TickCount) continue;
                        TraceInquiry(seat, InquiryGate.Track, track.Id);
                        if (track.PredictionSourceTick.HasValue) TraceInquiry(seat, InquiryGate.RetainedTrack, track.Id);
                        if (track.Reappearances > 0) TraceInquiry(seat, InquiryGate.ReappearedTrack, track.Id);
                    }
                }
                actor.ReachViewTick = _sim.TickCount;
                actor.ReachViewPosition = head.position;
                actor.ReachViewRotation = head.rotation;
                actor.ReachViewOrigin = (_stereo.RightReference ? _rightEye : _eye).transform.position;
                actor.ReachRetina ??= new byte[_processed.Length];
                System.Array.Copy(_processed, actor.ReachRetina, _processed.Length);
                int reinspection = (memory.LibraryMasks & LibraryAblationMask.MaskLibraryThree) == 0
                    ? memory.ObjectAttention.ReinspectionTarget(_sim.TickCount) : -1;
                state.Observe(_stereo, memory.CameraModel.Tracks, _processed, _sim.TickCount, actor.Spec.BirthSeed,
                    allowProbe: memory.WakingViewTrial?.Active != true, reinspectionTarget: reinspection);
                ObserveWorkshopFixation(actor);
            }
            else if (remember) TraceInquiry(seat, InquiryGate.ClosedEyes);
            return true;
        }

        void SampleWakingViewExperiment(Actor actor, Transform head, Transform left, Transform right, OcularState eyes)
        {
            if (eyes.Mode != OcularMode.Adaptive || !eyes.LeftOpen || !eyes.RightOpen ||
                _sim.Find(actor.Spec.Id).Body.Energy < .33f) return;
            var memory = actor.State;
            var trial = memory.WakingViewTrial;
            if (trial?.Active != true && !WakingViewExperiment.CanSelect(memory.Library, _sim.DayIndex)) return;
            float yaw = (Mathf.DeltaAngle(0f, left.localEulerAngles.y) + Mathf.DeltaAngle(0f, right.localEulerAngles.y)) * .5f;
            float pitch = (Mathf.DeltaAngle(0f, left.localEulerAngles.x) + Mathf.DeltaAngle(0f, right.localEulerAngles.x)) * .5f;
            var p = ToNumerics(head.position);
            var q = ToNumerics(head.rotation);
            if (trial?.Active == true) trial.Observe(memory.Library, _sim.TickCount, yaw, p, q, _leftDirect);
            else
            {
                trial ??= new WakingViewExperiment();
                if (trial.TrySelect(memory.Library, _sim.DayIndex, _sim.TickCount, yaw, pitch, p, q, _leftDirect))
                    memory.WakingViewTrial = trial;
            }
        }

        void ReadRetinaFromNaturalRt(Camera camera, RenderTexture naturalRt, byte[] retinal, byte[] direct, Quaternion head, float tangent,
            RenderTexture smallTarget, bool open)
        {
            System.Array.Clear(retinal, 0, retinal.Length);
            System.Array.Clear(direct, 0, direct.Length);
            if (!open || naturalRt == null || smallTarget == null) return;
            const int width = BinocularVision.Width, height = BinocularVision.Height;
            Graphics.Blit(naturalRt, smallTarget);
            RenderTexture.active = smallTarget;
            _dreamKeyframe.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            var pixels = _dreamKeyframe.GetRawTextureData<byte>();
            pixels.CopyTo(direct);
            for (int i = 3; i < direct.Length; i += 4) direct[i] = 255;
            Quaternion retinalFrame = Quaternion.Inverse(camera.transform.rotation) * head;
            float horizontal = tangent * width / height;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Vector3 ray = retinalFrame * new Vector3((2f * (x + .5f) / width - 1f) * horizontal,
                    (2f * (y + .5f) / height - 1f) * tangent, 1f);
                if (ray.z <= 0f) continue;
                float u = .5f + .5f * ray.x / (ray.z * horizontal);
                float v = .5f + .5f * ray.y / (ray.z * tangent);
                if (u < 0f || u >= 1f || v < 0f || v >= 1f) continue;
                int source = ((int)(v * height) * width + (int)(u * width)) * 4;
                int dest = (y * width + x) * 4;
                for (int c = 0; c < 3; c++) retinal[dest + c] = pixels[source + c];
                retinal[dest + 3] = 255;
            }
        }

        void FeedNaturalPerceptionToCognition(Actor actor, RenderTexture naturalRt, OcularState ocular)
        {
            if (actor?.State == null || naturalRt == null || _cognitiveThumbRt == null || _cognitiveThumbTex == null)
                return;
            int w = VisualKeyframeMemory.StoredThumbWidth;
            int h = VisualKeyframeMemory.StoredThumbHeight;
            Graphics.Blit(naturalRt, _cognitiveThumbRt);
            var prev = RenderTexture.active;
            RenderTexture.active = _cognitiveThumbRt;
            _cognitiveThumbTex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            _cognitiveThumbTex.Apply(false, false);
            RenderTexture.active = prev;

            byte[] rawBottomUp = _cognitiveThumbTex.GetRawTextureData<byte>().ToArray();
            byte[] rgba = new byte[rawBottomUp.Length];
            int rowBytes = w * 4;
            for (int y = 0; y < h; y++)
            {
                System.Buffer.BlockCopy(rawBottomUp, (h - 1 - y) * rowBytes, rgba, y * rowBytes, rowBytes);
            }
            float[] visualPatch = NaturalVisionExtractor.ExtractNaturalVisualPatch(rgba, w, h);
            NaturalVisionExtractor.ExtractSalientColorAndContrast(rgba, w, h, out byte mr, out byte mg, out byte mb, out float contrast);

            float attention = Mathf.Clamp01(0.45f + contrast * 0.55f);
            float stateValence = actor.State.Emotions?.Valence ?? 0f;
            float stateArousal = actor.State.Emotions?.Arousal ?? 0f;
            float emotion = Mathf.Clamp01(Mathf.Abs(stateValence) * 0.65f + stateArousal * 0.35f);
            float episodic = Mathf.Clamp01(_sim.IsNight ? 0.3f : 0.6f);
            string linkedId = $"visual:obs:{_sim.DayIndex}:{_sim.TickCount}";

            // Feed genuine natural RGB sensory features (strictly zero diagnostic Object-ID leakage).
            var canvas = actor.State.EnsureMentalCanvas();
            var sensory = new SensoryCanvasPayload();
            System.Array.Copy(visualPatch, sensory.VisualPatch, Mathf.Min(visualPatch.Length, sensory.VisualPatch.Length));
            sensory.SemanticSignature[0] = attention;
            sensory.SemanticSignature[1] = contrast;
            canvas.ObserveMultimodalReality(
                entityId: $"retina:gaze:{_sim.DayIndex}:{_sim.TickCount % 4}",
                label: $"Natural view rgb({mr},{mg},{mb})",
                category: "natural-vision",
                x: actor.Pos.x,
                y: actor.Pos.y,
                z: actor.Pos.z,
                salience: attention,
                uncertainty: Mathf.Clamp01(1f - _stereo.FusionConfidence * 0.5f),
                valence: stateValence,
                simMs: _sim.CoordinateMilliseconds,
                sensory: sensory,
                originalRecordId: linkedId);

            VisualKeyframeMemory vkf = actor.State.EnsureVisualKeyframes();
            VisualKeyframeRecord retained;
            bool retainedFrame = attention >= 0.75f
                ? vkf.TryRetainSalientKeyframe(rgba, w, h, _sim.CoordinateMilliseconds, _sim.DayIndex,
                    VisualGovernor.EffectiveProfile, attention, emotion, episodic, linkedId, out retained)
                : vkf.TryRetainKeyframe(rgba, w, h, _sim.CoordinateMilliseconds, _sim.DayIndex,
                    VisualGovernor.EffectiveProfile, attention, emotion, episodic, linkedId, out retained);
            if (retainedFrame)
            {
                actor.State.Library?.AppendExperience(
                    linkedId,
                    $"Retained visual keyframe {retained.KeyframeId} ({retained.ProfileUsed} -> {retained.StoredWidth}x{retained.StoredHeight}, novelty={retained.NoveltyScore:0.00})",
                    $"rgb=({mr},{mg},{mb}) contrast={contrast:0.00} retention={retained.RetentionScore:0.00}",
                    retained.RetentionScore,
                    _sim.TickCount,
                    "eye-camera-natural");
                UpdateRecalledKeyframeTexture(retained);
            }
        }

        void UpdateRecalledKeyframeTexture(VisualKeyframeRecord rec)
        {
            if (rec == null || string.IsNullOrEmpty(rec.PngBase64)) return;
            try
            {
                byte[] pngBytes = Convert.FromBase64String(rec.PngBase64);
                _recalledKeyframeTex ??= new Texture2D(
                    VisualKeyframeMemory.StoredThumbWidth,
                    VisualKeyframeMemory.StoredThumbHeight,
                    TextureFormat.RGBA32,
                    false);
                _recalledKeyframeTex.filterMode = FilterMode.Bilinear;
                _recalledKeyframeTex.wrapMode = TextureWrapMode.Clamp;
                _recalledKeyframeTex.LoadImage(pngBytes, false);
            }
            catch
            {
                // Ignore malformed cached bytes cleanly.
            }
        }

        Texture2D BuildImaginedCanvasTexture(Actor actor)
        {
            const int w = 64, h = 48;
            _imaginedPreviewTex ??= new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[w * h];
            var canvas = actor?.State?.MentalCanvas;
            float[] patch = null;
            if (canvas != null && canvas.Entities.Count > 0)
            {
                for (int i = canvas.Entities.Count - 1; i >= 0; i--)
                {
                    if (canvas.Entities[i]?.Sensory?.VisualPatch != null &&
                        canvas.Entities[i].Sensory.VisualPatch.Length >= 16)
                    {
                        patch = canvas.Entities[i].Sensory.VisualPatch;
                        break;
                    }
                }
            }
            for (int y = 0; y < h; y++)
            {
                int gy = Mathf.Clamp((y * 4) / h, 0, 3);
                for (int x = 0; x < w; x++)
                {
                    int gx = Mathf.Clamp((x * 4) / w, 0, 3);
                    float lum = patch != null ? Mathf.Clamp01(patch[gy * 4 + gx]) : 0.12f;
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(lum * 235f + 10f), 0, 255);
                    byte tintR = (byte)Mathf.Clamp(Mathf.RoundToInt(b * 0.92f), 0, 255);
                    byte tintB = (byte)Mathf.Clamp(Mathf.RoundToInt(b * 1.05f), 0, 255);
                    px[y * w + x] = new Color32(tintR, b, tintB, 255);
                }
            }
            _imaginedPreviewTex.SetPixels32(px);
            _imaginedPreviewTex.Apply(false, false);
            return _imaginedPreviewTex;
        }

        public Texture GetObservatoryChannelTexture(ObservatoryChannel channel)
        {
            Actor actor = _babies.Count > 0 ? _babies[_focus] : null;
            switch (channel)
            {
                case ObservatoryChannel.LeftEye:
                    return _leftNaturalRt;
                case ObservatoryChannel.RightEye:
                    return _rightNaturalRt;
                case ObservatoryChannel.BinocularStereo:
                    return _binocularCompareRt;
                case ObservatoryChannel.ObjectId:
                    return _segRt;
                case ObservatoryChannel.DepthMap:
                    if (actor != null)
                    {
                        LearnerVisionView prev = _visionView;
                        _visionView = LearnerVisionView.Depth;
                        OcularPreview(actor);
                        _visionView = prev;
                    }
                    return _ocularPreview;
                case ObservatoryChannel.RecalledKeyframe:
                    if (_recalledKeyframeTex == null && actor?.State?.VisualKeyframes?.LatestKeyframe != null)
                        UpdateRecalledKeyframeTexture(actor.State.VisualKeyframes.LatestKeyframe);
                    return _recalledKeyframeTex;
                case ObservatoryChannel.ImaginedCanvas:
                    return BuildImaginedCanvasTexture(actor);
                case ObservatoryChannel.InternalDream:
                    if (actor != null)
                    {
                        LearnerVisionView prev = _visionView;
                        _visionView = LearnerVisionView.Dream;
                        OcularPreview(actor);
                        _visionView = prev;
                    }
                    return _ocularDream;
                case ObservatoryChannel.ExternalLtxDream:
                    return null;
                default:
                    return _leftNaturalRt;
            }
        }

        Texture OcularPreview(Actor actor)
        {
            const int width = BinocularVision.Width, height = BinocularVision.Height;
            var state = actor.State?.Ocular ?? new OcularState();
            if (_visionView == LearnerVisionView.Dream)
            {
                var library = actor.State?.Library;
                var dream = library?.GetOrNull($"dream:camera:day{_sim.DayIndex + 1}") ??
                    library?.GetOrNull($"dream:camera:day{_sim.DayIndex}");
                byte[] pixels = DreamRecombinator.RenderCameraDream(dream);
                if (pixels == null) return null;
                _ocularDream ??= new Texture2D(DreamRecombinator.DreamWidth, DreamRecombinator.DreamHeight, TextureFormat.RGBA32, false);
                _ocularDream.LoadRawTextureData(pixels);
                _ocularDream.Apply(false);
                return _ocularDream;
            }
            switch (_visionView)
            {
                case LearnerVisionView.LeftEye: _stereo.ApplyOptics(_leftRetina, _previewPixels, state, EyeProjectionTangent, -1); break;
                case LearnerVisionView.RightEye: _stereo.ApplyOptics(_rightRetina, _previewPixels, state, EyeProjectionTangent, 1); break;
                case LearnerVisionView.Depth:
                    for (int i = 0; i < _stereo.Depth.Length; i++)
                    {
                        _previewPixels[i * 4] = 0;
                        _previewPixels[i * 4 + 1] = (byte)(_stereo.Depth[i] > 0f ? 255f / (1f + _stereo.Depth[i]) : 0f);
                        _previewPixels[i * 4 + 2] = _stereo.Confidence[i];
                        _previewPixels[i * 4 + 3] = 255;
                    }
                    break;
                case LearnerVisionView.Reconstruction:
                    System.Array.Clear(_previewPixels, 0, _previewPixels.Length);
                    if (actor.State?.CameraModel != null)
                        foreach (var track in actor.State.CameraModel.Tracks)
                        {
                            int minX = Mathf.Clamp((int)((track.X - track.Width * .5f) * width), 0, width - 1);
                            int maxX = Mathf.Clamp((int)((track.X + track.Width * .5f) * width), 0, width - 1);
                            int minY = Mathf.Clamp((int)((track.Y - track.Height * .5f) * height), 0, height - 1);
                            int maxY = Mathf.Clamp((int)((track.Y + track.Height * .5f) * height), 0, height - 1);
                            for (int y = minY; y <= maxY; y++)
                            for (int x = minX; x <= maxX; x++)
                            {
                                int i = (y * width + x) * 4;
                                _previewPixels[i] = (byte)(track.Rgb >> 16);
                                _previewPixels[i + 1] = (byte)(track.Rgb >> 8);
                                _previewPixels[i + 2] = (byte)track.Rgb;
                                _previewPixels[i + 3] = (byte)(255f * track.Confidence);
                            }
                        }
                    break;
                case LearnerVisionView.Fused when _stereo.HasUnfusedViews:
                    for (int i = 0; i < _previewPixels.Length; i += 4)
                    {
                        for (int c = 0; c < 3; c++)
                            _previewPixels[i + c] = (byte)((_leftDirect[i + c] + _rightDirect[i + c]) / 2);
                        _previewPixels[i + 3] = 255;
                    }
                    break;
                default:
                    _stereo.ApplyOptics(_stereo.Fused, _previewPixels, state, EyeProjectionTangent);
                    if (_visionView == LearnerVisionView.Fixation)
                    {
                        int x = Mathf.Clamp((int)(state.AttentionX * width), 0, width - 1);
                        int y = Mathf.Clamp((int)(state.AttentionY * height), 0, height - 1);
                        for (int dy = Mathf.Max(0, y - 2); dy <= Mathf.Min(height - 1, y + 2); dy++)
                        for (int dx = Mathf.Max(0, x - 2); dx <= Mathf.Min(width - 1, x + 2); dx++)
                        {
                            int i = (dy * width + dx) * 4;
                            _previewPixels[i] = _previewPixels[i + 1] = _previewPixels[i + 3] = 255;
                            _previewPixels[i + 2] = 0;
                        }
                    }
                    break;
            }
            _ocularPreview ??= new Texture2D(width, height, TextureFormat.RGBA32, false);
            _ocularPreview.LoadRawTextureData(_previewPixels);
            _ocularPreview.Apply(false);
            return _ocularPreview;
        }
    }
}
