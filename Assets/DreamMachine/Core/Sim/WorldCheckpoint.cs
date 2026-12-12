using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Mind;
using DreamMachine.Social;
using DreamMachine.Util;

namespace DreamMachine.Sim
{
    public sealed class ResearchIntervention
    {
        public int Tick { get; }
        public string EntityId { get; }
        public string Kind { get; }
        public string Previous { get; }
        public string Requested { get; }
        public string Result { get; }
        public string Reason { get; }

        internal ResearchIntervention(int tick, string entityId, string kind, string previous,
            string requested, string result, string reason)
        {
            Tick = tick;
            EntityId = entityId;
            Kind = kind;
            Previous = previous;
            Requested = requested;
            Result = result;
            Reason = reason;
        }
    }

    public sealed partial class WorldSimulation
    {
        // Version 1 stores the embedded kernel at a completed tick boundary.
        const int CheckpointVersion = 1;
        const int PhysicalCheckpointVersion = 12;
        const int TownCheckpointVersion = 13;
        const int MaxCheckpointBytes = 64 * 1024 * 1024;
        const uint ConversationTrailerMagic = 0x434F4E56u; // "CONV"
        const uint S612TrailerMagic = 0x32313653u; // "S612"
        const uint VocalConditionTrailerMagic = 0x564F434Cu; // "VOCL"
        const uint LifetimeTrailerMagic = 0x4546494Cu; // "LIFE"
        const uint LifetimeSleepTrailerMagic = 0x3246494Cu; // "LIF2"
        const uint LifetimeRevisitTrailerMagic = 0x3346494Cu; // "LIF3"
        readonly System.Collections.Generic.List<ResearchIntervention> _interventions =
            new System.Collections.Generic.List<ResearchIntervention>();

        public System.Collections.Generic.IReadOnlyList<ResearchIntervention> ReadInterventions() =>
            _interventions.AsReadOnly();

        public SimChild ResetLearnerForResearch(string id, string reason)
        {
            SimChild child = Find(id);
            if (child == null) throw new ArgumentException("Unknown learner.", nameof(id));
            string previous = MiniJson.Stringify(child.State.ToData(includeAllObservations: true));
            ResetChild(id);
            _interventions.Add(new ResearchIntervention(TickCount, id, "reset-learner", previous,
                "Return to initial developmental state using the same identity and birth seed.",
                child.State.ToJson(), reason ?? ""));
            return child;
        }

        public byte[] CaptureCheckpoint() => CaptureCheckpoint(ExperienceStorage.Full);

