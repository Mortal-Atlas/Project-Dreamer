namespace DreamMachine.Social
{
    /// <summary>
    /// A parent feeds or rests a child before hunger or exhaustion can sit at the floor.
    /// The response is logged. The streak above the ceiling cannot pass the cap.
    /// </summary>
    public sealed class CaregiverNeeds
    {
        public const float FeedHunger = 0.7f;
        public const float RestEnergy = 0.2f;
        public const float HungerCeiling = 0.85f;
        public const float EnergyFloor = 0.15f;
        public const int CapTicks = 40;
        const int Slots = 8;
        const int LogSlots = 64;
        readonly int[] _hunger = new int[Slots];
        readonly int[] _energy = new int[Slots];
        public readonly int[] LogTick = new int[LogSlots];
        public readonly byte[] LogChild = new byte[LogSlots];
        public readonly byte[] LogKind = new byte[LogSlots];
        public int Responses;

        public int HungerStreak(int slot) => _hunger[Slot(slot)];
        public int EnergyStreak(int slot) => _energy[Slot(slot)];

        public void Apply(int slot, float hunger, float energy, int tick, ref bool eating, ref bool resting)
        {
            int i = Slot(slot);
            if (hunger > HungerCeiling) _hunger[i]++; else _hunger[i] = 0;
            if (energy < EnergyFloor) _energy[i]++; else _energy[i] = 0;
            bool feed = hunger > FeedHunger || _hunger[i] >= CapTicks;
            bool rest = energy < RestEnergy || _energy[i] >= CapTicks;
            if (feed) eating = true;
            if (rest) resting = true;
            if (!feed && !rest) return;
            if (Responses < LogSlots)
            {
                LogTick[Responses] = tick;
                LogChild[Responses] = (byte)i;
                LogKind[Responses] = (byte)((feed ? 1 : 0) + (rest ? 2 : 0));
            }
            Responses++;
        }

        static int Slot(int slot)
        {
            if (slot < 0) return 0;
            if (slot >= Slots) return slot % Slots;
            return slot;
        }
    }
}
