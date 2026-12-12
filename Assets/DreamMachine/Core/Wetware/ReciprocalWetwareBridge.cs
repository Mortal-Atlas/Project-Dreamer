using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DreamMachine.Util;

namespace DreamMachine.Wetware
{
    public enum WetwareBridgeMode : byte
    {
        SiliconOnly = 0,
        ReciprocalPlastic = 1,
        FrozenWetware = 2,
        ShamReadout = 3,
        DisconnectedWetware = 4
    }

    public enum WetwareBackendKind : byte
    {
        SyntheticLattice = 0,
        ConnectomeUnmodified = 1,
        ConnectomeDegreeMatchedRandom = 2,
        ConnectomeAdaptedFixed = 3,
        ConnectomeAdaptedPlastic = 4,
        Brian2Experiment = 5
    }

    public readonly struct WetwareReadoutSignal
    {
        public readonly bool Active;
        public readonly float ExplorationBias;
        public readonly float VerificationDrive;
        public readonly float ConfidenceDelta;
        public readonly float InhibitionSignal;
        public readonly long ElapsedMilliseconds;
        public readonly float MeanRate;

        public WetwareReadoutSignal(
            bool active,
            float explorationBias,
            float verificationDrive,
            float confidenceDelta,
            float inhibitionSignal,
            long elapsedMilliseconds,
            float meanRate)
        {
            Active = active;
            ExplorationBias = explorationBias;
            VerificationDrive = verificationDrive;
            ConfidenceDelta = confidenceDelta;
            InhibitionSignal = inhibitionSignal;
            ElapsedMilliseconds = elapsedMilliseconds;
            MeanRate = meanRate;
        }
    }

    /// <summary>
    /// Abstraction boundary for swappable biological/spiking substrates behind the bridge
    /// without altering the Squire's cognitive loop or three-library architecture.
    /// </summary>
    public interface INeuralSubstrateBackend
    {
        int Neurons { get; }
        int Connections { get; }
        long ElapsedMilliseconds { get; }
        int SpikesLastStep { get; }
        bool Plastic { get; }
        void StepMillisecond(float body, float sensory, float cultural, float social);
        float PopulationRate(int population);
        void ApplyOutcome(float signedOutcome);
        byte[] CaptureState();
    }

    public interface IBatchedNeuralSubstrateBackend : INeuralSubstrateBackend
    {
        int StepMilliseconds(int steps, float body, float sensory, float cultural, float social);
    }

    public sealed class SyntheticWetwareBackend : INeuralSubstrateBackend
    {
        readonly SyntheticWetware _network;

        public SyntheticWetwareBackend(int neurons, int seed, bool plastic)
        {
            _network = new SyntheticWetware(neurons, seed, plastic);
        }

        SyntheticWetwareBackend(SyntheticWetware restored)
        {
            _network = restored ?? throw new ArgumentNullException(nameof(restored));
        }

        public int Neurons => _network.Neurons;
        public int Connections => _network.Connections;
        public long ElapsedMilliseconds => _network.ElapsedMilliseconds;
        public int SpikesLastStep => _network.SpikesLastStep;
        public bool Plastic => _network.Plastic;

        public void StepMillisecond(float body, float sensory, float cultural, float social) =>
            _network.Step(body, sensory, cultural, social);

        public float PopulationRate(int population) => _network.PopulationRate(population);

        public void ApplyOutcome(float signedOutcome) => _network.ApplyOutcome(signedOutcome);

        public byte[] CaptureState()
        {
            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            _network.WriteCheckpoint(writer);
            writer.Flush();
            return ms.ToArray();
        }

        public static SyntheticWetwareBackend RestoreState(byte[] bytes)
        {
            using var ms = new MemoryStream(bytes, writable: false);
            using var reader = new BinaryReader(ms);
            return new SyntheticWetwareBackend(SyntheticWetware.ReadCheckpoint(reader));
        }
    }

    /// <summary>
    /// Opt-in per-Squire reciprocal silicon-wetware bridge built over SyntheticWetware.
    /// Scheduled on authoritative world time with partial time credit, trainable encoder/readout,
    /// outcome-coupled plasticity, and matched silicon-only/frozen/sham/disconnected controls.
    /// </summary>
    public sealed class ReciprocalWetwareBridge
    {
        public const int CurrentSchemaVersion = 1;
        public const int DefaultNeuronCount = 128;
        const int EncoderInputs = 6;
        const int PopulationCount = 4;
        const int ReadoutChannels = 4;

