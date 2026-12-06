using System;

namespace DreamMachine.Libraries
{
    /// <summary>Expected entropy reduction from a binary observation under two competing forecasts.</summary>
    public static class InquiryInformation
    {
        public static float Gain(float first, float second, float weight)
        {
            return Entropy(first * weight + second * (1f - weight)) -
                weight * Entropy(first) - (1f - weight) * Entropy(second);
        }

        // Takes the expectation over the first completed outcome before evaluating the next action.
        // The two observations are assumed independent conditional on each forecast model.
        public static float AdditionalGain(float first, float second, float nextFirst, float nextSecond, float weight)
        {
            float seen = weight * first + (1f - weight) * second;
            float confirmed = seen > 0f ? seen * Gain(nextFirst, nextSecond, weight * first / seen) : 0f;
            float missed = seen < 1f ? (1f - seen) * Gain(nextFirst, nextSecond, weight * (1f - first) / (1f - seen)) : 0f;
            return Math.Max(0f, confirmed + missed);
        }

        static float Entropy(float probability)
        {
            if (probability <= 0f || probability >= 1f) return 0f;
            const float inverseLogTwo = 1.44269504f;
            return -(probability * MathF.Log(probability) + (1f - probability) * MathF.Log(1f - probability)) * inverseLogTwo;
        }
    }
}
