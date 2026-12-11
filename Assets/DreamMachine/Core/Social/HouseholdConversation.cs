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
            float duration = Math.Max(0.50f, Math.Min(8.0f, 0.35f + phonemes.Length * 0.055f));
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
                PhonemeSignature = PhonemeWordCodec.ComputeWordSignature(text),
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
            if (night || sim == null || sim.Skeleton == null || sim.Home == null) return;
            if ((sim.TickCount % 20) != 0) return;

            if (_pendingReplyTick >= 0)
            {
                if (sim.TickCount < _pendingReplyTick || sim.SimSeconds < _lastDialogueEndSimSec + .20f) return;
                int spk = _pendingReplySpeaker;
                int lst = _pendingReplyListener;
                _pendingReplyTick = -1;
                if (!CanConverse(sim.Home, spk, lst)) return;
                SpeechUtterance reply = Emit(sim.TickCount, sim.SimSeconds, spk, lst,
                    UtteranceKind.MentorToMentor, SpeechProsody.Conversational, _pendingReplyText, 0.42f);
                DeliverToAvailableLearners(sim, reply);
                sim.Skeleton.LastLine = reply.Text;
                return;
            }

            if (sim.SimSeconds < _lastDialogueEndSimSec + 6.5f) return;

            int starter = (_topicIndex & 1) == 0 ? FamilySeats.Father : FamilySeats.Mother;
            int partner = starter == FamilySeats.Father ? FamilySeats.Mother : FamilySeats.Father;
            if (!CanConverse(sim.Home, starter, partner)) return;
            var topic = DescribeIntention(sim.Home.ReadPerson(starter));
            if (topic.Reply == _pendingReplyText)
            {
                topic = DescribeIntention(sim.Home.ReadPerson(partner));
                if (topic.Reply == _pendingReplyText) return;
                (starter, partner) = (partner, starter);
            }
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

        bool CanConverse(HouseholdLife home, int speaker, int listener)
        {
            if (home.ReadPerson(speaker).SleepStage >= SleepStage.SeekingRest ||
                home.ReadPerson(listener).SleepStage >= SleepStage.SeekingRest) return false;
            if (NativeSpeechPosition == null) return true;
            var left = NativeSpeechPosition(speaker);
            var right = NativeSpeechPosition(listener);
            return left.HasValue && right.HasValue &&
                System.Numerics.Vector2.DistanceSquared(left.Value, right.Value) <= 16f;
        }

        static (string Line, string Reply) DescribeIntention(HomePersonView state) => state.Activity switch
        {
            HomeActivity.Eat => ("I am going to eat something.", "I will let you finish your meal."),
            HomeActivity.Drink => ("I could use some water.", "Take a moment for a drink."),
            HomeActivity.Tidy or HomeActivity.Sort => ("I want to put a few things in order.", "I can keep the space clear while you work."),
            HomeActivity.FindToy => ("I am still looking for the toy.", "Tell me if you find where it went."),
            HomeActivity.Stack or HomeActivity.Open or HomeActivity.Close or HomeActivity.Roll =>
                ("I want to try something with what is here.", "I am here if you want a hand."),
            HomeActivity.Watch or HomeActivity.Inspect => ("I want to watch for a moment.", "I will give you room to look."),
            _ => ("I am taking a quiet moment.", "We have a little time to rest.")
        };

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
