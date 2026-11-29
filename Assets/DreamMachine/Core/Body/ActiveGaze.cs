using System;

namespace DreamMachine.Body
{
    /// <summary>Bounded search in the reference frame of the estimated bearing.</summary>
    public sealed class ActiveGaze
    {
        public const float YawLimit = 32f;
        public const float FovealDegrees = 5f;
        public readonly float BearingTarget, SearchHalfWidth;
        readonly bool _active;
        int _settledMisses, _confirmations;

        public float RequestedYaw { get; private set; }
        public int Candidate { get; private set; }
        public int Corrections { get; private set; }
        public bool Confirmed => _confirmations >= 2;
        public bool Exhausted { get; private set; }

        public ActiveGaze(AuditoryCue cue, float currentYaw, float searchHalfWidth, bool active)
        {
            _active = active;
            BearingTarget = Bound(currentYaw + cue.Bearing);
            RequestedYaw = active ? BearingTarget : Bound(currentYaw);
            SearchHalfWidth = searchHalfWidth;
        }

        public void Observe(float actualYaw, float? localBearing)
        {
            if (Confirmed || Exhausted) return;
            if (localBearing is float bearing)
            {
                _settledMisses = 0;
                if (MathF.Abs(bearing) <= FovealDegrees || !_active)
                {
                    _confirmations++;
                    return;
                }
                _confirmations = 0;
                float target = Bound(actualYaw + bearing);
                if (MathF.Abs(target - RequestedYaw) >= 1f)
                {
                    RequestedYaw = target;
                    Corrections++;
                }
                return;
            }
            _confirmations = 0;
            if (!_active || MathF.Abs(actualYaw - RequestedYaw) > 3f || ++_settledMisses < 3) return;
            _settledMisses = 0;
            if (Candidate == 2) { Exhausted = true; return; }
            Candidate++;
            RequestedYaw = Bound(BearingTarget + (Candidate == 1 ? -SearchHalfWidth : SearchHalfWidth));
        }

        static float Bound(float yaw) => Math.Clamp(ImpactHearing.Wrap(yaw), -YawLimit, YawLimit);
    }
}
