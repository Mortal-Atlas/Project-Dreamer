using System;
using System.Collections.Generic;
using System.Numerics;
using DreamMachine.Util;

namespace DreamMachine.Body
{
    public enum ScentSignature : byte
    {
        None = 0,
        CaregiverA = 1,
        CaregiverB = 2,
        Bedding = 3,
        WarmFood = 4,
        Soap = 5,
        Outdoors = 6
    }

    public struct ScentEmitter
    {
        public ScentSignature Signature;
        public float X;
        public float Z;
        public float Intensity;
        public float Radius;
    }

    /// <summary>
    /// Bounded sparse olfactory concentration field with distance falloff, wall transmission
    /// occlusion, perceptual detection threshold, and habituation. Zero tick allocations.
    /// </summary>
    public sealed class OlfactoryField
    {
        public const int MaxEmitters = 8;
        public const float DetectionThreshold = 0.04f;
        readonly ScentEmitter[] _emitters = new ScentEmitter[MaxEmitters];

        public void SetEmitter(int slot, ScentSignature sig, float x, float z, float intensity, float radius)
        {
            if ((uint)slot >= MaxEmitters) return;
            _emitters[slot] = new ScentEmitter
            {
                Signature = sig,
                X = x,
                Z = z,
                Intensity = Math.Max(0f, intensity),
                Radius = Math.Max(0.25f, radius)
            };
        }

        public float Sample(float x, float z, ScentSignature sig, ISoundOcclusion occlusion, float habituation = 0f)
        {
            if (sig == ScentSignature.None) return 0f;
            float habScale = 1f - 0.65f * Math.Max(0f, Math.Min(1f, habituation));
            float total = 0f;
            for (int i = 0; i < MaxEmitters; i++)
            {
                ScentEmitter e = _emitters[i];
                if (e.Signature != sig || e.Intensity <= 0.001f) continue;
                float dx = x - e.X;
                float dz = z - e.Z;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                if (dist > e.Radius) continue;
                float falloff = 1f - (dist / e.Radius);
                float trans = occlusion != null
                    ? occlusion.Transmission(new Vector3(e.X, 0.5f, e.Z), new Vector3(x, 0.35f, z))
                    : 1f;
                total += e.Intensity * falloff * falloff * trans * habScale;
            }
            if (total < DetectionThreshold) return 0f;
            return Math.Min(1f, total);
        }
    }

    /// <summary>
    /// Learned multimodal comfort-to-scent associations earned strictly through lived caregiving
    /// relief and soothing warmth, never initialized with hardcoded affection at birth.
    /// </summary>
    public sealed class ComfortAttachmentMemory
    {
        public const int SignatureCount = 7;
        readonly float[] _comfortWeights = new float[SignatureCount];
        readonly float[] _habituation = new float[SignatureCount];
        readonly int[] _exposures = new int[SignatureCount];

        public float ComfortAssociationOf(ScentSignature sig) =>
            (uint)sig >= SignatureCount ? 0f : _comfortWeights[(int)sig];

        public float HabituationOf(ScentSignature sig) =>
            (uint)sig >= SignatureCount ? 0f : _habituation[(int)sig];

        public int ExposuresOf(ScentSignature sig) =>
            (uint)sig >= SignatureCount ? 0 : _exposures[(int)sig];

        public void RecordScentComfortAssociation(ScentSignature sig, float concentration,
            float comfortRelief, float oxytocinSignal)
        {
            if (sig == ScentSignature.None || (uint)sig >= SignatureCount || concentration < OlfactoryField.DetectionThreshold) return;
            int idx = (int)sig;
            _exposures[idx]++;
            _habituation[idx] = Math.Min(0.85f, _habituation[idx] + 0.08f * concentration);
            if (comfortRelief <= 0.02f) return;

            float gain = Math.Min(0.28f, (comfortRelief * 0.45f + oxytocinSignal * 0.15f) * concentration);
            _comfortWeights[idx] = Math.Min(1f, _comfortWeights[idx] + gain);
        }

        public void DecayHabituation(float dt)
        {
            if (dt <= 0f) return;
            float drop = 0.05f * dt;
            for (int i = 0; i < SignatureCount; i++)
                _habituation[i] = Math.Max(0f, _habituation[i] - drop);
        }

        public float VoluntaryApproachAffinity(ScentSignature sig, float currentConcentration)
        {
            if (sig == ScentSignature.None || (uint)sig >= SignatureCount || currentConcentration < 0.04f)
                return 0f;
            return Math.Min(1f, _comfortWeights[(int)sig] * Math.Min(1f, currentConcentration * 1.4f));
        }

        public Dictionary<string, object> ToData()
        {
            var weights = new List<object>(SignatureCount);
            var hab = new List<object>(SignatureCount);
            var exp = new List<object>(SignatureCount);
            for (int i = 0; i < SignatureCount; i++)
            {
                weights.Add(_comfortWeights[i]);
                hab.Add(_habituation[i]);
                exp.Add(_exposures[i]);
            }
            return new Dictionary<string, object>
            {
                { "w", weights },
                { "h", hab },
                { "e", exp }
            };
        }

        public void LoadData(Dictionary<string, object> data)
        {
            if (data == null) return;
            if (data.TryGetValue("w", out object wo) && wo != null)
            {
                var arr = MiniJson.AsArray(wo);
                for (int i = 0; i < SignatureCount && i < arr.Count; i++) _comfortWeights[i] = MiniJson.AsFloat(arr[i]);
            }
            if (data.TryGetValue("h", out object ho) && ho != null)
            {
                var arr = MiniJson.AsArray(ho);
                for (int i = 0; i < SignatureCount && i < arr.Count; i++) _habituation[i] = MiniJson.AsFloat(arr[i]);
            }
            if (data.TryGetValue("e", out object eo) && eo != null)
            {
                var arr = MiniJson.AsArray(eo);
                for (int i = 0; i < SignatureCount && i < arr.Count; i++) _exposures[i] = MiniJson.AsInt(arr[i]);
            }
        }
    }
}
