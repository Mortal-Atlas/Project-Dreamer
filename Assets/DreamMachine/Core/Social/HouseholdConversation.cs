using System;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;

namespace DreamMachine.Social
{
    public enum UtteranceKind : byte
    {
        MentorToMentor = 0,
        MentorToLearner = 1,
        LearnerVocalization = 2
    }

    public enum SpeechProsody : byte
    {
        Conversational = 0,
        Warm = 1,
        Encouraging = 2,
        Descriptive = 3,
        Calm = 4
    }

    public struct SpeechUtterance
    {
        public int SequenceId;
        public int Tick;
        public int SpeakerSeat;
        public int ListenerSeat;
        public UtteranceKind Kind;
        public SpeechProsody Prosody;
        public string Text;
        public uint PhonemeSignature;
        public byte[] Phonemes;
        public float StartSimSeconds;
        public float DurationSec;
        public float Loudness;
    }

    /// <summary>
    /// Audible household dialogue stream with strict turn-taking, silence intervals,
    /// acoustic phoneme delivery via <see cref="ISoundOcclusion"/>, and zero text/ID leakage to learners.
    /// </summary>
    public sealed class HouseholdConversation
    {
        public const int Capacity = 16;

        static readonly (string Line, string Reply)[] MentorTopics =
        {
            ("Look how steadily they explore today.", "Yes, let us give them space to try."),
            ("Should we keep the red block within reach?", "Good idea, I will show how it lifts first."),
            ("Let us step back so they can experiment freely.", "Agreed, quiet focus helps them test ideas."),
            ("Notice how their grip changed after the slip.", "They are adjusting from real contact.")
        };

        readonly SpeechUtterance[] _ring = new SpeechUtterance[Capacity];
        int _head;
        int _count;
        int _sequence;
        int _topicIndex;
        int _pendingReplyTick = -1;
        int _pendingReplySpeaker = -1;
        int _pendingReplyListener = -1;
        string _pendingReplyText;
        float _lastDialogueEndSimSec = -10f;

        public int TotalUtterances { get; private set; }
        public bool HasConversationState => TotalUtterances > 0 || _pendingReplyTick >= 0 || _topicIndex > 0;
        public int MentorToMentorCount { get; private set; }
        public int MentorToLearnerCount { get; private set; }
        public int LearnerVocalizationCount { get; private set; }
        public SpeechUtterance LastUtterance { get; private set; }
        public Func<int, System.Numerics.Vector2?> NativeSpeechPosition { get; set; }

        public bool TryGetActive(float simSeconds, out SpeechUtterance utterance)
        {
            for (int offset = 0; offset < _count; offset++)
            {
                var candidate = _ring[(_head + Capacity - 1 - offset) % Capacity];
                if (simSeconds < candidate.StartSimSeconds) continue;
                if (simSeconds < candidate.StartSimSeconds + candidate.DurationSec)
                {
                    utterance = candidate;
                    return true;
                }
                break;
            }
            utterance = default;
            return false;
        }

        public SpeechUtterance Emit(int tick, float simSeconds, int speakerSeat, int listenerSeat,
            UtteranceKind kind, SpeechProsody prosody, string text, float loudness = 0.45f)
        {
            byte[] phonemes = PhonemeWordCodec.EncodePhrase(text);
            if (phonemes.Length == 0) phonemes = new byte[] { 1 };
            return EmitSound(tick, simSeconds, speakerSeat, listenerSeat, kind, prosody, text, phonemes,
                PhonemeWordCodec.ComputeWordSignature(text), loudness);
        }

        internal SpeechUtterance EmitLearnerSounds(int tick, float simSeconds, int speakerSeat, int listenerSeat,
            SpeechProsody prosody, byte[] phonemes, float loudness, float cadence = 1f) =>
            EmitSound(tick, simSeconds, speakerSeat, listenerSeat, UtteranceKind.LearnerVocalization, prosody,
                "", (byte[])phonemes.Clone(), 0u, loudness, cadence);