        public byte[] CaptureCheckpoint(ExperienceStorage experienceStorage)
        {
            if (PhysicalPractice?.AttemptRunning == true || Home?.BallTransferRunning == true || Home?.ActiveLookRunning == true)
                throw new InvalidDataException("Wait for the supported physical interaction to finish before saving.");
            bool hasTown = Home != null && Skeleton.HasTownCheckpoint;
            bool hasPhysical = Home?.HasPhysicalBodyCheckpoint == true;
            bool hasMentors = Home != null && (HasValidMentorSnapshots() || hasPhysical);
            using var payload = new MemoryStream();
            using var writer = new BinaryWriter(payload);
            writer.Write((int)Preset);
            writer.Write(TickCount);
            writer.Write(SimSeconds);
            writer.Write(_lastLoggedDay);
            writer.Write(Population.IsHousehold);
            writer.Write(Population.People.Count);
            foreach (PersonSpec person in Population.People)
            {
                writer.Write(person.Id);
                writer.Write(person.DisplayName ?? "");
                writer.Write((int)person.Sex);
                writer.Write((int)person.Group);
                writer.Write((int)person.Style);
                writer.Write((int)person.Role);
                writer.Write(person.IsLeader);
                writer.Write(person.PairedWithId);
                writer.Write(person.BirthSeed);
            }
            writer.Write(Elements.Width);
            writer.Write(Elements.Height);
            Elements.WriteCheckpoint(writer);
            foreach (SimChild child in Children)
            {
                var snapshot = child.State.ToData(includeAllObservations: true);
                ExperienceCheckpointStorage.Pack(snapshot, experienceStorage);
                writer.Write(MiniJson.Stringify(snapshot));
                writer.Write((int)child.Mind.Condition);
                writer.Write(child.X);
                writer.Write(child.Z);
                writer.Write(child.Yaw);
                writer.Write(child.SawParentPour);
                foreach (float angle in child.Pose) writer.Write(angle);
                writer.Write(child.State.Walker.InitialDistance);
                writer.Write(child.State.Walker.RecordRolloutRom);
                child.Body.WriteCheckpoint(writer);
                child.State.Emotions.WriteCheckpoint(writer);
                child.Wetware.WriteCheckpoint(writer);
            }
            writer.Write(PhysiologyLog.Count);
            foreach (PhysiologySample sample in PhysiologyLog)
            {
                writer.Write(sample.AgentId);
                writer.Write(sample.Day);
                writer.Write(sample.Phase);
                sample.WriteCheckpoint(writer);
            }
            writer.Write(_interventions.Count);
            foreach (ResearchIntervention entry in _interventions)
            {
                writer.Write(entry.Tick);
                writer.Write(entry.EntityId);
                writer.Write(entry.Kind);
                writer.Write(entry.Previous);
                writer.Write(entry.Requested);
                writer.Write(entry.Result);
                writer.Write(entry.Reason);
            }
            Home?.Write(writer);
            if (Home != null)
            {
                writer.Write(PhysicalPractice != null);
                PhysicalPractice?.Write(writer);
                Home.WriteBallTransfer(writer);
                WriteSkeleton(writer);
                WriteWalkers(writer);
                if (hasTown) writer.Write(hasMentors);
                if (hasMentors) WriteMentorSnapshots(writer);
                if (hasTown) writer.Write(hasPhysical);
                if (hasPhysical) Home.WritePhysicalBodies(writer);
                if (hasTown) Skeleton.WriteTownCheckpoint(writer);
            }
            if (Conversation.HasConversationState)
            {
                writer.Write(ConversationTrailerMagic);
                Conversation.WriteCheckpoint(writer);
            }
            if (HasS612TrailerState)
            {
                writer.Write(S612TrailerMagic);
                WriteS612Trailer(writer);
            }
            if (Skeleton != null && TickCount > 0)
            {
                writer.Write(VocalConditionTrailerMagic);
                for (int i = 0; i < FamilySeats.Count; i++)
                {
                    writer.Write(_vocalFatigue[i]);
                    writer.Write(_vocalSoreness[i]);
                    var shape = Skeleton.Voices[i].Shape;
                    writer.Write(shape.TonguePosition);
                    writer.Write(shape.TongueDiameter);
                    writer.Write(shape.Lips);
                    writer.Write(shape.Velum);
                    writer.Write(shape.GlottalTension);
                    writer.Write(shape.PitchHz);
                }
            }
            if (Lifetime != null)
            {
                writer.Write(LifetimeRevisitTrailerMagic);
                Lifetime.Write(writer);
            }
            byte[] bytes = payload.ToArray();
            using var envelope = new MemoryStream();
            using var manifest = new BinaryWriter(envelope);
            using var digest = SHA256.Create();
            manifest.Write("DreamMachine.World");
            int version = Home == null ? CheckpointVersion :
                hasTown ? TownCheckpointVersion : hasPhysical ? PhysicalCheckpointVersion : hasMentors ? 10 : 9;
            manifest.Write(version);
            manifest.Write(bytes.Length);
            manifest.Write(digest.ComputeHash(bytes));
            manifest.Write(bytes);
            return envelope.ToArray();
        }

