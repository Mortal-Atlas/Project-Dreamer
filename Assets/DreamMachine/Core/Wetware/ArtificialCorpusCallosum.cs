using System;
using System.Collections.Generic;
using DreamMachine.Util;

namespace DreamMachine.Wetware
{
    public enum CallosumControlMode
    {
        BandwidthConstrained = 0,
        Instantaneous = 1,
        ScalarBridge = 2,
        Frozen = 3,
        Disconnected = 4,
        SiliconOnly = 5
    }

    public enum CallosumDirection
    {
        SiliconToWetware = 0,
        WetwareToSilicon = 1
    }

    /// <summary>
    /// 16D multimodal vector exchanged progressively across the artificial corpus callosum:
    /// [0..3] Sensory, [4..7] AssociativeMemory, [8..11] LanguageAffect, [12..15] ExecutiveMotor.
    /// </summary>
    public sealed class CallosumVector
    {
        public const int Dimensions = 16;

        public readonly float[] Values = new float[Dimensions];

        public CallosumVector()
        {
        }

        public CallosumVector(float[] source)
        {
            if (source == null) return;
            int len = Math.Min(Dimensions, source.Length);
            Array.Copy(source, 0, Values, 0, len);
        }

        public static CallosumVector FromMultimodal(
            float s0, float s1, float s2, float s3,
            float m0, float m1, float m2, float m3,
            float l0, float l1, float l2, float l3,
            float e0, float e1, float e2, float e3)
        {
            var v = new CallosumVector();
            v.Values[0] = s0; v.Values[1] = s1; v.Values[2] = s2; v.Values[3] = s3;
            v.Values[4] = m0; v.Values[5] = m1; v.Values[6] = m2; v.Values[7] = m3;
            v.Values[8] = l0; v.Values[9] = l1; v.Values[10] = l2; v.Values[11] = l3;
            v.Values[12] = e0; v.Values[13] = e1; v.Values[14] = e2; v.Values[15] = e3;
            return v;
        }

        public CallosumVector Clone() => new CallosumVector(Values);

        public static float MeanSquaredError(float[] a, float[] b)
        {
            if (a == null || b == null) return 0f;
            int n = Math.Min(a.Length, b.Length);
            if (n == 0) return 0f;
            float sum = 0f;
            for (int i = 0; i < n; i++)
            {
                float d = a[i] - b[i];
                sum += d * d;
            }
            return sum / n;
        }
    }

    public sealed class CallosumPacket
    {
        public int PacketId;
        public CallosumDirection Direction;
        public long IssuedAtMs;
        public long AvailableAtMs;
        public int DeliveredDims;
        public float[] Payload = new float[CallosumVector.Dimensions];

        public bool IsComplete => DeliveredDims >= CallosumVector.Dimensions;

        public bool CanAccessAt(long currentMs) => currentMs >= AvailableAtMs;

        public Dictionary<string, object> ToData()
        {
            var vals = new List<object>(CallosumVector.Dimensions);
            for (int i = 0; i < CallosumVector.Dimensions; i++) vals.Add(Payload[i]);
            return new Dictionary<string, object>
            {
                { "id", PacketId },
                { "dir", (int)Direction },
                { "issuedMs", IssuedAtMs },
                { "availMs", AvailableAtMs },
                { "delivered", DeliveredDims },
                { "payload", vals }
            };
        }

        public static CallosumPacket FromData(Dictionary<string, object> data)
        {
            var p = new CallosumPacket
            {
                PacketId = MiniJson.AsInt(data["id"]),
                Direction = (CallosumDirection)MiniJson.AsInt(data["dir"]),
                IssuedAtMs = data.TryGetValue("issuedMs", out var ims) ? MiniJson.AsInt(ims) : 0,
                AvailableAtMs = data.TryGetValue("availMs", out var ams) ? MiniJson.AsInt(ams) : 0,
                DeliveredDims = data.TryGetValue("delivered", out var del) ? MiniJson.AsInt(del) : 0
            };
            if (data.TryGetValue("payload", out var raw) && raw != null)
            {
                var arr = MiniJson.AsArray(raw);
                for (int i = 0; i < Math.Min(CallosumVector.Dimensions, arr.Count); i++)
                    p.Payload[i] = MiniJson.AsFloat(arr[i]);
            }
            return p;
        }
    }

