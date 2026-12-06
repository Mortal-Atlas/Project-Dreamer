using System;
using System.IO;
using DreamMachine.Util;

namespace DreamMachine.Wetware
{
    /// <summary>A software-only recurrent substrate for controlled commissioning.</summary>
    public sealed class SyntheticWetware
    {
        const int FanOut = 8;
        const int LegacyVersion = 1;
        const int Version = 2;
        const int MaxNeurons = 100_000;
        readonly int _seed;
        readonly int[] _targets;
        readonly float[] _weights;
        readonly float[] _eligibility;
        readonly long[] _arrivalTick;
        readonly float[] _voltage;
        readonly float[] _rate;
        readonly float[] _resource;
        readonly float[] _current;
        readonly byte[] _refractory;
        int[] _previousSpikes;
        int[] _nextSpikes;
        int _previousCount;

        public int Neurons { get; }
        public int Connections => _targets.Length;
        public long ElapsedMilliseconds { get; private set; }
        public int SpikesLastStep => _previousCount;
        public bool Plastic { get; }

        public SyntheticWetware(int neurons, int seed, bool plastic = true)
        {
            if (neurons < 32 || neurons > MaxNeurons)
                throw new ArgumentOutOfRangeException(nameof(neurons));
            Neurons = neurons;
            _seed = seed;
            Plastic = plastic;
            _targets = new int[neurons * FanOut];
            _weights = new float[_targets.Length];
            _eligibility = new float[_targets.Length];
            _arrivalTick = new long[_targets.Length];
            _voltage = new float[neurons];
            _rate = new float[neurons];
            _resource = new float[neurons];
            _current = new float[neurons];
            _refractory = new byte[neurons];
            _previousSpikes = new int[neurons];
            _nextSpikes = new int[neurons];
            var random = new SeededRandom(seed);
            int width = (int)Math.Ceiling(Math.Pow(neurons, 1d / 3d));
            int plane = width * width;
            var offsets = new[] { 1, -1, width, -width, plane, -plane, width + 1, plane + width };
            for (int neuron = 0; neuron < neurons; neuron++)
            {
                _resource[neuron] = 1f;
                for (int slot = 0; slot < FanOut; slot++)
                {
                    int edge = neuron * FanOut + slot;
                    _targets[edge] = (neuron + offsets[slot] + neurons) % neurons;
                    _weights[edge] = random.Range(0.16f, 0.32f);
                }
            }
        }

        // One millisecond of network time. Inputs are bounded exogenous streams.
        public void Step(float body, float sensory, float cultural, float social)
        {
            float a = Input(body);
            float b = Input(sensory);
            float c = Input(cultural);
            float d = Input(social);
            ElapsedMilliseconds = checked(ElapsedMilliseconds + 1);

            for (int i = 0; i < _previousCount; i++)
            {
                int source = _previousSpikes[i];
                float sign = source % 5 == 0 ? -1f : 1f;
                for (int edge = source * FanOut; edge < (source + 1) * FanOut; edge++)
                    _current[_targets[edge]] += sign * _weights[edge];
            }

            int nextCount = 0;
            for (int neuron = 0; neuron < Neurons; neuron++)
            {
                int population = neuron * 4 / Neurons;
                float drive = population == 0 ? a : population == 1 ? b : population == 2 ? c : d;
                _resource[neuron] += (1f - _resource[neuron]) * 0.005f;
                _rate[neuron] *= 0.985f;
                float arrival = _current[neuron];
                _current[neuron] = 0f;
                if (_refractory[neuron] > 0)
                {
                    _refractory[neuron]--;
                    continue;
                }

                _voltage[neuron] = Math.Max(-1f, _voltage[neuron] * 0.9f + drive * 0.19f + arrival);
                float threshold = 1f + _rate[neuron] + (1f - _resource[neuron]) * 0.5f;
                if (_voltage[neuron] < threshold)
                    continue;
                _nextSpikes[nextCount++] = neuron;
                _voltage[neuron] = 0f;
                _refractory[neuron] = 3;
                _rate[neuron] += 0.015f;
                _resource[neuron] *= 0.97f;
            }

            if (Plastic)
            {
                for (int i = 0; i < _previousCount; i++)
                {
                    int source = _previousSpikes[i];
                    for (int edge = source * FanOut; edge < (source + 1) * FanOut; edge++)
                    {
                        _eligibility[edge] = DecayedEligibility(edge) + _rate[_targets[edge]];
                        _arrivalTick[edge] = ElapsedMilliseconds;
                    }
                }
            }
            var swap = _previousSpikes;
            _previousSpikes = _nextSpikes;
            _nextSpikes = swap;
            _previousCount = nextCount;
        }

