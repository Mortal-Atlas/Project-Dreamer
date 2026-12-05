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
        public int SupportContacts { get; private set; }
        internal float LastSupportTime { get; private set; } = float.NegativeInfinity;
        GraspPoint _gripper;
        internal Collider[] Surfaces { get; private set; }
        internal int AttachmentIdentity => _gripper != null && _gripper.GrabbedBody != null ? _gripper.GetInstanceID() : 0;
        internal float LastCollisionTime { get; private set; } = float.NegativeInfinity;

        void Awake() => Surfaces = GetComponentsInChildren<Collider>();

        internal bool TryClaimGrip(GraspPoint palm)
        {
            if (_gripper != null && _gripper != palm && _gripper.GrabbedBody != null) return false;
            _gripper = palm;
            return true;
        }

        void OnCollisionStay(Collision collision) => RecordContact(collision);

        void OnCollisionEnter(Collision collision) => RecordContact(collision);

        void RecordContact(Collision collision)
        {
            LastCollisionTime = DreamMachineApp.HouseholdFixedTime;
            if (App != null && App.ObservePropCollision(Id, collision)) CharacterContactCount++;
            RecordSupportContact(collision);
        }

        void RecordSupportContact(Collision collision)
        {
            if (collision.contactCount > 0 && collision.impulse.y > .001f && collision.GetContact(0).normal.y > .55f &&
                collision.collider.GetComponentInParent<SegmentedBody>() == null)
            {
                SupportContacts++;
                LastSupportTime = DreamMachineApp.HouseholdFixedTime;
            }
        }
    }
}
