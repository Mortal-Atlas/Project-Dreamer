using System;
using System.Collections.Generic;
using DreamMachine.Util;

namespace DreamMachine.Vision
{
    public enum OcularMode { Adaptive, Fixed, Side, Crossed, LeftOnly, RightOnly, NearFocus, FarFocus, Manual }

    public sealed class OcularState
    {
        public OcularMode Mode { get; set; }
        public float LeftYaw { get; private set; }
        public float RightYaw { get; private set; }
        public float LeftPitch { get; private set; }
        public float RightPitch { get; private set; }
        public float AttentionX { get; private set; } = .5f;
        public float AttentionY { get; private set; } = .5f;
        public float FixationConfidence { get; private set; }
        public int FixatedTrack { get; private set; } = -1;
        public int FixationStartTick { get; private set; } = -1;
        public int LastSelectionTick { get; private set; } = -1;
        public float FocusDiopters { get; private set; } = 1f;
        public float Pupil { get; private set; } = .5f;
        public float FusionConfidence { get; private set; }
        public bool Blinking { get; private set; }
        public bool LeftOpen => !Blinking && Mode != OcularMode.RightOnly && !(Mode == OcularMode.Adaptive && _probeEye > 0);
        public bool RightOpen => !Blinking && Mode != OcularMode.LeftOnly && !(Mode == OcularMode.Adaptive && _probeEye < 0);
        public bool CanFuse => MathF.Abs(LeftYaw - RightYaw) < 22f && MathF.Abs(LeftPitch - RightPitch) < 9f;
        public float EyePreference { get; private set; }
        public float? LastMonocularDetailChange { get; private set; }
        public int LastMonocularComparisonTick { get; private set; } = -1;
        public int MonocularProbeEye => Mode == OcularMode.Adaptive ? _probeEye : 0;
        float _desiredFocus = 1f;
        float _luminance = .5f;
        float _gain = .35f;
        float _manualLeftYaw, _manualLeftPitch, _manualRightYaw, _manualRightPitch;
        int _probeEye, _probeStart = -200, _probeTrack;
        float _probeX, _probeY, _probeDetail;

        public bool SetEyeTargets(float leftYaw, float leftPitch, float rightYaw, float rightPitch)
        {
            if (!float.IsFinite(leftYaw) || !float.IsFinite(leftPitch) ||
                !float.IsFinite(rightYaw) || !float.IsFinite(rightPitch)) return false;
            _manualLeftYaw = Math.Clamp(leftYaw, -32f, 32f);
            _manualRightYaw = Math.Clamp(rightYaw, -32f, 32f);
            _manualLeftPitch = Math.Clamp(leftPitch, -23f, 23f);
            _manualRightPitch = Math.Clamp(rightPitch, -23f, 23f);
            Mode = OcularMode.Manual;
            return true;
        }

        public void Step(int tick, int seed, bool sleeping, float yawMotion, float pitchMotion, float halfFov,
            float aspect, float baseline, (float Yaw, float Pitch)? voluntaryView = null,
            (float Yaw, float Pitch)? tactileView = null)
        {
            int blinkPhase = (tick + (seed & 63)) % 93;
            Blinking = sleeping || (blinkPhase < 2 && Mode != OcularMode.Fixed);
            if (Mode != OcularMode.Adaptive || sleeping || tick - _probeStart > 70) _probeEye = 0;
            if (sleeping) return;
            float yaw = 0f, pitch = 0f, vergence = 0f, skew = 0f;
            float focus = _desiredFocus;
            switch (Mode)
            {
                case OcularMode.Adaptive:
                    float tangent = MathF.Tan(halfFov * MathF.PI / 180f);
                    yaw = MathF.Atan((AttentionX * 2f - 1f) * tangent * aspect) * 180f / MathF.PI;
                    pitch = -MathF.Atan((AttentionY * 2f - 1f) * tangent) * 180f / MathF.PI;
                    vergence = MathF.Atan(baseline * .5f * focus) * 180f / MathF.PI;
                    yaw -= Math.Clamp(yawMotion * .7f, -12f, 12f);
                    pitch -= Math.Clamp(pitchMotion * .7f, -8f, 8f);
                    if (tactileView.HasValue)
                    {
                        yaw += .65f * (tactileView.Value.Yaw - yaw);
                        pitch += .65f * (tactileView.Value.Pitch - pitch);
                    }
                    if (voluntaryView.HasValue) { yaw = voluntaryView.Value.Yaw; pitch = voluntaryView.Value.Pitch; }
                    break;
                case OcularMode.Manual:
                    yaw = (_manualLeftYaw + _manualRightYaw) * .5f;
                    pitch = (_manualLeftPitch + _manualRightPitch) * .5f;
                    vergence = (_manualLeftYaw - _manualRightYaw) * .5f;
                    skew = (_manualLeftPitch - _manualRightPitch) * .5f;
                    break;
                case OcularMode.Fixed: focus = 1f; break;
                case OcularMode.Side: yaw = 23f; pitch = -8f; skew = 3f; break;
                case OcularMode.Crossed: vergence = 24f; skew = 6f; break;
                case OcularMode.NearFocus: focus = 4f; break;
                case OcularMode.FarFocus: focus = .2f; break;
            }
            float rate = Mode == OcularMode.Adaptive ? 2f + 7f * _gain : 12f;
            LeftYaw = Move(LeftYaw, yaw + vergence, rate, 32f);
            RightYaw = Move(RightYaw, yaw - vergence, rate, 32f);
            LeftPitch = Move(LeftPitch, pitch + skew, rate, 23f);
            RightPitch = Move(RightPitch, pitch - skew, rate, 23f);
            FocusDiopters = Move(FocusDiopters, focus, .13f, 5f);
            Pupil = Move(Pupil, Math.Clamp(1f - _luminance, .15f, .9f), .08f, 1f);
        }

