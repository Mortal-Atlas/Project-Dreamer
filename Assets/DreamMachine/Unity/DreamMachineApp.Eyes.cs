using DreamMachine.Vision;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public enum LearnerVisionView { LeftEye, RightEye, Fused, Depth, Fixation, Reconstruction, Dream }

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
        public Camera RightEyeCamera => _rightEye;
        public LearnerVisionView VisionView => _visionView;
        public Texture2D LearnerVisionImage => _visionView == LearnerVisionView.Dream ? _ocularDream : _ocularPreview;
        public bool TryReadPreviewDepth(float x, float y, out float meters, out float confidence) =>
            _stereo.TryDepthAt(x, y, out meters, out confidence);
        float EyeProjectionTangent => Mathf.Tan(_eye.fieldOfView * .5f * Mathf.Deg2Rad);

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
                state.Step(_sim.TickCount, actor.Spec.BirthSeed, _sim.IsNight, yaw, pitch,
                    _eye.fieldOfView * .5f, (float)BinocularVision.Width / BinocularVision.Height,
                    Vector3.Distance(left.position, right.position), trial?.Command);
                ApplyEyes(state, left, right);
                if (!_sim.IsNight)
                {
                    left.localScale = new Vector3(1f, state.LeftOpen ? 1f : .08f, 1f);
                    right.localScale = new Vector3(1f, state.RightOpen ? 1f : .08f, 1f);
                }
            }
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

        bool CaptureBinocular(Actor actor, bool remember, bool recordWaking = true)
        {
            int seat = remember && _traceInquiry && _sim?.Home != null ? _sim.Home.FindPerson(actor.Spec.Id) : -1;
            if (_rightEye == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                !TryEyeRig(actor, out Transform head, out Transform left, out Transform right))
            {
                TraceInquiry(seat, InquiryGate.MissingRetina);
                return false;
            }
            OcularState state = actor.State?.Ocular;
            ApplyEyes(state, left, right);
            AimEye(_eye, left, head);
            AimEye(_rightEye, right, head);
            const int width = BinocularVision.Width, height = BinocularVision.Height;
            _dreamKeyframe ??= new Texture2D(width, height, TextureFormat.RGBA32, false);
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            var hidden = HideSelfHeadRenderers(actor);
            var debug = HideDebugMarkersForSquireVision();
            float tangent = EyeProjectionTangent;
            try
            {
                ReadRetina(_eye, _leftRetina, _leftDirect, head.rotation, tangent, target, state?.LeftOpen ?? true);
                ReadRetina(_rightEye, _rightRetina, _rightDirect, head.rotation, tangent, target, state?.RightOpen ?? true);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                RestoreDebugMarkers(debug);
                RestoreRenderers(hidden, actor);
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
                memory.CameraModel.Observe(_processed, width, height, _sim.TickCount, _stereo);
                if (seat >= 2)
                {
                    TraceInquiry(seat, InquiryGate.Observation, details: System.FormattableString.Invariant(
                        $"reference={(_stereo.RightReference ? "right" : "left")}; eyesOpen={state.LeftOpen}/{state.RightOpen}; fusion={_stereo.FusionConfidence:F3}"));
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
                state.Observe(_stereo, memory.CameraModel.Tracks, _processed, _sim.TickCount, actor.Spec.BirthSeed,
                    allowProbe: memory.WakingViewTrial?.Active != true);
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

        void ReadRetina(Camera camera, byte[] retinal, byte[] direct, Quaternion head, float tangent,
            RenderTexture target, bool open)
        {
            System.Array.Clear(retinal, 0, retinal.Length);
            System.Array.Clear(direct, 0, direct.Length);
            if (!open) return;
            const int width = BinocularVision.Width, height = BinocularVision.Height;
            var previous = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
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
            finally
            {
                camera.targetTexture = previous;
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
