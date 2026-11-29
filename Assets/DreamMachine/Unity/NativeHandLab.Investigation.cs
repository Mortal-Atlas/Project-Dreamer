using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class NativeHandLab
    {
        internal void AimInvestigation(float yaw) => _arm.Seated.InvestigationYaw =
            Mathf.Clamp(yaw, -ActiveGaze.YawLimit, ActiveGaze.YawLimit);

        internal Vector3 InvestigationTorque => _arm.Seated.NeckTorque;
        internal Vector3 ImpactReceiver { get; private set; }
        internal Quaternion ImpactReceiverRotation { get; private set; }

        void CaptureImpactReceiver()
        {
            if (_arm?.Seated?.InvestigationYaw.HasValue != true) return;
            var frame = _arm.Seated.HeadFrame;
            ImpactReceiver = frame.position;
            ImpactReceiverRotation = frame.rotation;
        }

        internal void PlaceViewBarrier(Vector3 centre, float yaw)
        {
            var barrier = New("Opaque investigation screen", centre);
            barrier.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Box(barrier, new Vector3(.38f, .60f, .025f), Vector3.zero, _objectMaterial);
        }

        internal float? ViewImpactObject()
        {
            var head = _arm.Seated;
            Vector3 eye = head.Eye;
            Quaternion rotation = head.EyeRotation;
            float sum = 0f;
            int samples = 0;
            for (int yaw = -12; yaw <= 12; yaw += 4)
            for (int pitch = -5; pitch <= 25; pitch += 5)
            {
                var ray = rotation * (Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward);
                if (!_physics.Raycast(eye, ray, out var hit, 1.65f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    hit.collider != _objectCollider) continue;
                sum += yaw;
                samples++;
            }
            return samples == 0 ? null : sum / samples;
        }
    }
}