        readonly INeuralSubstrateBackend _backend;
        readonly float[] _encoderWeights = new float[PopulationCount * EncoderInputs];
        readonly float[] _readoutWeights = new float[ReadoutChannels * PopulationCount];
        readonly float[] _lastEncodedFeatures = new float[EncoderInputs];
        readonly float[] _lastRates = new float[PopulationCount];
        uint _shamState;

        public int SchemaVersion => CurrentSchemaVersion;
        public string OwnerAgentId { get; }
        public int OwnerBirthSeed { get; }
        public WetwareBridgeMode Mode { get; }
        public WetwareBackendKind BackendKind { get; }
        public INeuralSubstrateBackend Backend => _backend;
        public int NeuronCount => _backend.Neurons;
        public int Connections => _backend.Connections;
        public long ElapsedMilliseconds => _backend.ElapsedMilliseconds;
        public int SpikesLastStep => _backend.SpikesLastStep;
        public double PartialTimeCreditMs { get; private set; }
        public long TotalStepsMs { get; private set; }
        public long TotalWorldTicks { get; private set; }
        public long TotalSpikes { get; private set; }
        public int TotalPlasticityUpdates { get; private set; }
        public int LastOutcomeActionId { get; private set; } = -1;
        public string LastOutcomeMemoryId { get; private set; } = "";
        public float LastOutcomeDelta { get; private set; }
        public float LastDriveBody { get; private set; }
        public float LastDriveSensory { get; private set; }
        public float LastDriveCultural { get; private set; }
        public float LastDriveSocial { get; private set; }
        public WetwareReadoutSignal LastReadout { get; private set; }

        public ReciprocalWetwareBridge(
            string ownerAgentId,
            int ownerBirthSeed,
            WetwareBridgeMode mode,
            int neuronCount = DefaultNeuronCount)
        {
            if (string.IsNullOrWhiteSpace(ownerAgentId))
                throw new ArgumentException("Owner agent id is required.", nameof(ownerAgentId));

            OwnerAgentId = ownerAgentId;
            OwnerBirthSeed = ownerBirthSeed;
            Mode = mode;
            BackendKind = WetwareBackendKind.SyntheticLattice;
            bool plasticSubstrate = mode == WetwareBridgeMode.ReciprocalPlastic;
            int substrateSeed = ownerBirthSeed ^ unchecked((int)0x57E7B12E);
            _backend = new SyntheticWetwareBackend(neuronCount, substrateSeed, plasticSubstrate);
            _shamState = (uint)(ownerBirthSeed ^ 0x51A0999);
            if (_shamState == 0u) _shamState = 1u;

            InitializeWeights(ownerBirthSeed);
            RefreshPopulationRates();
        }

        public ReciprocalWetwareBridge(
            string ownerAgentId,
            int ownerBirthSeed,
            WetwareBridgeMode mode,
            INeuralSubstrateBackend customBackend,
            WetwareBackendKind backendKind)
        {
            if (string.IsNullOrWhiteSpace(ownerAgentId))
                throw new ArgumentException("Owner agent id is required.", nameof(ownerAgentId));
            _backend = customBackend ?? throw new ArgumentNullException(nameof(customBackend));

            OwnerAgentId = ownerAgentId;
            OwnerBirthSeed = ownerBirthSeed;
            Mode = mode;
            BackendKind = backendKind;
            _shamState = (uint)(ownerBirthSeed ^ 0x51A0999);
            if (_shamState == 0u) _shamState = 1u;

            InitializeWeights(ownerBirthSeed);
            RefreshPopulationRates();
        }

        ReciprocalWetwareBridge(
            string ownerAgentId,
            int ownerBirthSeed,
            WetwareBridgeMode mode,
            WetwareBackendKind backendKind,
            INeuralSubstrateBackend backend,
            uint shamState)
        {
            OwnerAgentId = ownerAgentId;
            OwnerBirthSeed = ownerBirthSeed;
            Mode = mode;
            BackendKind = backendKind;
            _backend = backend;
            _shamState = shamState == 0u ? 1u : shamState;
            RefreshPopulationRates();
        }