        public static WorldSimulation RestoreCheckpoint(byte[] checkpoint)
        {
            try
            {
                using var envelope = new BinaryReader(new MemoryStream(checkpoint, writable: false));
                if (checkpoint.Length > MaxCheckpointBytes || envelope.ReadString() != "DreamMachine.World")
                    throw new InvalidDataException("Unsupported world checkpoint.");
                int version = envelope.ReadInt32();
                if (version < CheckpointVersion || version > TownCheckpointVersion)
                    throw new InvalidDataException("Unsupported world checkpoint.");
                int length = envelope.ReadInt32();
                if (length < 0 || length != envelope.BaseStream.Length - envelope.BaseStream.Position - 32)
                    throw new InvalidDataException("Invalid checkpoint payload length.");
                byte[] expected = envelope.ReadBytes(32);
                byte[] bytes = envelope.ReadBytes(length);
                using var digest = SHA256.Create();
                if (!expected.SequenceEqual(digest.ComputeHash(bytes)))
                    throw new InvalidDataException("World checkpoint checksum failed.");
                using var payload = new BinaryReader(new MemoryStream(bytes, writable: false));
                WorldSimulation world = ReadCheckpoint(payload);
                if (version != CheckpointVersion)
                {
                    if (!world.EnableHouseholdLife()) throw new InvalidDataException("Household activity roster does not match.");
                    world.Home.Read(payload, version);
                    if (version >= 6 && payload.ReadBoolean())
                        world.PhysicalPractice = HouseholdGripSession.Read(payload, world.Find(HouseholdGripSession.Arthur), world.TickCount);
                    if (version >= 7) world.Home.ReadBallTransfer(payload, version >= 11);
                    if (version >= 8) world.ReadSkeleton(payload);
                    if (version >= 9) world.ReadWalkers(payload);
                    if (version >= TownCheckpointVersion)
                    {
                        if (payload.ReadBoolean()) world.ReadMentorSnapshots(payload);
                        if (payload.ReadBoolean()) world.Home.ReadPhysicalBodies(payload);
                        world.Skeleton.ReadTownCheckpoint(payload, world.TickCount, world.DayIndex);
                    }
                    else
                    {
                        if (version >= 10) world.ReadMentorSnapshots(payload);
                        if (version >= 11) world.Home.ReadPhysicalBodies(payload);
                    }
                }
                while (payload.BaseStream.Position + 4 <= payload.BaseStream.Length)
                {
                    uint maybeMagic = payload.ReadUInt32();
                    if (maybeMagic == ConversationTrailerMagic)
                        world.Conversation.ReadCheckpoint(payload);
                    else if (maybeMagic == S612TrailerMagic)
                        world.ReadS612Trailer(payload);
                    else if (maybeMagic == LifetimeTrailerMagic || maybeMagic == LifetimeSleepTrailerMagic ||
                        maybeMagic == LifetimeRevisitTrailerMagic)
                        world.Lifetime = LifetimeDevelopment.Read(payload, world.Home, maybeMagic != LifetimeTrailerMagic,
                            maybeMagic == LifetimeRevisitTrailerMagic);
                    else if (maybeMagic == VocalConditionTrailerMagic)
                    {
                        if (world.Skeleton == null) throw new InvalidDataException("Missing vocal anatomy.");
                        for (int i = 0; i < FamilySeats.Count; i++)
                        {
                            float fatigue = payload.ReadSingle(), soreness = payload.ReadSingle();
                            if (!(fatigue >= 0f && fatigue <= 1f && soreness >= 0f && soreness <= 1f))
                                throw new InvalidDataException("Invalid vocal condition.");
                            world._vocalFatigue[i] = fatigue;
                            world._vocalSoreness[i] = soreness;
                            world.Skeleton.Voices[i].Shape = new TractShape
                            {
                                TonguePosition = ReadVocalFloat(payload),
                                TongueDiameter = ReadVocalFloat(payload),
                                Lips = ReadVocalFloat(payload),
                                Velum = ReadVocalFloat(payload),
                                GlottalTension = ReadVocalFloat(payload),
                                PitchHz = ReadVocalFloat(payload)
                            };
                            world.Skeleton.Voices[i].ApplyCommand(ref world.Skeleton.Mouths[i]);
                        }
                    }
                    else
                        throw new InvalidDataException("Unexpected trailing checkpoint data.");
                }
                if (payload.BaseStream.Position != payload.BaseStream.Length)
                    throw new InvalidDataException("Unexpected trailing checkpoint data.");
                return world;
            }
            catch (Exception error) when (error is EndOfStreamException || error is FormatException ||
                error is InvalidOperationException || error is ArgumentException)
            {
                throw new InvalidDataException("Invalid world checkpoint.", error);
            }
        }

