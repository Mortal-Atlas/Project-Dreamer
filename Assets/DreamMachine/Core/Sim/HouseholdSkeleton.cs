using System.IO;
using System.Numerics;
using DreamMachine.Body;
using DreamMachine.Brain;
using DreamMachine.Social;

namespace DreamMachine.Sim
{
    /// <summary>
    /// One pass of the family scaffolds on the household tick. Unity only reads it.
    /// A tick does not allocate. Ollama is asked off the tick; a missing model stays on a scripted line.
    /// </summary>
    public sealed class HouseholdSkeleton : IUtteranceSink
    {
        public const int Seats = FamilySeats.Count;

        public readonly ProceduralMotor[] Motors = new ProceduralMotor[Seats];
        public readonly SkinPainMap[] Skin = new SkinPainMap[Seats];
        public readonly MouthState[] Mouths = new MouthState[Seats];
        public readonly BabbleLearner[] Voices = new BabbleLearner[Seats];
        public readonly PhonemeStream[] Ears = new PhonemeStream[Seats];
        public readonly FamilyDirector Director = new FamilyDirector();
        public readonly MemoryWorld Memory = new MemoryWorld();
        public readonly MentorDialogue Dialogue;
        public readonly MotifSpread Songs = new MotifSpread();
        public readonly IdColorBuffer Colors = new IdColorBuffer();
        public readonly FamilyWalker[] Walkers = new FamilyWalker[Seats];
        public readonly float[] ListenerDistance = new float[Seats];
        public readonly byte[] RenderMark = new byte[Seats];
        public readonly GridOcclusion Occlusion;
        public VisitState Visit;
        public MentorPost Mentor;
        public bool RunEnded;
        public string LastLine = "";
        public int AllowedTraining;
        public bool TrainingLoaded;
        public int HolidaySongId;
        public LocationId Place = LocationId.Home;
        public readonly FamilyTravel Travel = new FamilyTravel();
        public readonly HouseholdOutingDirector Outing = new HouseholdOutingDirector();
        public readonly LocationLoader Places = new LocationLoader();

        readonly CpuIdColorTable _colors;
        readonly float[] _felt = new float[5];
        readonly byte[] _phoneme = new byte[Seats];
        readonly float[] _level = new float[Seats];
        readonly float[] _pitch = new float[Seats];
        int _offerSeat;
        int _nativeSkinSeats;
        int _notedDay = -1;
        int _lastScheduledVisitDay = -1;
        bool _asked;

        static readonly float[] SeatX = { -1.6f, -0.6f, 0.5f, 1.4f };
        static readonly float[] SeatZ = { 0.4f, 0.4f, 1.1f, 1.1f };

        public static HouseholdSkeleton For(WorldSimulation world) => new HouseholdSkeleton(world);

        HouseholdSkeleton(WorldSimulation world)
        {
            Occlusion = new GridOcclusion(world.Elements, WorldSimulation.HalfExtent);
            var rows = new PerceivedObject[Seats];
            byte[] red = { 70, 170, 220, 230 };
            byte[] green = { 110, 90, 170, 190 };
            byte[] blue = { 180, 110, 120, 90 };
            for (int i = 0; i < Seats; i++)
            {
                int seed = 1 + i;
                if (world.Population != null)
                {
                    var person = world.Population.Find(FamilySeats.Keys[i]);
                    if (person != null) seed = person.BirthSeed;
                }
                Motors[i] = new ProceduralMotor(seed);
                if (i <= FamilySeats.Mother) Motors[i].AdvanceGrowth(HumanoidAnatomy.AdultAgeDays, true);
                Walkers[i] = new FamilyWalker();
                Walkers[i].ScriptedFallback = i <= FamilySeats.Mother;
                Walkers[i].AddLocomotionComponents();
                Skin[i] = new SkinPainMap();
                Mouths[i] = MouthState.Create();
                Voices[i] = new BabbleLearner(i <= FamilySeats.Mother ? 1f : 0f);
                if (i <= FamilySeats.Mother)
                    for (int n = 0; n < 12; n++) Voices[i].NudgeToward((byte)PhonemeClass.Vowel, 180f);
                Ears[i] = new PhonemeStream();
                rows[i] = new PerceivedObject { Id = (ushort)(i + 1), R = red[i], G = green[i], B = blue[i] };
                ListenerDistance[i] = 0.4f + 0.35f * i;
            }
            _colors = new CpuIdColorTable(rows);
            Colors.Read(_colors);
            Places.LoadedScene = "home";
            Dialogue = new MentorDialogue(new OllamaHttpClient());
            Mentor = new MentorPost { Seat = FamilySeats.Mother, BornAdult = true, CareUntilMilestone = 1 };
            VoiceRenderGate.MarkNearest(ListenerDistance, Seats, RenderMark, VoiceRenderGate.DefaultNearest);
        }