        void InitializeWeights(int seed)
        {
            var encRng = new SeededRandom(seed ^ 0x4E1C0DE);
            for (int p = 0; p < PopulationCount; p++)
            {
                for (int f = 0; f < EncoderInputs; f++)
                {
                    float baseWeight = p == (f % PopulationCount) ? 0.65f : 0.20f;
                    _encoderWeights[p * EncoderInputs + f] = baseWeight + encRng.Range(-0.08f, 0.08f);
                }
            }

            var readRng = new SeededRandom(seed ^ 0x52EAD07);
            for (int r = 0; r < ReadoutChannels; r++)
            {
                for (int p = 0; p < PopulationCount; p++)
                {
                    float w = p == r ? 0.55f : 0.15f;
                    _readoutWeights[r * PopulationCount + p] = w + readRng.Range(-0.10f, 0.10f);
                }
            }
        }

        public void Advance(
            float dtSeconds,
            float energy,
            float hunger,
            float thirst,
            float sensorySalience,
            float culturalPrior,
            float livedConfidence,
            float uncertainty,
            float frustration)
        {
            if (float.IsNaN(dtSeconds) || float.IsInfinity(dtSeconds) || dtSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(dtSeconds));

            TotalWorldTicks++;
            if (Mode == WetwareBridgeMode.SiliconOnly) return;

            _lastEncodedFeatures[0] = Clamp01(energy);
            _lastEncodedFeatures[1] = Clamp01(1f - hunger * 0.6f - thirst * 0.4f);
            _lastEncodedFeatures[2] = Clamp01(sensorySalience);
            _lastEncodedFeatures[3] = Clamp01(culturalPrior);
            _lastEncodedFeatures[4] = Clamp01(livedConfidence);
            _lastEncodedFeatures[5] = Clamp01(1f - uncertainty * 0.7f - frustration * 0.3f);

            float d0 = 0f, d1 = 0f, d2 = 0f, d3 = 0f;
            if (Mode != WetwareBridgeMode.DisconnectedWetware)
            {
                d0 = EncodePopulation(0);
                d1 = EncodePopulation(1);
                d2 = EncodePopulation(2);
                d3 = EncodePopulation(3);
            }
            LastDriveBody = d0;
            LastDriveSensory = d1;
            LastDriveCultural = d2;
            LastDriveSocial = d3;

            PartialTimeCreditMs += dtSeconds * 1000.0;
            int steps = (int)Math.Floor(PartialTimeCreditMs + 1e-9);
            if (steps > 0)
            {
                PartialTimeCreditMs -= steps;
                if (PartialTimeCreditMs < 0.0) PartialTimeCreditMs = 0.0;
                if (_backend is IBatchedNeuralSubstrateBackend batch)
                {
                    TotalSpikes += batch.StepMilliseconds(steps, d0, d1, d2, d3);
                }
                else
                {
                    for (int s = 0; s < steps; s++)
                    {
                        _backend.StepMillisecond(d0, d1, d2, d3);
                        TotalSpikes += _backend.SpikesLastStep;
                    }
                }
                TotalStepsMs += steps;
                RefreshPopulationRates();
            }
        }

        float EncodePopulation(int pop)
        {
            float sum = 0f;
            int offset = pop * EncoderInputs;
            for (int f = 0; f < EncoderInputs; f++)
                sum += _encoderWeights[offset + f] * _lastEncodedFeatures[f];
            // Scale into bounded [0.05, 1.0] exogenous drive compatible with SyntheticWetware thresholds.
            return Math.Clamp(0.20f + sum * 0.42f, 0f, 1f);
        }

        void RefreshPopulationRates()
        {
            for (int p = 0; p < PopulationCount; p++)
                _lastRates[p] = _backend.PopulationRate(p);
        }

