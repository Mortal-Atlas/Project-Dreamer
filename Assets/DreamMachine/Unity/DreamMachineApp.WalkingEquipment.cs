using DreamMachine.Sim;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        readonly Rigidbody[] _walkerWheels = new Rigidbody[4];
        static readonly Quaternion WalkerWheelRotation = Quaternion.Euler(0f, 0f, 90f);

        static Vector3 WalkerAxle(int index) =>
            new Vector3(index < 2 ? -.226f : .226f, .074f, index % 2 == 0 ? -.198f : .198f);

        void RestoreWalkerAxles(bool paused)
        {
            var frame = _householdBodies[(int)HouseholdBody.PushWalker];
            if (frame == null) return;
            for (int i = 0; i < _walkerWheels.Length; i++)
            {
                var wheel = _walkerWheels[i];
                if (wheel == null) continue;
                wheel.position = frame.transform.TransformPoint(WalkerAxle(i));
                wheel.rotation = frame.rotation * WalkerWheelRotation;
                wheel.isKinematic = paused;
                if (!paused)
                {
                    wheel.linearVelocity = frame.GetPointVelocity(wheel.position);
                    wheel.angularVelocity = frame.angularVelocity;
                }
            }
        }

        void SetWalkerWheelsPaused(bool paused)
        {
            foreach (var wheel in _walkerWheels)
                if (wheel != null) wheel.isKinematic = paused;
        }

        Transform _walkingEquipmentRoom;

        public bool DeployHouseholdPushWalker()
        {
            if (_walkingEquipmentRoom == null || _householdBodies[(int)HouseholdBody.PushWalker] != null)
                return false;
            BuildWalkingEquipment(_walkingEquipmentRoom);
            int seat = (int)HouseholdBody.PushWalker;
            if (_householdBodiesPaused)
            {
                _householdPaused[seat] = _householdDefaults[seat];
                ApplyBodyState(_householdBodies[seat], _householdPaused[seat], paused: true);
                SetWalkerWheelsPaused(true);
            }
            ObserveHouseholdBodies();
            return true;
        }

        void BuildWalkingEquipment(Transform room)
        {
            var walker = new GameObject("Push walker").transform;
            walker.SetParent(room, false);
            walker.localPosition = new Vector3(3.38f, .01f, 4.10f);
            SolidPiece(walker, PrimitiveType.Cube, "Walker handle", new Vector3(0f, .52f, -.19f),
                new Vector3(.46f, .04f, .04f), "#78513D");
            for (int side = -1; side <= 1; side += 2)
            {
                SolidPiece(walker, PrimitiveType.Cube, "Handle upright", new Vector3(side * .20f, .29f, -.19f),
                    new Vector3(.04f, .47f, .04f), "#BD8055");
                SolidPiece(walker, PrimitiveType.Cube, "Walker side frame", new Vector3(side * .20f, .125f, 0f),
                    new Vector3(.045f, .04f, .48f), "#BD8055");
            }
            SolidPiece(walker, PrimitiveType.Cube, "Walker cross brace", new Vector3(0f, .125f, .16f),
                new Vector3(.42f, .04f, .045f), "#BD8055");

            var body = RegisterHouseholdBody(HouseholdBody.PushWalker, walker, 2.4f);
            body.centerOfMass = new Vector3(0f, .11f, .01f);
            body.maxLinearVelocity = 2f;
            for (int i = 0; i < _walkerWheels.Length; i++)
            {
                var wheel = ConvexPiece(walker, PrimitiveType.Cylinder, "Walker wheel", WalkerAxle(i),
                    new Vector3(.146f, .027f, .146f), "#345456");
                wheel.localRotation = WalkerWheelRotation;
                wheel.gameObject.layer = HouseholdPropLayer;
                // Separate wheel bodies keep the axle passive even under a sustained external push.
                var wheelBody = wheel.gameObject.AddComponent<Rigidbody>();
                wheelBody.mass = .15f;
                wheelBody.angularDamping = .06f;
                wheelBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                wheelBody.solverIterations = 12;
                _walkerWheels[i] = wheelBody;
                var axle = wheel.gameObject.AddComponent<HingeJoint>();
                axle.connectedBody = body;
                axle.autoConfigureConnectedAnchor = false;
                axle.connectedAnchor = WalkerAxle(i);
                axle.axis = Vector3.up;
                axle.useMotor = false;
            }
        }
    }
}
