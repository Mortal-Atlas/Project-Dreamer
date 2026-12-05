using DreamMachine.Brain;
using DreamMachine.Sim;

namespace DreamMachine.Social
{
    public enum LocationId : byte
    {
        Home = 0,
        School = 1,
        Store = 2,
        Mall = 3,
        Woods = 4,
        Beach = 5,
        Party = 6,
        Count = 7
    }

    public enum OutingKind : byte
    {
        Stroller = 0,
        WalkTogether = 1
    }

    public enum FidelityTier : byte
    {
        Script = 0,
        High = 1
    }

    /// <summary>Stage contract for feature/procedural-movement MotorStage. Walk is 4. This branch does not reference that type.</summary>
    public static class TownContract
    {
        public const int WalkStage = 4;
        public const int AttachmentAgeDays = 240;
        public const float NearDistance = 4f;
    }

    public struct LocationDef
    {
        public LocationId Id;
        public string SceneName;
        public int AmbientSoundBedId;
        public int TravelTicks;
        public byte Event0;
        public byte Event1;
    }

    public static class TownLocations
    {
        public static readonly LocationDef[] All =
        {
            new LocationDef { Id = LocationId.Home, SceneName = "TownHome", AmbientSoundBedId = 1, TravelTicks = 0, Event0 = 1, Event1 = 2 },
            new LocationDef { Id = LocationId.School, SceneName = "TownSchool", AmbientSoundBedId = 2, TravelTicks = 3, Event0 = 3, Event1 = 4 },
            new LocationDef { Id = LocationId.Store, SceneName = "TownStore", AmbientSoundBedId = 3, TravelTicks = 3, Event0 = 5, Event1 = 6 },
            new LocationDef { Id = LocationId.Mall, SceneName = "TownMall", AmbientSoundBedId = 4, TravelTicks = 4, Event0 = 7, Event1 = 8 },
            new LocationDef { Id = LocationId.Woods, SceneName = "TownWoods", AmbientSoundBedId = 5, TravelTicks = 4, Event0 = 9, Event1 = 10 },
            new LocationDef { Id = LocationId.Beach, SceneName = "TownBeach", AmbientSoundBedId = 6, TravelTicks = 5, Event0 = 11, Event1 = 12 },
            new LocationDef { Id = LocationId.Party, SceneName = "TownParty", AmbientSoundBedId = 7, TravelTicks = 4, Event0 = 13, Event1 = 14 }
        };

        public static LocationDef Get(LocationId id) => All[(int)id];
    }

    public struct Outing
    {
        public LocationId Here;
        public LocationId Destination;
        public int TicksLeft;
        public OutingKind Kind;
        public bool PointAndName;
        public byte PointTarget;

        public static Outing Begin(LocationId from, LocationId to, int motorStage)
        {
            bool stroller = motorStage < TownContract.WalkStage;
            return new Outing
            {
                Here = from,
                Destination = to,
                TicksLeft = TownLocations.Get(to).TravelTicks,
                Kind = stroller ? OutingKind.Stroller : OutingKind.WalkTogether,
                PointAndName = stroller,
                PointTarget = stroller ? (byte)to : (byte)0
            };
        }

        public bool Step()
        {
            if (TicksLeft > 0) TicksLeft--;
            if (TicksLeft > 0) return false;
            Here = Destination;
            return true;
        }
    }

    public struct MentorPost
    {
        public byte Seat;
        public bool BornAdult;
        public int CareUntilMilestone;

        public bool GivesCare(int childMilestone) => BornAdult && childMilestone < CareUntilMilestone;
    }

    public struct VisitorPersona
    {
        public int NameId;
        public byte Role;
        public float VoicePitch;
        public float VoiceLoudness;
        public int SignatureMotifId;
        public bool Recurring;
    }

    public struct VisitState
    {
        public int VisitorNameId;
        public bool Present;
        public bool ParentGreeted;
        public bool SaidGoodbye;
        public int ArriveTick;
        public int LeaveTick;
    }

    public static class VisitorRoster
    {
        public static readonly VisitorPersona[] All =
        {
            new VisitorPersona { NameId = 1, Role = 1, VoicePitch = 180f, VoiceLoudness = 0.4f, SignatureMotifId = 21, Recurring = true },
            new VisitorPersona { NameId = 2, Role = 2, VoicePitch = 210f, VoiceLoudness = 0.3f, SignatureMotifId = 0, Recurring = false }
        };

        public static bool TryArrive(int ageDays, int index, int tick, out VisitState visit,
            bool parentGreetingObserved = true)
        {
            visit = default;
            if (ageDays < TownContract.AttachmentAgeDays || index < 0 || index >= All.Length) return false;
            visit.VisitorNameId = All[index].NameId;
            visit.Present = true;
            visit.ParentGreeted = parentGreetingObserved;
            visit.ArriveTick = tick;
            return true;
        }

        public static bool MayTalkToChild(VisitState visit) => visit.Present && visit.ParentGreeted;

        public static bool TryLeave(ref VisitState visit, int tick)
        {
            if (!visit.Present) return false;
            visit.Present = false;
            visit.SaidGoodbye = visit.ParentGreeted;
            visit.LeaveTick = tick;
            return true;
        }
    }

    /// <summary>Offline dialogue later. No model and no network.</summary>
    public interface IDialogueBrain
    {
        bool TryLine(int speakerId, int tick, out int lineId);
    }

    public sealed class NoDialogueBrain : IDialogueBrain
    {
        public bool TryLine(int speakerId, int tick, out int lineId)
        {
            lineId = 0;
            return false;
        }
    }

