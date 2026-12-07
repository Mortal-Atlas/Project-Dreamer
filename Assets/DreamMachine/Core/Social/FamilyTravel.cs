using System.IO;
using DreamMachine.Sim;

namespace DreamMachine.Social
{
    /// <summary>
    /// One day's outings for the family. The schedule is fixed, the tick does not allocate,
    /// and a child is never out without a parent. NPC mentors skip the baby stroller.
    /// </summary>
    public sealed class FamilyTravel
    {
        public const float BlendSeconds = 0.6f;

        struct Leg
        {
            public float At;
            public string Place;
            public string Spawn;
            public bool StrollerSlot;
        }

        static readonly Leg[] Legs =
        {
            new Leg { At = 0f, Place = "home", Spawn = "home-door", StrollerSlot = false },
            new Leg { At = 6f, Place = "street", Spawn = "street-from-home", StrollerSlot = true },
            new Leg { At = 14f, Place = "store", Spawn = "store-door", StrollerSlot = false },
            new Leg { At = 22f, Place = "playground", Spawn = "playground-gate", StrollerSlot = false },
            new Leg { At = 30f, Place = "home", Spawn = "home-door", StrollerSlot = false }
        };

        public string Place = "home";
        public bool ParentPresent = true;
        public bool MentorPresent;
        public bool Stroller;
        public bool ChildAttended = true;
        public bool SawStore;
        public bool SawPlayground;
        public bool SawHome = true;
        public bool SawStroller;
        public int Moves;
        public int UnattendedTicks;
        public bool HoldDepartureFromHome;
        public bool ForceDepart;
        public bool ReturnHomeNow;
        public bool EarlyDepart;
        public float HeldSeconds;

        public void Advance(float simSeconds, int youngerStage, LocationLoader loader)
        {
            float span = WorldSimulation.DayLength;
            float day = span <= 0f ? 0f : simSeconds % span;
            if (day < 0f) day += span;
            int pick = 0;
            for (int i = 0; i < Legs.Length; i++)
                if (day >= Legs[i].At) pick = i;
            if (ReturnHomeNow)
            {
                EarlyDepart = false;
                if (Place != "home") pick = 0;
            }
            else if (ForceDepart && Place == "home")
            {
                EarlyDepart = true;
                ForceDepart = false;
            }
            if (EarlyDepart && pick == 0) pick = 1;
            if (day >= 6f) EarlyDepart = false;
            Leg leg = Legs[pick];
            if (Place == "home" && leg.Place != "home" && HoldDepartureFromHome)
            {
                HeldSeconds += WorldSimulation.Dt;
                return;
            }
            HeldSeconds = 0f;
            bool baby = youngerStage < TownContract.WalkStage;
            Stroller = leg.StrollerSlot && baby;
            ParentPresent = true;
            MentorPresent = !Stroller;
            ChildAttended = ParentPresent;
            if (Stroller) SawStroller = true;
            if (!ChildAttended) UnattendedTicks++;
            if (Place != leg.Place)
            {
                if (loader != null && !loader.GoTo(leg.Place, leg.Spawn, BlendSeconds)) return;
                Place = leg.Place;
                Moves++;
                if (loader != null) loader.Loaded = loader.Preloaded = AsLocation();
            }
            if (Place == "store") SawStore = true;
            else if (Place == "playground") SawPlayground = true;
            else if (Place == "home") SawHome = true;
        }

        internal void WriteCheckpoint(BinaryWriter writer)
        {
            int leg = 0;
            while (leg < Legs.Length - 1 && Legs[leg].Place != Place) leg++;
            if (Legs[leg].Place != Place) throw new InvalidDataException("Unknown household travel stop.");
            writer.Write((byte)leg);
            writer.Write(Stroller);
            writer.Write(SawStore);
            writer.Write(SawPlayground);
            writer.Write(SawStroller);
            writer.Write(Moves);
            writer.Write(HoldDepartureFromHome);
            writer.Write(ForceDepart);
            writer.Write(ReturnHomeNow);
            writer.Write(EarlyDepart);
            writer.Write(HeldSeconds);
        }

        internal void ReadCheckpoint(BinaryReader reader, LocationLoader loader)
        {
            int legIndex = reader.ReadByte();
            if (legIndex >= Legs.Length) throw new InvalidDataException("Invalid household travel stop.");
            Leg leg = Legs[legIndex];
            Place = leg.Place;
            Stroller = reader.ReadBoolean();
            SawStore = reader.ReadBoolean();
            SawPlayground = reader.ReadBoolean();
            SawStroller = reader.ReadBoolean();
            Moves = reader.ReadInt32();
            HoldDepartureFromHome = reader.ReadBoolean();
            ForceDepart = reader.ReadBoolean();
            ReturnHomeNow = reader.ReadBoolean();
            EarlyDepart = reader.ReadBoolean();
            HeldSeconds = reader.ReadSingle();
            if (Moves < 0 || HeldSeconds < 0f || (Stroller && !leg.StrollerSlot))
                throw new InvalidDataException("Invalid household travel progress.");
            ParentPresent = ChildAttended = true;
            MentorPresent = !Stroller;

            // Restore the logical stop without replaying a transition.
            loader.Loaded = loader.Preloaded = AsLocation();
            loader.LoadedScene = loader.PreloadedScene = Place;
            loader.HandOffSpawn = leg.Spawn;
        }

        public LocationId AsLocation()
        {
            if (Place == "store") return LocationId.Store;
            if (Place == "playground") return LocationId.Woods;
            if (Place == "school") return LocationId.School;
            if (Place == "beach") return LocationId.Beach;
            if (Place == "mall") return LocationId.Mall;
            if (Place == "street") return LocationId.Party;
            return LocationId.Home;
        }
    }
}