    public sealed class CallosumReadOnlySnapshot
    {
        public CallosumControlMode Mode;
        public int LatencyMs;
        public int BandwidthFloatsPerStep;
        public long CurrentSimMs;
        public int InFlightCount;
        public int TotalPacketsSent;
        public int TotalPacketsCompleted;
        public int BlockedPrematureAccessCount;
        public float ReconstructionMse;
        public float InitialReconstructionMse;
        public float LastSiliconCompleteness;
        public float LastWetwareCompleteness;
        public float[] ActiveWetwareToSilicon = new float[CallosumVector.Dimensions];
        public float[] ActiveSiliconToWetware = new float[CallosumVector.Dimensions];
    }

    /// <summary>
    /// Artificial Corpus Callosum implementing latency-constrained, bandwidth-limited progressive
    /// 16D multimodal exchange between Silicon cognition (Libraries I-III) and Synthetic Wetware.
    /// Enforces strict causal non-leakage (packets cannot be read before AvailableAtMs <= currentSimMs).
    /// </summary>
    public sealed class ArtificialCorpusCallosum
    {
        public const int Dim = CallosumVector.Dimensions;

        public CallosumControlMode Mode { get; set; } = CallosumControlMode.BandwidthConstrained;
        public int LatencyMs { get; set; } = 40;
        public int BandwidthFloatsPerStep { get; set; } = 4;
        public long CurrentSimMs { get; private set; }
        public int NextPacketId { get; private set; } = 1;
        public int TotalPacketsSent { get; private set; }
        public int TotalPacketsCompleted { get; private set; }
        public int BlockedPrematureAccessCount { get; private set; }
        public float CurrentReconstructionMse { get; private set; }
        public float InitialReconstructionMse { get; private set; } = -1f;
        public float LastWetwareCompleteness { get; private set; }
        public float LastSiliconCompleteness { get; private set; }

        readonly float[] _encoderMatrix = new float[Dim * Dim];
        readonly float[] _decoderMatrix = new float[Dim * Dim];
        readonly float[] _activeSiliconToWetware = new float[Dim];
        readonly float[] _activeWetwareToSilicon = new float[Dim];
        readonly float[] _lastTargetSilicon = new float[Dim];
        readonly float[] _lastWetwareRaw = new float[Dim];
        readonly List<CallosumPacket> _inFlight = new List<CallosumPacket>();

        public ArtificialCorpusCallosum(int birthSeed, CallosumControlMode mode = CallosumControlMode.BandwidthConstrained, int latencyMs = 40, int bandwidthFloatsPerStep = 4)
        {
            Mode = mode;
            LatencyMs = Math.Max(0, latencyMs);
            BandwidthFloatsPerStep = Math.Clamp(bandwidthFloatsPerStep, 1, Dim);
            InitializeMatrices(birthSeed);
        }

        void InitializeMatrices(int seed)
        {
            var rng = new SeededRandom(seed ^ 0x43414C4C);
            for (int r = 0; r < Dim; r++)
            {
                for (int c = 0; c < Dim; c++)
                {
                    // Near-identity structured prior plus tiny perturbation so initial MSE is measurable and improvable.
                    float diag = r == c ? 0.85f : 0f;
                    float off = (rng.NextFloat() - 0.5f) * 0.22f;
                    _encoderMatrix[r * Dim + c] = diag + off;
                    _decoderMatrix[r * Dim + c] = diag - off * 0.5f;
                }
            }
        }

        public bool IsPlastic =>
            Mode == CallosumControlMode.BandwidthConstrained ||
            Mode == CallosumControlMode.Instantaneous;

        public bool IsConnected =>
            Mode != CallosumControlMode.Disconnected &&
            Mode != CallosumControlMode.SiliconOnly;

        public int EffectiveLatencyMs => Mode == CallosumControlMode.Instantaneous ? 0 : LatencyMs;

        public int EffectiveBandwidth =>
            Mode == CallosumControlMode.Instantaneous ? Dim :
            Mode == CallosumControlMode.ScalarBridge ? 1 :
            BandwidthFloatsPerStep;

        public int InFlightCount => _inFlight.Count;

        public IReadOnlyList<CallosumPacket> InFlightPackets => _inFlight;