        public float PopulationRate(int population)
        {
            if (population < 0 || population >= 4)
                throw new ArgumentOutOfRangeException(nameof(population));
            int first = (population * Neurons + 3) / 4;
            int end = ((population + 1) * Neurons + 3) / 4;
            double total = 0;
            for (int i = first; i < end; i++)
                total += _rate[i];
            return (float)(total / (end - first));
        }

        public void ApplyOutcome(float signedOutcome)
        {
            if (!Plastic)
                return;
            float reward = Math.Max(-1f, Math.Min(1f, Finite(signedOutcome)));
            for (int edge = 0; edge < _weights.Length; edge++)
            {
                float change = 0.035f * reward * DecayedEligibility(edge);
                _weights[edge] = Math.Max(0.02f, Math.Min(0.45f, _weights[edge] + change));
            }
        }

        float DecayedEligibility(int edge)
        {
            if (_eligibility[edge] == 0f || _arrivalTick[edge] == ElapsedMilliseconds)
                return _eligibility[edge];
            return _eligibility[edge] *
                (float)Math.Exp(-0.01d * (ElapsedMilliseconds - _arrivalTick[edge]));
        }

        static float Finite(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new ArgumentOutOfRangeException(nameof(value));
            return value;
        }

        static float Input(float value) => Math.Max(0f, Math.Min(1f, Finite(value)));

        public void WriteCheckpoint(BinaryWriter writer)
        {
            writer.Write(Version);
            writer.Write(Neurons);
            writer.Write(_seed);
            writer.Write(Plastic);
            writer.Write(ElapsedMilliseconds);
            writer.Write(_previousCount);
            for (int i = 0; i < _previousCount; i++)
                writer.Write(_previousSpikes[i]);
            for (int neuron = 0; neuron < Neurons; neuron++)
            {
                writer.Write(_voltage[neuron]);
                writer.Write(_rate[neuron]);
                writer.Write(_resource[neuron]);
                writer.Write(_refractory[neuron]);
            }
            for (int edge = 0; edge < Connections; edge++)
            {
                writer.Write(_weights[edge]);
                writer.Write(_eligibility[edge]);
                writer.Write(_arrivalTick[edge]);
            }
        }

        public static SyntheticWetware ReadCheckpoint(BinaryReader reader)
        {
            int version = reader.ReadInt32();
            if (version != LegacyVersion && version != Version)
                throw new InvalidDataException("Unknown synthetic network checkpoint version.");
            int neurons = reader.ReadInt32();
            if (neurons < 32 || neurons > MaxNeurons)
                throw new InvalidDataException("Invalid synthetic network size.");
            var restored = new SyntheticWetware(neurons, reader.ReadInt32(), reader.ReadBoolean());
            restored.ElapsedMilliseconds = version >= Version ? reader.ReadInt64() : reader.ReadInt32();
            restored._previousCount = reader.ReadInt32();
            if (restored.ElapsedMilliseconds < 0 || restored._previousCount < 0 ||
                restored._previousCount > neurons)
                throw new InvalidDataException("Invalid synthetic network clock or spike count.");

            int last = -1;
            for (int i = 0; i < restored._previousCount; i++)
            {
                int source = reader.ReadInt32();
                if (source <= last || source >= neurons)
                    throw new InvalidDataException("Invalid synthetic network spike order.");
                restored._previousSpikes[i] = source;
                last = source;
            }
            for (int neuron = 0; neuron < neurons; neuron++)
            {
                restored._voltage[neuron] = ReadRange(reader, -1f, 2.5f);
                restored._rate[neuron] = ReadRange(reader, 0f, 1f);
                restored._resource[neuron] = ReadRange(reader, 0f, 1f);
                restored._refractory[neuron] = reader.ReadByte();
                if (restored._refractory[neuron] > 3)
                    throw new InvalidDataException("Invalid synthetic network refractory state.");
            }
            for (int edge = 0; edge < restored.Connections; edge++)
            {
                restored._weights[edge] = ReadRange(reader, 0.02f, 0.45f);
                restored._eligibility[edge] = ReadRange(reader, 0f, float.MaxValue);
                long arrival = version >= Version ? reader.ReadInt64() : reader.ReadInt32();
                if (arrival < 0 || arrival > restored.ElapsedMilliseconds)
                    throw new InvalidDataException("Invalid synthetic network arrival time.");
                restored._arrivalTick[edge] = arrival;
            }
            return restored;
        }

        static float ReadRange(BinaryReader reader, float min, float max)
        {
            float value = reader.ReadSingle();
            if (float.IsNaN(value) || value < min || value > max)
                throw new InvalidDataException("Invalid synthetic network checkpoint value.");
            return value;
        }
    }
}
