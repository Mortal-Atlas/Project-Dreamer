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

        public void Advance(float simSeconds, int youngerStage, LocationLoader loader)
        {
            float span = WorldSimulation.DayLength;
            float day = span <= 0f ? 0f : simSeconds % span;
            if (day < 0f) day += span;
            int pick = 0;
            for (int i = 0; i < Legs.Length; i++)
                if (day >= Legs[i].At) pick = i;
            Leg leg = Legs[pick];
            bool baby = youngerStage < TownContract.WalkStage;
            Stroller = leg.StrollerSlot && baby;
            ParentPresent = true;
            MentorPresent = !Stroller;
            ChildAttended = ParentPresent;
            if (Stroller) SawStroller = true;
            if (!ChildAttended) UnattendedTicks++;
            if (Place != leg.Place)
            {
                if (loader != null) loader.GoTo(leg.Place, leg.Spawn, BlendSeconds);
                Place = leg.Place;
                Moves++;
            }
            if (Place == "store") SawStore = true;
            else if (Place == "playground") SawPlayground = true;
            else if (Place == "home") SawHome = true;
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