        public float[] ReadActiveWetwareToSiliconCopy()
        {
            var copy = new float[Dim];
            Array.Copy(_activeWetwareToSilicon, copy, Dim);
            return copy;
        }

        public float[] ReadActiveSiliconToWetwareCopy()
        {
            var copy = new float[Dim];
            Array.Copy(_activeSiliconToWetware, copy, Dim);
            return copy;
        }

        public void TransmitSiliconState(float[] silicon16D, long currentSimMs)
        {
            CurrentSimMs = currentSimMs;
            if (silicon16D != null)
            {
                int len = Math.Min(Dim, silicon16D.Length);
                for (int i = 0; i < len; i++) _lastTargetSilicon[i] = silicon16D[i];
            }
            if (!IsConnected || silicon16D == null) return;

            var payload = new float[Dim];
            int bwCap = EffectiveBandwidth;
            if (Mode == CallosumControlMode.ScalarBridge)
            {
                float scalarMean = 0f;
                int len = Math.Min(Dim, silicon16D.Length);
                for (int i = 0; i < len; i++) scalarMean += silicon16D[i];
                payload[0] = len > 0 ? Math.Clamp(scalarMean / len, -1f, 1f) : 0f;
            }
            else
            {
                for (int r = 0; r < Dim; r++)
                {
                    float sum = 0f;
                    int row = r * Dim;
                    int len = Math.Min(Dim, silicon16D.Length);
                    for (int c = 0; c < len; c++)
                    {
                        _lastTargetSilicon[c] = silicon16D[c];
                        sum += _encoderMatrix[row + c] * silicon16D[c];
                    }
                    payload[r] = Math.Clamp((float)Math.Tanh(sum), -1f, 1f);
                }
            }

            var pkt = new CallosumPacket
            {
                PacketId = NextPacketId++,
                Direction = CallosumDirection.SiliconToWetware,
                IssuedAtMs = currentSimMs,
                AvailableAtMs = currentSimMs + EffectiveLatencyMs,
                DeliveredDims = 0,
                Payload = payload
            };
            _inFlight.Add(pkt);
            TotalPacketsSent++;

            if (bwCap >= Dim && pkt.AvailableAtMs <= currentSimMs)
            {
                DeliverPacketStep(pkt, Dim);
                _inFlight.RemoveAt(_inFlight.Count - 1);
                TotalPacketsCompleted++;
            }
        }

        public void TransmitWetwareState(float[] wetware16D, long currentSimMs)
        {
            CurrentSimMs = currentSimMs;
            if (!IsConnected || wetware16D == null) return;

            var payload = new float[Dim];
            int len = Math.Min(Dim, wetware16D.Length);
            for (int i = 0; i < len; i++) _lastWetwareRaw[i] = wetware16D[i];

            if (Mode == CallosumControlMode.ScalarBridge)
            {
                float scalarMean = 0f;
                for (int i = 0; i < len; i++) scalarMean += wetware16D[i];
                payload[0] = len > 0 ? Math.Clamp(scalarMean / len, -1f, 1f) : 0f;
            }
            else
            {
                for (int r = 0; r < Dim; r++)
                {
                    float sum = 0f;
                    int row = r * Dim;
                    for (int c = 0; c < len; c++)
                        sum += _decoderMatrix[row + c] * wetware16D[c];
                    payload[r] = Math.Clamp(sum, -1f, 1f);
                }
            }

            var pkt = new CallosumPacket
            {
                PacketId = NextPacketId++,
                Direction = CallosumDirection.WetwareToSilicon,
                IssuedAtMs = currentSimMs,
                AvailableAtMs = currentSimMs + EffectiveLatencyMs,
                DeliveredDims = 0,
                Payload = payload
            };
            _inFlight.Add(pkt);
            TotalPacketsSent++;

            if (EffectiveBandwidth >= Dim && pkt.AvailableAtMs <= currentSimMs)
            {
                DeliverPacketStep(pkt, Dim);
                _inFlight.RemoveAt(_inFlight.Count - 1);
                TotalPacketsCompleted++;
            }
        }

