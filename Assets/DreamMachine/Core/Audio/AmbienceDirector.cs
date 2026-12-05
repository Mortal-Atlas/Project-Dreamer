using System;
using System.Text;
using System.Threading;
using DreamMachine.Social;

namespace DreamMachine.Audio
{
    /// <summary>
    /// Location beds keyed by a string id. <see cref="TransitionTo"/> is the only crossfade.
    /// Indoor beds can add a short synthetic room when the scene has no AudioReverbZone.
    /// Outdoor beds stay dry. An unknown id plays the quiet neutral bed.
    /// Cries, pain, and punishment sounds are not generated.
    /// </summary>
    public sealed class AmbienceDirector
    {
        public const string Home = "home";
        public const string StreetHub = "street-hub";
        public const string Store = "store";
        public const string Playground = "playground";
        public const string School = "school";
        public const string Bus = "bus";
        public const string Beach = "beach";
        public const string Alley = "alley";
        public const string Mall = "mall";
        public const string Neutral = "neutral";

        public const string HomeMedia = "amb.home.room_tone";
        public const string TrafficMedia = "amb.town.traffic";
        public const string WindMedia = "amb.outdoor.wind";
        public const string OneShotMedia = "amb.kenney.impacts";

        const int NeutralBed = 0;
        const int HomeBed = 1;
        const int StreetBed = 2;
        const int StoreBed = 3;
        const int PlayBed = 4;
        const int SchoolBed = 5;
        const int BusBed = 6;
        const int BeachBed = 7;
        const int AlleyBed = 8;
        const int MallBed = 9;
        const int BedCount = 10;

        struct Plan
        {
            public int Bed0;
            public int Bed1;
            public int InSlot;
            public int FromBed;
            public int ToBed;
            public int DurationSamples;
            public int Generation;
        }

        struct Tone
        {
            public uint Rng;
            public float Low;
            public float Open;
            public float PhaseA;
            public float PhaseB;
            public float Lfo;
            public int Sample;
            public int RoomAt;
            public float Room;
        }

        readonly int _sampleRate;
        readonly Plan[] _plans = new Plan[2];
        readonly Tone[] _tones = new Tone[BedCount];
        readonly float[] _room;
        readonly float[] _loops;
        readonly int[] _loopLength = new int[BedCount];
        readonly int[] _loopOffset = new int[BedCount];
        readonly float[] _scratchA = new float[2048];
        readonly float[] _scratchB = new float[2048];
        int _planIndex;
        int _heardGen = 1;
        int _zones;
        int _season = -1;
        int _holiday;
        int _pos0;
        int _pos1;
        int _seen0 = 1;
        int _seen1 = 1;

        public int SampleRate => _sampleRate;

        public AmbienceDirector(int sampleRate)
        {
            _sampleRate = sampleRate < 8000 ? 44100 : sampleRate;
            _room = new float[BedCount * 2048];
            _loops = new float[BedCount * _sampleRate * 4];
            for (int i = 0; i < BedCount; i++) _tones[i].Rng = (uint)(0x12345678u + i * 997u);
            _plans[0].Generation = 1;
            _plans[0].InSlot = 0;
            _planIndex = 0;
        }

        public string TargetId => Name(Read().ToBed);
        public string OutgoingId => Name(Read().FromBed);

        public string SettledId
        {
            get
            {
                Plan plan = Read();
                return Volatile.Read(ref _heardGen) == plan.Generation ? Name(plan.ToBed) : Name(plan.FromBed);
            }
        }

        public int SeasonId => Volatile.Read(ref _season);
        public bool HolidayLayer => Volatile.Read(ref _holiday) != 0;

        public string SlotLocation(int slot)
        {
            Plan plan = Read();
            return Name(slot == 0 ? plan.Bed0 : plan.Bed1);
        }

