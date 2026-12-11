using System.Collections.Generic;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;
using RoutePoint = System.Numerics.Vector2;

namespace DreamMachine.UnityBridge
{
    public enum MentorBedPhase
    {
        Awake = 0,
        ApproachingSide = 1,
        SittingOnEdge = 2,
        LyingDown = 3,
        Sleeping = 4,
        GettingUp = 5
    }

    public struct FurnitureObstacle
    {
        public string Name;
        public Bounds HorizontalBounds;
        public int BedPerson;
        public int SeatItem;
    }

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
        const float FurnitureBodyRadius = .22f;
        const float FurnitureCornerClearance = .09f;
        SegmentedBody _body;
        Vector3 _pos;
        float _yawDeg;
        float _gaitDistance;
        const float LinearAcceleration = 3.6f;
        const float TurnAcceleration = 720f;
        const float MaxTurnSpeed = 175f;
        Vector3 _moveVelocity;
        float _turnVelocity;
        float _poseTime;
        Transform[] _blendedJoints;
        Quaternion[] _jointRotations;
        bool _havePreviousPose;
        Vector3 _reachTarget;
        float _reachWeight;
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
        MentorBedPhase _bedPhase;
        float _sleepReclineWeight;
        float _seatedWeight;
        float _activeSeatSurfaceY = 0.40f;
        int _activeSeatItem = -1;
        internal TownPedestrianWorld TownNavigation { get; set; }
        internal float TravelEnergy { get; set; } = 1f;
        internal float CompanionPaceLimit { get; set; } = float.PositiveInfinity;
        internal bool Speaking { get; set; }
        float _talkMotionWeight;
        public int MotionReferenceSamples { get; private set; }
        readonly List<RoutePoint> _townPath = new();
        int _townLeg;
        Vector3 _townGoal;
        float _townRouteRetry, _townBlockedTime, _townRouteRadius;
        public int TownRoutePlans { get; private set; }
        public int TownRouteFailures { get; private set; }
        public int TownCollisionStops { get; private set; }
        public float TownSidewalkDistanceM { get; private set; }
        public float TownCrossingDistanceM { get; private set; }
        public float TownRoadDistanceM { get; private set; }
        public float ActualSpeedMps => new Vector2(_moveVelocity.x, _moveVelocity.z).magnitude;

        static readonly RaycastHit[] GroundRayHits = new RaycastHit[16];
        static readonly float[] DetourStepAngles = { 35f, -35f, 65f, -65f, 95f, -95f, 125f, -125f, 155f, -155f };
        static readonly float[] DetourArcAngles = { 55f, -55f, 95f, -95f, 130f, -130f };

        // World-locked stance foot anchors to eliminate foot sliding.
        bool _prevLeftSupport;
        bool _prevRightSupport;
        Vector3 _leftPlantWorld;
        Vector3 _rightPlantWorld;
        Vector3 _leftPlantStart;
        Vector3 _rightPlantStart;

        // Grounded telemetry metrics for acceptance verification.
        internal bool HasHouseholdContacts;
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
        internal float ReachWeight => _reachWeight;
        internal Vector3 ReachTarget => _reachTarget;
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
        internal Vector3 MotionVelocity => _moveVelocity;
        internal Vector3 MotionAngularVelocity => Vector3.up * (_turnVelocity * Mathf.Deg2Rad);
        public Vector3 WorldPosition => _pos;
        public bool IsOutsideHousehold => DreamMachine.Social.HouseholdNavigationMath.IsOutsideHousehold(_pos.z);
        public bool AllowSouthDoorPassage { get; set; }
        internal float SouthDoorTravelLimit { get; set; } = DreamMachine.Social.HouseholdNavigationMath.WorldMinZ;
        public int StuckRecoveries { get; private set; }
        float _stuckTimer;
        Vector3 _stuckRefPos;
        float _detourTimer;
        float _detourSign = 1f;
        public float YawDegrees => _yawDeg;
        public bool Walking { get; private set; }
        enum BedApproachLeg { Direct, ClearFoot, CrossAisle }
        BedApproachLeg _bedApproachLeg;

        public MentorBedPhase BedPhase => _bedPhase;
        public float SleepReclineWeight => _sleepReclineWeight;
        public float SeatedWeight => _seatedWeight;
        public float ActiveSeatSurfaceY => _activeSeatSurfaceY;
        public bool IsActivelySleepingOrLying => _bedPhase == MentorBedPhase.LyingDown || _bedPhase == MentorBedPhase.Sleeping || (_bedPhase == MentorBedPhase.GettingUp && _sleepReclineWeight > 0.25f);
        public bool IsSeatedNow => (_seatedWeight > 0.35f || _bedPhase == MentorBedPhase.SittingOnEdge) && !IsActivelySleepingOrLying;

        public void ResetSafetyMetrics()
        {
            MinInfantFootClearanceM = float.PositiveInfinity;
            UnsafeStepRejections = 0;
        }

