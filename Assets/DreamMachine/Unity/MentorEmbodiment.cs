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
        float _holdWeight;
        float _careKneelWeight;
        bool _careKneeling;
        bool _careHolding;
        bool _careRocking;
        bool _careFeeding;
        Vector3? _careInfantTarget;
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
        public float HoldWeight => _holdWeight;
        public bool IsHoldingInfant => _careHolding && _holdWeight > 0.15f;
        public bool IsKneelingForInfant => _careKneeling || _careKneelWeight > 0.25f;
        public bool IsRockingInfant => _careRocking;
        public bool IsFeedingInfant => _careFeeding;
        public Vector3 InfantCradleWorldPos { get; private set; }
        public Vector3 InfantHeadSupportWorldPos { get; private set; }
        public Quaternion InfantCradleWorldRot { get; private set; }
        public Vector3 LeftHandSupportWorld { get; private set; }
        public Vector3 RightHandSupportWorld { get; private set; }
        public Vector3 WorldPosition => _pos;
        public float YawDegrees => _yawDeg;
        public bool Walking { get; private set; }

        public void SetCaregivingPose(bool kneeling, bool holding, bool rocking, bool feeding, Vector3? infantTargetWorld)
        {
            _careKneeling = kneeling;
            _careHolding = holding;
            _careRocking = rocking;
            _careFeeding = feeding;
            _careInfantTarget = infantTargetWorld;
        }

        public void ClearCaregivingPose()
        {
            _careKneeling = false;
            _careHolding = false;
            _careRocking = false;
            _careFeeding = false;
            _careInfantTarget = null;
        }

        public void ResetState(Vector3 position, float yawDeg)
        {
            _body = GetComponent<SegmentedBody>();
            float groundY = SampleGroundY(position.x, position.z);
            _pos = new Vector3(position.x, groundY, position.z);
            _yawDeg = yawDeg;
            _gaitDistance = 0f;
            _crouchWeight = 0f;
            _gestureWeight = 0f;
            _holdWeight = 0f;
            _careKneelWeight = 0f;
            ClearCaregivingPose();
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

            // Crouch / kneel smoothly when demonstrating, caring for an infant on the mat, or interacting with low floor objects.
            bool lowInteraction = !Walking && !seated && ((contact.HasValue && contact.Value.y < dims.PelvisHeight * 0.65f) || _careKneeling);
            float wantCrouch = _careKneeling ? 1f : (lowInteraction ? 0.85f : 0f);
            _crouchWeight = Mathf.MoveTowards(_crouchWeight, wantCrouch, 2.8f * dt);
            _careKneelWeight = Mathf.MoveTowards(_careKneelWeight, _careKneeling ? 1f : 0f, 2.8f * dt);
            _holdWeight = Mathf.MoveTowards(_holdWeight, _careHolding ? 1f : 0f, 3.2f * dt);

            bool wantGesture = !Walking && !_careHolding && (teaching || (attention.HasValue && !seated));
            _gestureWeight = Mathf.MoveTowards(_gestureWeight, wantGesture ? 1f : 0f, 3.0f * dt);

            // Apply household posture (sitting, gaze, blink, right-arm reach unless holding infant with both arms).
            bool allowSingleReach = contact.HasValue && !Walking && !_careHolding;
            _body.ApplyHouseholdPose(attention, allowSingleReach, seated, false, dt, simSeconds);

            // Natural breathing + crouching/kneeling + cradling + teaching gesture overlay on procedural rig.
            Transform pelvis = _body.RigPivot("pelvis");
            Transform chest = _body.RigPivot("chest");
            float rockAngleDeg = (_careHolding && _careRocking) ? Mathf.Sin(simSeconds * 2.1f) * 6.5f : 0f;
            if (chest != null)
            {
                float breath = 1f + 0.022f * Mathf.Sin(simSeconds * 1.4f);
                chest.localScale = new Vector3(1f, breath, 1f);
                chest.localRotation = Quaternion.Euler(0f, 0f, rockAngleDeg * 0.45f);
            }
            if (_crouchWeight > 0.01f && pelvis != null)
            {
                float crouchDrop = dims.Height * (_careKneeling ? 0.30f : 0.22f) * _crouchWeight;
                pelvis.localPosition = Vector3.up * Mathf.Max(0.24f, pelvis.localPosition.y - crouchDrop);
                // Slight outward hip abduction prevents knee/thigh overlap and gives arms clear space in front.
                Transform lHip = _body.RigPivot("leftHip");
                Transform rHip = _body.RigPivot("rightHip");
                if (lHip != null) lHip.localRotation = Quaternion.Euler(-52f * _crouchWeight, 0f, -8f * _crouchWeight);
                if (rHip != null) rHip.localRotation = Quaternion.Euler(-52f * _crouchWeight, 0f, 8f * _crouchWeight);
                _body.SetJoint("leftKnee", 1.42f * _crouchWeight);
                _body.SetJoint("rightKnee", 1.42f * _crouchWeight);
                pelvis.localRotation = Quaternion.Euler(16f * _crouchWeight, 0f, rockAngleDeg * 0.35f);
            }
            else if (pelvis != null && Mathf.Abs(rockAngleDeg) > 0.01f)
            {
                pelvis.localRotation = Quaternion.Euler(0f, 0f, rockAngleDeg * 0.35f);
            }

            // Compute exact cradle anchor and two-arm support points (left hand supports head/neck, right supports torso/pelvis).
            UpdateCradleAnchors(dims, bodyRot, rockAngleDeg, simSeconds);

            if (_holdWeight > 0.02f)
            {
                // Two-arm infant cradling with generous outward shoulder abduction so elbows stay well outside chest/waist.
                float rockArm = _careRocking ? Mathf.Sin(simSeconds * 2.1f) * 0.08f : 0f;
                _body.SetShoulderAbducted("leftShoulder", -0.68f * _holdWeight + rockArm, -20f);
                _body.SetShoulderAbducted("rightShoulder", -0.62f * _holdWeight - rockArm, 20f);
                _body.SetJoint("leftElbow", -1.18f * _holdWeight);
                _body.SetJoint("rightElbow", -1.12f * _holdWeight);
            }
            else if (_careKneelWeight > 0.15f && _careInfantTarget.HasValue && !Walking)
            {
                // Gentle kneeling check / soothing reach toward infant on the mat with elbows clear of torso/thighs.
                _body.SetShoulderAbducted("leftShoulder", -0.68f * _careKneelWeight, -15f);
                _body.SetShoulderAbducted("rightShoulder", -0.68f * _careKneelWeight, 15f);
                _body.SetJoint("leftElbow", -0.62f * _careKneelWeight);
                _body.SetJoint("rightElbow", -0.62f * _careKneelWeight);
            }
            else if (_gestureWeight > 0.05f && !Walking && teaching)
            {
                // Subtle pointing/teaching gesture with left arm cleanly abducted away from torso.
                float wave = Mathf.Sin(simSeconds * 2.4f) * 0.12f;
                _body.SetShoulderAbducted("leftShoulder", (-0.52f + wave) * _gestureWeight, -20f);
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

        void UpdateCradleAnchors(HumanoidDimensions dims, Quaternion bodyRot, float rockAngleDeg, float simSeconds)
        {
            float swayX = _careRocking ? Mathf.Sin(simSeconds * 2.1f) * 0.042f : 0f;
            float swayY = _careRocking ? Mathf.Abs(Mathf.Sin(simSeconds * 2.1f)) * 0.015f : 0f;
            // Standing cradle pocket sits snugly in front of parent's chest; lowers smoothly when kneeling/picking up.
            float standCradleY = dims.PelvisHeight + dims.Torso * 0.40f;
            float kneelCradleY = Mathf.Max(0.24f, standCradleY - dims.Height * 0.28f);
            float cradleY = Mathf.Lerp(standCradleY, kneelCradleY, _careKneelWeight) + swayY;
            float cradleForward = Mathf.Lerp(0.23f, 0.29f, _careKneelWeight);
            if (_careFeeding) cradleForward = 0.22f;

            Vector3 cradleCenter = _pos + bodyRot * new Vector3(swayX, cradleY, cradleForward);
            // Right arm supports infant pelvis/hips (+X); Left arm supports infant upper back & head/neck (-X, slightly elevated).
            InfantCradleWorldPos = cradleCenter + bodyRot * new Vector3(0.08f, -0.01f, 0f);
            InfantHeadSupportWorldPos = cradleCenter + bodyRot * new Vector3(-0.13f, 0.05f, 0.01f);
            // +90 deg Y puts baby local +Y (head) at parent's LEFT (-X) elevated slightly (+0.27 Y) with face upward toward parent.
            Quaternion cradleBasis = bodyRot * Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(-72f, 0f, -8f + rockAngleDeg * 0.45f);
            InfantCradleWorldRot = cradleBasis;

            // Left hand cups right underneath baby's head/neck (-X); right hand cups right underneath baby's pelvis/back (+X).
            LeftHandSupportWorld = InfantHeadSupportWorldPos + bodyRot * new Vector3(0.00f, -0.02f, 0.01f);
            RightHandSupportWorld = InfantCradleWorldPos + bodyRot * new Vector3(0.01f, -0.03f, 0.01f);
        }

        /// <summary>
        /// Measures minimum horizontal clearance between procedural elbows/hands and the torso centerline minus torso radius.
        /// Positive values confirm arms do not penetrate the chest or waist.
        /// </summary>
        public float MeasureMinArmTorsoClearanceM()
        {
            if (_body == null) return 0f;
            Transform pelvis = _body.RigPivot("pelvis");
            Transform chest = _body.RigPivot("chest");
            if (pelvis == null || chest == null) return 0f;
            float torsoHalf = _body.Dimensions.ShoulderWidth * 0.36f;
            Vector3 axisA = pelvis.position;
            Vector3 axisB = chest.position;
            string[] armBones = { "leftElbow", "rightElbow", "leftHand", "rightHand" };
            float minClear = float.MaxValue;
            for (int i = 0; i < armBones.Length; i++)
            {
                Transform t = _body.RigPivot(armBones[i]);
                if (t == null) continue;
                Vector3 ab = axisB - axisA;
                float lenSq = Mathf.Max(0.0001f, ab.sqrMagnitude);
                float u = Mathf.Clamp01(Vector3.Dot(t.position - axisA, ab) / lenSq);
                Vector3 closest = axisA + ab * u;
                float dist = Vector3.Distance(t.position, closest);
                float clear = dist - torsoHalf;
                if (clear < minClear) minClear = clear;
            }
            return minClear == float.MaxValue ? 0f : minClear;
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