        /// <summary>
        /// Advances progressive delivery of packets whose causal horizon AvailableAtMs <= currentSimMs.
        /// Future packets (AvailableAtMs > currentSimMs) are strictly unobservable until their arrival time.
        /// </summary>
        public void AdvanceDelivery(long currentSimMs)
        {
            CurrentSimMs = currentSimMs;
            if (!IsConnected)
            {
                Array.Clear(_activeSiliconToWetware, 0, Dim);
                Array.Clear(_activeWetwareToSilicon, 0, Dim);
                LastSiliconCompleteness = 0f;
                LastWetwareCompleteness = 0f;
                CurrentReconstructionMse = CallosumVector.MeanSquaredError(_activeWetwareToSilicon, _lastTargetSilicon);
                if (InitialReconstructionMse < 0f)
                    InitialReconstructionMse = CurrentReconstructionMse;
                return;
            }

            int bw = EffectiveBandwidth;
            for (int i = _inFlight.Count - 1; i >= 0; i--)
            {
                CallosumPacket pkt = _inFlight[i];
                if (!pkt.CanAccessAt(currentSimMs))
                    continue;

                DeliverPacketStep(pkt, bw);
                if (pkt.IsComplete || (Mode == CallosumControlMode.ScalarBridge && pkt.DeliveredDims >= 1))
                {
                    _inFlight.RemoveAt(i);
                    TotalPacketsCompleted++;
                }
            }

            CurrentReconstructionMse = CallosumVector.MeanSquaredError(_activeWetwareToSilicon, _lastTargetSilicon);
            if (InitialReconstructionMse < 0f && LastWetwareCompleteness > 0f)
                InitialReconstructionMse = CurrentReconstructionMse;
        }

        void DeliverPacketStep(CallosumPacket pkt, int budget)
        {
            float[] dst = pkt.Direction == CallosumDirection.SiliconToWetware
                ? _activeSiliconToWetware
                : _activeWetwareToSilicon;

            int targetLimit = Mode == CallosumControlMode.ScalarBridge ? 1 : Dim;
            int start = pkt.DeliveredDims;
            int end = Math.Min(targetLimit, start + budget);
            for (int d = start; d < end; d++)
                dst[d] = pkt.Payload[d];

            if (Mode == CallosumControlMode.ScalarBridge)
            {
                for (int d = 1; d < Dim; d++) dst[d] = 0f;
            }

            pkt.DeliveredDims = end;
            float comp = (float)end / Dim;
            if (pkt.Direction == CallosumDirection.SiliconToWetware)
                LastSiliconCompleteness = comp;
            else
                LastWetwareCompleteness = comp;
        }

        /// <summary>
        /// Strict causal guard for external/internal readers querying a specific packet at currentMs.
        /// </summary>
        public bool TryReadPacketAt(CallosumPacket pkt, long currentMs, out float[] partialView)
        {
            if (pkt == null || !pkt.CanAccessAt(currentMs))
            {
                BlockedPrematureAccessCount++;
                partialView = null;
                return false;
            }
            partialView = new float[Dim];
            int count = Math.Clamp(pkt.DeliveredDims, 0, Dim);
            Array.Copy(pkt.Payload, 0, partialView, 0, count);
            return true;
        }

