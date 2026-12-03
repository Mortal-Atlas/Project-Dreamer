using UnityEngine;

namespace DreamMachine.UnityBridge
{
    internal sealed class HouseholdMentorContact : MonoBehaviour
    {
        internal string PersonId;
    }

    public sealed class HouseholdPropContact : MonoBehaviour
    {
        internal DreamMachineApp App;
        internal DreamMachine.Sim.HouseholdBody Id;
        public int CharacterContactCount { get; private set; }

        void OnCollisionEnter(Collision collision)
        {
            if (App != null && App.ObservePropCollision(Id, collision)) CharacterContactCount++;
        }
    }
}
