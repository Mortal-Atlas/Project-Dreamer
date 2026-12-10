using System;

namespace DreamMachine.Body
{
    public static class MentorPace
    {
        public static float SpeedLimit(bool traveling, bool carrying, float energy, float urgency,
            float distance, float surfaceLimit, float companionLimit)
        {
            float stamina = .58f + .42f * Math.Clamp(energy, 0f, 1f);
            float pace = traveling ? 1.27f + .7f * Math.Clamp(urgency, 0f, 1f) : .82f;
            if (carrying) pace = Math.Min(pace, .90f);
            if (distance < .85f) pace = Math.Min(pace, .62f + distance * .35f);
            return Math.Min(pace * stamina, Math.Min(surfaceLimit, companionLimit));
        }
    }
}