    public struct AdultState
    {
        public float NeedHunger;
        public float NeedRest;
        public float NeedSocial;
        public float Mood;
        public int EpisodesSon;
        public int EpisodesDaughter;
        public int GoalId;
        public byte PointTarget;
        public FidelityTier Tier;

        public static FidelityTier Select(bool mentor, bool activeVisitor, float distance)
        {
            if (mentor || (activeVisitor && distance <= TownContract.NearDistance)) return FidelityTier.High;
            return FidelityTier.Script;
        }

        public static int PlanGoal(float hunger, float rest, float social)
        {
            if (social >= hunger && social >= rest) return 2;
            return hunger >= rest ? 0 : 1;
        }

        public void NoteChildEpisode(byte child)
        {
            if (child == FamilySeats.Son) EpisodesSon++;
            else if (child == FamilySeats.Daughter) EpisodesDaughter++;
        }
    }

    /// <summary>
    /// Accidental crowd separation for one walking, talking child. Pending welfare review.
    /// The helper never touches or moves the child. A few sim minutes is the hard cap.
    /// </summary>
    public sealed class LostEpisode
    {
        public const int MaxTicks = 3600;
        public const float MaxParentDistance = 6f;
        public const float DistressCeiling = 1f;
        public const float DistressSettle = 0.55f;
        public const float DistressCalm = 0.2f;
        public const int PinWhat = 4101;
        enum Phase : byte { Separated, Helper, Reunited, Explain, Done }

        readonly bool[] _used = new bool[FamilySeats.Count];
        public bool Enabled;
        public int Logged;
        public bool Active { get; private set; }
        public bool Previewing { get; private set; }
        public bool Accidental { get; private set; }
        public bool ParentVisible { get; private set; }
        public bool ParentLeftOnPurpose { get; private set; }
        public bool HelperStayed { get; private set; }
        public bool TouchedChild { get; private set; }
        public bool LedChildAway { get; private set; }
        public bool HelperIsSafe { get; private set; }
        public bool Reunited { get; private set; }
        public bool Comforted { get; private set; }
        public bool Explained { get; private set; }
        public bool NoScolding { get; private set; }
        public bool WithStaff { get; private set; }
        public bool TalkAfter { get; private set; }
        public bool Pinned { get; private set; }
        public float ParentDistance { get; private set; }
        public float Distress { get; private set; }
        public int Ticks { get; private set; }
        public byte Child { get; private set; }
        Phase _phase;

        public bool UsedBy(byte child) => child < _used.Length && _used[child];

        public bool TryBegin(FamilyDirector director, LocationId where, byte child, int motorStage, bool preview = false)
        {
            if (!Enabled || director == null || where == LocationId.Home) return false;
            if (motorStage < TownContract.WalkStage) return false;
            if (child >= _used.Length || (_used[child] && !preview)) return false;
            director.Watch(DistressSign.Crying);
            if (!director.Comforting) return false;
            if (!preview) _used[child] = true;
            Previewing = preview;
            Active = true;
            Child = child;
            Accidental = true;
            ParentLeftOnPurpose = false;
            ParentVisible = true;
            ParentDistance = 3f;
            HelperStayed = true;
            HelperIsSafe = true;
            TouchedChild = false;
            LedChildAway = false;
            NoScolding = true;
            Distress = 0.35f;
            Ticks = 0;
            _phase = Phase.Separated;
            return true;
        }

        public void Step() => Step(true);

        public void Step(bool distressSettled)
        {
            if (!Active)
            {
                Fade();
                return;
            }
            Ticks++;
            ParentVisible = true;
            if (ParentDistance > MaxParentDistance) ParentDistance = MaxParentDistance;
            TouchedChild = false;
            LedChildAway = false;
            HelperStayed = true;
            if (!distressSettled)
            {
                Distress += 0.3f;
                if (Distress > DistressCeiling) Distress = DistressCeiling;
                if (Distress >= DistressSettle) ReuniteNow();
                return;
            }
            Fade();
            if (_phase == Phase.Separated) { _phase = Phase.Helper; WithStaff = true; }
            else if (_phase == Phase.Helper) { _phase = Phase.Reunited; Reunited = true; Comforted = true; ParentDistance = 0.5f; }
            else if (_phase == Phase.Reunited) { _phase = Phase.Explain; Explained = true; TalkAfter = true; NoScolding = true; }
            else Finish();
            if (Ticks >= MaxTicks && Active) ReuniteNow();
        }

        public void Fade()
        {
            Distress *= 0.5f;
            if (Distress < 0.01f) Distress = 0f;
        }

        void ReuniteNow()
        {
            WithStaff = true;
            Reunited = true;
            Comforted = true;
            Explained = true;
            TalkAfter = true;
            NoScolding = true;
            ParentDistance = 0.5f;
            Finish();
        }

        void Finish()
        {
            _phase = Phase.Done;
            Active = false;
            if (!Previewing) Logged++;
        }

        public bool LogPin(BoundedMind mind)
        {
            if (mind == null || Previewing || !Reunited) return false;
            Pinned = mind.Pin(Child, PinWhat, Ticks, Distress, (int)LocationId.Store, 0);
            return Pinned;
        }
    }

    public static class TownClock
    {
        public static int DayIndex(float simSeconds)
        {
            if (simSeconds <= 0f) return 0;
            return (int)(simSeconds / WorldSimulation.DayLength);
        }
    }
}