        static float ReadVocalFloat(BinaryReader reader)
        {
            float value = reader.ReadSingle();
            return float.IsFinite(value) ? value : throw new InvalidDataException("Invalid vocal articulation.");
        }

        static WorldSimulation ReadCheckpoint(BinaryReader reader)
        {
            var preset = (QualityPreset)reader.ReadInt32();
            int tick = reader.ReadInt32();
            float seconds = reader.ReadSingle();
            int lastDay = reader.ReadInt32();
            if (!Enum.IsDefined(typeof(QualityPreset), preset) || tick < 0 ||
                float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0)
                throw new InvalidDataException("Invalid checkpoint clock or quality preset.");
            var population = new PopulationConfig { IsHousehold = reader.ReadBoolean() };
            int count = reader.ReadInt32();
            if (count < 2 || count > 1024) throw new InvalidDataException("Invalid checkpoint population.");
            for (int i = 0; i < count; i++)
            {
                population.People.Add(new PersonSpec
                {
                    Id = reader.ReadString(), DisplayName = reader.ReadString(), Sex = (Sex)reader.ReadInt32(),
                    Group = (GroupId)reader.ReadInt32(), Style = (GroupStyle)reader.ReadInt32(),
                    Role = (MemberRole)reader.ReadInt32(), IsLeader = reader.ReadBoolean(),
                    PairedWithId = reader.ReadString(), BirthSeed = reader.ReadInt32()
                });
            }
            population.Validate();
            if (population.People.Select(person => person.Id).Distinct().Count() != count)
                throw new InvalidDataException("Duplicate checkpoint identities.");
            var world = Create(population, preset, 0);
            world.TickCount = tick;
            world.SimSeconds = seconds;
            world._lastLoggedDay = lastDay;
            int width = reader.ReadInt32(), height = reader.ReadInt32();
            if (width != world.GridSize || height != world.GridSize)
                throw new InvalidDataException("Checkpoint grid dimensions do not match the preset.");
            world.Elements.ReadCheckpoint(reader);
            foreach (SimChild child in world.Children)
            {
                AgentPersistentState state = AgentPersistentState.FromJson(reader.ReadString(), false);
                if (state.AgentId != child.Spec.Id || state.BirthSeed != child.Spec.BirthSeed)
                    throw new InvalidDataException("Checkpoint child does not match " + child.Spec.Id);
                BindChildState(child, state);
                child.Mind.Condition = (MindCondition)reader.ReadInt32();
                child.X = reader.ReadSingle();
                child.Z = reader.ReadSingle();
                child.Yaw = reader.ReadSingle();
                child.SawParentPour = reader.ReadBoolean();
                for (int i = 0; i < child.Pose.Length; i++) child.Pose[i] = reader.ReadSingle();
                state.Walker.InitialDistance = reader.ReadSingle();
                state.Walker.RecordRolloutRom = reader.ReadBoolean();
                child.Body.ReadCheckpoint(reader);
                state.Emotions.ReadCheckpoint(reader);
                child.Wetware.ReadCheckpoint(reader);
            }
            for (int i = 0; i < world.Infants.Length; i++)
                world.Infants[i] = i < world.Children.Count ? world.Children[i].State.Infant : new InfantState();
            int samples = reader.ReadInt32();
            if (samples < 0 || samples > MaxCheckpointBytes / 80)
                throw new InvalidDataException("Invalid physiology log length.");
            for (int i = 0; i < samples; i++)
            {
                var sample = new PhysiologySample { AgentId = reader.ReadString(), Day = reader.ReadInt32(), Phase = reader.ReadString() };
                sample.ReadCheckpoint(reader);
                world.PhysiologyLog.Add(sample);
            }
            int interventions = reader.ReadInt32();
            if (interventions < 0 || interventions > MaxCheckpointBytes / 16)
                throw new InvalidDataException("Invalid intervention count.");
            for (int i = 0; i < interventions; i++)
                world._interventions.Add(new ResearchIntervention(reader.ReadInt32(), reader.ReadString(),
                    reader.ReadString(), reader.ReadString(), reader.ReadString(), reader.ReadString(), reader.ReadString()));
            return world;
        }