        public static string Canonical(string locationId)
        {
            switch (Normalize(locationId))
            {
                case "home":
                case "townhome":
                    return Home;
                case "streethub":
                case "street":
                case "hub":
                case "townstreet":
                    return StreetHub;
                case "store":
                case "townstore":
                    return Store;
                case "playground":
                    return Playground;
                case "school":
                case "townschool":
                    return School;
                case "bus":
                    return Bus;
                case "beach":
                case "townbeach":
                    return Beach;
                case "alley":
                    return Alley;
                case "mall":
                case "townmall":
                    return Mall;
                default:
                    return Neutral;
            }
        }

        public static string Normalize(string locationId)
        {
            if (string.IsNullOrEmpty(locationId)) return "";
            var text = new StringBuilder(locationId.Length);
            for (int i = 0; i < locationId.Length; i++)
            {
                char c = locationId[i];
                if (c >= 'A' && c <= 'Z') c = (char)(c + 32);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) text.Append(c);
            }
            return text.ToString();
        }

        public static bool IsKnown(string locationId)
        {
            string key = Normalize(locationId);
            return key == "home" || key == "townhome"
                || key == "streethub" || key == "street" || key == "hub" || key == "townstreet"
                || key == "store" || key == "townstore"
                || key == "playground"
                || key == "school" || key == "townschool"
                || key == "bus"
                || key == "beach" || key == "townbeach"
                || key == "alley"
                || key == "mall" || key == "townmall";
        }

        public static bool IsIndoor(string locationId)
        {
            switch (Canonical(locationId))
            {
                case Home:
                case Store:
                case School:
                case Bus:
                case Mall:
                    return true;
                default:
                    return false;
            }
        }

        public static bool HasSeasonSlot(string locationId)
        {
            return IsKnown(locationId) || Canonical(locationId) == Neutral;
        }

        public static string MediaId(string locationId)
        {
            switch (Canonical(locationId))
            {
                case Home:
                case Store:
                case School:
                case Bus:
                case Mall:
                    return HomeMedia;
                case StreetHub:
                    return TrafficMedia;
                case Playground:
                case Beach:
                case Alley:
                    return WindMedia;
                default:
                    return "";
            }
        }

        /// <summary>Starts the only bed crossfade. blendSeconds of 0 settles on the new bed immediately.</summary>
        public void TransitionTo(string locationId, float blendSeconds)
        {
            Plan cur = Read();
            int dest = Index(Canonical(locationId));
            bool settled = Volatile.Read(ref _heardGen) == cur.Generation || cur.DurationSamples <= 0;
            if (dest == cur.ToBed && settled) return;

            int fromSlot = cur.InSlot;
            int toSlot = fromSlot ^ 1;
            int bed0 = fromSlot == 0 ? cur.ToBed : dest;
            int bed1 = fromSlot == 1 ? cur.ToBed : dest;
            if (cur.DurationSamples <= 0 && cur.ToBed == NeutralBed && cur.FromBed == NeutralBed && cur.Generation == 1 && dest != NeutralBed)
            {
                fromSlot = 0;
                toSlot = 1;
                bed0 = NeutralBed;
                bed1 = dest;
            }
            int samples = 0;
            if (blendSeconds > 0.001f)
            {
                samples = (int)(blendSeconds * _sampleRate);
                if (samples < 1) samples = 1;
            }
            int generation = cur.Generation + 1;
            var next = new Plan
            {
                Bed0 = bed0,
                Bed1 = bed1,
                InSlot = toSlot,
                FromBed = cur.ToBed,
                ToBed = dest,
                DurationSamples = samples,
                Generation = generation
            };
            int write = Volatile.Read(ref _planIndex) ^ 1;
            _plans[write] = next;
            if (samples == 0) Volatile.Write(ref _heardGen, generation);
            Volatile.Write(ref _planIndex, write);
        }

        public void SetSeason(int seasonId, bool holiday)
        {
            if (seasonId < -1) seasonId = -1;
            if (seasonId > 3) seasonId = 3;
            Volatile.Write(ref _season, seasonId);
            Volatile.Write(ref _holiday, holiday ? 1 : 0);
        }

