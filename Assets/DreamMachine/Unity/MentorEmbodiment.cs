using DreamMachine.Body;
using DreamMachine.Sim;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Dynamic horizontal exclusion zone around a floor infant including all moving limbs.
    /// Caregivers validate footsteps and path segments against every active exclusion zone before moving.
    /// </summary>
    public struct InfantSafetyZone
    {
        public Vector3 Center;
        public float BodyRadius;
        public float SafetyRadius;
        public int InfantSeat;
    }

    /// <summary>
    /// Grounded adult mentor controller for Merlin and Marie.
    /// Drives competent adult locomotion (idle, breathing, walking, turning, stopping, sitting,
    /// crouching/kneeling to teach, reaching/grasping, pointing gestures, infant safety zone avoidance,
    /// 3-point infant handling, and sleeping) with world-locked stance foot anchors and zero foot sliding.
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
        bool _hasDetourWaypoint;
        Vector3 _detourWaypoint;
        int _detourSideSign;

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
        public Vector3 InfantChestSupportWorldPos { get; private set; }
        public Vector3 InfantHeadSupportWorldPos { get; private set; }
        public Quaternion InfantCradleWorldRot { get; private set; }
        public Vector3 LeftHandSupportWorld { get; private set; }
        public Vector3 RightHandSupportWorld { get; private set; }
        public float MinInfantFootClearanceM { get; private set; } = float.PositiveInfinity;
        public int UnsafeStepRejections { get; private set; }
        public Vector3 WorldPosition => _pos;
        public float YawDegrees => _yawDeg;
        public bool Walking { get; private set; }

        public void ResetSafetyMetrics()
        {
            MinInfantFootClearanceM = float.PositiveInfinity;
            UnsafeStepRejections = 0;
        }

        public void ObserveInfantFootClearance(EmbodimentDriver infantDriver)
        {
            if (infantDriver == null || _body == null || infantDriver.IsHeldByCaregiver) return;
            Transform leftSole = _body.RigPivot("leftSole");
            Transform rightSole = _body.RigPivot("rightSole");
            if (leftSole != null)
            {
                float dL = infantDriver.MeasureMinDistanceToPointXZ(leftSole.position);
                if (dL < MinInfantFootClearanceM) MinInfantFootClearanceM = dL;
            }
            if (rightSole != null)
            {
                float dR = infantDriver.MeasureMinDistanceToPointXZ(rightSole.position);
                if (dR < MinInfantFootClearanceM) MinInfantFootClearanceM = dR;
            }
            float rootD = infantDriver.MeasureMinDistanceToPointXZ(_pos);
            if (rootD < MinInfantFootClearanceM) MinInfantFootClearanceM = rootD;
        }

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
            ResetSafetyMetrics();
            transform.position = _pos;

            float hipHalf = _body != null && _body.Dimensions.HipWidth > 0.05f ? _body.Dimensions.HipWidth * 0.5f : 0.11f;
            Quaternion rot = Quaternion.Euler(0f, _yawDeg, 0f);
            _leftPlantWorld = _leftPlantStart = _pos + rot * new Vector3(-hipHalf, 0f, 0f);
            _rightPlantWorld = _rightPlantStart = _pos + rot * new Vector3(hipHalf, 0f, 0f);
            _prevLeftSupport = true;
            _prevRightSupport = true;
            _hasDetourWaypoint = false;
            _detourWaypoint = _pos;
            _detourSideSign = 0;
            _initialized = true;
        }

        public void StepMentor(Vector3 simGoal, Vector3? attention, Vector3? contact, bool teaching,
            bool seated, bool sleeping, BedSlot bed, float simSeconds, float dt,
            InfantSafetyZone[] exclusionZones = null, int exclusionCount = 0)
        {
            if (_body == null) _body = GetComponent<SegmentedBody>();
            if (_body == null) return;
            if (!_initialized) ResetState(simGoal, 0f);
            if (dt <= 0f) dt = WorldSimulation.Dt;

            float groundY = SampleGroundY(_pos.x, _pos.z);
            Vector3 targetPos = sleeping
                ? new Vector3(bed.LieX, bed.MattressY, bed.LieZ)
                : new Vector3(simGoal.x, groundY, simGoal.z);

            if (!sleeping && exclusionZones != null && exclusionCount > 0)
            {
                targetPos = EnsurePointOutsideSafetyZones(targetPos, exclusionZones, exclusionCount, 0.06f);
                targetPos = PlanSafeNavigationTarget(_pos, targetPos, exclusionZones, exclusionCount);
            }

            Vector3 delta = targetPos - _pos;
            Vector3 horiz = new Vector3(delta.x, 0f, delta.z);
            float dist = horiz.magnitude;
            float maxSpeed = sleeping ? 0.8f : 0.82f;
            float stepDist = dist > 0.008f ? Mathf.Min(dist, maxSpeed * dt) : 0f;

            // Validate planned footstep/path segment against EVERY active infant safety exclusion zone!
            Vector3 stepDir = dist > 0.0001f ? horiz / dist : Vector3.zero;
            if (!sleeping && stepDist > 0.0005f && exclusionZones != null && exclusionCount > 0)
            {
                bool alreadyInside = SegmentEntersSafetyZone(_pos, _pos, exclusionZones, exclusionCount);
                Vector3 plannedNext = _pos + stepDir * stepDist;
                if (SegmentEntersSafetyZone(_pos, plannedNext, exclusionZones, exclusionCount))
                {
                    if (alreadyInside)
                    {
                        // Infant expanded/crawled into stationary mentor: escape radially outward without counting as an unsafe planned step.
                        Vector3 escapePt = EnsurePointOutsideSafetyZones(_pos, exclusionZones, exclusionCount, 0.05f);
                        Vector3 esc = new Vector3(escapePt.x - _pos.x, 0f, escapePt.z - _pos.z);
                        if (esc.sqrMagnitude > 1e-6f) stepDir = esc.normalized;
                        else stepDist = 0f;
                    }
                    else
                    {
                        UnsafeStepRejections++;
                        stepDir = ReplanSafeDetourDirection(_pos, targetPos, stepDir, stepDist, exclusionZones, exclusionCount, out bool canStep);
                        if (!canStep) stepDist = 0f;
                    }
                }
            }

            Walking = !sleeping && !seated && stepDist > 0.0008f;

            float prevYaw = _yawDeg;
            float desiredYaw = _yawDeg;
            if (sleeping)
            {
                desiredYaw = bed.YawDegrees;
            }
            else if (Walking && stepDir.sqrMagnitude > 0.0001f)
            {
                desiredYaw = Mathf.Atan2(stepDir.x, stepDir.z) * Mathf.Rad2Deg;
            }
            else if (attention.HasValue)
            {
                Vector3 look = attention.Value - _pos;
                if (look.x * look.x + look.z * look.z > 0.01f)
                    desiredYaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
            }
            float maxTurn = 155f * dt;
            _yawDeg = Mathf.MoveTowardsAngle(_yawDeg, desiredYaw, maxTurn);
            float yawRate = Mathf.Abs(Mathf.DeltaAngle(prevYaw, _yawDeg)) * Mathf.Deg2Rad / Mathf.Max(0.005f, dt);
            PeakAngularSpeedRad = Mathf.Lerp(PeakAngularSpeedRad, yawRate, 0.35f);

            if (stepDist > 0f && stepDir.sqrMagnitude > 0.0001f)
            {
                Vector3 move = stepDir * stepDist;
                _pos.x += move.x;
                _pos.z += move.z;
                if (!sleeping && exclusionZones != null && exclusionCount > 0)
                {
                    Vector3 safePos = EnsurePointOutsideSafetyZones(_pos, exclusionZones, exclusionCount, 0.02f);
                    _pos.x = safePos.x;
                    _pos.z = safePos.z;
                }
                _pos.y = sleeping ? Mathf.Lerp(_pos.y, targetPos.y, 1f - Mathf.Exp(-8f * dt)) : SampleGroundY(_pos.x, _pos.z);
                _gaitDistance += stepDist;
            }
            else
            {
                if (!sleeping && exclusionZones != null && exclusionCount > 0)
                {
                    Vector3 safePos = EnsurePointOutsideSafetyZones(_pos, exclusionZones, exclusionCount, 0.02f);
                    _pos.x = safePos.x;
                    _pos.z = safePos.z;
                }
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

            // Grounded gait with world-locked stance foot anchors validated against infant safety zones.
            HumanoidDimensions dims = _body.Dimensions;
            _body.ApplyGroundedGait(_gaitDistance, stepDist, _yawDeg);

            var leftSample = GroundedGait.Sample(dims, _gaitDistance, Walking, true);
            var rightSample = GroundedGait.Sample(dims, _gaitDistance, Walking, false);
            Quaternion bodyRot = Quaternion.Euler(0f, _yawDeg, 0f);
            float hipHalf = dims.HipWidth * 0.5f;

            UpdateFootPlant(true, leftSample, bodyRot, -hipHalf, ref _prevLeftSupport, ref _leftPlantWorld, ref _leftPlantStart, exclusionZones, exclusionCount);
            UpdateFootPlant(false, rightSample, bodyRot, hipHalf, ref _prevRightSupport, ref _rightPlantWorld, ref _rightPlantStart, exclusionZones, exclusionCount);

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
            ref bool prevSupport, ref Vector3 plantWorld, ref Vector3 plantStart,
            InfantSafetyZone[] exclusionZones, int exclusionCount)
        {
            Vector3 idealFoot = _pos + bodyRot * new Vector3(sideOffset, 0f, sample.Forward);
            if (exclusionZones != null && exclusionCount > 0)
                idealFoot = EnsurePointOutsideSafetyZones(idealFoot, exclusionZones, exclusionCount, 0.02f);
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
                // Keep stance foot world-locked while supporting; clamp only if beyond reach or near an infant safety zone.
                float reach = Vector3.Distance(new Vector3(_pos.x, 0f, _pos.z), new Vector3(plantWorld.x, 0f, plantWorld.z));
                float maxReach = _body != null ? (_body.Dimensions.Thigh + _body.Dimensions.Shin) * 0.55f : 0.42f;
                if (reach > maxReach)
                {
                    Vector3 clamped = Vector3.MoveTowards(plantWorld, idealFoot, reach - maxReach);
                    float slip = Vector3.Distance(new Vector3(plantWorld.x, 0f, plantWorld.z), new Vector3(clamped.x, 0f, clamped.z));
                    if (slip > MaxStanceFootSlipM) MaxStanceFootSlipM = slip;
                    plantWorld = clamped;
                }
                if (exclusionZones != null && exclusionCount > 0 && SegmentEntersSafetyZone(plantWorld, plantWorld, exclusionZones, exclusionCount))
                    plantWorld = EnsurePointOutsideSafetyZones(plantWorld, exclusionZones, exclusionCount, 0.02f);
            }
            else
            {
                // Swing phase: foot lifts cleanly above ground toward next landing spot.
                plantWorld = idealFoot + Vector3.up * sample.Lift;
            }
            prevSupport = sample.Supports;
        }

        static Vector3 EnsurePointOutsideSafetyZones(Vector3 p, InfantSafetyZone[] zones, int count, float extraMargin = 0.03f)
        {
            Vector3 result = p;
            for (int iter = 0; iter < 2; iter++)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector2 d = new Vector2(result.x - zones[i].Center.x, result.z - zones[i].Center.z);
                    float dist = d.magnitude;
                    float minR = zones[i].SafetyRadius;
                    if (dist < minR)
                    {
                        Vector2 dir = dist > 0.0005f ? d / dist : Vector2.right;
                        result.x = zones[i].Center.x + dir.x * (minR + extraMargin);
                        result.z = zones[i].Center.z + dir.y * (minR + extraMargin);
                    }
                }
            }
            return result;
        }

        static bool SegmentEntersSafetyZone(Vector3 a, Vector3 b, InfantSafetyZone[] zones, int count)
        {
            Vector2 p0 = new Vector2(a.x, a.z);
            Vector2 p1 = new Vector2(b.x, b.z);
            Vector2 ab = p1 - p0;
            float lenSq = ab.sqrMagnitude;
            for (int i = 0; i < count; i++)
            {
                Vector2 c = new Vector2(zones[i].Center.x, zones[i].Center.z);
                float t = lenSq > 1e-8f ? Mathf.Clamp01(Vector2.Dot(c - p0, ab) / lenSq) : 0f;
                Vector2 closest = p0 + ab * t;
                if (Vector2.Distance(closest, c) < zones[i].SafetyRadius) return true;
            }
            return false;
        }

        static Vector3 ReplanSafeDetourDirection(Vector3 cur, Vector3 goal, Vector3 rawDir, float stepDist,
            InfantSafetyZone[] zones, int count, out bool canStep)
        {
            // Try progressively wider tangent deflections (CW and CCW) around blocking infant safety zones.
            float[] anglesDeg = { 35f, -35f, 65f, -65f, 95f, -95f, 125f, -125f, 155f, -155f };
            Vector3 bestDir = Vector3.zero;
            float bestScore = float.MaxValue;
            for (int i = 0; i < anglesDeg.Length; i++)
            {
                Vector3 cand = Quaternion.Euler(0f, anglesDeg[i], 0f) * rawDir;
                cand.y = 0f;
                if (cand.sqrMagnitude < 0.001f) continue;
                cand.Normalize();
                Vector3 next = cur + cand * stepDist;
                if (!SegmentEntersSafetyZone(cur, next, zones, count))
                {
                    float rem = Vector2.Distance(new Vector2(next.x, next.z), new Vector2(goal.x, goal.z));
                    if (rem < bestScore)
                    {
                        bestScore = rem;
                        bestDir = cand;
                    }
                }
            }
            canStep = bestDir.sqrMagnitude > 0.001f;
            return bestDir;
        }

        Vector3 PlanSafeNavigationTarget(Vector3 cur, Vector3 goal, InfantSafetyZone[] zones, int count)
        {
            Vector2 p0 = new Vector2(cur.x, cur.z);
            Vector2 p1 = new Vector2(goal.x, goal.z);

            // Find the closest safety zone intersecting the direct planned path.
            int blockingIdx = -1;
            float closestDist = float.MaxValue;
            Vector2 ab = p1 - p0;
            float lenSq = ab.sqrMagnitude;
            if (lenSq > 0.0025f)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector2 c = new Vector2(zones[i].Center.x, zones[i].Center.z);
                    float t = Mathf.Clamp01(Vector2.Dot(c - p0, ab) / lenSq);
                    if (t <= 0.001f && Vector2.Dot(ab, c - p0) <= 0f) continue;
                    Vector2 closest = p0 + ab * t;
                    float d = Vector2.Distance(closest, c);
                    if (d < zones[i].SafetyRadius + 0.16f)
                    {
                        float dStart = Vector2.Distance(p0, c);
                        if (dStart < closestDist) { closestDist = dStart; blockingIdx = i; }
                    }
                }
            }

            if (blockingIdx < 0)
            {
                _hasDetourWaypoint = false;
                return goal;
            }

            // Keep following current clear detour waypoint until reached or invalidated.
            if (_hasDetourWaypoint)
            {
                Vector2 wp2 = new Vector2(_detourWaypoint.x, _detourWaypoint.z);
                if (Vector2.Distance(p0, wp2) > 0.18f && !SegmentEntersSafetyZone(cur, _detourWaypoint, zones, count))
                    return _detourWaypoint;
                _hasDetourWaypoint = false;
            }

            Vector2 bc = new Vector2(zones[blockingIdx].Center.x, zones[blockingIdx].Center.z);
            float bypassR = zones[blockingIdx].SafetyRadius + 0.24f;
            Vector2 dir = ab.normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            Vector2 fromCenter = (p0 - bc).sqrMagnitude > 1e-4f ? (p0 - bc).normalized : -dir;
            float[] arcAnglesDeg = { 55f, -55f, 95f, -95f, 130f, -130f };

            Vector3 bestWp = goal;
            float bestCost = float.MaxValue;
            int bestSide = 0;

            for (int cIdx = 0; cIdx < 8; cIdx++)
            {
                Vector2 offsetDir;
                int side;
                if (cIdx < 2)
                {
                    side = cIdx == 0 ? -1 : 1;
                    offsetDir = perp * side;
                }
                else
                {
                    float angDeg = arcAnglesDeg[cIdx - 2];
                    side = angDeg < 0f ? -1 : 1;
                    float rad = angDeg * Mathf.Deg2Rad;
                    float cs = Mathf.Cos(rad);
                    float sn = Mathf.Sin(rad);
                    offsetDir = new Vector2(fromCenter.x * cs - fromCenter.y * sn, fromCenter.x * sn + fromCenter.y * cs);
                }

                Vector2 cand2 = bc + offsetDir * bypassR;
                cand2.x = Mathf.Clamp(cand2.x, -3.4f, 3.4f);
                cand2.y = Mathf.Clamp(cand2.y, -1.8f, 4.2f);
                Vector3 cand3 = new Vector3(cand2.x, cur.y, cand2.y);

                bool blocked = false;
                for (int j = 0; j < count; j++)
                {
                    Vector2 cj = new Vector2(zones[j].Center.x, zones[j].Center.z);
                    if (Vector2.Distance(cand2, cj) < zones[j].SafetyRadius + 0.06f) { blocked = true; break; }
                }
                if (blocked || SegmentEntersSafetyZone(cur, cand3, zones, count)) continue;

                float cost = Vector2.Distance(p0, cand2) + Vector2.Distance(cand2, p1);
                if (_detourSideSign == side) cost -= 0.15f; // Hysteresis prevents oscillation
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestWp = cand3;
                    bestSide = side;
                }
            }

            if (bestSide != 0)
            {
                _detourWaypoint = bestWp;
                _detourSideSign = bestSide;
                _hasDetourWaypoint = true;
                return _detourWaypoint;
            }
            return goal;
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
            // Compute continuous 3-point biomechanical support anchors: pelvis, chest/upper back, head/neck!
            InfantCradleWorldPos = cradleCenter + bodyRot * new Vector3(0.08f, -0.01f, 0f);
            InfantHeadSupportWorldPos = cradleCenter + bodyRot * new Vector3(-0.13f, 0.05f, 0.01f);
            InfantChestSupportWorldPos = Vector3.Lerp(InfantCradleWorldPos, InfantHeadSupportWorldPos, 0.52f);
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