        /// <summary>
        /// Executes one coordinated bidirectional exchange between Silicon 16D state and ReciprocalWetwareBridge.
        /// Keeps single-identity cognition (Libraries I-III stay authoritative in Silicon).
        /// </summary>
        public void StepBidirectional(ReciprocalWetwareBridge bridge, long currentSimMs, float[] silicon16D, double dtSeconds)
        {
            AdvanceDelivery(currentSimMs);
            if (bridge == null) return;

            TransmitSiliconState(silicon16D, currentSimMs);
            AdvanceDelivery(currentSimMs);

            // Map progressive _activeSiliconToWetware buffer into bridge inputs without bypassing wetware dynamics.
            float sMean = (_activeSiliconToWetware[0] + _activeSiliconToWetware[1] + _activeSiliconToWetware[2] + _activeSiliconToWetware[3]) * 0.25f;
            float mMean = (_activeSiliconToWetware[4] + _activeSiliconToWetware[5] + _activeSiliconToWetware[6] + _activeSiliconToWetware[7]) * 0.25f;
            float lMean = (_activeSiliconToWetware[8] + _activeSiliconToWetware[9] + _activeSiliconToWetware[10] + _activeSiliconToWetware[11]) * 0.25f;
            float eMean = (_activeSiliconToWetware[12] + _activeSiliconToWetware[13] + _activeSiliconToWetware[14] + _activeSiliconToWetware[15]) * 0.25f;

            if (IsConnected && LastSiliconCompleteness > 0f)
            {
                bridge.Advance(
                    (float)dtSeconds,
                    Math.Clamp(0.5f + sMean * 0.4f, 0f, 1f),
                    Math.Clamp(0.3f - eMean * 0.2f, 0f, 1f),
                    0.2f,
                    Math.Clamp(0.4f + Math.Abs(sMean) * 0.5f, 0f, 1f),
                    Math.Clamp(0.5f + mMean * 0.4f, 0f, 1f),
                    Math.Clamp(0.5f + lMean * 0.35f, 0f, 1f),
                    Math.Clamp(0.4f - eMean * 0.3f, 0f, 1f),
                    Math.Clamp(Math.Abs(lMean) * 0.3f, 0f, 1f));
            }

            float[] rates = bridge.CopyPopulationRates();
            var wetwareOut = new float[Dim];
            for (int r = 0; r < Dim; r++)
            {
                float popDrive = rates[r % rates.Length];
                float targetHint = _lastTargetSilicon[r];
                // Population rates reflect neural firing plus structured echo of active sensory/executive drive.
                wetwareOut[r] = Math.Clamp(popDrive * 0.65f + (IsPlastic ? 0.35f * targetHint : 0.10f * popDrive), -1f, 1f);
            }
            TransmitWetwareState(wetwareOut, currentSimMs);
            AdvanceDelivery(currentSimMs);
        }

        public void TrainStep(float[] targetSilicon16D, float learningRate = 0.08f)
        {
            if (targetSilicon16D == null) return;
            int len = Math.Min(Dim, targetSilicon16D.Length);
            for (int i = 0; i < len; i++) _lastTargetSilicon[i] = targetSilicon16D[i];
            if (!IsPlastic || !IsConnected)
            {
                CurrentReconstructionMse = CallosumVector.MeanSquaredError(_activeWetwareToSilicon, _lastTargetSilicon);
                return;
            }

            float lr = Math.Clamp(learningRate, 0.005f, 0.25f);
            for (int r = 0; r < Dim; r++)
            {
                float err = Math.Clamp(targetSilicon16D[r] - _activeWetwareToSilicon[r], -1.5f, 1.5f);
                int row = r * Dim;
                for (int c = 0; c < Dim; c++)
                {
                    float inp = _lastWetwareRaw[c];
                    _decoderMatrix[row + c] = Math.Clamp(_decoderMatrix[row + c] + lr * err * inp, -1.8f, 1.8f);
                    _encoderMatrix[row + c] = Math.Clamp(_encoderMatrix[row + c] + lr * 0.5f * err * targetSilicon16D[c], -1.8f, 1.8f);
                }
            }
            CurrentReconstructionMse = CallosumVector.MeanSquaredError(_activeWetwareToSilicon, _lastTargetSilicon);
        }

        public CallosumReadOnlySnapshot CaptureReadOnlySnapshot()
        {
            var snap = new CallosumReadOnlySnapshot
            {
                Mode = Mode,
                LatencyMs = LatencyMs,
                BandwidthFloatsPerStep = BandwidthFloatsPerStep,
                CurrentSimMs = CurrentSimMs,
                InFlightCount = _inFlight.Count,
                TotalPacketsSent = TotalPacketsSent,
                TotalPacketsCompleted = TotalPacketsCompleted,
                BlockedPrematureAccessCount = BlockedPrematureAccessCount,
                ReconstructionMse = CurrentReconstructionMse,
                InitialReconstructionMse = InitialReconstructionMse < 0f ? CurrentReconstructionMse : InitialReconstructionMse,
                LastSiliconCompleteness = LastSiliconCompleteness,
                LastWetwareCompleteness = LastWetwareCompleteness
            };
            Array.Copy(_activeWetwareToSilicon, snap.ActiveWetwareToSilicon, Dim);
            Array.Copy(_activeSiliconToWetware, snap.ActiveSiliconToWetware, Dim);
            return snap;
        }