        public SkinPainMap UseNativeSkinSource(int seat)
        {
            _nativeSkinSeats |= 1 << seat;
            return Skin[seat];
        }

        public void EndRun()
        {
            RunEnded = true;
            Director.EndRun();
        }

        public void Step(WorldSimulation world, bool night)
        {
            if (RunEnded || Director.Ended) return;
            float dt = WorldSimulation.Dt;
            int day = world.DayIndex;
            if (day != _notedDay)
            {
                if (_notedDay >= 0) Consolidate(_notedDay);
                _notedDay = day;
                NoteDay(world, day);
            }
            byte heard = (byte)PhonemeClass.Vowel;
            float heardPitch = 180f;
            for (int i = 0; i < Seats; i++)
            {
                if (night) Motors[i].AdvanceGrowth(dt / WorldSimulation.DayLength, true);
                float age = i <= FamilySeats.Mother ? HumanoidAnatomy.AdultAgeDays : ChildAge(world, i);
                if (i > FamilySeats.Mother) Walkers[i].ResumeLivedAge(age);
                int look = i == FamilySeats.Son ? FamilySeats.Daughter : FamilySeats.Son;
                Walkers[i].Step(age, dt, world.SimSeconds, !night, SeatX[look], SeatZ[look]);
                ApplyWalker(i, Walkers[i].Pose);
                Motors[i].Tick(dt);
                var posed = Walkers[i].Pose;
                posed.Overlaps = BodyClearance.CountOverlaps(Motors[i]);
                Walkers[i].Pose = posed;
                if ((_nativeSkinSeats & (1 << i)) == 0)
                {
                    ApplyTouch(i);
                    Skin[i].Tick(dt);
                }
                if (i > FamilySeats.Mother) continue;
                Voices[i].ApplyCommand(ref Mouths[i]);
                _offerSeat = i;
                Voices[i].Speak(i, world.TickCount, 0.35f, this);
                heard = _phoneme[i];
                heardPitch = _pitch[i];
            }
            for (int i = FamilySeats.Son; i < Seats; i++)
            {
                Mouths[i].CopyProprioception(_felt);
                Voices[i].CommandFromFelt(heard, heardPitch, _felt[0], _felt[1], _felt[2], _felt[4]);
                Voices[i].ApplyCommand(ref Mouths[i]);
                _offerSeat = i;
                Voices[i].Speak(i, world.TickCount, 0.25f, this);
            }
            for (int i = 0; i < Seats; i++)
            {
                Mouths[i].Tick(dt);
                for (int s = 0; s < Seats; s++)
                {
                    var source = new Vector3(SeatX[s], 1f, SeatZ[s]);
                    var head = new Vector3(SeatX[i], 1f, SeatZ[i]);
                    float transmission = Occlusion.Transmission(source, head);
                    Ears[i].Push(world.TickCount, _phoneme[s], _level[s] * transmission);
                }
            }
            int younger = (int)Motors[FamilySeats.Son].Stage;
            int daughterStage = (int)Motors[FamilySeats.Daughter].Stage;
            if (daughterStage < younger) younger = daughterStage;
            Outing.BeforeTravel(world);
            Travel.Advance(world.SimSeconds, younger, Places);
            Place = Travel.AsLocation();
            Outing.AfterTravel(world);
            VoiceRenderGate.MarkNearest(ListenerDistance, Seats, RenderMark, VoiceRenderGate.DefaultNearest);
            if (!_asked)
            {
                _asked = true;
                Dialogue.Ask(Director, FamilySeats.Mother, world.TickCount, "What are we doing today?", false, 1, false);
            }
            string line = Dialogue.Poll(world.TickCount);
            if (!string.IsNullOrEmpty(line)) LastLine = line;
            if (world.Home != null) AdvanceScheduledVisit(world, day, night);
            Director.Advance();
        }