        internal Vector3 ProtectFinalSupport(InfantSafetyZone[] zones, int count)
        {
            if (_body == null || count == 0) return _pos;

            // Caregiving can finish after the other mentor has planned. Resolve the
            // current clearance from the actual sole positions before publishing the pose.
            Vector3 left = _body.RigPivot("leftSole").position;
            Vector3 right = _body.RigPivot("rightSole").position;
            Vector3 shift = Vector3.zero;
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    Guard(_pos, zones[i]);
                    Guard(left, zones[i]);
                    Guard(right, zones[i]);
                }
            }
            if (shift.sqrMagnitude < .000001f) return _pos;
            _pos += shift;
            transform.position = _pos;
            _leftPlantWorld += shift;
            _rightPlantWorld += shift;
            _leftPlantStart += shift;
            _rightPlantStart += shift;
            Vector3 away = shift.normalized;
            float inward = Vector3.Dot(_moveVelocity, away);
            if (inward < 0f) _moveVelocity -= away * inward;
            return _pos;

            void Guard(Vector3 point, InfantSafetyZone zone)
            {
                Vector3 offset = point + shift - zone.Center;
                offset.y = 0f;
                float radius = zone.BodyRadius + .12f;
                float distance = offset.magnitude;
                if (distance >= radius) return;
                Vector3 direction = distance > .001f ? offset / distance : (_pos - zone.Center).normalized;
                direction.y = 0f;
                if (direction.sqrMagnitude < .000001f) direction = Vector3.forward;
                shift += direction.normalized * (radius - distance);
            }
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
            float groundY = GroundY(position.x, position.z);
            _pos = new Vector3(position.x, groundY, position.z);
            _yawDeg = yawDeg;
            _gaitDistance = 0f;
            _moveVelocity = Vector3.zero;
            _turnVelocity = 0f;
            _poseTime = 0f;
            _talkMotionWeight = 0f;
            MotionReferenceSamples = 0;
            TownRoutePlans = TownRouteFailures = TownCollisionStops = 0;
            TownSidewalkDistanceM = TownCrossingDistanceM = TownRoadDistanceM = 0f;
            _havePreviousPose = false;
            _reachWeight = 0f;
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
            InvalidateTownRoute();
            _bedPhase = MentorBedPhase.Awake;
            _bedApproachLeg = BedApproachLeg.Direct;
            _sleepReclineWeight = 0f;
            _seatedWeight = 0f;
            _activeSeatSurfaceY = 0.40f;
            _activeSeatItem = -1;
            _initialized = true;
        }

        public MentorPhysicalSnapshot CaptureSnapshot()
        {
            return new MentorPhysicalSnapshot
            {
                Valid = _initialized,
                PosX = _pos.x,
                PosY = _pos.y,
                PosZ = _pos.z,
                YawDeg = _yawDeg,
                BedPhase = (int)_bedPhase,
                SleepReclineWeight = _sleepReclineWeight,
                SeatedWeight = _seatedWeight,
                Seated = IsSeatedNow,
                Sleeping = IsActivelySleepingOrLying,
                SeatItem = _activeSeatItem
            };
        }

        public void RestoreSnapshot(MentorPhysicalSnapshot snap)
        {
            if (!snap.Valid) return;
            _body = GetComponent<SegmentedBody>();
            _pos = new Vector3(snap.PosX, snap.PosY, snap.PosZ);
            _yawDeg = snap.YawDeg;
            _bedPhase = System.Enum.IsDefined(typeof(MentorBedPhase), snap.BedPhase)
                ? (MentorBedPhase)snap.BedPhase
                : MentorBedPhase.Awake;
            _bedApproachLeg = _bedPhase == MentorBedPhase.ApproachingSide && Mathf.Abs(_pos.x) > 2.48f
                ? _pos.z < .62f ? BedApproachLeg.ClearFoot : BedApproachLeg.CrossAisle
                : BedApproachLeg.Direct;
            _sleepReclineWeight = Mathf.Clamp01(snap.SleepReclineWeight);
            _seatedWeight = Mathf.Clamp01(snap.SeatedWeight);
            _activeSeatItem = snap.SeatItem;
            _activeSeatSurfaceY = _bedPhase == MentorBedPhase.SittingOnEdge ? BedRest.MattressHeight + 0.02f : 0.40f;
            _gaitDistance = 0f;
            _moveVelocity = Vector3.zero;
            _turnVelocity = 0f;
            _poseTime = 0f;
            _havePreviousPose = false;
            InvalidateTownRoute();
            _reachWeight = 0f;
            _crouchWeight = 0f;
            _gestureWeight = 0f;
            _holdWeight = 0f;
            _careKneelWeight = 0f;
            ClearCaregivingPose();
            transform.position = _pos;
            Quaternion rot = Quaternion.Euler(0f, _yawDeg, 0f);
            float hipHalf = _body != null && _body.Dimensions.HipWidth > 0.05f ? _body.Dimensions.HipWidth * 0.5f : 0.11f;
            float baseFootY = GroundY(_pos.x, _pos.z);
            _leftPlantWorld = _leftPlantStart = new Vector3(_pos.x, baseFootY, _pos.z) + rot * new Vector3(-hipHalf, 0f, 0f);
            _rightPlantWorld = _rightPlantStart = new Vector3(_pos.x, baseFootY, _pos.z) + rot * new Vector3(hipHalf, 0f, 0f);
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
            => StepMentor(simGoal, attention, contact, teaching, seated, sleeping, bed, simSeconds, dt,
                exclusionZones, exclusionCount, sleeping, 0.40f, _yawDeg, null, -1, -1);

        public void StepMentor(Vector3 simGoal, Vector3? attention, Vector3? contact, bool teaching,
            bool seated, bool sleeping, BedSlot bed, float simSeconds, float dt,
            InfantSafetyZone[] exclusionZones, int exclusionCount,
            bool goingToBed, float seatSurfaceY, float seatYawDeg,
            IReadOnlyList<FurnitureObstacle> obstacles, int ownSeat, int seatItem)
        {
            if (_body == null) _body = GetComponent<SegmentedBody>();
            if (_body == null) return;
            if (!_initialized) ResetState(simGoal, 0f);
            dt = Mathf.Clamp(dt, .001f, .1f);
            _poseTime += dt;

            bool wantBed = (goingToBed || sleeping) && !_careHolding;
            float sideSign = bed.AnchorX < 0f ? 1f : -1f;
            Vector3 bedSideFloor = new Vector3(bed.AnchorX + sideSign * 0.68f, SampleGroundY(bed.AnchorX + sideSign * 0.68f, bed.LieZ), bed.LieZ);
            Vector3 bedEdgeSit = new Vector3(bed.AnchorX + sideSign * 0.34f, 0f, bed.LieZ);
            Vector3 bedLiePos = new Vector3(bed.LieX, bed.MattressY, bed.LieZ);
            float sitEdgeYaw = sideSign > 0f ? 90f : -90f;
            const float supineYaw = 0f;

            // Progress bedside approach -> sit on edge -> lie down -> sleep -> get up lifecycle.
            if (!wantBed && (_bedPhase == MentorBedPhase.LyingDown || _bedPhase == MentorBedPhase.Sleeping || _bedPhase == MentorBedPhase.SittingOnEdge))
            {
                _bedPhase = MentorBedPhase.GettingUp;
            }
            else if (!wantBed && _bedPhase == MentorBedPhase.ApproachingSide)
            {
                _bedPhase = MentorBedPhase.Awake;
            }

            if (wantBed && _bedPhase == MentorBedPhase.Awake)
            {
                _bedPhase = MentorBedPhase.ApproachingSide;
                _bedApproachLeg = Mathf.Abs(_pos.x) > Mathf.Abs(bed.AnchorX) + .4f && _pos.z < .6f
                    ? BedApproachLeg.ClearFoot : BedApproachLeg.Direct;
            }

            if (_bedPhase == MentorBedPhase.ApproachingSide)
            {
                float dSide = Vector2.Distance(new Vector2(_pos.x, _pos.z), new Vector2(bedSideFloor.x, bedSideFloor.z));
                if (_bedApproachLeg == BedApproachLeg.ClearFoot && _pos.z >= .62f)
                    _bedApproachLeg = BedApproachLeg.CrossAisle;
                if (_bedApproachLeg == BedApproachLeg.CrossAisle && Mathf.Abs(_pos.x - bedSideFloor.x) < .16f)
                    _bedApproachLeg = BedApproachLeg.Direct;
                if (_bedApproachLeg == BedApproachLeg.Direct && dSide < .22f)
                    _bedPhase = MentorBedPhase.SittingOnEdge;
            }
            else if (_bedPhase == MentorBedPhase.SittingOnEdge)
            {
                _activeSeatSurfaceY = bed.MattressY + 0.02f;
                _activeSeatItem = bed.BedItem;
                _seatedWeight = Mathf.MoveTowards(_seatedWeight, 1f, 2.6f * dt);
                _sleepReclineWeight = Mathf.MoveTowards(_sleepReclineWeight, 0f, 3.0f * dt);
                MoveBedside(bedEdgeSit, .65f, dt);
                TurnToward(sitEdgeYaw, dt);
                transform.position = _pos;
                if (_seatedWeight >= 0.85f && Vector3.Distance(_pos, bedEdgeSit) < .012f)
                {
                    _bedPhase = MentorBedPhase.LyingDown;
                }
            }
            else if (_bedPhase == MentorBedPhase.LyingDown)
            {
                _sleepReclineWeight = Mathf.MoveTowards(_sleepReclineWeight, 1f, 1.4f * dt);
                _seatedWeight = Mathf.MoveTowards(_seatedWeight, 0f, 2.2f * dt);
                MoveBedside(Vector3.Lerp(bedEdgeSit, bedLiePos, Mathf.SmoothStep(0f, 1f, _sleepReclineWeight)), .85f, dt);
                TurnToward(supineYaw, dt);
                transform.position = _pos;
                if (_sleepReclineWeight >= .999f && Vector3.Distance(_pos, bedLiePos) < .006f &&
                    Mathf.Abs(Mathf.DeltaAngle(_yawDeg, supineYaw)) < 1f)
                {
                    _sleepReclineWeight = 1f;
                    _seatedWeight = 0f;
                    _bedPhase = MentorBedPhase.Sleeping;
                }
            }
            else if (_bedPhase == MentorBedPhase.Sleeping)
            {
                _sleepReclineWeight = 1f;
                _seatedWeight = 0f;
                MoveBedside(bedLiePos, .85f, dt);
                TurnToward(supineYaw, dt);
                transform.position = _pos;
            }
            else if (_bedPhase == MentorBedPhase.GettingUp)
            {
                if (_sleepReclineWeight > 0.01f)
                {
                    _sleepReclineWeight = Mathf.MoveTowards(_sleepReclineWeight, 0f, 1.6f * dt);
                    _seatedWeight = Mathf.MoveTowards(_seatedWeight, 1f - _sleepReclineWeight, 2.0f * dt);
                    MoveBedside(Vector3.Lerp(bedEdgeSit, bedLiePos, Mathf.SmoothStep(0f, 1f, _sleepReclineWeight)), .85f, dt);
                    TurnToward(sitEdgeYaw, dt);
                    transform.position = _pos;
                }
                else
                {
                    _sleepReclineWeight = 0f;
                    _seatedWeight = Mathf.MoveTowards(_seatedWeight, 0f, 2.5f * dt);
                    MoveBedside(bedSideFloor, .72f, dt);
                    TurnToward(sitEdgeYaw, dt);
                    transform.position = _pos;
                    if (Vector2.Distance(new Vector2(_pos.x, _pos.z), new Vector2(bedSideFloor.x, bedSideFloor.z)) < 0.14f)
                    {
                        _seatedWeight = 0f;
                        _activeSeatItem = -1;
                        _bedPhase = MentorBedPhase.Awake;
                    }
                }
            }

            if (IsActivelySleepingOrLying)
            {
                Walking = false;
                _crouchWeight = 0f;
                _holdWeight = 0f;
                _careKneelWeight = 0f;
                _reachWeight = 0f;
                _gestureWeight = 0f;
                _body.ApplyBedPose(bed, _sleepReclineWeight, _yawDeg);
                BlendLimbPose(dt);
                LeftFootGroundDistanceM = 0f;
                RightFootGroundDistanceM = 0f;
                StanceGroundReactionForceN = 65f * 9.81f;
                TiltErrorDeg = 0f;
                return;
            }

            if (_bedPhase == MentorBedPhase.SittingOnEdge || _bedPhase == MentorBedPhase.GettingUp)
            {
                Walking = false;
                _crouchWeight = 0f;
                _activeSeatSurfaceY = bed.MattressY + 0.02f;
                _body.ApplyGroundedGait(_gaitDistance, 0f, _yawDeg);
                _body.ApplyHouseholdPose(attention, false, _bedPhase == MentorBedPhase.SittingOnEdge, false, dt, _poseTime, _activeSeatSurfaceY);
                HumanoidDimensions sDims = _body.Dimensions;
                float sHipHalf = sDims.HipWidth * 0.5f;
                Quaternion sRot = Quaternion.Euler(0f, _yawDeg, 0f);
                Vector3 fwdFoot = sRot * new Vector3(0f, 0f, Mathf.Clamp(sDims.Thigh * 0.86f, 0.24f, 0.36f));
                _leftPlantWorld = Vector3.MoveTowards(_leftPlantWorld, _pos + fwdFoot + sRot * new Vector3(-sHipHalf, 0f, 0f), dt);
                _rightPlantWorld = Vector3.MoveTowards(_rightPlantWorld, _pos + fwdFoot + sRot * new Vector3(sHipHalf, 0f, 0f), dt);
                _leftPlantWorld.y = SampleGroundY(_leftPlantWorld.x, _leftPlantWorld.z);
                _rightPlantWorld.y = SampleGroundY(_rightPlantWorld.x, _rightPlantWorld.z);
                BlendLimbPose(dt);
                _body.PlantFeet(_leftPlantWorld, _rightPlantWorld);
                LeftFootGroundDistanceM = 0f;
                RightFootGroundDistanceM = 0f;
                StanceGroundReactionForceN = 65f * 9.81f;
                TiltErrorDeg = 0f;
                return;
            }

            Vector3 startOfStep = _pos;
            float groundY = GroundY(_pos.x, _pos.z);
            Vector3 targetPos = new Vector3(simGoal.x, groundY, simGoal.z);
            if (_bedPhase == MentorBedPhase.ApproachingSide)
            {
                targetPos = _bedApproachLeg switch
                {
                    BedApproachLeg.ClearFoot => new Vector3(_pos.x, groundY, .76f),
                    BedApproachLeg.CrossAisle => new Vector3(bedSideFloor.x, groundY, .76f),
                    _ => bedSideFloor,
                };
            }

            bool allowDoorNow = AllowSouthDoorPassage || IsOutsideHousehold;
            if (!seated && _bedPhase == MentorBedPhase.Awake && allowDoorNow)
            {
                DreamMachine.Social.HouseholdNavigationMath.PlanDoorwayWaypoint(
                    _pos.x, _pos.z, targetPos.x, targetPos.z, true, out float wpX, out float wpZ);
                targetPos = new Vector3(wpX, SampleGroundY(wpX, wpZ), wpZ);
            }

            bool town = TownNavigation != null && IsOutsideHousehold && _bedPhase == MentorBedPhase.Awake;
            float radius = _careHolding ? TownPedestrianWorld.CarryRadius : TownPedestrianWorld.AdultRadius;
            if (town)
            {
                var porch = new Vector3(HouseholdNavigationMath.DoorCenterX, 0f, -3.35f);
                bool awayFromPorch = _pos.z < -3.58f || Mathf.Abs(_pos.x - porch.x) > .26f;
                if (simGoal.z < -3.4f || awayFromPorch && simGoal.z > HouseholdNavigationMath.DoorWallZ)
                    targetPos = PlanTownWaypoint(simGoal.z < -3.4f ? simGoal : porch, radius, dt);
            }

            if (!seated && _bedPhase == MentorBedPhase.Awake && obstacles != null && !IsOutsideHousehold && targetPos.z > -2.8f)
                targetPos = PlanFurnitureWaypoint(_pos, targetPos, obstacles, seatItem, exclusionZones, exclusionCount);
            if (!town && !seated && _bedPhase == MentorBedPhase.Awake && _detourTimer > 0f)
            {
                _detourTimer = Mathf.Max(0f, _detourTimer - dt);
                Vector3 toGoal = new Vector3(targetPos.x - _pos.x, 0f, targetPos.z - _pos.z);
                if (toGoal.sqrMagnitude > 0.04f)
                {
                    Vector3 fwd = toGoal.normalized;
                    Vector3 side = new Vector3(-fwd.z * _detourSign, 0f, fwd.x * _detourSign);
                    targetPos = _pos + (fwd * 0.65f + side * 0.95f);
                }
            }
            if (exclusionZones != null && exclusionCount > 0)
            {
                targetPos = EnsurePointOutsideSafetyZones(targetPos, exclusionZones, exclusionCount, .09f);
                targetPos = PlanSafeNavigationTarget(_pos, targetPos, exclusionZones, exclusionCount);
            }

            Vector3 delta = targetPos - _pos;
            Vector3 horiz = new Vector3(delta.x, 0f, delta.z);
            float dist = horiz.magnitude;
            bool activelySeated = seated && !_careHolding && !_careKneeling && dist < .24f;
            float speedCap = activelySeated ? .55f : MentorPace.SpeedLimit(town, _careHolding, TravelEnergy,
                0f, dist, town ? TownNavigation.SpeedLimit(_pos) : float.PositiveInfinity, CompanionPaceLimit);
            Vector3 wantedVelocity = DesiredVelocity(horiz, speedCap, dt);
            _moveVelocity = PlanSafeVelocity(wantedVelocity, targetPos, dt, exclusionZones, exclusionCount);
            float moveSpeed = _moveVelocity.magnitude;
            float stepDist = moveSpeed * dt;
            // Validate every proposed displacement against the active infant clearance envelope.
            Vector3 stepDir = moveSpeed > .0001f ? _moveVelocity / moveSpeed : Vector3.zero;
            if (stepDist > 0.0005f && exclusionZones != null && exclusionCount > 0)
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

            if (town)
            {
                if (stepDist > .0005f)
                {
                    float free = TownNavigation.FreeDistance(_pos, stepDir, stepDist, radius);
                    if (free + .0005f < stepDist)
                    {
                        if (_townBlockedTime == 0f) TownCollisionStops++;
                        _townBlockedTime += dt;
                    }
                    else _townBlockedTime = 0f;
                    stepDist = free;
                }
                else if (_townBlockedTime > 0f) _townBlockedTime += dt;
            }

            if (activelySeated)
            {
                _seatedWeight = Mathf.MoveTowards(_seatedWeight, 1f, 3.0f * dt);
                _activeSeatSurfaceY = seatSurfaceY > 0.05f ? seatSurfaceY : 0.40f;
                _activeSeatItem = seatItem;
            }
            else
            {
                _seatedWeight = Mathf.MoveTowards(_seatedWeight, 0f, 4.0f * dt);
                if (_seatedWeight < 0.05f) _activeSeatItem = -1;
            }

            Walking = !activelySeated && stepDist > 0.0008f;

            float desiredYaw = _yawDeg;
            if (activelySeated)
            {
                desiredYaw = seatYawDeg;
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
            TurnToward(desiredYaw, dt);

            if (stepDist > 0f && stepDir.sqrMagnitude > 0.0001f)
            {
                Vector3 prevPos = _pos;
                Vector3 move = stepDir * stepDist;
                Vector3 candidate = new Vector3(_pos.x + move.x, _pos.y, _pos.z + move.z);
                if (obstacles != null && obstacles.Count > 0 && !IsOutsideHousehold)
                    candidate = Vector3.MoveTowards(_pos,
                        PushOutOfFurniture(candidate, obstacles, ownSeat, seatItem, _bedPhase != MentorBedPhase.Awake), stepDist);
                DreamMachine.Social.HouseholdNavigationMath.ClampMovementPreservingOutdoorFreedom(
                    _pos.x, _pos.z, candidate.x, candidate.z,
                    AllowSouthDoorPassage || IsOutsideHousehold,
                    SouthDoorTravelLimit,
                    out _pos.x, out _pos.z);
                if (exclusionZones != null && exclusionCount > 0)
                {
                    // The infant can be placed into the current space between samples during a handoff.
                    Vector3 safePos = EnsurePointOutsideSafetyZones(_pos, exclusionZones, exclusionCount, .04f);
                    _pos.x = safePos.x;
                    _pos.z = safePos.z;
                }
                _pos.y = GroundY(_pos.x, _pos.z);
                float moved = Vector2.Distance(new Vector2(prevPos.x, prevPos.z), new Vector2(_pos.x, _pos.z));
                _gaitDistance += moved;

                // Blocked-path / stuck detection and gentle lateral detour recovery (no teleportation).
                if (!town && dist > 0.40f && _detourTimer <= 0f)
                {
                    _stuckTimer += dt;
                    if (_stuckTimer >= 0.65f)
                    {
                        float progress = Vector2.Distance(new Vector2(_stuckRefPos.x, _stuckRefPos.z), new Vector2(_pos.x, _pos.z));
                        if (progress < 0.06f)
                        {
                            _detourSign = -_detourSign;
                            _detourTimer = 0.85f;
                            StuckRecoveries++;
                        }
                        _stuckTimer = 0f;
                        _stuckRefPos = _pos;
                    }
                }
                else
                {
                    _stuckTimer = 0f;
                    _stuckRefPos = _pos;
                }
            }
            else
            {
                if (exclusionZones != null && exclusionCount > 0)
                {
                    // The infant can be placed into the current space between samples during a handoff.
                    Vector3 safePos = EnsurePointOutsideSafetyZones(_pos, exclusionZones, exclusionCount, .04f);
                    _pos.x = safePos.x;
                    _pos.z = safePos.z;
                }
                _pos.y = GroundY(_pos.x, _pos.z);
            }
            transform.position = _pos;

            Vector3 traveled = _pos - startOfStep;
            traveled.y = 0f;
            _moveVelocity = traveled / dt;
            stepDist = traveled.magnitude;
            Walking = !activelySeated && stepDist > .0008f;
            if (town && Walking)
            {
                switch (TownNavigation.SurfaceAt(TownPedestrianWorld.Flat((startOfStep + _pos) * .5f)))
                {
                    case PedestrianSurface.Sidewalk:
                    case PedestrianSurface.Path:
                        TownSidewalkDistanceM += stepDist;
                        break;
                    case PedestrianSurface.Crossing:
                        TownCrossingDistanceM += stepDist;
                        break;
                    case PedestrianSurface.Road:
                        TownRoadDistanceM += stepDist;
                        break;
                }
            }

            // Grounded gait with world-locked stance foot anchors validated against infant safety zones.
            HumanoidDimensions dims = _body.Dimensions;
            _body.ApplyGroundedGait(_gaitDistance, Walking ? stepDist : 0f, _yawDeg);

            var leftSample = GroundedGait.Sample(dims, _gaitDistance, Walking, true);
            var rightSample = GroundedGait.Sample(dims, _gaitDistance, Walking, false);
            Quaternion bodyRot = Quaternion.Euler(0f, _yawDeg, 0f);
            float hipHalf = dims.HipWidth * 0.5f;

            if (activelySeated || _seatedWeight > 0.35f)
            {
                Vector3 seatFwdFoot = bodyRot * new Vector3(0f, 0f, Mathf.Clamp(dims.Thigh * 0.88f, 0.24f, 0.38f));
                _leftPlantWorld = Vector3.MoveTowards(_leftPlantWorld, _pos + seatFwdFoot + bodyRot * new Vector3(-hipHalf, 0f, 0f), dt);
                _rightPlantWorld = Vector3.MoveTowards(_rightPlantWorld, _pos + seatFwdFoot + bodyRot * new Vector3(hipHalf, 0f, 0f), dt);
                if (exclusionZones != null && exclusionCount > 0)
                {
                    _leftPlantWorld = EnsurePointOutsideSafetyZones(_leftPlantWorld, exclusionZones, exclusionCount, .04f);
                    _rightPlantWorld = EnsurePointOutsideSafetyZones(_rightPlantWorld, exclusionZones, exclusionCount, .04f);
                }
                _leftPlantWorld.y = GroundY(_leftPlantWorld.x, _leftPlantWorld.z);
                _rightPlantWorld.y = GroundY(_rightPlantWorld.x, _rightPlantWorld.z);
            }
            else
            {
                UpdateFootPlant(true, leftSample, bodyRot, -hipHalf, ref _prevLeftSupport, ref _leftPlantWorld, ref _leftPlantStart, exclusionZones, exclusionCount);
                UpdateFootPlant(false, rightSample, bodyRot, hipHalf, ref _prevRightSupport, ref _rightPlantWorld, ref _rightPlantStart, exclusionZones, exclusionCount);
            }

            // Crouch / kneel smoothly when demonstrating, caring for an infant on the mat, or interacting with low floor objects.
            bool lowInteraction = !Walking && !activelySeated && ((contact.HasValue && contact.Value.y < dims.PelvisHeight * 0.65f) || _careKneeling);
            float wantCrouch = _careKneeling ? 1f : (lowInteraction ? 0.85f : 0f);
            _crouchWeight = Mathf.MoveTowards(_crouchWeight, wantCrouch, 2.8f * dt);
            _careKneelWeight = Mathf.MoveTowards(_careKneelWeight, _careKneeling ? 1f : 0f, 2.8f * dt);
            _holdWeight = Mathf.MoveTowards(_holdWeight, _careHolding ? 1f : 0f, 3.2f * dt);

            bool wantGesture = !Walking && !_careHolding && (teaching || (attention.HasValue && !activelySeated));
            _gestureWeight = Mathf.MoveTowards(_gestureWeight, wantGesture ? 1f : 0f, 3.0f * dt);

            // Apply household posture (sitting, gaze, blink, right-arm reach unless holding infant with both arms).
            bool allowSingleReach = contact.HasValue && !Walking && !_careHolding;
            if (allowSingleReach)
            {
                if (_reachWeight < .001f) _reachTarget = _body.RigPivot("rightHand").position;
                _reachTarget = Vector3.MoveTowards(_reachTarget, contact.Value, 1.25f * dt);
            }
            _reachWeight = Mathf.MoveTowards(_reachWeight, allowSingleReach ? 1f : 0f, 5f * dt);
            _body.ApplyHouseholdPose(attention, _reachWeight > .001f, activelySeated, false, dt, _poseTime,
                _activeSeatSurfaceY, _reachTarget, _reachWeight);

            // Natural breathing + crouching/kneeling + cradling + teaching gesture overlay on procedural rig.
            Transform pelvis = _body.RigPivot("pelvis");
            Transform chest = _body.RigPivot("chest");
            float rockAngleDeg = (_careHolding && _careRocking) ? Mathf.Sin(_poseTime * 2.1f) * 6.5f : 0f;
            if (chest != null)
            {
                float breath = 1f + 0.022f * Mathf.Sin(_poseTime * 1.4f);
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
            UpdateCradleAnchors(dims, bodyRot, rockAngleDeg);
            _talkMotionWeight = Mathf.MoveTowards(_talkMotionWeight, Speaking ? 1f : 0f, 3f * dt);
            if (MentorMotionLibrary.Shared is MentorMotionLibrary motion &&
                _holdWeight <= .02f && _careKneelWeight <= .15f && !activelySeated)
            {
                Vector4 arms = motion.Sample(_gaitDistance / GroundedGait.Stride(dims), ActualSpeedMps, _poseTime, _talkMotionWeight);
                _body.SetShoulderAbducted("leftShoulder", arms.x, -15f);
                _body.SetJoint("leftElbow", arms.y);
                if (_reachWeight <= .001f)
                {
                    _body.SetShoulderAbducted("rightShoulder", arms.z, 15f);
                    _body.SetJoint("rightElbow", arms.w);
                }
                MotionReferenceSamples++;
            }

            if (_holdWeight > 0.02f)
            {
                // Two-arm infant cradling with generous outward shoulder abduction so elbows stay well outside chest/waist.
                float rockArm = _careRocking ? Mathf.Sin(_poseTime * 2.1f) * 0.08f : 0f;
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
                float wave = Mathf.Sin(_poseTime * 2.4f) * 0.12f;
                _body.SetShoulderAbducted("leftShoulder", (-0.52f + wave) * _gestureWeight, -20f);
                _body.SetJoint("leftElbow", -0.45f * _gestureWeight);
            }

            BlendLimbPose(dt);
            _body.PlantFeet(_leftPlantWorld, _rightPlantWorld);

            // Measure the resulting pose against the same support surface used by physics.
            Transform leftSole = _body.RigPivot("leftSole");
            Transform rightSole = _body.RigPivot("rightSole");
            float floorY = GroundY(_pos.x, _pos.z);
            LeftFootGroundDistanceM = leftSole != null ? Mathf.Max(0f, leftSole.position.y - floorY) : leftSample.Lift;
            RightFootGroundDistanceM = rightSole != null ? Mathf.Max(0f, rightSole.position.y - floorY) : rightSample.Lift;

            bool anySupport = leftSample.Supports || rightSample.Supports;
            StanceGroundReactionForceN = anySupport ? 65f * 9.81f : 0f;
            if (!anySupport && stepDist > 0f) UnsupportedTranslationM += stepDist;
            TiltErrorDeg = _crouchWeight * 18f;
        }

        void InvalidateTownRoute()
        {
            _townGoal = new Vector3(float.PositiveInfinity, 0f, 0f);
            _townLeg = 0;
            _townPath.Clear();
            _townRouteRetry = _townBlockedTime = 0f;
        }

        Vector3 PlanTownWaypoint(Vector3 goal, float radius, float dt)
        {
            RoutePoint current = TownPedestrianWorld.Flat(_pos);
            if ((current - TownPedestrianWorld.Flat(goal)).LengthSquared() < .13f * .13f)
                return goal;
            _townRouteRetry -= dt;
            bool changedGoal = (TownPedestrianWorld.Flat(goal) - TownPedestrianWorld.Flat(_townGoal)).LengthSquared() > .04f;
            if (changedGoal || _townRouteRadius != radius || _townRouteRetry <= 0f &&
                (_townPath.Count == 0 || _townBlockedTime > .45f))
            {
                bool dynamicObstruction = _townBlockedTime > .45f;
                _townGoal = goal;
                _townRouteRadius = radius;
                _townRouteRetry = 1.1f;
                _townLeg = 0;
                _townBlockedTime = 0f;
                TownRoutePlans++;
                if (!TownNavigation.TryPlan(_pos, goal, radius, dynamicObstruction, _townPath))
                    TownRouteFailures++;
                else
                    PedestrianRouting.KeepRouteCorners(_townPath);
            }
            if (_townPath.Count == 0) return _pos;
            while (_townLeg < _townPath.Count - 1 && (_townPath[_townLeg] - current).LengthSquared() <= .21f * .21f)
                _townLeg++;
            RoutePoint next = _townPath[_townLeg];
            return new Vector3(next.X, _pos.y, next.Y);
        }

        float GroundY(float x, float z)
        {
            float y = SampleGroundY(x, z);
            return TownNavigation == null ? y : TownNavigation.GroundHeight(x, z, y);
        }

        Vector3 PlanSafeVelocity(Vector3 desired, Vector3 destination, float dt, InfantSafetyZone[] zones, int count)
        {
            float dv = LinearAcceleration * dt;
            Vector3 next = Vector3.MoveTowards(_moveVelocity, desired, dv);
            if (count == 0 || zones == null || next.sqrMagnitude < .000001f ||
                SegmentEntersSafetyZone(_pos, _pos, zones, count)) return next;

            // Check the braking path before committing to a step. A changing target can
            // otherwise steer safely while the parent's previous momentum is still inward.
            float speed = next.magnitude;
            float lookAhead = speed * dt + speed * speed / (2f * LinearAcceleration) + .035f;
            Vector3 dir = next / speed;
            if (!SegmentEntersSafetyZone(_pos, _pos + dir * lookAhead, zones, count)) return next;

            Vector3 tangent = ReplanSafeDetourDirection(_pos, destination, dir, lookAhead, zones, count, out bool canTurn);
            if (canTurn)
            {
                Vector3 turn = Vector3.MoveTowards(_moveVelocity, tangent * speed, dv);
                if (!SegmentEntersSafetyZone(_pos, _pos + turn.normalized * lookAhead, zones, count)) return turn;
            }

            Vector3 braking = Vector3.MoveTowards(_moveVelocity, Vector3.zero, dv);
            if (!SegmentEntersSafetyZone(_pos, _pos + braking * dt, zones, count)) return braking;
            // A moving infant can close the margin within a single sample.
            return canTurn ? tangent * Mathf.Min(speed, .18f) : Vector3.zero;
        }

        static float SpeedForStoppingDistance(float distance, float acceleration, float dt)
        {
            float halfStep = .5f * acceleration * dt;
            return Mathf.Sqrt(2f * acceleration * distance + halfStep * halfStep) - halfStep;
        }

        static Vector3 DesiredVelocity(Vector3 delta, float speedCap, float dt)
        {
            float distance = delta.magnitude;
            return distance < .002f ? Vector3.zero :
                delta * (Mathf.Min(speedCap, SpeedForStoppingDistance(distance, LinearAcceleration, dt)) / distance);
        }

        void MoveBedside(Vector3 target, float speedCap, float dt)
        {
            Vector3 delta = target - _pos;
            _moveVelocity = Vector3.MoveTowards(_moveVelocity, DesiredVelocity(delta, speedCap, dt), LinearAcceleration * dt);
            _pos += _moveVelocity * dt;
        }

        void TurnToward(float target, float dt)
        {
            float angle = Mathf.DeltaAngle(_yawDeg, target);
            float rate = Mathf.Sign(angle) * Mathf.Min(MaxTurnSpeed, SpeedForStoppingDistance(Mathf.Abs(angle), TurnAcceleration, dt));
            _turnVelocity = Mathf.MoveTowards(_turnVelocity, rate, TurnAcceleration * dt);
            _yawDeg += _turnVelocity * dt;
            PeakAngularSpeedRad = Mathf.Max(PeakAngularSpeedRad, Mathf.Abs(_turnVelocity) * Mathf.Deg2Rad);
        }

        void BlendLimbPose(float dt)
        {
            if (_blendedJoints == null)
            {
                string[] names = { "pelvis", "chest", "head", "leftShoulder", "leftElbow", "rightShoulder",
                    "rightElbow", "leftHip", "leftKnee", "leftAnkle", "rightHip", "rightKnee", "rightAnkle" };
                _blendedJoints = new Transform[names.Length];
                _jointRotations = new Quaternion[names.Length];
                for (int i = 0; i < names.Length; i++) _blendedJoints[i] = _body.RigPivot(names[i]);
            }
            for (int i = 0; i < _blendedJoints.Length; i++)
            {
                var joint = _blendedJoints[i];
                Quaternion target = joint.localRotation;
                if (_havePreviousPose)
                    joint.localRotation = Quaternion.RotateTowards(_jointRotations[i], target, (i < 3 ? 200f : 420f) * dt);
                _jointRotations[i] = joint.localRotation;
            }
            _havePreviousPose = true;
        }

        void UpdateFootPlant(bool isLeft, GroundedGait.Leg sample, Quaternion bodyRot, float sideOffset,
            ref bool prevSupport, ref Vector3 plantWorld, ref Vector3 plantStart,
            InfantSafetyZone[] exclusionZones, int exclusionCount)
        {
            Vector3 idealFoot = _pos + bodyRot * new Vector3(sideOffset, 0f, sample.Forward);
            if (exclusionZones != null && exclusionCount > 0)
                idealFoot = EnsurePointOutsideSafetyZones(idealFoot, exclusionZones, exclusionCount, 0.02f);
            idealFoot.y = GroundY(idealFoot.x, idealFoot.z);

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
                float maxReach = _body != null ? (_body.Dimensions.Thigh + _body.Dimensions.Shin) * 0.68f : 0.54f;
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
            Vector3 bestDir = Vector3.zero;
            float bestScore = float.MaxValue;
            for (int i = 0; i < DetourStepAngles.Length; i++)
            {
                Vector3 cand = Quaternion.Euler(0f, DetourStepAngles[i], 0f) * rawDir;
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
                    float angDeg = DetourArcAngles[cIdx - 2];
                    side = angDeg < 0f ? -1 : 1;
                    float rad = angDeg * Mathf.Deg2Rad;
                    float cs = Mathf.Cos(rad);
                    float sn = Mathf.Sin(rad);
                    offsetDir = new Vector2(fromCenter.x * cs - fromCenter.y * sn, fromCenter.x * sn + fromCenter.y * cs);
                }

                Vector2 cand2 = bc + offsetDir * bypassR;
                if (!IsOutsideHousehold)
                {
                    cand2.x = Mathf.Clamp(cand2.x, -3.4f, 3.4f);
                    cand2.y = Mathf.Clamp(cand2.y, -1.8f, 4.2f);
                }
                else
                {
                    cand2.x = Mathf.Clamp(cand2.x, DreamMachine.Social.HouseholdNavigationMath.WorldMinX, DreamMachine.Social.HouseholdNavigationMath.WorldMaxX);
                    cand2.y = Mathf.Clamp(cand2.y, DreamMachine.Social.HouseholdNavigationMath.WorldMinZ, DreamMachine.Social.HouseholdNavigationMath.WorldMaxZ);
                }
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

        void UpdateCradleAnchors(HumanoidDimensions dims, Quaternion bodyRot, float rockAngleDeg)
        {
            float swayX = _careRocking ? Mathf.Sin(_poseTime * 2.1f) * 0.042f : 0f;
            float swayY = _careRocking ? Mathf.Abs(Mathf.Sin(_poseTime * 2.1f)) * 0.015f : 0f;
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

        Vector3 PlanFurnitureWaypoint(Vector3 start, Vector3 goal, IReadOnlyList<FurnitureObstacle> obstacles,
            int seatItem, InfantSafetyZone[] zones, int zoneCount)
        {
            for (int i = 0; i < obstacles.Count; i++)
            {
                if (seatItem != -1 && obstacles[i].SeatItem == seatItem) continue;
                Rect bounds = FurnitureClearance(obstacles[i]);
                if (bounds.Contains(new Vector2(start.x, start.z)) || bounds.Contains(new Vector2(goal.x, goal.z)))
                    return goal;
            }
            if (FurnitureLegClear(start, goal, obstacles, seatItem)) return goal;

            Vector3 waypoint = goal;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < obstacles.Count; i++)
            {
                if (seatItem != -1 && obstacles[i].SeatItem == seatItem) continue;
                Rect bounds = FurnitureClearance(obstacles[i]);
                if (!FurnitureBlocksLeg(start, goal, bounds)) continue;
                for (int first = 0; first < 4; first++)
                {
                    Vector3 near = FurnitureCorner(bounds, first, start.y);
                    if (!CanRouteVia(near) || !LegClear(start, near)) continue;
                    if (LegClear(near, goal)) Consider(near, Vector3.Distance(near, goal));
                    for (int second = 0; second < 4; second++)
                    {
                        if (second == first) continue;
                        Vector3 far = FurnitureCorner(bounds, second, start.y);
                        if (CanRouteVia(far) && LegClear(near, far) && LegClear(far, goal))
                            Consider(near, Vector3.Distance(near, far) + Vector3.Distance(far, goal));
                    }
                }
            }
            return waypoint;

            void Consider(Vector3 candidate, float remaining)
            {
                float length = Vector3.Distance(start, candidate) + remaining;
                if (length >= bestDistance) return;
                bestDistance = length;
                waypoint = candidate;
            }

            bool CanRouteVia(Vector3 corner)
            {
                if (IsOutsideHousehold)
                    return corner.x >= DreamMachine.Social.HouseholdNavigationMath.WorldMinX &&
                           corner.x <= DreamMachine.Social.HouseholdNavigationMath.WorldMaxX &&
                           corner.z >= DreamMachine.Social.HouseholdNavigationMath.WorldMinZ &&
                           corner.z <= DreamMachine.Social.HouseholdNavigationMath.WorldMaxZ;
                bool doorway = AllowSouthDoorPassage && corner.x >= -.55f && corner.x <= .95f;
                return corner.x >= -3.75f && corner.x <= 3.75f && corner.z <= 4.45f &&
                    corner.z >= (doorway ? SouthDoorTravelLimit : -2.05f);
            }

            bool LegClear(Vector3 from, Vector3 to) => FurnitureLegClear(from, to, obstacles, seatItem) &&
                (zones == null || zoneCount <= 0 || !SegmentEntersSafetyZone(from, to, zones, zoneCount));
        }

        static Rect FurnitureClearance(FurnitureObstacle obstacle)
        {
            Bounds bounds = obstacle.HorizontalBounds;
            return Rect.MinMaxRect(bounds.min.x - FurnitureBodyRadius, bounds.min.z - FurnitureBodyRadius,
                bounds.max.x + FurnitureBodyRadius, bounds.max.z + FurnitureBodyRadius);
        }

        static Vector3 FurnitureCorner(Rect bounds, int index, float y) => new Vector3(
            (index & 1) == 0 ? bounds.xMin - FurnitureCornerClearance : bounds.xMax + FurnitureCornerClearance, y,
            (index & 2) == 0 ? bounds.yMin - FurnitureCornerClearance : bounds.yMax + FurnitureCornerClearance);

        static bool FurnitureLegClear(Vector3 from, Vector3 to, IReadOnlyList<FurnitureObstacle> obstacles, int seatItem)
        {
            for (int i = 0; i < obstacles.Count; i++)
            {
                if (seatItem != -1 && obstacles[i].SeatItem == seatItem) continue;
                if (FurnitureBlocksLeg(from, to, FurnitureClearance(obstacles[i]))) return false;
            }
            return true;
        }

        static bool FurnitureBlocksLeg(Vector3 from, Vector3 to, Rect bounds)
        {
            float enter = 0f, exit = 1f;
            return Clip(from.x, to.x - from.x, bounds.xMin, bounds.xMax) &&
                Clip(from.z, to.z - from.z, bounds.yMin, bounds.yMax);

            bool Clip(float start, float delta, float min, float max)
            {
                if (Mathf.Abs(delta) < .00001f) return start > min && start < max;
                float a = (min - start) / delta;
                float b = (max - start) / delta;
                enter = Mathf.Max(enter, Mathf.Min(a, b));
                exit = Mathf.Min(exit, Mathf.Max(a, b));
                return exit > enter;
            }
        }

        static Vector3 PushOutOfFurniture(Vector3 pos, IReadOnlyList<FurnitureObstacle> obstacles, int ownSeat, int activeSeatItem, bool inBedSequence)
        {
            Vector3 res = pos;
            for (int i = 0; i < obstacles.Count; i++)
            {
                FurnitureObstacle obs = obstacles[i];
                if (inBedSequence && obs.BedPerson == ownSeat) continue;
                if (activeSeatItem != -1 && obs.SeatItem == activeSeatItem) continue;
                Rect clearance = FurnitureClearance(obs);
                float minX = clearance.xMin, maxX = clearance.xMax;
                float minZ = clearance.yMin, maxZ = clearance.yMax;
                if (res.x > minX && res.x < maxX && res.z > minZ && res.z < maxZ)
                {
                    float dxMin = res.x - minX;
                    float dxMax = maxX - res.x;
                    float dzMin = res.z - minZ;
                    float dzMax = maxZ - res.z;
                    float best = dxMin;
                    Vector3 fixedPos = new Vector3(minX, res.y, res.z);
                    if (dxMax < best) { best = dxMax; fixedPos = new Vector3(maxX, res.y, res.z); }
                    if (dzMin < best) { best = dzMin; fixedPos = new Vector3(res.x, res.y, minZ); }
                    if (dzMax < best) { fixedPos = new Vector3(res.x, res.y, maxZ); }
                    res = fixedPos;
                }
            }
            return res;
        }

        public static float SampleGroundY(float x, float z)
        {
            int hits = Physics.RaycastNonAlloc(new Vector3(x, 1.8f, z), Vector3.down, GroundRayHits, 3.5f);
            float best = 0f;
            bool found = false;
            for (int i = 0; i < hits; i++)
            {
                Collider col = GroundRayHits[i].collider;
                if (col == null) continue;
                if (col.name == "Ground" || col.name == "Floor")
                {
                    if (!found || GroundRayHits[i].point.y > best)
                    {
                        best = GroundRayHits[i].point.y;
                        found = true;
                    }
                }
            }
            return found ? best : 0f;
        }
    }
}
