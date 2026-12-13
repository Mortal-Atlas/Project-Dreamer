using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>Thin guided contact pad. PhysX retains ownership of both the contact and deformation coordinate.</summary>
    public sealed class CompliantSurface : MonoBehaviour
    {
        Rigidbody _backing, _face;
        Vector3 _rest;
        Vector3 _localNormal;
        internal System.Action<Collision> ContactReceiver;

        public bool MeasureContact { get; set; }
        public float NormalImpulse { get; private set; }
        public float ShearImpulse { get; private set; }

        public void ResetContactMeasurement() => NormalImpulse = ShearImpulse = 0f;

        void OnCollisionEnter(Collision collision) => SampleContact(collision);
        void OnCollisionStay(Collision collision) => SampleContact(collision);

        void SampleContact(Collision collision)
        {
            ContactReceiver?.Invoke(collision);
            if (!MeasureContact) return;
            Vector3 axis = _backing.transform.TransformDirection(_localNormal);
            NormalImpulse += Mathf.Abs(Vector3.Dot(collision.impulse, axis));
            ShearImpulse += Vector3.ProjectOnPlane(collision.impulse, axis).magnitude;
        }

        public float CompressionMetres => Mathf.Max(0f, Vector3.Dot(
            _backing.transform.TransformPoint(_rest) - _face.position, _backing.transform.TransformDirection(_localNormal)));

        public static CompliantSurface Fit(Rigidbody backing, Rigidbody face, float stiffness, float damping,
            float stroke, Vector3? localNormal = null)
        {
            var surface = face.gameObject.AddComponent<CompliantSurface>();
            surface._backing = backing;
            surface._face = face;
            surface._rest = backing.transform.InverseTransformPoint(face.position);
            surface._localNormal = (localNormal ?? Vector3.up).normalized;
            face.useGravity = false;
            face.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            face.solverIterations = Mathf.Max(face.solverIterations, 12);
            var joint = face.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = backing;
            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = Vector3.zero;
            joint.connectedAnchor = surface._rest;
            if (localNormal.HasValue)
            {
                Vector3 normal = face.transform.InverseTransformDirection(backing.transform.TransformDirection(surface._localNormal));
                Vector3 reference = Mathf.Abs(Vector3.Dot(normal, Vector3.right)) < .95f ? Vector3.right : Vector3.up;
                joint.axis = Vector3.ProjectOnPlane(reference, normal).normalized;
                joint.secondaryAxis = normal;
            }
            joint.xMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Locked;
            joint.yMotion = stroke > 0f ? ConfigurableJointMotion.Limited : ConfigurableJointMotion.Locked;
            joint.linearLimit = new SoftJointLimit { limit = stroke };
            joint.yDrive = new JointDrive { positionSpring = stiffness, positionDamper = damping, maximumForce = 100f };
            return surface;
        }
    }
}