        public void Offer(in UtteranceEvent utterance)
        {
            if ((uint)_offerSeat >= (uint)Seats) return;
            _phoneme[_offerSeat] = utterance.Phoneme;
            _level[_offerSeat] = utterance.Loudness;
            _pitch[_offerSeat] = utterance.PitchHz;
        }

        void AdvanceScheduledVisit(WorldSimulation world, int day, bool night)
        {
            const int repeatDays = 7;
            const float arrivalSeconds = .5f;
            const float departureSeconds = 5.5f;
            float seconds = world.SimSeconds % WorldSimulation.DayLength;
            bool visitWindow = !night && Place == LocationId.Home &&
                seconds >= arrivalSeconds && seconds < departureSeconds;
            if (Visit.Present)
            {
                if (!visitWindow || day != _lastScheduledVisitDay)
                {
                    VisitorRoster.TryLeave(ref Visit, world.TickCount);
                    Visit.SaidGoodbye = false;
                }
                return;
            }
            if (!visitWindow || (_lastScheduledVisitDay >= 0 && day - _lastScheduledVisitDay < repeatDays))
                return;
            if (!VisitorRoster.TryArrive((int)world.MinAgeDays(), 0, world.TickCount, out VisitState visit,
                    parentGreetingObserved: false))
                return;
            Visit = visit;
            _lastScheduledVisitDay = day;
            Director.Schedule(world.TickCount, DirectorEventKind.TownVisit, FamilySeats.Mother, FamilySeats.Son);
        }

        internal bool HasTownCheckpoint => Travel.Moves > 0 || Visit.VisitorNameId > 0;

        internal void WriteTownCheckpoint(BinaryWriter writer)
        {
            Travel.WriteCheckpoint(writer);
            writer.Write(_lastScheduledVisitDay);
            writer.Write(Visit.VisitorNameId);
            writer.Write(Visit.ArriveTick);
            writer.Write(Visit.LeaveTick);
            writer.Write(Visit.Present);
            writer.Write(Visit.ParentGreeted);
            writer.Write(Visit.SaidGoodbye);
            writer.Write(_asked);
            Outing.WriteCheckpoint(writer);
        }

        internal void ReadTownCheckpoint(BinaryReader reader, int tick, int day)
        {
            Travel.ReadCheckpoint(reader, Places);
            Place = Travel.AsLocation();
            _lastScheduledVisitDay = reader.ReadInt32();
            Visit = new VisitState
            {
                VisitorNameId = reader.ReadInt32(),
                ArriveTick = reader.ReadInt32(),
                LeaveTick = reader.ReadInt32(),
                Present = reader.ReadBoolean(),
                ParentGreeted = reader.ReadBoolean(),
                SaidGoodbye = reader.ReadBoolean()
            };
            if (_lastScheduledVisitDay < -1 || _lastScheduledVisitDay > day ||
                Visit.ArriveTick < 0 || Visit.ArriveTick > tick || Visit.LeaveTick < 0 || Visit.LeaveTick > tick ||
                (Visit.Present && Visit.VisitorNameId <= 0))
                throw new InvalidDataException("Invalid household visit progress.");
            _asked = reader.ReadBoolean();
            Outing.ReadCheckpoint(reader);
        }

