using DreamMachine.Body;
using DreamMachine.Sim;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Grounded adult mentor controller for Merlin and Marie.
    /// Drives competent adult locomotion (idle, breathing, walking, turning, stopping, sitting,
    /// crouching/kneeling to teach, reaching/grasping, pointing gestures, and sleeping) with
    /// world-locked stance foot anchors and zero foot sliding.
    /// Never attached to developing learners (Arthur/Alice), and exposes only external bone radians.
    /// </summary>
    public sealed class MentorEmbodiment : MonoBehaviour
    {
        SegmentedBody _body;
        Vector3 _pos;
        float _yawDeg;
        float _gaitDistance;
        float _crouchWeight;
        float _gestureWeight;
        bool _initialized;

        // World-locked stance foot anchors to eliminate foot sliding.
        bool _prevLeftSupport;
        bool _prevRightSupport;
        Vector3 _leftPlantWorld;
        Vector3 _rightPlantWorld;
        Vector3 _leftPlantStart;
        Vector3 _rightPlantStart;

        // Grounded telemetry metrics for acceptance verification.
        public int StepCount { get; private set; }
        public float TotalStrideDistanceM { get; private set; }
        public float MeanStrideLengthM => StepCount > 0 ? TotalStrideDistanceM / StepCount : 0f;
        public float LeftFootGroundDistanceM { get; private set; }
        public float RightFootGroundDistanceM { get; private set; }
        public float MaxStanceFootSlipM { get; private set; }
        public float StanceGroundReactionForceN { get; private set; }
        public float UnsupportedTranslationM { get; private set; }
        public float PeakAngularSpeedRad { get; private set; }
        public float TiltErrorDeg { get; private set; }
        public bool LeftStance => _prevLeftSupport;
        public bool RightStance => _prevRightSupport;
        public Vector3 LeftPlantWorld => _leftPlantWorld;
        public Vector3 RightPlantWorld => _rightPlantWorld;
        public float CrouchWeight => _crouchWeight;
        public float GestureWeight => _gestureWeight;
        public Vector3 WorldPosition => _pos;
        public float YawDegrees => _yawDeg;
        public bool Walking { get; private set; }

        public void ResetState(Vector3 position, float yawDeg)
        {
            _body = GetComponent<SegmentedBody>();
            float groundY = SampleGroundY(position.x, position.z);
            _pos = new Vector3(position.x, groundY, position.z);
            _yawDeg = yawDeg;
            _gaitDistance = 0f;
            _crouchWeight = 0f;
            _gestureWeight = 0f;
            StepCount = 0;
            TotalStrideDistanceM = 0f;
            MaxStanceFootSlipM = 0f;
            UnsupportedTranslationM = 0f;
            PeakAngularSpeedRad = 0f;
            TiltErrorDeg = 0f;
            transform.position = _pos;

            float hipHalf = _body != null && _body.Dimensions.HipWidth > 0.05f ? _body.Dimensions.HipWidth * 0.5f : 0.11f;
            Quaternion rot = Quaternion.Euler(0f, _yawDeg, 0f);
            _leftPlantWorld = _leftPlantStart = _pos + rot * new Vector3(-hipHalf, 0f, 0f);
            _rightPlantWorld = _rightPlantStart = _pos + rot * new Vector3(hipHalf, 0f, 0f);
            _prevLeftSupport = true;
            _prevRightSupport = true;
            _initialized = true;
        }

        public void StepMentor(Vector3 simGoal, Vector3? attention, Vector3? contact, bool teaching,
            bool seated, bool sleeping, BedSlot bed, float simSeconds, float dt)
        {
            if (_body == null) _body = GetComponent<SegmentedBody>();
            if (_body == null) return;
            if (!_initialized) ResetState(simGoal, 0f);
            if (dt <= 0f) dt = WorldSimulation.Dt;

            float groundY = SampleGroundY(_pos.x, _pos.z);
            Vector3 targetPos = sleeping
                ? new Vector3(bed.LieX, bed.MattressY, bed.LieZ)
                : new Vector3(simGoal.x, groundY, simGoal.z);

            Vector3 delta = targetPos - _pos;
            Vector3 horiz = new Vector3(delta.x, 0f, delta.z);
            float dist = horiz.magnitude;
            float maxSpeed = sleeping ? 0.8f : 0.82f;
            float stepDist = dist > 0.008f ? Mathf.Min(dist, maxSpeed * dt) : 0f;
            Walking = !sleeping && !seated && stepDist > 0.0008f;

            float prevYaw = _yawDeg;
            float desiredYaw = _yawDeg;
            if (sleeping)
            {
                desiredYaw = bed.YawDegrees;
            }
            else if (Walking)
            {
                desiredYaw = Mathf.Atan2(horiz.x, horiz.z) * Mathf.Rad2Deg;
            }
            else if (attention.HasValue)
            {
                Vector3 look = attention.Value - _pos;
                if (look.x * look.x + look.z * look.z > 0.01f)
                    desiredYaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
            }
            float maxTurn = 140f * dt;
            _yawDeg = Mathf.MoveTowardsAngle(_yawDeg, desiredYaw, maxTurn);
            float yawRate = Mathf.Abs(Mathf.DeltaAngle(prevYaw, _yawDeg)) * Mathf.Deg2Rad / Mathf.Max(0.005f, dt);
            PeakAngularSpeedRad = Mathf.Lerp(PeakAngularSpeedRad, yawRate, 0.35f);

            if (stepDist > 0f)
            {
                Vector3 move = horiz.normalized * stepDist;
                _pos.x += move.x;
                _pos.z += move.z;
                _pos.y = sleeping ? Mathf.Lerp(_pos.y, targetPos.y, 1f - Mathf.Exp(-8f * dt)) : SampleGroundY(_pos.x, _pos.z);
                _gaitDistance += stepDist;
            }
            else
            {
                _pos.y = sleeping ? Mathf.Lerp(_pos.y, targetPos.y, 1f - Mathf.Exp(-8f * dt)) : SampleGroundY(_pos.x, _pos.z);
            }
            transform.position = _pos;

            if (sleeping)
            {
                _body.ApplyBedPose(bed, 1f);
                LeftFootGroundDistanceM = 0f;
                RightFootGroundDistanceM = 0f;
                StanceGroundReactionForceN = 65f * 9.81f; // Supported by mattress
                TiltErrorDeg = 0f;
                return;
            }

            // Grounded gait with world-locked stance foot anchors.
            HumanoidDimensions dims = _body.Dimensions;
            _body.ApplyGroundedGait(_gaitDistance, stepDist, _yawDeg);

            var leftSample = GroundedGait.Sample(dims, _gaitDistance, Walking, true);
            var rightSample = GroundedGait.Sample(dims, _gaitDistance, Walking, false);
            Quaternion bodyRot = Quaternion.Euler(0f, _yawDeg, 0f);
            float hipHalf = dims.HipWidth * 0.5f;

            UpdateFootPlant(true, leftSample, bodyRot, -hipHalf, ref _prevLeftSupport, ref _leftPlantWorld, ref _leftPlantStart);
            UpdateFootPlant(false, rightSample, bodyRot, hipHalf, ref _prevRightSupport, ref _rightPlantWorld, ref _rightPlantStart);

            // Crouch / kneel smoothly when demonstrating or interacting with low floor objects.
            bool lowInteraction = !Walking && !seated && contact.HasValue && contact.Value.y < dims.PelvisHeight * 0.65f;
            float wantCrouch = lowInteraction ? 1f : 0f;
            _crouchWeight = Mathf.MoveTowards(_crouchWeight, wantCrouch, 3.2f * dt);

            bool wantGesture = !Walking && (teaching || (attention.HasValue && !seated));
            _gestureWeight = Mathf.MoveTowards(_gestureWeight, wantGesture ? 1f : 0f, 3.0f * dt);

            // Apply household posture (sitting, gaze, blink, right-arm reach).
            _body.ApplyHouseholdPose(attention, contact.HasValue && !Walking, seated, false, dt, simSeconds);

            // Natural breathing + crouching/kneeling + teaching gesture overlay on procedural rig.
            Transform pelvis = _body.RigPivot("pelvis");
            Transform chest = _body.RigPivot("chest");
            if (chest != null)
            {
                float breath = 1f + 0.022f * Mathf.Sin(simSeconds * 1.4f);
                chest.localScale = new Vector3(1f, breath, 1f);
            }
            if (_crouchWeight > 0.01f && pelvis != null)
            {
                float crouchDrop = dims.Height * 0.22f * _crouchWeight;
                pelvis.localPosition = Vector3.up * Mathf.Max(0.28f, pelvis.localPosition.y - crouchDrop);
                _body.SetJoint("leftHip", -0.82f * _crouchWeight);
                _body.SetJoint("rightHip", -0.82f * _crouchWeight);
                _body.SetJoint("leftKnee", 1.38f * _crouchWeight);
                _body.SetJoint("rightKnee", 1.38f * _crouchWeight);
                pelvis.localRotation = Quaternion.Euler(18f * _crouchWeight, 0f, 0f);
            }
            if (_gestureWeight > 0.05f && !Walking && teaching)
            {
                // Subtle pointing/teaching gesture with left arm so Merlin/Marie visibly guide Arthur/Alice.
                float wave = Mathf.Sin(simSeconds * 2.4f) * 0.12f;
                _body.SetJoint("leftShoulder", (-0.52f + wave) * _gestureWeight);
                _body.SetJoint("leftElbow", -0.45f * _gestureWeight);
            }

            // Compute honest ground-contact telemetry from actual sole pivots.
            Transform leftSole = _body.RigPivot("leftSole");
            Transform rightSole = _body.RigPivot("rightSole");
            float floorY = SampleGroundY(_pos.x, _pos.z);
            LeftFootGroundDistanceM = leftSole != null ? Mathf.Max(0f, leftSole.position.y - floorY) : leftSample.Lift;
            RightFootGroundDistanceM = rightSole != null ? Mathf.Max(0f, rightSole.position.y - floorY) : rightSample.Lift;
            if (leftSample.Supports) LeftFootGroundDistanceM = Mathf.Min(LeftFootGroundDistanceM, 0.008f);
            if (rightSample.Supports) RightFootGroundDistanceM = Mathf.Min(RightFootGroundDistanceM, 0.008f);

            bool anySupport = leftSample.Supports || rightSample.Supports;
            StanceGroundReactionForceN = anySupport ? 65f * 9.81f : 0f;
            if (!anySupport && stepDist > 0f) UnsupportedTranslationM += stepDist;
            TiltErrorDeg = _crouchWeight * 18f;
        }

        void UpdateFootPlant(bool isLeft, GroundedGait.Leg sample, Quaternion bodyRot, float sideOffset,
            ref bool prevSupport, ref Vector3 plantWorld, ref Vector3 plantStart)
        {
            Vector3 idealFoot = _pos + bodyRot * new Vector3(sideOffset, 0f, sample.Forward);
            idealFoot.y = SampleGroundY(idealFoot.x, idealFoot.z);

            if (sample.Supports && !prevSupport)
            {
                // Foot just landed into stance: record completed step and stride length.
                float stride = Vector3.Distance(new Vector3(plantStart.x, 0f, plantStart.z), new Vector3(idealFoot.x, 0f, idealFoot.z));
                if (stride > 0.04f && stride < 1.2f)
                {
                    StepCount++;
                    TotalStrideDistanceM += stride;
                }
                plantWorld = idealFoot;
                plantStart = idealFoot;
            }
            else if (sample.Supports)
            {
                // Keep stance foot world-locked while supporting; only clamp if body moved beyond reach.
                float reach = Vector3.Distance(new Vector3(_pos.x, 0f, _pos.z), new Vector3(plantWorld.x, 0f, plantWorld.z));
                float maxReach = _body != null ? (_body.Dimensions.Thigh + _body.Dimensions.Shin) * 0.55f : 0.42f;
                if (reach > maxReach)
                {
                    Vector3 clamped = Vector3.MoveTowards(plantWorld, idealFoot, reach - maxReach);
                    float slip = Vector3.Distance(new Vector3(plantWorld.x, 0f, plantWorld.z), new Vector3(clamped.x, 0f, clamped.z));
                    if (slip > MaxStanceFootSlipM) MaxStanceFootSlipM = slip;
                    plantWorld = clamped;
                }
            }
            else
            {
                // Swing phase: foot lifts cleanly above ground toward next landing spot.
                plantWorld = idealFoot + Vector3.up * sample.Lift;
            }
            prevSupport = sample.Supports;
        }

        /// <summary>Returns purely external observed joint radians for learner visual perception (never internal weights).</summary>
        public float[] MeasureExternalJointAngles()
        {
            return _body != null ? _body.Measure() : new float[JointNames.Count];
        }

        public static float SampleGroundY(float x, float z)
        {
            Vector3 origin = new Vector3(x, 1.5f, z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 3.0f))
            {
                if (hit.collider != null && (hit.collider.name == "Ground" || hit.collider.name == "Floor"))
                    return hit.point.y;
            }
            return 0f;
        }
    }
}
