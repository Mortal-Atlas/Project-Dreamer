using System.Collections.Generic;
using DreamMachine.Util;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>One collision-active leaf using a native breakable stem. The body survives joint failure.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class AdaptiveTownLeaf : MonoBehaviour
    {
        Rigidbody _body;
        HingeJoint _stem;
        Vector3 _origin;
        Quaternion _rotation;
        Vector3 _anchor;
        public bool Active { get; private set; }
        public bool Attached { get; private set; }

        public void Initialize()
        {
            _body = GetComponent<Rigidbody>();
            _origin = _body.position;
            _rotation = _body.rotation;
            _anchor = transform.TransformPoint(new Vector3(0f, 0f, -.5f));
            _body.mass = .012f;
            _body.angularDamping = .6f;
            _body.linearDamping = .6f;
            _body.isKinematic = true;
            _body.useGravity = false;
            Attached = true;
        }

        void OnCollisionEnter(Collision contact)
        {
            if (contact.rigidbody != null && !contact.rigidbody.isKinematic) Activate();
        }

        public void Activate()
        {
            if (_body == null || Active) return;
            Active = true;
            _body.isKinematic = false;
            if (!Attached) { _body.useGravity = true; return; }
            _stem = gameObject.AddComponent<HingeJoint>();
            _stem.autoConfigureConnectedAnchor = false;
            _stem.anchor = transform.InverseTransformPoint(_anchor);
            _stem.connectedAnchor = _anchor;
            _stem.axis = Vector3.right;
            _stem.useSpring = true;
            _stem.spring = new JointSpring { spring = .32f, damper = .026f, targetPosition = 0f };
            _stem.useLimits = true;
            _stem.limits = new JointLimits { min = -60f, max = 60f };
            _stem.breakForce = 7f;
            _stem.breakTorque = .50f;
        }

        void OnJointBreak(float force)
        {
            if (!Attached || !Active) return;
            Attached = false;
            _stem = null;
            _body.useGravity = true;
        }

        public Dictionary<string, object> Capture()
        {
            if (!Active) return null;
            var position = _body.position;
            var velocity = _body.linearVelocity;
            var angular = _body.angularVelocity;
            var rotation = _body.rotation;
            return new Dictionary<string, object>
            {
                ["attached"] = Attached,
                ["position"] = VectorData(position),
                ["velocity"] = VectorData(velocity),
                ["angular"] = VectorData(angular),
                ["rotation"] = new List<object> { rotation.x, rotation.y, rotation.z, rotation.w }
            };
        }

        public void Restore(Dictionary<string, object> snapshot)
        {
            if (_stem != null)
            {
                _stem.breakForce = float.PositiveInfinity;
                Destroy(_stem);
                _stem = null;
            }
            Active = false;
            Attached = true;
            _body.isKinematic = true;
            _body.useGravity = false;
            _body.position = _origin;
            _body.rotation = _rotation;
            if (snapshot == null || !snapshot.TryGetValue("attached", out var attached)) return;
            // Establish the hinge reference from the original pose before restoring the bent pose.
            Attached = MiniJson.AsBool(attached);
            Activate();
            if (snapshot.TryGetValue("position", out var position)) _body.position = ReadVector(position, _origin);
            if (snapshot.TryGetValue("velocity", out var velocity)) _body.linearVelocity = ReadVector(velocity, Vector3.zero);
            if (snapshot.TryGetValue("angular", out var angular)) _body.angularVelocity = ReadVector(angular, Vector3.zero);
            if (snapshot.TryGetValue("rotation", out var rotation) && MiniJson.AsArray(rotation) is List<object> row && row.Count == 4)
            {
                var q = new Quaternion(MiniJson.AsFloat(row[0]), MiniJson.AsFloat(row[1]), MiniJson.AsFloat(row[2]), MiniJson.AsFloat(row[3]));
                if (float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w)) _body.rotation = q.normalized;
            }
        }

        static List<object> VectorData(Vector3 value) => new List<object> { value.x, value.y, value.z };

        static Vector3 ReadVector(object data, Vector3 fallback)
        {
            var row = MiniJson.AsArray(data);
            if (row == null || row.Count != 3) return fallback;
            var v = new Vector3(MiniJson.AsFloat(row[0]), MiniJson.AsFloat(row[1]), MiniJson.AsFloat(row[2]));
            return float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z) ? v : fallback;
        }
    }
}
