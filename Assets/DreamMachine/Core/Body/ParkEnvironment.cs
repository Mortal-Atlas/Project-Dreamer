using System;
using System.Collections.Generic;
using System.Numerics;
using DreamMachine.Util;

namespace DreamMachine.Body
{
    public static class ParkEnvironment
    {
        public const float HalfWidth = 1.20f, HalfLength = .86f;

        public static float Surface(float x, float z, float seconds)
        {
            float radius = x * x / (HalfWidth * HalfWidth) + z * z / (HalfLength * HalfLength);
            return .013f + Math.Clamp(1f - radius, 0f, 1f) *
                (.085f + .018f * MathF.Sin(4f * z - 2.7f * seconds) + .009f * MathF.Sin(6f * x + 1.7f * seconds));
        }

        public static float WetDepth(float x, float y, float z, float seconds)
        {
            float radius = x * x / (HalfWidth * HalfWidth) + z * z / (HalfLength * HalfLength);
            return radius < 1f ? Math.Max(0f, Surface(x, z, seconds) - y) : 0f;
        }

        public static Vector2 Flow(float z, float seconds) =>
            new Vector2(.025f * MathF.Sin(seconds), .20f * MathF.Cos(4f * z - 2.7f * seconds));

        public static Vector3 WaterAcceleration(float depth, Vector2 flow, Vector3 velocity)
        {
            if (!(depth > 0f)) return Vector3.Zero;
            var drag = (flow - new Vector2(velocity.X, velocity.Z)) * depth * 9f;
            if (drag.LengthSquared() > .95f * .95f) drag = Vector2.Normalize(drag) * .95f;
            return new Vector3(drag.X, Math.Min(1.5f, depth * 12f), drag.Y);
        }

        public static Vector2 Air(float x, float z, float seconds)
        {
            float swell = .8f + .30f * MathF.Sin(.41f * seconds + z * .38f);
            float shelter = Math.Clamp(.3f + Math.Abs(x) * .48f, .3f, 1f);
            return new Vector2(swell * shelter, .30f * MathF.Cos(.62f * seconds + x) * shelter);
        }
    }

    public sealed class SkinMoisture
    {
        readonly float[] _wetness = new float[SkinPainMap.PatchCount];
        public int ActivePatches { get; private set; }

        public float WetnessOf(BodySegment segment) => (uint)segment < _wetness.Length ? _wetness[(int)segment] : 0f;

        public bool Sample(BodySegment segment, float depth, float airSpeed, float dt)
        {
            if ((uint)segment >= _wetness.Length || !(dt > 0f) || !float.IsFinite(dt) ||
                !float.IsFinite(depth) || !float.IsFinite(airSpeed)) return false;
            int index = (int)segment;
            float before = _wetness[index];
            float value = depth > 0f
                ? Math.Min(1f, before + Math.Min(4f, depth * 80f) * dt)
                : Math.Max(0f, before - (.045f + .027f * Math.Clamp(airSpeed, 0f, 2f)) * dt);
            _wetness[index] = value;
            if (before == 0f && value > 0f) ActivePatches++;
            if (before > 0f && value == 0f) ActivePatches--;
            return before < .2f && value >= .2f;
        }

        internal List<object> ToData()
        {
            var data = new List<object>();
            for (int i = 0; i < _wetness.Length; i++)
                if (_wetness[i] > 0f) data.Add(new List<object> { i, _wetness[i] });
            return data;
        }

        internal void Restore(object source)
        {
            foreach (object item in MiniJson.AsArray(source))
            {
                var row = MiniJson.AsArray(item);
                if (row.Count != 2) continue;
                int index = MiniJson.AsInt(row[0]);
                float wet = MiniJson.AsFloat(row[1]);
                if ((uint)index >= _wetness.Length || !(wet > 0f && wet <= 1f) || _wetness[index] > 0f) continue;
                _wetness[index] = wet;
                ActivePatches++;
            }
        }
    }
}