        /// <summary>True when this place's scene already has an AudioReverbZone. Synthetic room stays off for that bed.</summary>
        public void SetSceneZone(string locationId, bool zonePresent)
        {
            int bit = 1 << Index(Canonical(locationId));
            int cur = Volatile.Read(ref _zones);
            int next = zonePresent ? (cur | bit) : (cur & ~bit);
            Volatile.Write(ref _zones, next);
        }

        public bool UsesSyntheticRoom(string locationId)
        {
            if (!IsIndoor(locationId)) return false;
            int bit = 1 << Index(Canonical(locationId));
            return (Volatile.Read(ref _zones) & bit) == 0;
        }

        /// <summary>Copies a decoded loop onto beds that name this manifest id. Main thread only.</summary>
        public bool BindLoop(string mediaId, float[] samples)
        {
            if (string.IsNullOrEmpty(mediaId) || samples == null || samples.Length == 0) return false;
            int cap = _sampleRate * 4;
            int n = samples.Length < cap ? samples.Length : cap;
            bool any = false;
            for (int bed = 0; bed < BedCount; bed++)
            {
                if (MediaId(Name(bed)) != mediaId) continue;
                int offset = bed * cap;
                for (int i = 0; i < n; i++) _loops[offset + i] = samples[i];
                _loopOffset[bed] = offset;
                _loopLength[bed] = n;
                any = true;
            }
            return any;
        }

        public int BindCachedLoops(MediaCache cache)
        {
            if (cache == null) return 0;
            int bound = 0;
            bound += TryBind(cache, HomeMedia);
            bound += TryBind(cache, TrafficMedia);
            bound += TryBind(cache, WindMedia);
            return bound;
        }

        public void MixMono(float[] destination)
        {
            if (destination == null || destination.Length == 0) return;
            int done = 0;
            while (done < destination.Length)
            {
                int n = destination.Length - done;
                if (n > _scratchA.Length) n = _scratchA.Length;
                RenderSlot(0, _scratchA, n, 1);
                RenderSlot(1, _scratchB, n, 1);
                for (int i = 0; i < n; i++) destination[done + i] = _scratchA[i] + _scratchB[i];
                done += n;
            }
        }

        public void Fill(int slot, float[] interleaved, int channels)
        {
            if (interleaved == null || channels <= 0) return;
            RenderSlot(slot, interleaved, interleaved.Length / channels, channels);
        }

        void RenderSlot(int slot, float[] destination, int frames, int channels)
        {
            Plan plan = Read();
            int pos;
            if (slot == 0)
            {
                if (_seen0 != plan.Generation) { _seen0 = plan.Generation; _pos0 = 0; }
                pos = _pos0;
            }
            else
            {
                if (_seen1 != plan.Generation) { _seen1 = plan.Generation; _pos1 = 0; }
                pos = _pos1;
            }
            bool incoming = slot == plan.InSlot;
            int bed = slot == 0 ? plan.Bed0 : plan.Bed1;
            int zones = Volatile.Read(ref _zones);
            for (int i = 0; i < frames; i++)
            {
                float t = plan.DurationSamples <= 0 ? 1f : (pos + i) / (float)plan.DurationSamples;
                if (t < 0f) t = 0f;
                if (t > 1f) t = 1f;
                float gain = incoming ? MathF.Sin(t * 1.5707963f) : MathF.Cos(t * 1.5707963f);
                float sample = gain < 0.0008f ? 0f : gain * BedSample(bed, zones);
                if (!float.IsFinite(sample)) sample = 0f;
                int at = i * channels;
                for (int c = 0; c < channels; c++) destination[at + c] = sample;
            }
            pos += frames;
            if (slot == 0) _pos0 = pos;
            else _pos1 = pos;
            if (incoming && (plan.DurationSamples <= 0 || pos >= plan.DurationSamples))
                Volatile.Write(ref _heardGen, plan.Generation);
        }