        public void Observe(BinocularVision frame, IReadOnlyList<CameraWorldModel.ImageTrack> tracks,
            byte[] processed = null, int tick = 0, int seed = 0, bool allowProbe = true, int reinspectionTarget = -1)
        {
            FusionConfidence = frame.FusionConfidence;
            if (!LeftOpen && !RightOpen) return;
            float sum = 0f;
            int samples = 0;
            for (int i = 0; i < frame.Fused.Length; i += 16)
            {
                if (frame.Fused[i + 3] == 0) continue;
                sum += (frame.Fused[i] + frame.Fused[i + 1] + frame.Fused[i + 2]) / 765f;
                samples++;
            }
            if (samples > 0) _luminance = sum / samples;
            if (Mode != OcularMode.Adaptive) return;

            CameraWorldModel.ImageTrack target = null;
            float best = 0f;
            foreach (var track in tracks)
            {
                if (track.MissedViews != 0) continue;
                float score = track.Confidence - .45f *
                    (MathF.Abs(track.X - AttentionX) + MathF.Abs(track.Y - AttentionY));
                if (track.Id == reinspectionTarget && track.Confidence >= .55f) score += .16f;
                if (score <= best) continue;
                best = score;
                target = track;
            }
            int trackId = target?.Id ?? -1;
            if (trackId < 0 || trackId != FixatedTrack || LastSelectionTick < 0 || tick - LastSelectionTick > 12)
                FixationStartTick = trackId < 0 ? -1 : tick;
            FixatedTrack = trackId;
            LastSelectionTick = tick;
            if (target == null) FixationConfidence *= .8f;
            else
            {
                AttentionX = Math.Clamp(target.X + target.DxPerTick * 8f, .15f, .85f);
                AttentionY = Math.Clamp(target.Y + target.DyPerTick * 8f, .15f, .85f);
                FixationConfidence = target.Confidence;
            }
            if (allowProbe && processed != null) CompareEyeViews(frame, target, processed, tick, seed);
            if (!frame.TryDepthAt(AttentionX, AttentionY, out float depth, out float confidence) ||
                confidence < .12f) return;
            float measured = Math.Clamp(1f / depth, .15f, 5f);
            float residual = MathF.Abs(measured - FocusDiopters);
            _desiredFocus = .65f * _desiredFocus + .35f * measured;
            _gain = Math.Clamp(_gain + (residual < .25f ? .02f : -.015f), .2f, .85f);
        }

