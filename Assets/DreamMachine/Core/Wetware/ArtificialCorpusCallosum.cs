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

    public enum CallosumRepresentationProfile
    {
        Baseline16D = 16,
        Multimodal40D = 40
    }

    /// <summary>
    /// Multimodal representation vector exchanged across the artificial corpus callosum.
    /// Baseline16D: Sensory[0..3], AssociativeMemory[4..7], LanguageAffect[8..11], ExecutiveMotor[12..15].
    /// Multimodal40D: Visual[0..7], Auditory[8..15], Spatial[16..23], Semantic[24..31], Sensorimotor[32..39].
    /// </summary>
    public sealed class CallosumVector
    {
        public const int Dimensions = 16;
        public const int ExtendedDimensions = 40;

        public readonly float[] Values;

        public int Length => Values.Length;

        public CallosumVector() : this(Dimensions)
        {
        }

        public CallosumVector(int dimensions)
        {
            Values = new float[Math.Clamp(dimensions, Dimensions, ExtendedDimensions)];
        }

        public CallosumVector(float[] source)
        {
            if (source == null || source.Length == 0)
            {
                Values = new float[Dimensions];
                return;
            }
            int len = source.Length <= Dimensions ? Dimensions : ExtendedDimensions;
            Values = new float[len];
            Array.Copy(source, 0, Values, 0, Math.Min(len, source.Length));
        }

        public static CallosumVector FromMultimodal(
            float s0, float s1, float s2, float s3,
            float m0, float m1, float m2, float m3,
            float l0, float l1, float l2, float l3,
            float e0, float e1, float e2, float e3)
        {
            var v = new CallosumVector(Dimensions);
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
        public int PacketId { get; internal set; }
        public string RepresentationId { get; internal set; } = "";
        public CallosumDirection Direction { get; internal set; }
        public long IssuedAtMs { get; internal set; }
        public long AvailableAtMs { get; internal set; }
        public int DeliveredDims { get; internal set; }
        public int TotalDims { get; internal set; } = CallosumVector.Dimensions;

        readonly float[] _payload;

        internal CallosumPacket(int dimensions)
        {
            TotalDims = Math.Clamp(dimensions, 1, CallosumVector.ExtendedDimensions);
            _payload = new float[TotalDims];
        }

        internal CallosumPacket(float[] payloadCopy, int dimensions)
        {
            TotalDims = Math.Clamp(dimensions, 1, CallosumVector.ExtendedDimensions);
            _payload = new float[TotalDims];
            if (payloadCopy != null)
                Array.Copy(payloadCopy, 0, _payload, 0, Math.Min(TotalDims, payloadCopy.Length));
        }

        public bool IsComplete => DeliveredDims >= TotalDims;

        public bool CanAccessAt(long currentMs) => currentMs >= AvailableAtMs;

        internal float ReadDeliveredDimension(int index)
        {
            if (index < 0 || index >= DeliveredDims || index >= _payload.Length) return 0f;
            return _payload[index];
        }

        internal bool TryDeliverOneChunk(int maxAllowedDim, out int deliveredIndex, out float value)
        {
            int cap = Math.Min(TotalDims, maxAllowedDim);
            if (DeliveredDims >= cap)
            {
                deliveredIndex = -1;
                value = 0f;
                return false;
            }
            deliveredIndex = DeliveredDims;
            value = _payload[deliveredIndex];
            DeliveredDims++;
            return true;
        }

        internal bool TryCopyDeliveredPrefix(long currentMs, out float[] deliveredOnly)
        {
            if (!CanAccessAt(currentMs) || DeliveredDims <= 0)
            {
                deliveredOnly = null;
                return false;
            }
            deliveredOnly = new float[TotalDims];
            Array.Copy(_payload, 0, deliveredOnly, 0, Math.Min(DeliveredDims, TotalDims));
            return true;
        }

        public Dictionary<string, object> ToData()
        {
            var vals = new List<object>(TotalDims);
            for (int i = 0; i < TotalDims; i++) vals.Add(_payload[i]);
            return new Dictionary<string, object>
            {
                { "id", PacketId },
                { "repId", RepresentationId ?? "" },
                { "dir", (int)Direction },
                { "issuedMs", IssuedAtMs },
                { "availMs", AvailableAtMs },
                { "delivered", DeliveredDims },
                { "totalDims", TotalDims },
                { "payload", vals }
            };
        }

        public static CallosumPacket FromData(Dictionary<string, object> data)
        {
            int total = data.TryGetValue("totalDims", out var td) ? MiniJson.AsInt(td) : CallosumVector.Dimensions;
            var p = new CallosumPacket(total)
            {
                PacketId = MiniJson.AsInt(data["id"]),
                RepresentationId = data.TryGetValue("repId", out var rid) ? MiniJson.AsString(rid) : "",
                Direction = (CallosumDirection)MiniJson.AsInt(data["dir"]),
                IssuedAtMs = data.TryGetValue("issuedMs", out var ims) ? Convert.ToInt64(ims) : 0L,
                AvailableAtMs = data.TryGetValue("availMs", out var ams) ? Convert.ToInt64(ams) : 0L,
                DeliveredDims = data.TryGetValue("delivered", out var del) ? MiniJson.AsInt(del) : 0
            };
            if (data.TryGetValue("payload", out var raw) && raw != null)
            {
                var arr = MiniJson.AsArray(raw);
                for (int i = 0; i < Math.Min(p.TotalDims, arr.Count); i++)
                    p._payload[i] = MiniJson.AsFloat(arr[i]);
            }
            p.DeliveredDims = Math.Clamp(p.DeliveredDims, 0, p.TotalDims);
            return p;
        }
    }

    public sealed class CallosumReadOnlySnapshot
    {
        public CallosumControlMode Mode;
        public CallosumRepresentationProfile Profile;
        public int Dimensions;
        public int LatencyMs;
        public int BandwidthFloatsPerStep;
        public long CurrentSimMs;
        public int S2WQueueDepth;
        public int W2SQueueDepth;
        public int InFlightCount;
        public int MaxQueueDepth;
        public int TotalPacketsSent;
        public int TotalPacketsCompleted;
        public int BackpressureDropCount;
        public int BlockedPrematureAccessCount;
        public float AvailableS2WCredit;
        public float AvailableW2SCredit;
        public float ReconstructionMse;
        public float InitialReconstructionMse;
        public float LastSiliconCompleteness;
        public float LastWetwareCompleteness;
        public string ActiveS2WRepresentationId = "";
        public string ActiveW2SRepresentationId = "";
        public float[] ActiveWetwareToSilicon = Array.Empty<float>();
        public float[] ActiveSiliconToWetware = Array.Empty<float>();
    }

    /// <summary>
    /// Artificial Corpus Callosum implementing causally strict, aggregate-bandwidth-limited,
    /// independent-directional progressive multimodal exchange between Silicon cognition (Libraries I-III)
    /// and Synthetic Wetware. Zero target-value shortcuts: wetware outputs arise solely from actual neural
    /// activity plus delivered callosum drives and learned decoding weights.
    /// </summary>
    public sealed class ArtificialCorpusCallosum
    {
        public const int DefaultDim = CallosumVector.Dimensions;
        public const int StepDurationMs = 50;

        public CallosumControlMode Mode { get; set; } = CallosumControlMode.BandwidthConstrained;
        public CallosumRepresentationProfile Profile { get; }
        public int Dim { get; }

        public float DecoderAbsSum()
        {
            float sum = 0f;
            for (int i = 0; i < _decoderMatrix.Length; i++) sum += Math.Abs(_decoderMatrix[i]);
            return sum;
        }
        public int LatencyMs { get; set; } = 40;
        public int BandwidthFloatsPerStep { get; set; } = 4;
        public int MaxQueueDepth { get; set; } = 16;
        public long CurrentSimMs { get; private set; }
        public int NextPacketId { get; private set; } = 1;
        public int TotalPacketsSent { get; private set; }
        public int TotalPacketsCompleted { get; private set; }
        public int BackpressureDropCount { get; private set; }
        public int BlockedPrematureAccessCount { get; private set; }
        public float CurrentReconstructionMse { get; private set; }
        public float InitialReconstructionMse { get; private set; } = -1f;
        public float LastWetwareCompleteness { get; private set; }
        public float LastSiliconCompleteness { get; private set; }
        public string ActiveS2WRepresentationId { get; private set; } = "";
        public string ActiveW2SRepresentationId { get; private set; } = "";

        readonly float[] _encoderMatrix;
        readonly float[] _decoderMatrix;
        readonly float[] _wetwareProjectionMatrix;
        readonly float[] _activeSiliconToWetware;
        readonly float[] _activeWetwareToSilicon;
        readonly float[] _wetwareSustainedTrace;
        readonly float[] _lastMeasuredTarget;
        readonly float[] _lastWetwareRaw;
        readonly List<CallosumPacket> _s2wQueue = new List<CallosumPacket>();
        readonly List<CallosumPacket> _w2sQueue = new List<CallosumPacket>();

        long _lastCreditSimMs = -1L;
        float _s2wCredit;
        float _w2sCredit;
        int _s2wActivePacketId = -1;
        int _w2sActivePacketId = -1;

        public ArtificialCorpusCallosum(
            int birthSeed,
            CallosumControlMode mode = CallosumControlMode.BandwidthConstrained,
            int latencyMs = 40,
            int bandwidthFloatsPerStep = 4,
            CallosumRepresentationProfile profile = CallosumRepresentationProfile.Baseline16D)
        {
            Profile = profile;
            Dim = (int)profile;
            Mode = mode;
            LatencyMs = Math.Max(0, latencyMs);
            BandwidthFloatsPerStep = Math.Clamp(bandwidthFloatsPerStep, 1, Dim);

            _encoderMatrix = new float[Dim * Dim];
            _decoderMatrix = new float[Dim * Dim];
            _wetwareProjectionMatrix = new float[Dim * Dim];
            _activeSiliconToWetware = new float[Dim];
            _activeWetwareToSilicon = new float[Dim];
            _wetwareSustainedTrace = new float[Dim];
            _lastMeasuredTarget = new float[Dim];
            _lastWetwareRaw = new float[Dim];

            InitializeMatrices(birthSeed);
        }

        void InitializeMatrices(int seed)
        {
            var rng = new SeededRandom(seed ^ 0x43414C4C);
            for (int r = 0; r < Dim; r++)
            {
                for (int c = 0; c < Dim; c++)
                {
                    float diag = r == c ? 0.25f : 0f;
                    float off = (rng.NextFloat() - 0.5f) * 0.32f;
                    _encoderMatrix[r * Dim + c] = diag + off;
                    _decoderMatrix[r * Dim + c] = diag - off * 0.5f;
                    _wetwareProjectionMatrix[r * Dim + c] = (r == c ? 0.30f : 0f) + (rng.NextFloat() - 0.5f) * 0.20f;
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

        public int S2WQueueDepth => _s2wQueue.Count;
        public int W2SQueueDepth => _w2sQueue.Count;
        public int InFlightCount => _s2wQueue.Count + _w2sQueue.Count;

        public IReadOnlyList<CallosumPacket> InFlightPackets
        {
            get
            {
                var combined = new List<CallosumPacket>(_s2wQueue.Count + _w2sQueue.Count);
                combined.AddRange(_s2wQueue);
                combined.AddRange(_w2sQueue);
                return combined;
            }
        }

        public IReadOnlyList<CallosumPacket> SiliconToWetwareQueue => _s2wQueue;
        public IReadOnlyList<CallosumPacket> WetwareToSiliconQueue => _w2sQueue;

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

        public bool TransmitSiliconState(float[] siliconVec, long currentSimMs, string representationId = null)
        {
            CurrentSimMs = Math.Max(CurrentSimMs, currentSimMs);
            if (_lastCreditSimMs < 0L)
            {
                _lastCreditSimMs = currentSimMs;
                float initCredit = Mode == CallosumControlMode.Instantaneous ? Dim : EffectiveBandwidth;
                _s2wCredit = initCredit;
                _w2sCredit = initCredit;
            }

            if (siliconVec != null)
            {
                int len = Math.Min(Dim, siliconVec.Length);
                for (int i = 0; i < len; i++) _lastMeasuredTarget[i] = siliconVec[i];
            }
            if (!IsConnected || siliconVec == null) return false;

            if (_s2wQueue.Count >= MaxQueueDepth)
            {
                BackpressureDropCount++;
                return false;
            }

            var payload = new float[Dim];
            int lenVec = Math.Min(Dim, siliconVec.Length);
            if (Mode == CallosumControlMode.ScalarBridge)
            {
                float scalarMean = 0f;
                for (int i = 0; i < lenVec; i++) scalarMean += siliconVec[i];
                payload[0] = lenVec > 0 ? Math.Clamp(scalarMean / lenVec, -1f, 1f) : 0f;
            }
            else
            {
                for (int r = 0; r < Dim; r++)
                {
                    float sum = 0f;
                    int row = r * Dim;
                    for (int c = 0; c < lenVec; c++)
                        sum += _encoderMatrix[row + c] * siliconVec[c];
                    payload[r] = Math.Clamp((float)Math.Tanh(sum), -1f, 1f);
                }
            }

            int id = NextPacketId++;
            var pkt = new CallosumPacket(payload, Dim)
            {
                PacketId = id,
                RepresentationId = string.IsNullOrEmpty(representationId) ? $"s2w:{id}" : representationId,
                Direction = CallosumDirection.SiliconToWetware,
                IssuedAtMs = currentSimMs,
                AvailableAtMs = currentSimMs + EffectiveLatencyMs
            };
            _s2wQueue.Add(pkt);
            TotalPacketsSent++;
            return true;
        }

        public bool TransmitWetwareState(float[] wetwareVec, long currentSimMs, string representationId = null)
        {
            CurrentSimMs = Math.Max(CurrentSimMs, currentSimMs);
            if (_lastCreditSimMs < 0L)
            {
                _lastCreditSimMs = currentSimMs;
                float initCredit = Mode == CallosumControlMode.Instantaneous ? Dim : EffectiveBandwidth;
                _s2wCredit = initCredit;
                _w2sCredit = initCredit;
            }
            if (!IsConnected || wetwareVec == null) return false;

            if (_w2sQueue.Count >= MaxQueueDepth)
            {
                BackpressureDropCount++;
                return false;
            }

            var payload = new float[Dim];
            int lenVec = Math.Min(Dim, wetwareVec.Length);
            for (int i = 0; i < lenVec; i++) _lastWetwareRaw[i] = wetwareVec[i];

            if (Mode == CallosumControlMode.ScalarBridge)
            {
                float scalarMean = 0f;
                for (int i = 0; i < lenVec; i++) scalarMean += wetwareVec[i];
                payload[0] = lenVec > 0 ? Math.Clamp(scalarMean / lenVec, -1f, 1f) : 0f;
            }
            else
            {
                for (int r = 0; r < Dim; r++)
                {
                    float sum = 0f;
                    int row = r * Dim;
                    for (int c = 0; c < lenVec; c++)
                        sum += _decoderMatrix[row + c] * wetwareVec[c];
                    payload[r] = Math.Clamp(sum, -1f, 1f);
                }
            }

            int id = NextPacketId++;
            var pkt = new CallosumPacket(payload, Dim)
            {
                PacketId = id,
                RepresentationId = string.IsNullOrEmpty(representationId) ? $"w2s:{id}" : representationId,
                Direction = CallosumDirection.WetwareToSilicon,
                IssuedAtMs = currentSimMs,
                AvailableAtMs = currentSimMs + EffectiveLatencyMs
            };
            _w2sQueue.Add(pkt);
            TotalPacketsSent++;
            return true;
        }

        /// <summary>
        /// Advances directional FIFO queues using aggregate time-based transmission credits.
        /// Calling multiple times at the same simulated timestamp accrues zero additional credit.
        /// Delivers strictly from head-of-queue packet so aggregate bandwidth never scales with queue depth
        /// and partial chunks from unrelated packets never mix.
        /// </summary>
        public void AdvanceDelivery(long currentSimMs)
        {
            if (currentSimMs > CurrentSimMs) CurrentSimMs = currentSimMs;
            if (!IsConnected)
            {
                Array.Clear(_activeSiliconToWetware, 0, Dim);
                Array.Clear(_activeWetwareToSilicon, 0, Dim);
                LastSiliconCompleteness = 0f;
                LastWetwareCompleteness = 0f;
                CurrentReconstructionMse = CallosumVector.MeanSquaredError(_activeWetwareToSilicon, _lastMeasuredTarget);
                if (InitialReconstructionMse < 0f)
                    InitialReconstructionMse = CurrentReconstructionMse;
                return;
            }

            int bw = EffectiveBandwidth;
            if (_lastCreditSimMs < 0L)
            {
                _lastCreditSimMs = currentSimMs;
                _s2wCredit = bw;
                _w2sCredit = bw;
            }
            else if (currentSimMs > _lastCreditSimMs)
            {
                long deltaMs = currentSimMs - _lastCreditSimMs;
                _lastCreditSimMs = currentSimMs;
                float accrued = bw * (deltaMs / (float)StepDurationMs);
                _s2wCredit = Math.Min(bw, _s2wCredit + accrued);
                _w2sCredit = Math.Min(bw, _w2sCredit + accrued);
            }

            DeliverHeadOfDirectionQueue(
                _s2wQueue, currentSimMs, ref _s2wCredit,
                _activeSiliconToWetware, ref _s2wActivePacketId, isS2W: true);

            DeliverHeadOfDirectionQueue(
                _w2sQueue, currentSimMs, ref _w2sCredit,
                _activeWetwareToSilicon, ref _w2sActivePacketId, isS2W: false);

            CurrentReconstructionMse = CallosumVector.MeanSquaredError(_activeWetwareToSilicon, _lastMeasuredTarget);
            if (InitialReconstructionMse < 0f && LastWetwareCompleteness > 0f)
                InitialReconstructionMse = CurrentReconstructionMse;
        }

        void DeliverHeadOfDirectionQueue(
            List<CallosumPacket> queue,
            long currentSimMs,
            ref float credit,
            float[] stagingBuffer,
            ref int activePacketId,
            bool isS2W)
        {
            int targetLimit = Mode == CallosumControlMode.ScalarBridge ? 1 : Dim;
            int budget = (int)Math.Floor(credit + 1e-6f);
            if (budget <= 0 || queue.Count == 0) return;

            while (budget > 0 && queue.Count > 0)
            {
                CallosumPacket head = queue[0];
                if (!head.CanAccessAt(currentSimMs))
                    break; // Strict FIFO causal order at head of directional queue.

                if (activePacketId != head.PacketId)
                {
                    Array.Clear(stagingBuffer, 0, Dim);
                    activePacketId = head.PacketId;
                    if (isS2W) ActiveS2WRepresentationId = head.RepresentationId;
                    else ActiveW2SRepresentationId = head.RepresentationId;
                }

                while (budget > 0 && head.DeliveredDims < targetLimit)
                {
                    if (!head.TryDeliverOneChunk(targetLimit, out int idx, out float val))
                        break;
                    stagingBuffer[idx] = val;
                    budget--;
                    credit = Math.Max(0f, credit - 1f);
                }

                float comp = (float)head.DeliveredDims / Dim;
                if (isS2W) LastSiliconCompleteness = comp;
                else LastWetwareCompleteness = comp;

                if (head.DeliveredDims >= targetLimit)
                {
                    queue.RemoveAt(0);
                    TotalPacketsCompleted++;
                }
            }
        }

        /// <summary>
        /// Strict causal guard for external/internal readers querying a packet at currentMs.
        /// Never returns undelivered dimensions and logs premature access attempts.
        /// </summary>
        public bool TryReadPacketAt(CallosumPacket pkt, long currentMs, out float[] partialView)
        {
            if (pkt == null || !pkt.CanAccessAt(currentMs))
            {
                BlockedPrematureAccessCount++;
                partialView = null;
                return false;
            }
            if (!pkt.TryCopyDeliveredPrefix(currentMs, out partialView))
            {
                // Packet has arrived at causal horizon but 0 dims have been pushed yet; return zero-filled without exposing _payload.
                partialView = new float[pkt.TotalDims];
                return true;
            }
            return true;
        }

        /// <summary>
        /// Executes one causally valid bidirectional cycle.
        /// 1. Neural clock advances independently of callosum packet arrivals (using physiological baseline when no packet has arrived).
        /// 2. Wetware outputs are synthesized strictly from neural population rates, sustained delivered S->W trace,
        ///    and learned wetware-side matrices — zero leakage of original _lastMeasuredTarget values.
        /// </summary>
        public void StepBidirectional(
            ReciprocalWetwareBridge bridge,
            long currentSimMs,
            float[] siliconVec,
            double dtSeconds,
            string representationId = null)
        {
            AdvanceDelivery(currentSimMs);

            if (bridge != null && Mode != CallosumControlMode.SiliconOnly)
            {
                bool hasDelivered = IsConnected && LastSiliconCompleteness > 0f;
                if (hasDelivered)
                {
                    for (int d = 0; d < Dim; d++)
                        _wetwareSustainedTrace[d] = _wetwareSustainedTrace[d] * 0.35f + _activeSiliconToWetware[d] * 0.65f;
                }
                else
                {
                    for (int d = 0; d < Dim; d++)
                        _wetwareSustainedTrace[d] *= 0.85f;
                }

                // Summarize currently delivered S->W buffer (or spontaneous baseline prior to packet arrival).
                float sMean = MeanSlice(_wetwareSustainedTrace, 0, Math.Max(1, Dim / 4));
                float mMean = MeanSlice(_wetwareSustainedTrace, Dim / 4, Dim / 2);
                float lMean = MeanSlice(_wetwareSustainedTrace, Dim / 2, (3 * Dim) / 4);
                float eMean = MeanSlice(_wetwareSustainedTrace, (3 * Dim) / 4, Dim);

                bridge.Advance(
                    (float)dtSeconds,
                    hasDelivered ? Math.Clamp(0.50f + sMean * 0.40f, 0f, 1f) : 0.45f,
                    hasDelivered ? Math.Clamp(0.30f - eMean * 0.20f, 0f, 1f) : 0.25f,
                    0.20f,
                    hasDelivered ? Math.Clamp(0.40f + Math.Abs(sMean) * 0.50f, 0f, 1f) : 0.30f,
                    hasDelivered ? Math.Clamp(0.50f + mMean * 0.40f, 0f, 1f) : 0.40f,
                    hasDelivered ? Math.Clamp(0.50f + lMean * 0.35f, 0f, 1f) : 0.50f,
                    hasDelivered ? Math.Clamp(0.40f - eMean * 0.30f, 0f, 1f) : 0.35f,
                    hasDelivered ? Math.Clamp(Math.Abs(lMean) * 0.30f, 0f, 1f) : 0.15f);
            }

            if (siliconVec != null)
            {
                int len = Math.Min(Dim, siliconVec.Length);
                for (int i = 0; i < len; i++) _lastMeasuredTarget[i] = siliconVec[i];
            }

            if (bridge != null && IsConnected)
            {
                float[] rates = bridge.CopyPopulationRates();
                float expBias = bridge.LastReadout.ExplorationBias;
                float verDrive = bridge.LastReadout.VerificationDrive;
                float confDelta = bridge.LastReadout.ConfidenceDelta;
                float inhib = bridge.LastReadout.InhibitionSignal;

                var wetwareOut = new float[Dim];
                for (int r = 0; r < Dim; r++)
                {
                    float popRate = rates[r % rates.Length];
                    float mod = (r & 3) switch
                    {
                        0 => expBias,
                        1 => verDrive - 0.3f,
                        2 => confDelta,
                        _ => -inhib * 0.4f
                    };
                    float proj = 0f;
                    int row = r * Dim;
                    for (int c = 0; c < Dim; c++)
                        proj += _wetwareProjectionMatrix[row + c] * _wetwareSustainedTrace[c];

                    wetwareOut[r] = Math.Clamp((float)Math.Tanh(proj + (popRate - 0.15f) * 0.55f + mod * 0.25f), -1f, 1f);
                }

                TransmitWetwareState(wetwareOut, currentSimMs, representationId);
            }

            if (siliconVec != null)
                TransmitSiliconState(siliconVec, currentSimMs, representationId);

            // Only immediate/zero-latency packets available at currentSimMs advance using existing credit.
            AdvanceDelivery(currentSimMs);
        }

        static float MeanSlice(float[] src, int startInclusive, int endExclusive)
        {
            if (endExclusive <= startInclusive) return 0f;
            float sum = 0f;
            for (int i = startInclusive; i < endExclusive; i++) sum += src[i];
            return sum / (endExclusive - startInclusive);
        }

        public void TrainStep(float[] targetVec, float learningRate = 0.08f, string expectedRepresentationId = null)
        {
            if (targetVec == null) return;
            int len = Math.Min(Dim, targetVec.Length);
            for (int i = 0; i < len; i++) _lastMeasuredTarget[i] = targetVec[i];
            if (!IsPlastic || !IsConnected)
            {
                CurrentReconstructionMse = CallosumVector.MeanSquaredError(_activeWetwareToSilicon, _lastMeasuredTarget);
                return;
            }
            if (!string.IsNullOrEmpty(expectedRepresentationId) &&
                !string.Equals(ActiveW2SRepresentationId, expectedRepresentationId, StringComparison.Ordinal))
            {
                CurrentReconstructionMse = CallosumVector.MeanSquaredError(_activeWetwareToSilicon, _lastMeasuredTarget);
                return;
            }

            int deliveredRows = (int)Math.Floor(LastWetwareCompleteness * Dim + 1e-6f);
            if (deliveredRows <= 0)
            {
                CurrentReconstructionMse = CallosumVector.MeanSquaredError(_activeWetwareToSilicon, _lastMeasuredTarget);
                return;
            }
            float lr = Math.Clamp(learningRate, 0.002f, 0.12f);

            // True transposed gradient propagation across Decoder <- WetwareProjection <- Encoder (zero shortcutting).
            var errOut = new float[Dim];
            var gradWet = new float[Dim];
            var gradSil = new float[Dim];

            for (int r = 0; r < deliveredRows; r++)
                errOut[r] = Math.Clamp(_lastMeasuredTarget[r] - _activeWetwareToSilicon[r], -1.2f, 1.2f);

            for (int c = 0; c < Dim; c++)
            {
                float e = 0f;
                for (int r = 0; r < deliveredRows; r++)
                    e += _decoderMatrix[r * Dim + c] * errOut[r];
                float w = _lastWetwareRaw[c];
                gradWet[c] = e * Math.Max(0.15f, 1f - w * w);
            }

            for (int m = 0; m < Dim; m++)
            {
                float e = 0f;
                for (int k = 0; k < Dim; k++)
                    e += _wetwareProjectionMatrix[k * Dim + m] * gradWet[k];
                float s = _wetwareSustainedTrace[m];
                gradSil[m] = e * Math.Max(0.15f, 1f - s * s);
            }

            for (int r = 0; r < deliveredRows; r++)
            {
                float er = errOut[r];
                int row = r * Dim;
                for (int c = 0; c < Dim; c++)
                    _decoderMatrix[row + c] = Math.Clamp(_decoderMatrix[row + c] * 0.999f + lr * er * _lastWetwareRaw[c], -1.8f, 1.8f);
            }

            for (int r = 0; r < Dim; r++)
            {
                float gw = gradWet[r];
                float gs = gradSil[r];
                int row = r * Dim;
                for (int c = 0; c < Dim; c++)
                {
                    _wetwareProjectionMatrix[row + c] = Math.Clamp(_wetwareProjectionMatrix[row + c] * 0.999f + lr * 0.5f * gw * _wetwareSustainedTrace[c], -1.8f, 1.8f);
                    _encoderMatrix[row + c] = Math.Clamp(_encoderMatrix[row + c] * 0.999f + lr * 0.35f * gs * _lastMeasuredTarget[c], -1.8f, 1.8f);
                }
            }
            CurrentReconstructionMse = CallosumVector.MeanSquaredError(_activeWetwareToSilicon, _lastMeasuredTarget);
        }

        public CallosumReadOnlySnapshot CaptureReadOnlySnapshot()
        {
            var snap = new CallosumReadOnlySnapshot
            {
                Mode = Mode,
                Profile = Profile,
                Dimensions = Dim,
                LatencyMs = LatencyMs,
                BandwidthFloatsPerStep = BandwidthFloatsPerStep,
                CurrentSimMs = CurrentSimMs,
                S2WQueueDepth = _s2wQueue.Count,
                W2SQueueDepth = _w2sQueue.Count,
                InFlightCount = InFlightCount,
                MaxQueueDepth = MaxQueueDepth,
                TotalPacketsSent = TotalPacketsSent,
                TotalPacketsCompleted = TotalPacketsCompleted,
                BackpressureDropCount = BackpressureDropCount,
                BlockedPrematureAccessCount = BlockedPrematureAccessCount,
                AvailableS2WCredit = _s2wCredit,
                AvailableW2SCredit = _w2sCredit,
                ReconstructionMse = CurrentReconstructionMse,
                InitialReconstructionMse = InitialReconstructionMse < 0f ? CurrentReconstructionMse : InitialReconstructionMse,
                LastSiliconCompleteness = LastSiliconCompleteness,
                LastWetwareCompleteness = LastWetwareCompleteness,
                ActiveS2WRepresentationId = ActiveS2WRepresentationId ?? "",
                ActiveW2SRepresentationId = ActiveW2SRepresentationId ?? "",
                ActiveWetwareToSilicon = new float[Dim],
                ActiveSiliconToWetware = new float[Dim]
            };
            Array.Copy(_activeWetwareToSilicon, snap.ActiveWetwareToSilicon, Dim);
            Array.Copy(_activeSiliconToWetware, snap.ActiveSiliconToWetware, Dim);
            return snap;
        }

        public Dictionary<string, object> ToData()
        {
            var s2wList = new List<object>(_s2wQueue.Count);
            for (int i = 0; i < _s2wQueue.Count; i++) s2wList.Add(_s2wQueue[i].ToData());
            var w2sList = new List<object>(_w2sQueue.Count);
            for (int i = 0; i < _w2sQueue.Count; i++) w2sList.Add(_w2sQueue[i].ToData());

            var enc = new List<object>(Dim * Dim);
            var dec = new List<object>(Dim * Dim);
            var wpr = new List<object>(Dim * Dim);
            for (int i = 0; i < Dim * Dim; i++)
            {
                enc.Add(_encoderMatrix[i]);
                dec.Add(_decoderMatrix[i]);
                wpr.Add(_wetwareProjectionMatrix[i]);
            }

            var w2s = new List<object>(Dim);
            var s2w = new List<object>(Dim);
            var strace = new List<object>(Dim);
            var tgt = new List<object>(Dim);
            for (int i = 0; i < Dim; i++)
            {
                w2s.Add(_activeWetwareToSilicon[i]);
                s2w.Add(_activeSiliconToWetware[i]);
                strace.Add(_wetwareSustainedTrace[i]);
                tgt.Add(_lastMeasuredTarget[i]);
            }

            return new Dictionary<string, object>
            {
                { "mode", (int)Mode },
                { "profile", (int)Profile },
                { "latencyMs", LatencyMs },
                { "bwPerStep", BandwidthFloatsPerStep },
                { "maxQueue", MaxQueueDepth },
                { "currentMs", CurrentSimMs },
                { "lastCreditMs", _lastCreditSimMs },
                { "s2wCredit", _s2wCredit },
                { "w2sCredit", _w2sCredit },
                { "s2wActivePkt", _s2wActivePacketId },
                { "w2sActivePkt", _w2sActivePacketId },
                { "s2wRepId", ActiveS2WRepresentationId ?? "" },
                { "w2sRepId", ActiveW2SRepresentationId ?? "" },
                { "nextId", NextPacketId },
                { "sent", TotalPacketsSent },
                { "completed", TotalPacketsCompleted },
                { "drops", BackpressureDropCount },
                { "blockedPremature", BlockedPrematureAccessCount },
                { "mse", CurrentReconstructionMse },
                { "initMse", InitialReconstructionMse },
                { "lastSilComp", LastSiliconCompleteness },
                { "lastWetComp", LastWetwareCompleteness },
                { "enc", enc },
                { "dec", dec },
                { "wpr", wpr },
                { "w2s", w2s },
                { "s2w", s2w },
                { "strace", strace },
                { "tgt", tgt },
                { "s2wQueue", s2wList },
                { "w2sQueue", w2sList }
            };
        }

        public static ArtificialCorpusCallosum FromData(Dictionary<string, object> data)
        {
            var mode = data.TryGetValue("mode", out var m) ? (CallosumControlMode)MiniJson.AsInt(m) : CallosumControlMode.BandwidthConstrained;
            var profile = data.TryGetValue("profile", out var pr) ? (CallosumRepresentationProfile)MiniJson.AsInt(pr) : CallosumRepresentationProfile.Baseline16D;
            int lat = data.TryGetValue("latencyMs", out var l) ? MiniJson.AsInt(l) : 40;
            int bw = data.TryGetValue("bwPerStep", out var b) ? MiniJson.AsInt(b) : 4;
            var acc = new ArtificialCorpusCallosum(0, mode, lat, bw, profile)
            {
                MaxQueueDepth = data.TryGetValue("maxQueue", out var mq) ? MiniJson.AsInt(mq) : 16,
                CurrentSimMs = data.TryGetValue("currentMs", out var cm) ? Convert.ToInt64(cm) : 0L,
                _lastCreditSimMs = data.TryGetValue("lastCreditMs", out var lcm) ? Convert.ToInt64(lcm) : -1L,
                _s2wCredit = data.TryGetValue("s2wCredit", out var sc) ? MiniJson.AsFloat(sc) : 0f,
                _w2sCredit = data.TryGetValue("w2sCredit", out var wc) ? MiniJson.AsFloat(wc) : 0f,
                _s2wActivePacketId = data.TryGetValue("s2wActivePkt", out var spk) ? MiniJson.AsInt(spk) : -1,
                _w2sActivePacketId = data.TryGetValue("w2sActivePkt", out var wpk) ? MiniJson.AsInt(wpk) : -1,
                ActiveS2WRepresentationId = data.TryGetValue("s2wRepId", out var srid) ? MiniJson.AsString(srid) : "",
                ActiveW2SRepresentationId = data.TryGetValue("w2sRepId", out var wrid) ? MiniJson.AsString(wrid) : "",
                NextPacketId = data.TryGetValue("nextId", out var nid) ? MiniJson.AsInt(nid) : 1,
                TotalPacketsSent = data.TryGetValue("sent", out var st) ? MiniJson.AsInt(st) : 0,
                TotalPacketsCompleted = data.TryGetValue("completed", out var cp) ? MiniJson.AsInt(cp) : 0,
                BackpressureDropCount = data.TryGetValue("drops", out var dr) ? MiniJson.AsInt(dr) : 0,
                BlockedPrematureAccessCount = data.TryGetValue("blockedPremature", out var bp) ? MiniJson.AsInt(bp) : 0,
                CurrentReconstructionMse = data.TryGetValue("mse", out var mse) ? MiniJson.AsFloat(mse) : 0f,
                InitialReconstructionMse = data.TryGetValue("initMse", out var imse) ? MiniJson.AsFloat(imse) : -1f,
                LastSiliconCompleteness = data.TryGetValue("lastSilComp", out var lsc) ? MiniJson.AsFloat(lsc) : 0f,
                LastWetwareCompleteness = data.TryGetValue("lastWetComp", out var lwc) ? MiniJson.AsFloat(lwc) : 0f
            };
            LoadFloatArray(data, "enc", acc._encoderMatrix);
            LoadFloatArray(data, "dec", acc._decoderMatrix);
            LoadFloatArray(data, "wpr", acc._wetwareProjectionMatrix);
            LoadFloatArray(data, "w2s", acc._activeWetwareToSilicon);
            LoadFloatArray(data, "s2w", acc._activeSiliconToWetware);
            LoadFloatArray(data, "strace", acc._wetwareSustainedTrace);
            LoadFloatArray(data, "tgt", acc._lastMeasuredTarget);

            LoadPacketList(data, "s2wQueue", acc._s2wQueue);
            LoadPacketList(data, "w2sQueue", acc._w2sQueue);
            // Backward compatibility with legacy S6.12 serialized "inFlight" array.
            if (data.TryGetValue("inFlight", out var legacyRaw) && legacyRaw != null)
            {
                var list = MiniJson.AsArray(legacyRaw);
                for (int i = 0; i < list.Count; i++)
                {
                    var p = CallosumPacket.FromData(MiniJson.AsObject(list[i]));
                    if (p.Direction == CallosumDirection.SiliconToWetware) acc._s2wQueue.Add(p);
                    else acc._w2sQueue.Add(p);
                }
            }
            return acc;
        }

        static void LoadPacketList(Dictionary<string, object> data, string key, List<CallosumPacket> dst)
        {
            if (!data.TryGetValue(key, out var raw) || raw == null) return;
            var list = MiniJson.AsArray(raw);
            for (int i = 0; i < list.Count; i++)
                dst.Add(CallosumPacket.FromData(MiniJson.AsObject(list[i])));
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
