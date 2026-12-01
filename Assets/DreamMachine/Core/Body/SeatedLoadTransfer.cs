using System;
using System.Numerics;

namespace DreamMachine.Body
{
    public enum PelvicSupportMode : byte { Anchored, Passive, Reactive, Anticipatory }

    public readonly struct SeatedLoadCommand
    {
        public readonly Vector2 Lean;
        public readonly float Lift, Bias, TargetFeet;
        public SeatedLoadCommand(Vector2 lean, float lift, float bias, float targetFeet)
        { Lean = lean; Lift = lift; Bias = bias; TargetFeet = targetFeet; }
    }

    /// <summary>Contact feedback changes the desired leg geometry, not the applied external load.</summary>
    public static class SeatedLoadTransfer
    {
        public static SeatedLoadCommand Plan(PelvicSupportMode mode, Vector2 intention, float seat, float left, float right,
            Vector2 estimatedOffset, float carriedWeight)
        {
            if (mode < PelvicSupportMode.Reactive) return default;
            var lean = Vector2.Clamp(intention, new Vector2(-1f), Vector2.One);
            float total = seat + left + right;
            float feet = left + right;
            float targetFeet = Math.Clamp(.38f + .26f * lean.Y + .12f * Math.Abs(lean.X), .16f, .70f);
            // Leave the feedback term quiet if there is no measured seat or floor support.
            float lift = total > 2f ? .026f * (targetFeet - feet / total) : 0f;
            float bias = feet > 2f ? .020f * (.5f + .26f * lean.X - right / feet) : 0f;
            if (mode == PelvicSupportMode.Anticipatory)
            {
                lift += .012f * lean.Y + Math.Clamp(carriedWeight, 0f, 2f) * .0015f;
                bias += .007f * lean.X + .045f * Math.Clamp(estimatedOffset.X, -.07f, .07f);
            }
            return new SeatedLoadCommand(lean, Math.Clamp(lift, -.018f, .027f), Math.Clamp(bias, -.013f, .013f), targetFeet);
        }
    }
}
