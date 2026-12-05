using System;
using System.Collections.Generic;
using System.Numerics;
using DreamMachine.Libraries;
using DreamMachine.Util;

namespace DreamMachine.Vision
{
    /// <summary>A dream-sourced prediction tested by turning the eyes and then returning to the baseline view.</summary>
    public sealed class WakingViewExperiment
    {
        const int TimeoutTicks = 150;
        const string Source = "self-selected-waking-eye-experiment";
        int _day, _start, _turnedAt;
        int[] _baseline;
        Vector3 _headPosition;
        Quaternion _headRotation;
        float _yaw, _pitch, _target, _turnedDifference, _measuredTurn;
        public bool Active => _baseline != null;
        public static string ClaimId(int day) => $"hyp:dream:camera:day{day}";
        public static string ResultId(int day) => $"wake:active-view:day{day}";

        public static bool CanSelect(LibraryThree library, int day) => day > 0 &&
            library.GetOrNull(ClaimId(day))?.Source == "dream-hypothesis-unverified" &&
            library.GetOrNull(ResultId(day)) == null;

        public (float Yaw, float Pitch)? Command => Active ? (_turnedAt == 0 ? _target : _yaw, _pitch) : null;

        public bool TrySelect(LibraryThree library, int day, int tick, float yaw, float pitch,
            Vector3 position, Quaternion rotation, byte[] rgb)
        {
            if (Active || !CanSelect(library, day)) return false;
            int[] baseline = ReadCenter(rgb);
            if (baseline == null) return false;
            _day = day; _start = tick; _turnedAt = 0; _baseline = baseline;
            _yaw = yaw; _pitch = pitch;
            _target = Math.Clamp(yaw + (yaw >= 0f ? -20f : 20f), -22f, 22f);
            _headPosition = position; _headRotation = rotation;
            return true;
        }

        public void CheckAvailability(LibraryThree library, int day, int tick, bool available)
        {
            if (!Active) return;
            if (day != _day || tick - _start > TimeoutTicks || !available)
                Finish(library, tick, "Waking gaze experiment interrupted", "reason=interrupted; uncertainty=high", 0f);
        }

        public void Observe(LibraryThree library, int tick, float measuredYaw,
            Vector3 position, Quaternion rotation, byte[] rgb)
        {
            if (!Active || tick <= _start) return;
            if (Vector3.DistanceSquared(position, _headPosition) > .0049f ||
                MathF.Abs(Quaternion.Dot(rotation, _headRotation)) < .99755f)
            {
                Finish(library, tick, "Waking gaze experiment inconclusive", "reason=head-motion; uncertainty=high", 0f);
                return;
            }
            if (_turnedAt == 0)
            {
                float turn = measuredYaw - _yaw;
                if (MathF.Abs(measuredYaw - _target) > 5f || MathF.Abs(turn) < 12f) return;
                int[] shifted = ReadCenter(rgb);
                if (shifted == null) return;
                _turnedDifference = Difference(_baseline, shifted);
                _turnedAt = tick;
                _measuredTurn = turn;
                return;
            }
            if (tick <= _turnedAt || MathF.Abs(measuredYaw - _yaw) > 5f) return;
            int[] returned = ReadCenter(rgb);
            if (returned == null) return;
            float drift = Difference(_baseline, returned);
            bool stable = drift < 10f;
            bool effect = _turnedDifference - drift >= 12f;
            Finish(library, tick,
                !stable ? "Waking gaze experiment inconclusive" : effect ? "The eye shift changed the waking image" :
                    "No clear image change followed the eye shift",
                FormattableString.Invariant($"turnTick={_turnedAt}; measuredYaw={_measuredTurn:F2}; shiftedDelta={_turnedDifference:F2}; returnDelta={drift:F2}; uncertainty={(stable ? "scene-uncontrolled" : "high")}"),
                stable ? effect ? .45f : .15f : 0f);
        }

        void Finish(LibraryThree library, int tick, string statement, string result, float confidence)
        {
            library.AppendExperience(ResultId(_day), statement,
                FormattableString.Invariant($"hypothesis={ClaimId(_day)}; predicted=shifted-view-change; baselineTick={_start}; sampleTick={tick}; {result}"),
                confidence, tick, Source);
            _baseline = null;
        }

        // Four independent central retinal patches retain evidence of spatial change and exclude occluded input.
        static int[] ReadCenter(byte[] rgb)
        {
            if (rgb?.Length != BinocularVision.Width * BinocularVision.Height * 4) return null;
            var means = new int[12];
            const int span = 6;
            for (int cell = 0; cell < 4; cell++)
            {
                int x0 = BinocularVision.Width / 2 + ((cell & 1) - 1) * span;
                int y0 = BinocularVision.Height / 2 + ((cell >> 1) - 1) * span;
                for (int y = y0; y < y0 + span; y++)
                for (int x = x0; x < x0 + span; x++)
                {
                    int offset = (y * BinocularVision.Width + x) * 4;
                    if (rgb[offset + 3] == 0) return null;
                    for (int c = 0; c < 3; c++) means[cell * 3 + c] += rgb[offset + c];
                }
                for (int c = 0; c < 3; c++) means[cell * 3 + c] /= span * span;
            }
            return means;
        }

        static float Difference(int[] a, int[] b)
        {
            int sum = 0;
            for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
            return sum / (float)a.Length;
        }

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["day"] = _day, ["start"] = _start, ["turn"] = _turnedAt, ["baseline"] = _baseline,
            ["x"] = _headPosition.X, ["y"] = _headPosition.Y, ["z"] = _headPosition.Z,
            ["qx"] = _headRotation.X, ["qy"] = _headRotation.Y, ["qz"] = _headRotation.Z, ["qw"] = _headRotation.W,
            ["yaw"] = _yaw, ["pitch"] = _pitch, ["target"] = _target, ["delta"] = _turnedDifference, ["measured"] = _measuredTurn
        };

        internal static WakingViewExperiment FromData(Dictionary<string, object> data)
        {
            float Read(string key) => MiniJson.AsFloat(data[key]);
            var baseline = MiniJson.AsArray(data["baseline"]);
            var trial = new WakingViewExperiment
            {
                _day = MiniJson.AsInt(data["day"]), _start = MiniJson.AsInt(data["start"]),
                _turnedAt = MiniJson.AsInt(data["turn"]), _headPosition = new Vector3(Read("x"), Read("y"), Read("z")),
                _headRotation = new Quaternion(Read("qx"), Read("qy"), Read("qz"), Read("qw")),
                _yaw = Read("yaw"), _pitch = Read("pitch"), _target = Read("target"),
                _turnedDifference = Read("delta"), _measuredTurn = Read("measured")
            };
            if (baseline.Count == 12)
            {
                trial._baseline = new int[12];
                for (int n = 0; n < 12; n++) trial._baseline[n] = MiniJson.AsInt(baseline[n]);
            }
            return trial;
        }
    }
}