        public WetwareReadoutSignal ComputeReadout(int tick)
        {
            float meanRate = (_lastRates[0] + _lastRates[1] + _lastRates[2] + _lastRates[3]) * 0.25f;
            if (Mode == WetwareBridgeMode.SiliconOnly || Mode == WetwareBridgeMode.DisconnectedWetware)
            {
                LastReadout = new WetwareReadoutSignal(false, 0f, 0f, 0f, 0f, ElapsedMilliseconds, meanRate);
                return LastReadout;
            }

            if (Mode == WetwareBridgeMode.ShamReadout)
            {
                // Sham control: matched magnitude signals generated independently of neural rates & outcome plasticity.
                float sExp = (NextShamFloat() - 0.5f) * 0.20f;
                float sVer = NextShamFloat() * 0.45f;
                float sConf = (NextShamFloat() - 0.5f) * 0.12f;
                float sInh = NextShamFloat() * 0.40f;
                LastReadout = new WetwareReadoutSignal(true, sExp, sVer, sConf, sInh, ElapsedMilliseconds, meanRate);
                return LastReadout;
            }

            float c0 = ReadoutChannel(0);
            float c1 = ReadoutChannel(1);
            float c2 = ReadoutChannel(2);
            float c3 = ReadoutChannel(3);

            // ReciprocalPlastic & FrozenWetware decode active firing rates via learned readout weights.
            float expBias = Math.Clamp((c1 - c0) * 0.60f, -0.25f, 0.25f);
            float verDrive = Clamp01(c2 * 1.40f + 0.15f);
            float confDelta = Math.Clamp((c0 - c3) * 0.45f, -0.20f, 0.20f);
            float inhib = Clamp01(c3 * 1.25f);

            LastReadout = new WetwareReadoutSignal(true, expBias, verDrive, confDelta, inhib, ElapsedMilliseconds, meanRate);
            return LastReadout;
        }

        float ReadoutChannel(int channel)
        {
            float sum = 0f;
            int offset = channel * PopulationCount;
            for (int p = 0; p < PopulationCount; p++)
                sum += _readoutWeights[offset + p] * _lastRates[p];
            return sum;
        }

        public void ApplyExperiencedOutcome(int actionId, string memoryRecordId, bool success, float predictedChance)
        {
            if (Mode != WetwareBridgeMode.ReciprocalPlastic) return;

            float actual = success ? 1f : 0f;
            float signedSurprise = Math.Clamp(actual - Clamp01(predictedChance), -1f, 1f);
            float signedOutcome = success ? Math.Max(0.15f, signedSurprise) : Math.Min(-0.15f, signedSurprise);

            _backend.ApplyOutcome(signedOutcome);

            // Train readout & encoder weights strictly from actual experienced surprise and activity.
            float readoutLr = 0.04f * signedSurprise;
            for (int r = 0; r < ReadoutChannels; r++)
            {
                for (int p = 0; p < PopulationCount; p++)
                {
                    int idx = r * PopulationCount + p;
                    float sign = r == 3 ? -1f : 1f;
                    _readoutWeights[idx] = Math.Clamp(_readoutWeights[idx] + sign * readoutLr * (_lastRates[p] + 0.1f), -1.0f, 1.5f);
                }
            }

            float encoderLr = 0.025f * signedOutcome;
            for (int p = 0; p < PopulationCount; p++)
            {
                for (int f = 0; f < EncoderInputs; f++)
                {
                    int idx = p * EncoderInputs + f;
                    _encoderWeights[idx] = Math.Clamp(_encoderWeights[idx] + encoderLr * _lastEncodedFeatures[f], 0.02f, 1.5f);
                }
            }

            TotalPlasticityUpdates++;
            LastOutcomeActionId = actionId;
            LastOutcomeMemoryId = memoryRecordId ?? "";
            LastOutcomeDelta = signedOutcome;
        }

        public float[] CopyPopulationRates()
        {
            var copy = new float[PopulationCount];
            Array.Copy(_lastRates, copy, PopulationCount);
            return copy;
        }

        public Dictionary<string, object> ToData()
        {
            var enc = new List<object>(_encoderWeights.Length);
            for (int i = 0; i < _encoderWeights.Length; i++) enc.Add(_encoderWeights[i]);
            var read = new List<object>(_readoutWeights.Length);
            for (int i = 0; i < _readoutWeights.Length; i++) read.Add(_readoutWeights[i]);
            var feat = new List<object>(_lastEncodedFeatures.Length);
            for (int i = 0; i < _lastEncodedFeatures.Length; i++) feat.Add(_lastEncodedFeatures[i]);

            return new Dictionary<string, object>
            {
                { "schemaVersion", SchemaVersion },
                { "ownerAgentId", OwnerAgentId },
                { "ownerBirthSeed", OwnerBirthSeed },
                { "mode", (int)Mode },
                { "backendKind", (int)BackendKind },
                { "neurons", NeuronCount },
                { "partialCreditMs", PartialTimeCreditMs },
                { "totalStepsMs", TotalStepsMs },
                { "totalWorldTicks", TotalWorldTicks },
                { "totalSpikes", TotalSpikes },
                { "plasticityUpdates", TotalPlasticityUpdates },
                { "lastOutcomeActionId", LastOutcomeActionId },
                { "lastOutcomeMemoryId", LastOutcomeMemoryId ?? "" },
                { "lastOutcomeDelta", LastOutcomeDelta },
                { "shamState", (int)_shamState },
                { "encoderWeights", enc },
                { "readoutWeights", read },
                { "lastFeatures", feat },
                { "backendStateB64", Convert.ToBase64String(_backend.CaptureState()) }
            };
        }