        void WriteSkeleton(BinaryWriter writer)
        {
            if (Skeleton == null || Skeleton.Motors == null || Skeleton.Motors.Length != HouseholdSkeleton.Seats)
                throw new InvalidDataException("Skeleton seat count does not match.");
            writer.Write((byte)Skeleton.Motors.Length);
            for (int i = 0; i < Skeleton.Motors.Length; i++)
            {
                if (Skeleton.Motors[i] == null) throw new InvalidDataException("Skeleton motor is missing.");
                Skeleton.Motors[i].WriteSkeleton(writer);
            }
        }

        void ReadSkeleton(BinaryReader reader)
        {
            int count = reader.ReadByte();
            if (Skeleton == null || count != HouseholdSkeleton.Seats || count != Skeleton.Motors.Length)
                throw new InvalidDataException("Skeleton seat count does not match.");
            for (int i = 0; i < count; i++)
            {
                if (Skeleton.Motors[i] == null) throw new InvalidDataException("Skeleton motor is missing.");
                Skeleton.Motors[i].ReadSkeleton(reader);
            }
        }

        void WriteWalkers(BinaryWriter writer)
        {
            if (Skeleton == null || Skeleton.Walkers == null || Skeleton.Walkers.Length != HouseholdSkeleton.Seats)
                throw new InvalidDataException("Walker seat count does not match.");
            writer.Write((byte)Skeleton.Walkers.Length);
            for (int i = 0; i < Skeleton.Walkers.Length; i++)
            {
                if (Skeleton.Walkers[i] == null) throw new InvalidDataException("Skeleton walker is missing.");
                Skeleton.Walkers[i].WriteCheckpoint(writer);
            }
        }

        void ReadWalkers(BinaryReader reader)
        {
            int count = reader.ReadByte();
            if (Skeleton == null || count != HouseholdSkeleton.Seats || count != Skeleton.Walkers.Length)
                throw new InvalidDataException("Walker seat count does not match.");
            for (int i = 0; i < count; i++)
            {
                if (Skeleton.Walkers[i] == null) throw new InvalidDataException("Skeleton walker is missing.");
                Skeleton.Walkers[i].ReadCheckpoint(reader);
            }
        }

        bool HasValidMentorSnapshots()
        {
            for (int i = 0; i < MentorSnapshots.Length; i++)
                if (MentorSnapshots[i].Valid) return true;
            return false;
        }

        void WriteMentorSnapshots(BinaryWriter writer)
        {
            writer.Write((byte)MentorSnapshots.Length);
            for (int i = 0; i < MentorSnapshots.Length; i++)
            {
                MentorPhysicalSnapshot s = MentorSnapshots[i];
                writer.Write(s.Valid);
                writer.Write(s.PosX);
                writer.Write(s.PosY);
                writer.Write(s.PosZ);
                writer.Write(s.YawDeg);
                writer.Write(s.BedPhase);
                writer.Write(s.SleepReclineWeight);
                writer.Write(s.SeatedWeight);
                writer.Write(s.Seated);
                writer.Write(s.Sleeping);
                writer.Write(s.SeatItem);
            }
        }