        SpeechUtterance EmitSound(int tick, float simSeconds, int speakerSeat, int listenerSeat, UtteranceKind kind,
            SpeechProsody prosody, string text, byte[] phonemes, uint signature, float loudness, float cadence = 1f)
        {
            float duration = Math.Max(0.50f, Math.Min(8.0f, (0.35f + phonemes.Length * 0.055f) / cadence));
            float startSec = Math.Max(simSeconds, _lastDialogueEndSimSec + 0.20f);
            if (startSec - simSeconds > 1.2f) startSec = simSeconds;

            var utt = new SpeechUtterance
            {
                SequenceId = ++_sequence,
                Tick = tick,
                SpeakerSeat = speakerSeat,
                ListenerSeat = listenerSeat,
                Kind = kind,
                Prosody = prosody,
                Text = text ?? "",
                PhonemeSignature = signature,
                Phonemes = phonemes,
                StartSimSeconds = startSec,
                DurationSec = duration,
                Loudness = Math.Max(0f, Math.Min(1f, loudness))
            };

            _ring[_head] = utt;
            _head = (_head + 1) % Capacity;
            if (_count < Capacity) _count++;
            LastUtterance = utt;
            _lastDialogueEndSimSec = startSec + duration;

            TotalUtterances++;
            if (kind == UtteranceKind.MentorToMentor) MentorToMentorCount++;
            else if (kind == UtteranceKind.MentorToLearner) MentorToLearnerCount++;
            else LearnerVocalizationCount++;
            return utt;
        }

        public float DeliverToLearnerEars(in SpeechUtterance utt, PhonemeStream ears, ISoundOcclusion occlusion,
            float sx, float sz, float lx, float lz, float minimumLevel = 0f)
        {
            if (ears == null) return 0f;
            float transmission = occlusion != null
                ? occlusion.Transmission(new System.Numerics.Vector3(sx, 1f, sz), new System.Numerics.Vector3(lx, 0.25f, lz))
                : 1f;
            float dx = sx - lx;
            float dz = sz - lz;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            float atten = 1f / (1f + dist * 0.45f);
            float perceived = Math.Max(0f, Math.Min(1f, utt.Loudness * transmission * atten * 1.45f));
            if (perceived >= minimumLevel && utt.Phonemes != null)
            {
                for (int i = 0; i < utt.Phonemes.Length; i++)
                    ears.Push(utt.Tick + i, utt.Phonemes[i], perceived);
            }
            return perceived;
        }

        public void StepAutoConversation(WorldSimulation sim, bool night)
        {
            if (night || sim == null || sim.Skeleton == null) return;
            if ((sim.TickCount % 20) != 0) return;

            if (_pendingReplyTick >= 0 && sim.TickCount >= _pendingReplyTick)
            {
                int spk = _pendingReplySpeaker;
                int lst = _pendingReplyListener;
                string txt = _pendingReplyText;
                _pendingReplyTick = -1;
                _pendingReplyText = null;
                SpeechUtterance reply = Emit(sim.TickCount, sim.SimSeconds, spk, lst,
                    UtteranceKind.MentorToMentor, SpeechProsody.Conversational, txt, 0.42f);
                DeliverToAvailableLearners(sim, reply);
                sim.Skeleton.LastLine = reply.Text;
                return;
            }

            if (sim.SimSeconds < _lastDialogueEndSimSec + 6.5f) return;

            var topic = MentorTopics[_topicIndex % MentorTopics.Length];
            int starter = (_topicIndex & 1) == 0 ? FamilySeats.Father : FamilySeats.Mother;
            int partner = starter == FamilySeats.Father ? FamilySeats.Mother : FamilySeats.Father;
            _topicIndex++;

            SpeechUtterance opening = Emit(sim.TickCount, sim.SimSeconds, starter, partner,
                UtteranceKind.MentorToMentor, SpeechProsody.Conversational, topic.Line, 0.44f);
            DeliverToAvailableLearners(sim, opening);
            sim.Skeleton.LastLine = opening.Text;

            _pendingReplySpeaker = partner;
            _pendingReplyListener = starter;
            _pendingReplyText = topic.Reply;
            _pendingReplyTick = sim.TickCount + 36;
        }