        public static ReciprocalWetwareBridge FromData(Dictionary<string, object> data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            int schema = data.TryGetValue("schemaVersion", out object sv) ? MiniJson.AsInt(sv) : CurrentSchemaVersion;
            if (schema != CurrentSchemaVersion)
                throw new InvalidDataException("Unsupported reciprocal wetware bridge schema version.");

            string ownerId = MiniJson.AsString(data["ownerAgentId"]);
            int birthSeed = MiniJson.AsInt(data["ownerBirthSeed"]);
            var mode = (WetwareBridgeMode)MiniJson.AsInt(data["mode"]);
            var backendKind = data.TryGetValue("backendKind", out object bk)
                ? (WetwareBackendKind)MiniJson.AsInt(bk)
                : WetwareBackendKind.SyntheticLattice;
            int shamState = data.TryGetValue("shamState", out object sh) ? MiniJson.AsInt(sh) : (birthSeed ^ 0x51A0999);
            byte[] rawBackend = Convert.FromBase64String(MiniJson.AsString(data["backendStateB64"]));
            INeuralSubstrateBackend backend = backendKind == WetwareBackendKind.SyntheticLattice
                ? (INeuralSubstrateBackend)SyntheticWetwareBackend.RestoreState(rawBackend)
                : ConnectomeSubstrateBackend.RestoreState(rawBackend);

            var bridge = new ReciprocalWetwareBridge(ownerId, birthSeed, mode, backendKind, backend, (uint)shamState)
            {
                PartialTimeCreditMs = data.TryGetValue("partialCreditMs", out object pc) ? Convert.ToDouble(pc, CultureInfo.InvariantCulture) : 0.0,
                TotalStepsMs = data.TryGetValue("totalStepsMs", out object ts) ? Convert.ToInt64(ts, CultureInfo.InvariantCulture) : 0L,
                TotalWorldTicks = data.TryGetValue("totalWorldTicks", out object tw) ? Convert.ToInt64(tw, CultureInfo.InvariantCulture) : 0L,
                TotalSpikes = data.TryGetValue("totalSpikes", out object sp) ? Convert.ToInt64(sp, CultureInfo.InvariantCulture) : 0L,
                TotalPlasticityUpdates = data.TryGetValue("plasticityUpdates", out object pu) ? MiniJson.AsInt(pu) : 0,
                LastOutcomeActionId = data.TryGetValue("lastOutcomeActionId", out object la) ? MiniJson.AsInt(la) : -1,
                LastOutcomeMemoryId = data.TryGetValue("lastOutcomeMemoryId", out object lm) ? MiniJson.AsString(lm) : "",
                LastOutcomeDelta = data.TryGetValue("lastOutcomeDelta", out object ld) ? MiniJson.AsFloat(ld) : 0f
            };

            if (data.TryGetValue("encoderWeights", out object encObj) && encObj != null)
            {
                var rows = MiniJson.AsArray(encObj);
                for (int i = 0; i < Math.Min(bridge._encoderWeights.Length, rows.Count); i++)
                    bridge._encoderWeights[i] = MiniJson.AsFloat(rows[i]);
            }
            if (data.TryGetValue("readoutWeights", out object readObj) && readObj != null)
            {
                var rows = MiniJson.AsArray(readObj);
                for (int i = 0; i < Math.Min(bridge._readoutWeights.Length, rows.Count); i++)
                    bridge._readoutWeights[i] = MiniJson.AsFloat(rows[i]);
            }
            if (data.TryGetValue("lastFeatures", out object featObj) && featObj != null)
            {
                var rows = MiniJson.AsArray(featObj);
                for (int i = 0; i < Math.Min(bridge._lastEncodedFeatures.Length, rows.Count); i++)
                    bridge._lastEncodedFeatures[i] = MiniJson.AsFloat(rows[i]);
            }
            return bridge;
        }

        float NextShamFloat()
        {
            uint x = _shamState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _shamState = x == 0u ? 1u : x;
            return (_shamState & 0x00FFFFFFu) / 16777216f;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