        void ReadMentorSnapshots(BinaryReader reader)
        {
            int count = reader.ReadByte();
            if (count < 0 || count > 8) throw new InvalidDataException("Invalid mentor snapshot count.");
            for (int i = 0; i < count; i++)
            {
                var s = new MentorPhysicalSnapshot
                {
                    Valid = reader.ReadBoolean(),
                    PosX = reader.ReadSingle(),
                    PosY = reader.ReadSingle(),
                    PosZ = reader.ReadSingle(),
                    YawDeg = reader.ReadSingle(),
                    BedPhase = reader.ReadInt32(),
                    SleepReclineWeight = reader.ReadSingle(),
                    SeatedWeight = reader.ReadSingle(),
                    Seated = reader.ReadBoolean(),
                    Sleeping = reader.ReadBoolean(),
                    SeatItem = reader.ReadInt32()
                };
                if (i < MentorSnapshots.Length) MentorSnapshots[i] = s;
            }
        }

        public static WorldSimulation LoadCheckpoint(string path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                if (stream.Length > MaxCheckpointBytes) throw new InvalidDataException("World checkpoint exceeds size limit.");
                using var reader = new BinaryReader(stream);
                return RestoreCheckpoint(reader.ReadBytes((int)stream.Length));
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        public static WorldSimulation LoadPrimaryCheckpoint(string path)
        {
            WorldSimulation world = LoadCheckpoint(path);
            if (world == null && File.Exists(path + ".previous"))
                throw new InvalidDataException("The primary world checkpoint is missing. A previous checkpoint is available.");
            return world;
        }

        public void SaveCheckpoint(string path)
        {
            PublishCheckpoint(path, CaptureCheckpoint(), file => LoadPrimaryCheckpoint(file) != null);
        }

        public static void PublishCheckpoint(string path, byte[] data, Func<string, bool> validate,
            bool replaceExisting = true)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string pending = path + "." + Guid.NewGuid().ToString("N") + ".pending";
            try
            {
                using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write))
                {
                    stream.Write(data, 0, data.Length);
                    stream.Flush(true);
                }
                if (!validate(pending)) throw new InvalidDataException("Pending checkpoint is missing.");
                if (replaceExisting && validate(path)) File.Replace(pending, path, path + ".previous");
                else File.Move(pending, path);
            }
            finally
            {
                File.Delete(pending);
            }
        }

        bool HasS612TrailerState =>
            CultureArchive.Artifacts.Count > 0 || _individuallySleeping.Count > 0;

        void WriteS612Trailer(BinaryWriter writer)
        {
            var sleeping = _individuallySleeping.OrderBy(id => id, StringComparer.Ordinal).ToList();
            writer.Write(sleeping.Count);
            for (int i = 0; i < sleeping.Count; i++)
                writer.Write(sleeping[i]);
            writer.Write(MiniJson.Stringify(CultureArchive.ToData()));
        }

        void ReadS612Trailer(BinaryReader reader)
        {
            _individuallySleeping.Clear();
            int sleepCount = reader.ReadInt32();
            for (int i = 0; i < sleepCount; i++)
                _individuallySleeping.Add(reader.ReadString());

            string archiveJson = reader.ReadString();
            var parsed = DreamMachine.Universe.CulturalArchive.FromData(MiniJson.AsObject(MiniJson.Parse(archiveJson)));
            CultureArchive.Artifacts.Clear();
            foreach (var kv in parsed.Artifacts)
                CultureArchive.Artifacts[kv.Key] = kv.Value;
        }
    }
}