        void DeliverToAvailableLearners(WorldSimulation sim, in SpeechUtterance utt)
        {
            System.Numerics.Vector2? speaker = NativeSpeechPosition == null
                ? new System.Numerics.Vector2(-1.2f + utt.SpeakerSeat * .8f, 1.4f)
                : NativeSpeechPosition(utt.SpeakerSeat);
            if (!speaker.HasValue) return;
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                System.Numerics.Vector2? listener = NativeSpeechPosition == null
                    ? new System.Numerics.Vector2(seat == FamilySeats.Son ? -.44f : .44f, 1.42f)
                    : NativeSpeechPosition(seat);
                if (!listener.HasValue) continue;
                DeliverToLearnerEars(utt, sim.Skeleton.Ears[seat], sim.Skeleton.Occlusion,
                    speaker.Value.X, speaker.Value.Y, listener.Value.X, listener.Value.Y);
            }
        }

        public void WriteCheckpoint(System.IO.BinaryWriter w)
        {
            w.Write(_sequence);
            w.Write(_topicIndex);
            w.Write(_pendingReplyTick);
            w.Write(_pendingReplySpeaker);
            w.Write(_pendingReplyListener);
            w.Write(_pendingReplyText ?? "");
            w.Write(_lastDialogueEndSimSec);
            w.Write(TotalUtterances);
            w.Write(MentorToMentorCount);
            w.Write(MentorToLearnerCount);
            w.Write(LearnerVocalizationCount);
            w.Write(LastUtterance.SequenceId);
            w.Write(LastUtterance.Tick);
            w.Write(LastUtterance.SpeakerSeat);
            w.Write(LastUtterance.ListenerSeat);
            w.Write((byte)LastUtterance.Kind);
            w.Write((byte)LastUtterance.Prosody);
            w.Write(LastUtterance.Text ?? "");
            w.Write(LastUtterance.PhonemeSignature);
            w.Write(LastUtterance.StartSimSeconds);
            w.Write(LastUtterance.DurationSec);
            w.Write(LastUtterance.Loudness);
        }

        public void ReadCheckpoint(System.IO.BinaryReader r)
        {
            _sequence = r.ReadInt32();
            _topicIndex = r.ReadInt32();
            _pendingReplyTick = r.ReadInt32();
            _pendingReplySpeaker = r.ReadInt32();
            _pendingReplyListener = r.ReadInt32();
            _pendingReplyText = r.ReadString();
            if (_pendingReplyText.Length == 0 && _pendingReplyTick < 0) _pendingReplyText = null;
            _lastDialogueEndSimSec = r.ReadSingle();
            TotalUtterances = r.ReadInt32();
            MentorToMentorCount = r.ReadInt32();
            MentorToLearnerCount = r.ReadInt32();
            LearnerVocalizationCount = r.ReadInt32();
            LastUtterance = new SpeechUtterance
            {
                SequenceId = r.ReadInt32(),
                Tick = r.ReadInt32(),
                SpeakerSeat = r.ReadInt32(),
                ListenerSeat = r.ReadInt32(),
                Kind = (UtteranceKind)r.ReadByte(),
                Prosody = (SpeechProsody)r.ReadByte(),
                Text = r.ReadString(),
                PhonemeSignature = r.ReadUInt32(),
                StartSimSeconds = r.ReadSingle(),
                DurationSec = r.ReadSingle(),
                Loudness = r.ReadSingle()
            };
        }
    }
}