        void CompareEyeViews(BinocularVision frame, CameraWorldModel.ImageTrack target, byte[] processed, int tick, int seed)
        {
            if (_probeEye != 0)
            {
                if (target != null && target.Id == _probeTrack &&
                    MathF.Abs(target.X - _probeX) + MathF.Abs(target.Y - _probeY) < .08f &&
                    BinocularVision.TryMeasureDetail(processed, target.X, target.Y, out float detail))
                {
                    float change = detail - _probeDetail;
                    LastMonocularDetailChange = change;
                    LastMonocularComparisonTick = tick;
                    EyePreference = Math.Clamp(EyePreference + _probeEye * Math.Clamp(change, -.2f, .2f), -1f, 1f);
                }
                _probeEye = 0;
                return;
            }
            if (target == null || target.Confidence < .5f || !LeftOpen || !RightOpen ||
                tick < 160 || tick - _probeStart < 240 || frame.FusionConfidence >= .28f ||
                !BinocularVision.TryMeasureDetail(processed, target.X, target.Y, out float baseline) || baseline < .02f) return;
            _probeEye = ((seed ^ (tick / 240)) & 1) == 0 ? -1 : 1;
            _probeStart = tick;
            _probeTrack = target.Id;
            _probeX = target.X;
            _probeY = target.Y;
            _probeDetail = baseline;
        }

        static float Move(float value, float target, float step, float limit) =>
            Math.Clamp(value + Math.Clamp(Math.Clamp(target, -limit, limit) - value, -step, step), -limit, limit);

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["mode"] = (int)Mode, ["ly"] = LeftYaw, ["ry"] = RightYaw, ["lp"] = LeftPitch, ["rp"] = RightPitch,
            ["x"] = AttentionX, ["y"] = AttentionY, ["focus"] = FocusDiopters, ["pupil"] = Pupil,
            ["fix"] = FixationConfidence, ["fusion"] = FusionConfidence, ["blink"] = Blinking,
            ["wanted"] = _desiredFocus, ["light"] = _luminance, ["gain"] = _gain,
            ["mly"] = _manualLeftYaw, ["mlp"] = _manualLeftPitch, ["mry"] = _manualRightYaw, ["mrp"] = _manualRightPitch,
            ["probeEye"] = _probeEye, ["probeStart"] = _probeStart, ["probeTrack"] = _probeTrack,
            ["probeX"] = _probeX, ["probeY"] = _probeY, ["probeDetail"] = _probeDetail,
            ["lastCompare"] = LastMonocularComparisonTick, ["detailChange"] = LastMonocularDetailChange,
            ["eyePreference"] = EyePreference
        };

        internal static OcularState FromData(Dictionary<string, object> data) => new OcularState
        {
            Mode = (OcularMode)MiniJson.AsInt(data["mode"]), LeftYaw = MiniJson.AsFloat(data["ly"]),
            RightYaw = MiniJson.AsFloat(data["ry"]), LeftPitch = MiniJson.AsFloat(data["lp"]),
            RightPitch = MiniJson.AsFloat(data["rp"]), AttentionX = MiniJson.AsFloat(data["x"]),
            AttentionY = MiniJson.AsFloat(data["y"]), FocusDiopters = MiniJson.AsFloat(data["focus"]),
            Pupil = MiniJson.AsFloat(data["pupil"]), FixationConfidence = MiniJson.AsFloat(data["fix"]),
            FusionConfidence = MiniJson.AsFloat(data["fusion"]), Blinking = MiniJson.AsBool(data["blink"]),
            _desiredFocus = MiniJson.AsFloat(data["wanted"]), _luminance = MiniJson.AsFloat(data["light"]),
            _gain = MiniJson.AsFloat(data["gain"]), _manualLeftYaw = ReadOptionalNumber(data, "mly"),
            _manualLeftPitch = ReadOptionalNumber(data, "mlp"), _manualRightYaw = ReadOptionalNumber(data, "mry"),
            _manualRightPitch = ReadOptionalNumber(data, "mrp"),
            _probeEye = (int)ReadOptionalNumber(data, "probeEye"),
            _probeStart = data.TryGetValue("probeStart", out var start) ? MiniJson.AsInt(start) : -200,
            _probeTrack = (int)ReadOptionalNumber(data, "probeTrack"), _probeX = ReadOptionalNumber(data, "probeX"),
            _probeY = ReadOptionalNumber(data, "probeY"), _probeDetail = ReadOptionalNumber(data, "probeDetail"),
            LastMonocularComparisonTick = data.TryGetValue("lastCompare", out var compare) ? MiniJson.AsInt(compare) : -1,
            LastMonocularDetailChange = data.TryGetValue("detailChange", out var detail) && detail != null
                ? (float?)MiniJson.AsFloat(detail) : null,
            EyePreference = ReadOptionalNumber(data, "eyePreference")
        };

        static float ReadOptionalNumber(Dictionary<string, object> data, string key) =>
            data.TryGetValue(key, out var value) ? MiniJson.AsFloat(value) : 0f;
    }
}
