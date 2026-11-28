using DreamMachine.Body;
using DreamMachine.Sim;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class NativeHandLab
    {
        TouchWindow[] _touchWindows;

        public AnatomicalFrame? ReadAnatomicalFrame(BodySegment segment)
        {
            var seated = _arm?.Seated;
            Transform frame = segment switch
            {
                BodySegment.Head => seated?.HeadFrame,
                BodySegment.Pelvis => seated?.PelvisCollider.transform,
                BodySegment.Torso => _arm?.ThoraxCollider.transform,
                BodySegment.RightUpperArm => _arm?.UpperArmFrame,
                BodySegment.RightForearm => _arm?.ForearmFrame,
                BodySegment.RightHand => _palm.transform,
                BodySegment.RightThumb => _pads[0].transform,
                BodySegment.RightIndex => _pads[1].transform,
                _ => seated?.Legs?.SegmentFrame(segment)
            };
            if (frame == null) return null;
            Vector3 p = frame.position;
            Quaternion q = frame.rotation;
            return new AnatomicalFrame(segment, new System.Numerics.Vector3(p.x, p.y, p.z),
                new System.Numerics.Quaternion(q.x, q.y, q.z, q.w));
        }

        public void EnableAnatomicalTouch()
        {
            var seated = _arm?.Seated;
            _touchWindows = new[]
            {
                new TouchWindow(_pads[0], BodySegment.RightThumb),
                new TouchWindow(_pads[1], BodySegment.RightIndex),
                new TouchWindow(seated?.Legs?.SoleCollider(false), BodySegment.LeftFoot),
                new TouchWindow(seated?.Legs?.SoleCollider(true), BodySegment.RightFoot),
                new TouchWindow(seated?.PelvisCollider, BodySegment.Pelvis),
                new TouchWindow(_arm?.ThoraxCollider, BodySegment.Torso)
            };
        }

        public AnatomicalTouch? ReadAnatomicalTouch(string individual, int tick, TouchReceptor receptor)
        {
            int index = (int)receptor;
            if (_touchWindows == null || (uint)index >= _touchWindows.Length) return null;
            var sample = _touchWindows[index];
            return sample.Normal > 0f ? new AnatomicalTouch(individual, tick, receptor, sample.Segment,
                new System.Numerics.Vector3(sample.Local.x, sample.Local.y, sample.Local.z) / sample.Normal,
                sample.Normal / WorldSimulation.Dt, sample.Tangent / WorldSimulation.Dt, sample.Duration,
                WorldSimulation.Dt, sample.SpeedKnown ? sample.Speed : (float?)null, calibrationUncertainty: null) : null;
        }

        void SampleTouch(ContactPair pair)
        {
            int first = pair.colliderInstanceID, second = pair.otherColliderInstanceID;
            for (int i = 0; i < _touchWindows.Length; i++)
            {
                var channel = _touchWindows[i];
                int id = channel.Id;
                int other = id == first ? second : id == second ? first : 0;
                if (other == 0 || id == 0) continue;
                Collider counterpart = other == _objectCollider.GetInstanceID() ? _objectCollider :
                    other == _table.GetInstanceID() ? _table :
                    _shelf != null && other == _shelf.GetInstanceID() ? _shelf :
                    _arm?.PhysicalCollider(other) ?? _arm?.Seated?.Legs?.ColliderById(other);
                for (int j = 0; j < pair.contactCount; j++)
                {
                    var p = pair.GetContactPoint(j);
                    float normal = Mathf.Abs(Vector3.Dot(p.impulse, p.normal));
                    if (normal <= .000002f) continue;
                    channel.Normal += normal;
                    channel.Tangent += Vector3.ProjectOnPlane(p.impulse, p.normal).magnitude;
                    channel.Local += normal * channel.Collider.transform.InverseTransformPoint(p.position);
                    channel.Touched = true;
                    if (counterpart == null) continue;
                    Vector3 otherSpeed = counterpart.attachedRigidbody?.GetPointVelocity(p.position) ?? Vector3.zero;
                    Vector3 relative = channel.Collider.attachedRigidbody.GetPointVelocity(p.position) - otherSpeed;
                    channel.Speed = Mathf.Max(channel.Speed, Vector3.ProjectOnPlane(relative, p.normal).magnitude);
                    channel.SpeedKnown = true;
                }
            }
        }

        sealed class TouchWindow
        {
            public readonly Collider Collider;
            public readonly int Id;
            public readonly BodySegment Segment;
            public float Normal, Tangent, Duration, Speed;
            public Vector3 Local;
            public bool Touched, SpeedKnown;

            public TouchWindow(Collider collider, BodySegment segment)
            { Collider = collider; Id = collider != null ? collider.GetInstanceID() : 0; Segment = segment; }

            public void Begin()
            { Normal = Tangent = Duration = Speed = 0f; Touched = SpeedKnown = false; Local = Vector3.zero; }

            public void EndSubstep()
            { if (Touched) Duration += PhysicsDt; Touched = false; }
        }
    }
}
