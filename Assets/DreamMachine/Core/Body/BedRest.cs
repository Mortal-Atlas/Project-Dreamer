namespace DreamMachine.Body
{
    public struct BedSlot
    {
        public int Person;
        public int BedItem;
        public float AnchorX, AnchorZ;
        public float ApproachX, ApproachZ;
        public float LieX, LieZ;
        public float MattressY;
        public float YawDegrees;
        public bool OnSide;
        public bool Covers;
    }

    /// <summary>Where each person sleeps. The mattress is not the bed anchor the mesh is parented to.</summary>
    public static class BedRest
    {
        public const float MattressHeight = 0.28f;
        public const float ApproachReach = 0.18f;

        public static BedSlot Select(int person)
        {
            float anchorX;
            float anchorZ;
            bool child;
            if (person <= 0) { anchorX = -2.08f; anchorZ = -0.23f; child = false; }
            else if (person == 1) { anchorX = 2.08f; anchorZ = -0.23f; child = false; }
            else if (person == 2) { anchorX = -2.86f; anchorZ = -0.09f; child = true; }
            else { anchorX = 2.86f; anchorZ = -0.09f; child = true; }
            float scaleX = child ? 0.84f : 1f;
            float scaleZ = child ? 0.72f : 1f;
            float lieZ = anchorZ + (-0.55f * scaleZ);
            float side = anchorX < 0f ? 0.48f * scaleX : -0.48f * scaleX;
            return new BedSlot
            {
                Person = person,
                BedItem = 8 + (person < 0 ? 0 : person > 3 ? 3 : person),
                AnchorX = anchorX,
                AnchorZ = anchorZ,
                ApproachX = anchorX + side,
                ApproachZ = lieZ,
                LieX = anchorX,
                LieZ = lieZ,
                MattressY = MattressHeight,
                YawDegrees = 180f,
                OnSide = child,
                Covers = true
            };
        }

        public static bool UseApproach(float x, float z, BedSlot slot)
        {
            float dx = slot.ApproachX - x;
            float dz = slot.ApproachZ - z;
            return dx * dx + dz * dz > ApproachReach * ApproachReach;
        }
    }
}