        float BedSample(int bed, int zones)
        {
            if ((uint)bed >= (uint)BedCount) bed = NeutralBed;
            ref Tone tone = ref _tones[bed];
            tone.Sample++;
            int loop = _loopLength[bed];
            float sample;
            if (loop > 0)
            {
                int at = _loopOffset[bed] + (tone.Sample % loop);
                sample = _loops[at];
            }
            else sample = Procedural(bed, ref tone);

            int season = Volatile.Read(ref _season);
            if (season >= 0)
            {
                float air = (((tone.Sample * 1103515245) & 255) / 127.5f - 1f) * (season == 0 ? 0.035f : 0.012f);
                if (bed == NeutralBed) air *= 0.25f;
                sample += air;
            }
            if (Volatile.Read(ref _holiday) != 0 && bed != NeutralBed)
            {
                tone.Lfo += 1f / _sampleRate;
                sample += 0.01f * (MathF.Sin(6.2831853f * 392f * tone.Lfo) + 0.6f * MathF.Sin(6.2831853f * 587f * tone.Lfo));
            }
            bool indoor = bed == HomeBed || bed == StoreBed || bed == SchoolBed || bed == BusBed || bed == MallBed;
            if (indoor && (zones & (1 << bed)) == 0)
                sample = Room(bed, ref tone, sample);
            if (tone.Sample > _sampleRate && tone.Sample % (_sampleRate * 4) < (int)(0.08f * _sampleRate))
                sample += (Hash(ref tone.Rng) * 2f - 1f) * 0.03f;
            return sample;
        }

        float Procedural(int bed, ref Tone tone)
        {
            float noise = Hash(ref tone.Rng) * 2f - 1f;
            tone.PhaseA += 1f / _sampleRate;
            if (bed == HomeBed) return Low(ref tone.Low, noise, 0.025f) * 0.20f;
            if (bed == StreetBed)
            {
                float hum = MathF.Sin(6.2831853f * 95f * tone.PhaseA) * 0.18f;
                hum += MathF.Sin(6.2831853f * 142f * tone.PhaseA) * 0.07f;
                return hum + Low(ref tone.Low, noise, 0.02f) * 0.04f;
            }
            if (bed == StoreBed) return Low(ref tone.Low, noise, 0.035f) * 0.16f + (noise - tone.Low) * 0.02f;
            if (bed == PlayBed)
            {
                float open = Open(ref tone, noise);
                float gust = 0.65f + 0.35f * MathF.Sin(6.2831853f * 0.18f * tone.PhaseA);
                return open * gust * 0.18f;
            }
            if (bed == SchoolBed) return Low(ref tone.Low, noise, 0.04f) * 0.15f;
            if (bed == BusBed)
                return Low(ref tone.Low, noise, 0.02f) * 0.10f + MathF.Sin(6.2831853f * 58f * tone.PhaseA) * 0.06f;
            if (bed == BeachBed)
            {
                float open = Open(ref tone, noise);
                float wave = 0.55f + 0.45f * MathF.Sin(6.2831853f * 0.12f * tone.PhaseA);
                return open * wave * 0.20f;
            }
            if (bed == AlleyBed) return Low(ref tone.Low, Open(ref tone, noise), 0.08f) * 0.14f;
            if (bed == MallBed) return Low(ref tone.Low, noise, 0.03f) * 0.17f;
            return Low(ref tone.Low, noise, 0.02f) * 0.012f;
        }

        static float Low(ref float state, float sample, float coefficient)
        {
            state += coefficient * (sample - state);
            return state;
        }

        float Open(ref Tone tone, float noise)
        {
            float coefficient = 1f - MathF.Exp(-2f * MathF.PI * 500f / _sampleRate);
            tone.Open += coefficient * (noise - tone.Open);
            return noise - tone.Open;
        }