        public bool ConsiderVisitor(int ageDays, int tick)
        {
            if (Visit.Present || Visit.SaidGoodbye) return false;
            if (!VisitorRoster.TryArrive(ageDays, 0, tick, out VisitState visit)) return false;
            Visit = visit;
            Director.Schedule(tick, DirectorEventKind.TownVisit, FamilySeats.Mother, FamilySeats.Son);
            return true;
        }

        public bool TryLoadTraining(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            var sources = TrainingManifest.Load(path);
            int allowed = 0;
            for (int i = 0; i < sources.Count; i++)
                if (TrainingGate.Allows(sources[i])) allowed++;
            AllowedTraining = allowed;
            TrainingLoaded = true;
            return true;
        }

        public bool OfferTeacher(TrainingSource source, IPoseTeacher teacher)
        {
            if (!TrainingGate.TrainsPhysics(source)) return false;
            return Motors[FamilySeats.Son].AcceptTeacher(teacher);
        }

        public string Status
        {
            get
            {
                string visit = Visit.Present
                    ? (Visit.ParentGreeted ? "visitor greeted" : "visit scheduled")
                    : "no visit scheduled";
                string line = LastLine.Length == 0 ? "mentor quiet" : LastLine;
                string song = HolidaySongId == 0 ? "no song" : "song " + HolidaySongId;
                return TownLocations.Get(Place).SceneName + "  " + song + "  " + visit + "  " + line;
            }
        }

        void NoteDay(WorldSimulation world, int day)
        {
            Colors.Read(_colors);
            if (TownCalendar.Notice(TownCalendar.DayOfYear(day), out HolidayNotice notice)
                && notice.Beat == HolidayBeat.Ritual && notice.SongMotifId != 0)
            {
                HolidaySongId = notice.SongMotifId;
                for (int i = 0; i < Seats; i++) Songs.Note(notice.SongMotifId, i);
            }
            for (int i = 0; i < Seats; i++)
            {
                Memory.Minds[i].Record(i, 1 + (day & 3), world.TickCount, 0.1f, (byte)0, day);
                Memory.Minds[i].Habits.Learn((int)Motors[i].Stage + 1, 1, 0.2f);
            }
        }

        void Consolidate(int day)
        {
            for (int i = 0; i < Seats; i++) Memory.Minds[i].Sleep(day);
        }

        static float ChildAge(WorldSimulation world, int seat)
        {
            var child = world.Find(FamilySeats.Keys[seat]);
            return child != null ? child.Body.AgeDays : 0f;
        }

        void ApplyWalker(int seat, LocomotionSample pose)
        {
            ProceduralMotor motor = Motors[seat];
            motor.Target[(int)ProceduralBone.LeftThigh] = pose.LeftHip;
            motor.Target[(int)ProceduralBone.RightThigh] = pose.RightHip;
            motor.Target[(int)ProceduralBone.LeftShin] = pose.LeftKnee;
            motor.Target[(int)ProceduralBone.RightShin] = pose.RightKnee;
            motor.Target[(int)ProceduralBone.LeftUpperArm] = pose.LeftShoulder;
            motor.Target[(int)ProceduralBone.RightUpperArm] = pose.RightShoulder;
            motor.Target[(int)ProceduralBone.Head] = pose.HeadYaw;
            motor.Target[(int)ProceduralBone.Spine] = pose.Breath + pose.PelvisDrop * 0.15f;
        }

        void ApplyTouch(int seat)
        {
            ProceduralMotor motor = Motors[seat];
            SkinPainMap skin = Skin[seat];
            int n = motor.TouchCount;
            if (n > motor.Touches.Length) n = motor.Touches.Length;
            for (int t = 0; t < n; t++)
            {
                SelfTouch touch = motor.Touches[t];
                if (touch.Gap > 0.002f) continue;
                float pressure = 1f - touch.Gap / BodyClearance.TouchBand;
                if (pressure < 0f) pressure = 0f;
                if (pressure > 1f) pressure = 1f;
                skin.SetPressure(touch.PatchA, pressure);
                skin.SetPressure(touch.PatchB, pressure);
            }
        }
    }
}