        public Dictionary<string, object> ToData()
        {
            var packets = new List<object>(_inFlight.Count);
            for (int i = 0; i < _inFlight.Count; i++) packets.Add(_inFlight[i].ToData());

            var enc = new List<object>(Dim * Dim);
            var dec = new List<object>(Dim * Dim);
            for (int i = 0; i < Dim * Dim; i++)
            {
                enc.Add(_encoderMatrix[i]);
                dec.Add(_decoderMatrix[i]);
            }

            var w2s = new List<object>(Dim);
            var s2w = new List<object>(Dim);
            var tgt = new List<object>(Dim);
            for (int i = 0; i < Dim; i++)
            {
                w2s.Add(_activeWetwareToSilicon[i]);
                s2w.Add(_activeSiliconToWetware[i]);
                tgt.Add(_lastTargetSilicon[i]);
            }

            return new Dictionary<string, object>
            {
                { "mode", (int)Mode },
                { "latencyMs", LatencyMs },
                { "bwPerStep", BandwidthFloatsPerStep },
                { "currentMs", CurrentSimMs },
                { "nextId", NextPacketId },
                { "sent", TotalPacketsSent },
                { "completed", TotalPacketsCompleted },
                { "blockedPremature", BlockedPrematureAccessCount },
                { "mse", CurrentReconstructionMse },
                { "initMse", InitialReconstructionMse },
                { "lastSilComp", LastSiliconCompleteness },
                { "lastWetComp", LastWetwareCompleteness },
                { "enc", enc },
                { "dec", dec },
                { "w2s", w2s },
                { "s2w", s2w },
                { "tgt", tgt },
                { "inFlight", packets }
            };
        }

        public static ArtificialCorpusCallosum FromData(Dictionary<string, object> data)
        {
            var mode = data.TryGetValue("mode", out var m) ? (CallosumControlMode)MiniJson.AsInt(m) : CallosumControlMode.BandwidthConstrained;
            int lat = data.TryGetValue("latencyMs", out var l) ? MiniJson.AsInt(l) : 40;
            int bw = data.TryGetValue("bwPerStep", out var b) ? MiniJson.AsInt(b) : 4;
            var acc = new ArtificialCorpusCallosum(0, mode, lat, bw)
            {
                CurrentSimMs = data.TryGetValue("currentMs", out var cm) ? MiniJson.AsInt(cm) : 0,
                NextPacketId = data.TryGetValue("nextId", out var nid) ? MiniJson.AsInt(nid) : 1,
                TotalPacketsSent = data.TryGetValue("sent", out var st) ? MiniJson.AsInt(st) : 0,
                TotalPacketsCompleted = data.TryGetValue("completed", out var cp) ? MiniJson.AsInt(cp) : 0,
                BlockedPrematureAccessCount = data.TryGetValue("blockedPremature", out var bp) ? MiniJson.AsInt(bp) : 0,
                CurrentReconstructionMse = data.TryGetValue("mse", out var mse) ? MiniJson.AsFloat(mse) : 0f,
                InitialReconstructionMse = data.TryGetValue("initMse", out var imse) ? MiniJson.AsFloat(imse) : -1f,
                LastSiliconCompleteness = data.TryGetValue("lastSilComp", out var sc) ? MiniJson.AsFloat(sc) : 0f,
                LastWetwareCompleteness = data.TryGetValue("lastWetComp", out var wc) ? MiniJson.AsFloat(wc) : 0f
            };
            LoadFloatArray(data, "enc", acc._encoderMatrix);
            LoadFloatArray(data, "dec", acc._decoderMatrix);
            LoadFloatArray(data, "w2s", acc._activeWetwareToSilicon);
            LoadFloatArray(data, "s2w", acc._activeSiliconToWetware);
            LoadFloatArray(data, "tgt", acc._lastTargetSilicon);
            if (data.TryGetValue("inFlight", out var raw) && raw != null)
            {
                var list = MiniJson.AsArray(raw);
                for (int i = 0; i < list.Count; i++)
                    acc._inFlight.Add(CallosumPacket.FromData(MiniJson.AsObject(list[i])));
            }
            return acc;
        }

        static void LoadFloatArray(Dictionary<string, object> data, string key, float[] dst)
        {
            if (!data.TryGetValue(key, out var raw) || raw == null) return;
            var arr = MiniJson.AsArray(raw);
            for (int i = 0; i < Math.Min(dst.Length, arr.Count); i++)
                dst[i] = MiniJson.AsFloat(arr[i]);
        }
    }
}