        float Room(int bed, ref Tone tone, float sample)
        {
            int index = bed * 2048 + tone.RoomAt;
            float delayed = _room[index];
            _room[index] = sample + delayed * 0.55f;
            tone.RoomAt = (tone.RoomAt + 1) & 2047;
            tone.Room = delayed;
            return sample * 0.72f + delayed * 0.38f;
        }

        static float Hash(ref uint rng)
        {
            uint x = rng;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            if (x == 0u) x = 1u;
            rng = x;
            return (x & 16777215u) / 16777215f;
        }

        int TryBind(MediaCache cache, string mediaId)
        {
            if (!cache.TryGet(mediaId, out byte[] data)) return 0;
            if (!TryDecodeWav(data, _sampleRate, out float[] pcm)) return 0;
            return BindLoop(mediaId, pcm) ? 1 : 0;
        }

        public static bool TryDecodeWav(byte[] data, int sampleRate, out float[] pcm)
        {
            pcm = null;
            if (data == null || data.Length < 44) return false;
            if (data[0] != 'R' || data[1] != 'I' || data[2] != 'F' || data[3] != 'F') return false;
            if (data[8] != 'W' || data[9] != 'A' || data[10] != 'V' || data[11] != 'E') return false;
            int channels = 0;
            int rate = 0;
            int bits = 0;
            int dataAt = -1;
            int dataBytes = 0;
            int cursor = 12;
            while (cursor + 8 <= data.Length)
            {
                int size = data[cursor + 4] | (data[cursor + 5] << 8) | (data[cursor + 6] << 16) | (data[cursor + 7] << 24);
                if (size < 0) return false;
                string id = "" + (char)data[cursor] + (char)data[cursor + 1] + (char)data[cursor + 2] + (char)data[cursor + 3];
                int body = cursor + 8;
                if (id == "fmt " && body + 16 <= data.Length)
                {
                    int format = data[body] | (data[body + 1] << 8);
                    if (format != 1) return false;
                    channels = data[body + 2] | (data[body + 3] << 8);
                    rate = data[body + 4] | (data[body + 5] << 8) | (data[body + 6] << 16) | (data[body + 7] << 24);
                    bits = data[body + 14] | (data[body + 15] << 8);
                }
                else if (id == "data")
                {
                    dataAt = body;
                    dataBytes = size;
                    break;
                }
                cursor = body + size + (size & 1);
            }
            if (dataAt < 0 || channels < 1 || bits != 16 || rate < 8000) return false;
            if (dataAt + dataBytes > data.Length) dataBytes = data.Length - dataAt;
            int frames = dataBytes / (2 * channels);
            int cap = sampleRate * 4;
            if (frames > cap) frames = cap;
            pcm = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                int at = dataAt + i * 2 * channels;
                short sample = (short)(data[at] | (data[at + 1] << 8));
                pcm[i] = sample / 32768f;
            }
            return true;
        }

        Plan Read()
        {
            return _plans[Volatile.Read(ref _planIndex)];
        }

        static int Index(string canonical)
        {
            switch (canonical)
            {
                case Home: return HomeBed;
                case StreetHub: return StreetBed;
                case Store: return StoreBed;
                case Playground: return PlayBed;
                case School: return SchoolBed;
                case Bus: return BusBed;
                case Beach: return BeachBed;
                case Alley: return AlleyBed;
                case Mall: return MallBed;
                default: return NeutralBed;
            }
        }

        static string Name(int bed)
        {
            switch (bed)
            {
                case HomeBed: return Home;
                case StreetBed: return StreetHub;
                case StoreBed: return Store;
                case PlayBed: return Playground;
                case SchoolBed: return School;
                case BusBed: return Bus;
                case BeachBed: return Beach;
                case AlleyBed: return Alley;
                case MallBed: return Mall;
                default: return Neutral;
            }
        }
    }
}
