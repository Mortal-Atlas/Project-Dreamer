using DreamMachine.Brain;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>Copies budget numbers for a console. It does not draw them.</summary>
    public sealed class MemoryBudgetReadout : MonoBehaviour
    {
        public long WorldBytes;
        public long WorldCap;
        public long MindBytes0, MindBytes1, MindBytes2, MindBytes3;
        public long LibraryThree0;

        public void Pull(MemoryWorld world)
        {
            if (world == null) return;
            WorldBytes = world.BytesUsed;
            WorldCap = world.Budget.WorldCapBytes;
            MindBytes0 = world.Minds[0].BytesUsed;
            MindBytes1 = world.Minds[1].BytesUsed;
            MindBytes2 = world.Minds[2].BytesUsed;
            MindBytes3 = world.Minds[3].BytesUsed;
            LibraryThree0 = world.Minds[0].Usage().LibraryThree;
        }
    }
}
