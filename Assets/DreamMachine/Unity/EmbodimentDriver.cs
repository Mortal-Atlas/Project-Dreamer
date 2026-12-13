using DreamMachine.Body;
using DreamMachine.Development;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>Measures real Unity PhysX floor/support contact and normal reaction force on a bone.</summary>
    public sealed class GroundContactSensor : MonoBehaviour
    {
        public bool InContact { get; private set; }
        public float NormalForceN { get; private set; }
        public Vector3 LastContactPoint { get; private set; }
        public Transform ContactSurface { get; private set; }
        int _contactFrames;

        void FixedUpdate()
        {
            if (!DreamMachineApp.ScriptedHouseholdPhysics) StepContactAge();
        }

        internal void StepContactAge()
        {
            if (_contactFrames > 0)
            {
                _contactFrames--;
            }
            else
            {
                InContact = false;
                NormalForceN *= 0.5f;
                if (NormalForceN < 0.01f) NormalForceN = 0f;
            }
        }

        void OnCollisionStay(Collision collision)
        {
            if (collision == null || collision.collider == null) return;
            string colName = collision.collider.name;
            if (colName != "Ground" && !colName.StartsWith("Floor", System.StringComparison.Ordinal) && colName != "Play mat"
                && colName != "Linen" && colName != "Bed frame" && colName != "Pillow"
                && colName != "Learner seat" && colName != "Chair seat"
                && colName != "Sofa seat" && colName != "Sofa base")
                return;
            _contactFrames = 2;
            InContact = true;
            ContactSurface = collision.collider.transform;
            float dt = Time.fixedDeltaTime > 0.0001f ? Time.fixedDeltaTime : 0.02f;
            float fy = Mathf.Max(0f, collision.impulse.y / dt);
            NormalForceN = Mathf.Lerp(NormalForceN, Mathf.Clamp(fy, 0f, 500f), 0.5f);
            if (collision.contactCount > 0) LastContactPoint = collision.GetContact(0).point;
        }
    }

    /// <summary>
    /// Physically grounded articulated learner body (Arthur and Alice).
    /// Zero artificial anti-gravity suspension or unsupported pelvis propulsion:
    /// lying newborns rest 100% on the real PhysX floor collider under gravity,
    /// and crawling/standing/walking forces are strictly gated by measured ground contact forces.
    /// </summary>
    public sealed partial class EmbodimentDriver : MonoBehaviour
    {
        struct Bone
        {
            public string Name;
            public Transform Transform;
            public Rigidbody Body;
            public CapsuleCollider Capsule;
            public ConfigurableJoint Joint;
            public GroundContactSensor Sensor;
            public Quaternion BindRelRotation;
            public int Id;
            public int ParentId;
            public float MassWeight;
            public float BaseRadius;
            public float BaseHeight;
            public Vector3 BaseCenter;
            public Vector3 BaseConnectedAnchor;
            public Quaternion PrevRelRotation;
            public float SmoothedX;
            public float SmoothedY;
            public float SmoothedZ;
        }

        static readonly string[] BoneNames =
        {
            "pelvis", "chest", "head",
            "leftShoulder", "leftElbow", "leftHand",
            "rightShoulder", "rightElbow", "rightHand",
            "leftHip", "leftKnee", "leftFoot",
            "rightHip", "rightKnee", "rightFoot"
        };

        static readonly int[] ParentIds =
        {
            -1, 0, 1,
            1, 3, 4,
            1, 6, 7,
            0, 9, 10,
            0, 12, 13
        };

        // Realistic infant anthropometry: head + trunk carry ~77% of body mass while limbs are nimble,
        // so newborns effortlessly lift arms & legs off the play mat without kicking/spinning their pelvis.
        static readonly float[] MassWeights =
        {
            5.5f, 4.5f, 3.2f,
            0.45f, 0.32f, 0.18f,
            0.45f, 0.32f, 0.18f,
            0.65f, 0.45f, 0.20f,
            0.65f, 0.45f, 0.20f
        };

        Bone[] _bones;
        SegmentedBody _segmented;
        Rigidbody _root;
        LocomotionSample _target;
        Vector3 _goal;
        float _goalYawDeg;
        bool _hasGoal;
        bool _sleeping;
        bool _paused;
        Vector3[] _pausedLinVel;
        Vector3[] _pausedAngVel;
        bool _hasSavedPauseVel;
        float _scale = 0.30f;
        float _appliedAnatomyAge = -1f;
        float _appliedScale = -1f;
        float _totalMass = 3.5f;
        bool _spawned;
        float _nextReport;
        Vector3 _prevRootPos;
        bool _hasPrevRoot;
        bool _prevLeftFootContact;
        bool _prevRightFootContact;
        Vector3 _leftFootPlant;
        Vector3 _rightFootPlant;
        bool _inFall;
        InfantJointCommand _infantCmd;
        bool _hasInfantCmd;
        bool _heldByCaregiver;
        bool _headSupported;
        float _careSupportWeight;
        Vector3 _cradleWorldPos;
        Vector3 _chestSupportWorldPos;
        Vector3 _headSupportWorldPos;
        Quaternion _cradleWorldRot = Quaternion.identity;
        float _prevHeadYawDeg;
        bool _hasPrevHeadYaw;
        float _pendingCrawlDistM;
        float _pendingGoalProgressM;
        float _pendingCrawlSec;
        int _pendingAltCycles;
        bool _windowHadBalancedQuad;
        bool _windowHadTraction;
        int _lastCrawlPair;
        float _pairDwellSec;
        float _prevLimbTractionN;
        float _rollSideSign = 1f;
        float _diagDesiredRollDeg;
        float _diagLastRDeg;
        float _diagLastTorqueMag;
        static readonly int[] BoneSkinPatch =
        {
            (int)BodySegment.Pelvis,
            (int)BodySegment.Torso,
            (int)BodySegment.Head,
            (int)BodySegment.LeftUpperArm, (int)BodySegment.LeftForearm, (int)BodySegment.LeftHand,
            (int)BodySegment.RightUpperArm, (int)BodySegment.RightForearm, (int)BodySegment.RightHand,
            (int)BodySegment.LeftThigh, (int)BodySegment.LeftShin, (int)BodySegment.LeftFoot,
            (int)BodySegment.RightThigh, (int)BodySegment.RightShin, (int)BodySegment.RightFoot
        };

        string _diagLimbContacts = "";
        float _stimHandAmp, _stimTrunkAmp, _stimFootAmp;
        SupportModality _assistedModality = SupportModality.None;
        float _assistedSupportFraction;
        Vector3 _assistedLeftHandAnchor;
        Vector3 _assistedRightHandAnchor;
        bool _useRootLiftAbstraction;
        SkinPainMap _boundSkin;
        float _repositionTimer;
        int _repositionPatch = -1;
        float _locoStrideCadence = 1.0f;
        float _locoStanceWidth;
        float _locoPushScale = 1.0f;
        bool _independentUprightAttempt;
        Vector3 _independentUprightGoal;

        public int LastOverlaps { get; private set; }
        public int SelectiveCollisionIgnoredPairs { get; private set; }
        public int SelectiveCollisionActivePairs { get; private set; }
        public bool IsSelectiveCollisionVerified => SelectiveCollisionActivePairs > 0 && SelectiveCollisionIgnoredPairs > 0;
        public MotorStage ShownStage => _target.Stage;
        public float CurrentMeanJointErrorRad { get; private set; }
        public float CurrentPeakAngularSpeed { get; private set; }
        public string PeakAngularBone { get; private set; } = "";
        public float CurrentTiltErrorDeg { get; private set; }
        public float CumulativeJointMotionRad { get; private set; }
        public float ActualLimbMotionRad { get; private set; }
        public float HeldActiveJointMotionRad { get; private set; }
        public float MaxHeldSpinalBendDeg { get; private set; }
        public float PeakLimbExcursionDeg { get; private set; }
        public float PeakHandLiftAbovePelvisM { get; private set; }
        public float MeasuredRollAngleDeg { get; private set; }
        public float MeasuredChestLiftM { get; private set; }
        public float MeasuredCrawlDistanceM { get; private set; }
        public float LastCrawlStepDeltaM { get; private set; }
        public float MeasuredForwardGoalProgressM { get; private set; }
        public float MeasuredCrawlTractionN { get; private set; }
        public float MeasuredWeightTransferRatio { get; private set; }
        public float PeakCrawlSpeedMps { get; private set; }
        public int AlternatingLimbCycleCount { get; private set; }
        public bool BalancedQuadrupedNow { get; private set; }
        public float MeasuredHeadMotionDeg { get; private set; }
        public bool HasQuadrupedHandKneeContact { get; private set; }
        public float ContinuousAwakeInactivitySeconds { get; private set; }
        public float MaxAwakeInactivitySeconds { get; private set; }
        public float TotalGroundReactionForceN { get; private set; }
        public bool HasGroundContact { get; private set; }
        public float LeftFootReactionN { get; private set; }
        public float RightFootReactionN { get; private set; }
        public bool HasLoadedFoot => LeftFootReactionN > 0.1f || RightFootReactionN > 0.1f;
        public bool AppliedUprightControllerForces { get; private set; }
        public bool IsHeldByCaregiver => _heldByCaregiver && _careSupportWeight > 0.15f;
        public bool IsHeadSupported => _heldByCaregiver && _headSupported && _careSupportWeight > 0.15f;
        public float CareSupportWeight => _careSupportWeight;
        public float CaregiverVerticalForceN { get; private set; }
        public float MaxHeldHeightM { get; private set; }
        public float LeftFootGroundDistanceM { get; private set; }
        public float RightFootGroundDistanceM { get; private set; }
        public float MaxStanceFootSlipM { get; private set; }
        public float UnsupportedTranslationM { get; private set; }
        public Vector3 CenterOfMassWorld { get; private set; }
        public int FallCount { get; private set; }
        public int RecoveryCount { get; private set; }
        public SupportModality ActiveSupportModality => _assistedModality;
        public float ExternalSupportFraction => _assistedSupportFraction;
        public bool IsUsingRootLiftAbstraction => _useRootLiftAbstraction;
        public float MeasuredLeftHandSupportN { get; private set; }
        public float MeasuredRightHandSupportN { get; private set; }
        public float MeasuredRootLiftAbstractionN { get; private set; }
        public float MeasuredTotalSupportForceN => MeasuredLeftHandSupportN + MeasuredRightHandSupportN + MeasuredRootLiftAbstractionN;
        public int SpontaneousRepositionCount { get; private set; }
        public float ActiveSkinParesthesia => _boundSkin != null ? _boundSkin.MaxParesthesia : 0f;
        public float ActiveMotorStrideCadence => _locoStrideCadence;
        public float ActiveMotorStanceWidthDeg => _locoStanceWidth * 90f;
        public float ActiveMotorPushScale => _locoPushScale;
        public int StepCount { get; private set; }
        public float TotalStrideDistanceM { get; private set; }
        public float MeanStrideLengthM => StepCount > 0 ? TotalStrideDistanceM / StepCount : 0f;
        public bool IsPhysicallyStable => CurrentPeakAngularSpeed < 7.0f && (_heldByCaregiver || _hasInfantCmd || CurrentTiltErrorDeg < 60f) && LastOverlaps == 0;
        internal Rigidbody MotionRoot => _root;
        static readonly int[] MotionLimbBones = { 5, 8, 11, 14 };
        internal const int MotionLimbCount = 4;

        internal static string MotionLimbName(int index) => BoneNames[MotionLimbBones[index]];

        internal Rigidbody MotionLimb(int index, out float support)
        {
            support = index switch
            {
                0 => MeasuredLeftHandSupportN,
                1 => MeasuredRightHandSupportN,
                2 => LeftFootReactionN,
                _ => RightFootReactionN
            };
            return _bones == null ? null : _bones[MotionLimbBones[index]].Body;
        }
        public Vector3 WorldPosition => _root != null ? _root.position : transform.position;
        public float WorldYawDeg => _root != null ? _root.rotation.eulerAngles.y : transform.eulerAngles.y;
        public bool HasRoot => _root != null;

        public void OfferInfantCommand(in InfantJointCommand cmd)
        {
            _infantCmd = cmd;
            _hasInfantCmd = true;
        }

        public void OfferStimState(float handAmp, float trunkAmp, float footAmp)
        {
            _stimHandAmp = Mathf.Clamp01(handAmp);
            _stimTrunkAmp = Mathf.Clamp01(trunkAmp);
            _stimFootAmp = Mathf.Clamp01(footAmp);
        }

        public void BindSkinPainMap(SkinPainMap skin) => _boundSkin = skin;

        public void SetUprightControllerTrial(bool active, Vector3 goal)
        {
            _independentUprightAttempt = active;
            if (active) _independentUprightGoal = goal;
        }

        public void OfferLocomotorPolicy(float strideCadenceBias, float stanceWidthBias, float pushForceScale)
        {
            _locoStrideCadence = Mathf.Clamp(strideCadenceBias, 0.7f, 1.3f);
            _locoStanceWidth = Mathf.Clamp(stanceWidthBias, 0f, 0.15f);
            _locoPushScale = Mathf.Clamp(pushForceScale, 0.75f, 1.4f);
        }

        public void SetAssistedSupport(SupportModality modality, float supportFraction,
            Vector3 leftHandAnchor, Vector3 rightHandAnchor, bool useRootLiftAbstraction = false)
        {
            if (modality == SupportModality.None || supportFraction <= 0.001f)
            {
                _assistedModality = SupportModality.None;
                _assistedSupportFraction = 0f;
                _useRootLiftAbstraction = false;
                return;
            }
            _assistedModality = modality;
            _assistedSupportFraction = Mathf.Clamp01(supportFraction);
            _assistedLeftHandAnchor = leftHandAnchor;
            _assistedRightHandAnchor = rightHandAnchor;
            _useRootLiftAbstraction = useRootLiftAbstraction;
        }

        public void SetCaregiverHold(bool held, float supportWeight, Vector3 pelvisSupportWorldPos, Vector3 chestSupportWorldPos,
            Vector3 headSupportWorldPos, Quaternion cradleWorldRot, bool headSupported)
        {
            bool wasHeld = _heldByCaregiver;
            _careSupportWeight = Mathf.Clamp01(supportWeight);
            _heldByCaregiver = held || _careSupportWeight > 0.02f;
            _cradleWorldPos = pelvisSupportWorldPos;
            _chestSupportWorldPos = chestSupportWorldPos;
            _headSupportWorldPos = headSupportWorldPos;
            _cradleWorldRot = cradleWorldRot;
            _headSupported = _heldByCaregiver && headSupported;
            if (wasHeld && !_heldByCaregiver && _bones != null)
            {
                // Gentle progressive handoff complete: damp residual carry momentum without snapping.
                for (int i = 0; i < _bones.Length; i++)
                {
                    if (_bones[i].Body == null) continue;
                    _bones[i].Body.linearVelocity *= 0.1f;
                    _bones[i].Body.angularVelocity *= 0.1f;
                    _bones[i].Body.WakeUp();
                }
            }
        }

        public void SetCaregiverHold(bool held, Vector3 pelvisSupportWorldPos, Vector3 headSupportWorldPos, Quaternion cradleWorldRot, bool headSupported)
        {
            Vector3 chestPos = Vector3.Lerp(pelvisSupportWorldPos, headSupportWorldPos, 0.52f);
            SetCaregiverHold(held, held ? 1f : 0f, pelvisSupportWorldPos, chestPos, headSupportWorldPos, cradleWorldRot, headSupported);
        }

        public float ConsumeCrawlStepDeltaM()
        {
            float d = _pendingCrawlDistM;
            _pendingCrawlDistM = 0f;
            return d;
        }

        public void ConsumeCrawlWindow(out float distM, out float goalProgressM, out int altCycles,
            out float crawlSec, out bool hadBalancedQuad, out bool hadTraction)
        {
            distM = _pendingCrawlDistM;
            goalProgressM = _pendingGoalProgressM;
            altCycles = _pendingAltCycles;
            crawlSec = _pendingCrawlSec;
            hadBalancedQuad = _windowHadBalancedQuad;
            hadTraction = _windowHadTraction;
            _pendingCrawlDistM = 0f;
            _pendingGoalProgressM = 0f;
            _pendingCrawlSec = 0f;
            _pendingAltCycles = 0;
            _windowHadBalancedQuad = false;
            _windowHadTraction = false;
        }

        public void WakeUpAllBodies()
        {
            if (_bones == null) return;
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Body != null) _bones[i].Body.WakeUp();
            }
        }

        public void ResetDailyActivityCounters()
        {
            ContinuousAwakeInactivitySeconds = 0f;
            MaxAwakeInactivitySeconds = 0f;
        }

        /// <summary>
        /// Measures maximum separation in metres between every joint's anchor and its parent's connectedAnchor.
        /// Healthy articulated rigs remain well below 0.025 m; large values indicate separated limbs.
        /// </summary>
        public float MeasureMaxJointAnchorSeparationM()
        {
            if (_bones == null) return 0f;
            float maxSep = 0f;
            for (int i = 1; i < _bones.Length; i++)
            {
                if (_bones[i].Transform == null || _bones[i].Joint == null) continue;
                int p = _bones[i].ParentId;
                if (p < 0 || _bones[p].Transform == null) continue;
                Vector3 childAnchorWorld = _bones[i].Transform.TransformPoint(_bones[i].Joint.anchor);
                Vector3 parentAnchorWorld = _bones[p].Transform.TransformPoint(_bones[i].Joint.connectedAnchor);
                float sep = Vector3.Distance(childAnchorWorld, parentAnchorWorld);
                if (sep > maxSep) maxSep = sep;
            }
            return maxSep;
        }

        public bool VerifyNoDuplicatePhysicsComponents(out string detail)
        {
            var drivers = GetComponents<EmbodimentDriver>();
            if (drivers.Length != 1)
            {
                detail = $"Expected 1 EmbodimentDriver on {name}, found {drivers.Length}";
                return false;
            }
            var mentors = GetComponents<MentorEmbodiment>();
            if (mentors.Length != 0)
            {
                detail = $"Learner {name} unexpectedly has {mentors.Length} MentorEmbodiment components";
                return false;
            }
            if (_bones != null)
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    if (_bones[i].Transform == null) continue;
                    int rbCount = _bones[i].Transform.GetComponents<Rigidbody>().Length;
                    int colCount = _bones[i].Transform.GetComponents<CapsuleCollider>().Length;
                    int jCount = _bones[i].Transform.GetComponents<ConfigurableJoint>().Length;
                    int expectedJoint = i == 0 ? 0 : 1;
                    if (rbCount != 1 || colCount != 1 || jCount != expectedJoint)
                    {
                        detail = $"{name}.{_bones[i].Name} duplicates rb={rbCount}, col={colCount}, joint={jCount}";
                        return false;
                    }
                }
            }
            detail = "ok";
            return true;
        }

        public InfantPhysicalSnapshot CapturePhysicalSnapshot(int heldBySeat = -1)
        {
            var snap = new InfantPhysicalSnapshot();
            if (_bones == null || _root == null) return snap;

            snap.AppliedScale = _appliedScale > 0.05f ? _appliedScale : _scale;
            Vector3 rp = _root.position;
            Quaternion rr = _root.rotation;
            Vector3 rv = _root.linearVelocity;
            Vector3 rw = _root.angularVelocity;
            snap.RootPosX = rp.x; snap.RootPosY = rp.y; snap.RootPosZ = rp.z;
            snap.RootRotX = rr.x; snap.RootRotY = rr.y; snap.RootRotZ = rr.z; snap.RootRotW = rr.w;
            snap.RootLinVelX = rv.x; snap.RootLinVelY = rv.y; snap.RootLinVelZ = rv.z;
            snap.RootAngVelX = rw.x; snap.RootAngVelY = rw.y; snap.RootAngVelZ = rw.z;
            snap.BoneCount = _bones.Length;
            snap.BoneRelRot = new float[_bones.Length * 4];
            snap.BoneSmooth = new float[_bones.Length * 3];
            snap.BoneLinVel = new float[_bones.Length * 3];
            snap.BoneAngVel = new float[_bones.Length * 3];

            for (int i = 0; i < _bones.Length; i++)
            {
                int p = _bones[i].ParentId;
                Quaternion rel = (p >= 0 && _bones[p].Transform != null && _bones[i].Transform != null)
                    ? Quaternion.Inverse(_bones[p].Transform.rotation) * _bones[i].Transform.rotation
                    : Quaternion.identity;
                rel = rel.normalized;
                snap.BoneRelRot[i * 4 + 0] = rel.x;
                snap.BoneRelRot[i * 4 + 1] = rel.y;
                snap.BoneRelRot[i * 4 + 2] = rel.z;
                snap.BoneRelRot[i * 4 + 3] = rel.w;

                snap.BoneSmooth[i * 3 + 0] = _bones[i].SmoothedX;
                snap.BoneSmooth[i * 3 + 1] = _bones[i].SmoothedY;
                snap.BoneSmooth[i * 3 + 2] = _bones[i].SmoothedZ;

                Vector3 bv = _paused && _hasSavedPauseVel && _pausedLinVel != null && i < _pausedLinVel.Length
                    ? _pausedLinVel[i]
                    : (_bones[i].Body != null ? _bones[i].Body.linearVelocity : Vector3.zero);
                Vector3 bw = _paused && _hasSavedPauseVel && _pausedAngVel != null && i < _pausedAngVel.Length
                    ? _pausedAngVel[i]
                    : (_bones[i].Body != null ? _bones[i].Body.angularVelocity : Vector3.zero);
                snap.BoneLinVel[i * 3 + 0] = bv.x; snap.BoneLinVel[i * 3 + 1] = bv.y; snap.BoneLinVel[i * 3 + 2] = bv.z;
                snap.BoneAngVel[i * 3 + 0] = bw.x; snap.BoneAngVel[i * 3 + 1] = bw.y; snap.BoneAngVel[i * 3 + 2] = bw.z;
            }

            snap.HeldByCaregiver = _heldByCaregiver;
            snap.HeadSupported = _headSupported;
            snap.Sleeping = _sleeping;
            snap.HeldBySeat = heldBySeat;
            snap.CareSupportWeight = _careSupportWeight;
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Body == null || !_bones[i].Body.TryGetComponent<GraspPoint>(out var hand) ||
                    hand.GrabbedBody == null || !hand.GrabbedBody.TryGetComponent<HouseholdPropContact>(out var prop)) continue;
                snap.GraspedObjectId = prop.Id.ToString();
                snap.GraspHand = i;
                break;
            }
            snap.Valid = true;
            return snap;
        }

        internal void RestoreGrasp(int handIndex, Rigidbody prop)
        {
            if (_bones == null || (uint)handIndex >= (uint)_bones.Length || prop == null ||
                !_bones[handIndex].Transform.TryGetComponent<GraspPoint>(out var hand)) return;
            hand.Restore(prop);
        }

        public bool RestorePhysicalSnapshotAtomic(InfantPhysicalSnapshot snap, float fallbackScale)
        {
            if (snap == null || !snap.Valid || snap.BoneCount != BoneNames.Length || snap.BoneRelRot == null
                || snap.BoneRelRot.Length < BoneNames.Length * 4)
                return false;

            // The loaded age owns the dimensions and mass. Legacy snapshots may carry stale scale metadata.
            float scale = fallbackScale > 0.05f ? fallbackScale : _scale;
            _scale = scale;
            _sleeping = snap.Sleeping;
            _heldByCaregiver = snap.HeldByCaregiver;
            _headSupported = snap.HeadSupported;
            _careSupportWeight = snap.HeldByCaregiver ? Mathf.Clamp01(snap.CareSupportWeight) : 0f;

            Vector3 rootPos = new Vector3(snap.RootPosX, snap.RootPosY, snap.RootPosZ);
            if (!float.IsFinite(rootPos.x) || !float.IsFinite(rootPos.y) || !float.IsFinite(rootPos.z)) return false;
            Quaternion rootRot = new Quaternion(snap.RootRotX, snap.RootRotY, snap.RootRotZ, snap.RootRotW);
            if (!IsFiniteQuat(rootRot)) rootRot = DesiredRootRotation(_sleeping, _goalYawDeg);
            else rootRot = rootRot.normalized;

            var relRots = new Quaternion[BoneNames.Length];
            var smoothDegs = new Vector3[BoneNames.Length];
            var linVels = new Vector3[BoneNames.Length];
            var angVels = new Vector3[BoneNames.Length];
            relRots[0] = Quaternion.identity;
            for (int i = 0; i < BoneNames.Length; i++)
            {
                if (i > 0)
                {
                    var q = new Quaternion(
                        snap.BoneRelRot[i * 4 + 0],
                        snap.BoneRelRot[i * 4 + 1],
                        snap.BoneRelRot[i * 4 + 2],
                        snap.BoneRelRot[i * 4 + 3]);
                    relRots[i] = IsFiniteQuat(q) ? q.normalized : Quaternion.identity;
                }
                if (snap.BoneSmooth != null && snap.BoneSmooth.Length >= (i + 1) * 3)
                    smoothDegs[i] = new Vector3(snap.BoneSmooth[i * 3 + 0], snap.BoneSmooth[i * 3 + 1], snap.BoneSmooth[i * 3 + 2]);
                if (snap.BoneLinVel != null && snap.BoneLinVel.Length >= (i + 1) * 3)
                    linVels[i] = Vector3.ClampMagnitude(new Vector3(snap.BoneLinVel[i * 3 + 0], snap.BoneLinVel[i * 3 + 1], snap.BoneLinVel[i * 3 + 2]), 2.5f);
                if (snap.BoneAngVel != null && snap.BoneAngVel.Length >= (i + 1) * 3)
                    angVels[i] = Vector3.ClampMagnitude(new Vector3(snap.BoneAngVel[i * 3 + 0], snap.BoneAngVel[i * 3 + 1], snap.BoneAngVel[i * 3 + 2]), 4.5f);
            }

            ApplyAtomicPose(rootPos, rootRot, scale, relRots, smoothDegs, linVels, angVels);
            return true;
        }

        public float MattressReactionN(Transform bed)
        {
            if (_bones == null || bed == null) return 0f;
            float total = 0f;
            for (int i = 0; i < _bones.Length; i++)
            {
                var sensor = _bones[i].Sensor;
                if (sensor != null && sensor.InContact && sensor.ContactSurface != null &&
                    (sensor.ContactSurface.name == "Linen" || sensor.ContactSurface.name == "Pillow") &&
                    sensor.ContactSurface.IsChildOf(bed))
                    total += sensor.NormalForceN;
            }
            return total;
        }

        internal void GetMattressSupport(BedSlot bed, out Vector3 pelvis, out Vector3 chest,
            out Vector3 head, out Quaternion pose)
        {
            float mattress = SampleBedTopY(bed.LieX, bed.LieZ, bed.MattressY);
            pelvis = new Vector3(bed.LieX, mattress + .055f, bed.LieZ + .08f);
            pose = Quaternion.Euler(-86f, 0f, bed.OnSide ? 24f : 0f);
            Vector3 spine = pose * Vector3.up;
            chest = pelvis + spine * Vector3.Distance(_root.position, _bones[1].Body.position);
            head = chest + spine * Vector3.Distance(_bones[1].Body.position, _bones[2].Body.position);
        }

        public void PlaceAtBedAtomic(BedSlot bed, float scale)
        {
            _scale = scale > 0.05f ? scale : _scale;
            _sleeping = true;
            _heldByCaregiver = false;
            _headSupported = false;
            _careSupportWeight = 0f;
            float mattressTop = SampleBedTopY(bed.LieX, bed.LieZ, bed.MattressY);
            Vector3 rootPos = new Vector3(bed.LieX, mattressTop + 0.055f, bed.LieZ + 0.08f);
            Quaternion rootRot = Quaternion.Euler(-86f, 0f, bed.OnSide ? 24f : 0f);
            _goal = rootPos;
            _goalYawDeg = 0f;
            _hasGoal = true;
            BuildDefaultRelRots(lying: true, InfantPostureMode.Supine, out Quaternion[] relRots, out Vector3[] smoothDegs);
            ApplyAtomicPose(rootPos, rootRot, _scale, relRots, smoothDegs, null, null);
        }

        /// <summary>Preserves exact physical position & orientation when continuing or restoring a saved life.</summary>
        public void PreservePhysicalPlacement(Vector3 worldPos, float yawDeg, float scale, bool lying, InfantPostureMode posture)
        {
            _goal = worldPos;
            _goalYawDeg = yawDeg;
            _hasGoal = true;
            _scale = scale > 0.05f ? scale : _scale;
            _sleeping = false;
            _heldByCaregiver = false;
            _careSupportWeight = 0f;
            float groundY = SampleSupportTopY(worldPos.x, worldPos.z, false);
            float standPelvisH = _segmented != null && _segmented.Dimensions.PelvisHeight > 0.05f
                ? _segmented.Dimensions.PelvisHeight
                : 0.85f * _scale;
            float y = lying
                ? Mathf.Max(groundY + 0.055f, worldPos.y)
                : (posture == InfantPostureMode.Standing
                    ? groundY + Mathf.Max(0.16f, standPelvisH)
                    : DesiredSpawnPelvisY(false, groundY));
            Vector3 targetPos = new Vector3(worldPos.x, y, worldPos.z);
            Quaternion desiredRot = DesiredPostureRootRotation(lying, yawDeg, posture, 0f);
            BuildDefaultRelRots(lying, posture, out Quaternion[] relRots, out Vector3[] smoothDegs);
            ApplyAtomicPose(targetPos, desiredRot, _scale, relRots, smoothDegs, null, null);
        }

        void BuildDefaultRelRots(bool lying, InfantPostureMode posture, out Quaternion[] relRots, out Vector3[] smoothDegs)
        {
            relRots = new Quaternion[BoneNames.Length];
            smoothDegs = new Vector3[BoneNames.Length];
            for (int i = 0; i < BoneNames.Length; i++)
                relRots[i] = Quaternion.identity;
            // Neutral safe limb clearance angles so FK pose begins with zero joint strain and zero self-overlap.
            if (lying)
            {
                smoothDegs[3] = new Vector3(-14f, 0f, -20f);
                smoothDegs[6] = new Vector3(-14f, 0f, 20f);
                smoothDegs[4] = new Vector3(-24f, 0f, 0f);
                smoothDegs[7] = new Vector3(-24f, 0f, 0f);
                smoothDegs[9] = new Vector3(-16f, 0f, -12f);
                smoothDegs[12] = new Vector3(-16f, 0f, 12f);
                for (int i = 1; i < BoneNames.Length; i++)
                    relRots[i] = Quaternion.Euler(smoothDegs[i]);
            }
            else if (posture == InfantPostureMode.QuadrupedCrawl || _target.Stage == MotorStage.Crawl)
            {
                smoothDegs[3] = new Vector3(-55f, 0f, -12f);
                smoothDegs[6] = new Vector3(-55f, 0f, 12f);
                smoothDegs[4] = new Vector3(-18f, 0f, 0f);
                smoothDegs[7] = new Vector3(-18f, 0f, 0f);
                smoothDegs[9] = new Vector3(-58f, 0f, -10f);
                smoothDegs[12] = new Vector3(-58f, 0f, 10f);
                smoothDegs[10] = new Vector3(72f, 0f, 0f);
                smoothDegs[13] = new Vector3(72f, 0f, 0f);
                for (int i = 1; i < BoneNames.Length; i++)
                    relRots[i] = Quaternion.Euler(smoothDegs[i]);
            }
        }

        void ApplyAtomicPose(Vector3 rootPos, Quaternion rootRot, float scale,
            Quaternion[] relRots, Vector3[] smoothDegs, Vector3[] linVels, Vector3[] angVels)
        {
            EnsureBodies();
            if (_root == null || _bones == null) return;
            StopHandTarget(_leftPalm);
            _rightPalm?.Open();

            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Body == null) continue;
                if (!_bones[i].Body.isKinematic)
                {
                    _bones[i].Body.linearVelocity = Vector3.zero;
                    _bones[i].Body.angularVelocity = Vector3.zero;
                }
                _bones[i].Body.isKinematic = true;
            }

            Resize(scale, force: true);

            Quaternion safeRootRot = IsFiniteQuat(rootRot) ? rootRot.normalized : Quaternion.identity;
            _bones[0].Transform.SetPositionAndRotation(rootPos, safeRootRot);
            _bones[0].SmoothedX = 0f;
            _bones[0].SmoothedY = 0f;
            _bones[0].SmoothedZ = 0f;

            for (int i = 1; i < _bones.Length; i++)
            {
                if (_bones[i].Transform == null) continue;
                int p = _bones[i].ParentId;
                Transform parentTf = p >= 0 && _bones[p].Transform != null ? _bones[p].Transform : _bones[0].Transform;
                Quaternion rel = (relRots != null && i < relRots.Length && IsFiniteQuat(relRots[i]))
                    ? relRots[i].normalized
                    : Quaternion.identity;
                Quaternion childRot = (parentTf.rotation * rel).normalized;
                Vector3 anchorWorld = _bones[i].Joint != null
                    ? parentTf.TransformPoint(_bones[i].Joint.connectedAnchor)
                    : parentTf.position;
                Vector3 childAnchorOffset = _bones[i].Joint != null
                    ? childRot * Vector3.Scale(_bones[i].Joint.anchor, _bones[i].Transform.lossyScale)
                    : Vector3.zero;
                Vector3 childPos = anchorWorld - childAnchorOffset;
                _bones[i].Transform.SetPositionAndRotation(childPos, childRot);

                Vector3 sm = smoothDegs != null && i < smoothDegs.Length ? smoothDegs[i] : Vector3.zero;
                _bones[i].SmoothedX = sm.x;
                _bones[i].SmoothedY = sm.y;
                _bones[i].SmoothedZ = sm.z;
                if (_bones[i].Joint != null)
                    _bones[i].Joint.targetRotation = Quaternion.Inverse(Quaternion.Euler(sm.x, sm.y, sm.z));
                _bones[i].PrevRelRotation = RelativeToParent(i);
            }

            Physics.SyncTransforms();

            if (_paused)
            {
                if (_pausedLinVel == null || _pausedLinVel.Length != _bones.Length)
                    _pausedLinVel = new Vector3[_bones.Length];
                if (_pausedAngVel == null || _pausedAngVel.Length != _bones.Length)
                    _pausedAngVel = new Vector3[_bones.Length];
                for (int i = 0; i < _bones.Length; i++)
                {
                    _pausedLinVel[i] = linVels != null && i < linVels.Length ? linVels[i] : Vector3.zero;
                    _pausedAngVel[i] = angVels != null && i < angVels.Length ? angVels[i] : Vector3.zero;
                }
                _hasSavedPauseVel = true;
            }
            else
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    if (_bones[i].Body == null) continue;
                    _bones[i].Body.isKinematic = false;
                    _bones[i].Body.position = _bones[i].Transform.position;
                    _bones[i].Body.rotation = _bones[i].Transform.rotation;
                    _bones[i].Body.linearVelocity = linVels != null && i < linVels.Length ? linVels[i] : Vector3.zero;
                    _bones[i].Body.angularVelocity = angVels != null && i < angVels.Length ? angVels[i] : Vector3.zero;
                    _bones[i].Body.WakeUp();
                }
                _hasSavedPauseVel = false;
            }

            _prevRootPos = rootPos;
            _hasPrevRoot = true;
            _spawned = true;
        }

        static bool IsFiniteQuat(Quaternion q) =>
            float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w)
            && (q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w) > 0.0001f;

        static readonly RaycastHit[] SupportRayHits = new RaycastHit[12];

        static float SampleSupportTopY(float x, float z, bool sleeping)
        {
            if (sleeping) return SampleBedTopY(x, z, BedRest.MattressHeight);
            return MentorEmbodiment.SampleGroundY(x, z);
        }

        static float SampleBedTopY(float x, float z, float fallbackY)
        {
            int hits = Physics.RaycastNonAlloc(new Vector3(x, 2.0f, z), Vector3.down, SupportRayHits, 3.0f);
            float best = fallbackY;
            bool found = false;
            for (int i = 0; i < hits; i++)
            {
                Collider col = SupportRayHits[i].collider;
                if (col == null) continue;
                if (col.name == "Linen" || col.name == "Pillow" || col.name == "Bed frame")
                {
                    if (!found || SupportRayHits[i].point.y > best)
                    {
                        best = SupportRayHits[i].point.y;
                        found = true;
                    }
                }
            }
            return best;
        }

        /// <summary>
        /// Computes live horizontal safety exclusion zone wrapping ALL physical body parts and outstretched limbs
        /// so adult mentors never step onto, through, or across an infant.
        /// </summary>
        public void GetOccupiedHorizontalZone(out Vector3 centerWorld, out float bodyRadiusM, out float safetyRadiusM)
        {
            if (_bones == null || _root == null)
            {
                centerWorld = transform.position;
                bodyRadiusM = 0.25f;
                safetyRadiusM = 0.50f;
                return;
            }
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Transform == null) continue;
                Vector3 p = _bones[i].Transform.position;
                float r = _bones[i].Capsule != null
                    ? Mathf.Max(0.02f, _bones[i].Capsule.radius * _bones[i].Transform.lossyScale.y)
                    : 0.03f;
                if (p.x - r < minX) minX = p.x - r;
                if (p.x + r > maxX) maxX = p.x + r;
                if (p.z - r < minZ) minZ = p.z - r;
                if (p.z + r > maxZ) maxZ = p.z + r;
            }
            centerWorld = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
            float halfW = (maxX - minX) * 0.5f;
            float halfD = (maxZ - minZ) * 0.5f;
            bodyRadiusM = Mathf.Clamp(Mathf.Sqrt(halfW * halfW + halfD * halfD), 0.18f, 0.55f);
            safetyRadiusM = bodyRadiusM + 0.26f;
        }

        public Vector3 GetSpineForwardHorizontal()
        {
            if (_bones != null && _bones.Length > 2 && _bones[0].Transform != null && _bones[2].Transform != null)
            {
                Vector3 d = _bones[2].Transform.position - _bones[0].Transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 0.0004f) return d.normalized;
            }
            return Vector3.back;
        }

        public float MeasureMinDistanceToPointXZ(Vector3 worldPoint)
        {
            if (_bones == null || _root == null) return 99f;
            float minDist = float.MaxValue;
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Transform == null) continue;
                Vector3 bp = _bones[i].Transform.position;
                float r = _bones[i].Capsule != null
                    ? Mathf.Max(0.015f, _bones[i].Capsule.radius * _bones[i].Transform.lossyScale.y)
                    : 0.025f;
                float d = Vector2.Distance(new Vector2(worldPoint.x, worldPoint.z), new Vector2(bp.x, bp.z)) - r;
                if (d < minDist) minDist = d;
            }
            return minDist == float.MaxValue ? 99f : Mathf.Max(0f, minDist);
        }

        public void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            if (_bones == null) return;
            if (_pausedLinVel == null || _pausedLinVel.Length != _bones.Length)
                _pausedLinVel = new Vector3[_bones.Length];
            if (_pausedAngVel == null || _pausedAngVel.Length != _bones.Length)
                _pausedAngVel = new Vector3[_bones.Length];

            if (paused)
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    Rigidbody b = _bones[i].Body;
                    if (b == null) continue;
                    if (!b.isKinematic)
                    {
                        _pausedLinVel[i] = b.linearVelocity;
                        _pausedAngVel[i] = b.angularVelocity;
                        b.linearVelocity = Vector3.zero;
                        b.angularVelocity = Vector3.zero;
                    }
                    b.isKinematic = true;
                }
                _hasSavedPauseVel = true;
            }
            else
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    Rigidbody b = _bones[i].Body;
                    if (b == null) continue;
                    b.isKinematic = false;
                    if (_hasSavedPauseVel)
                    {
                        b.linearVelocity = _pausedLinVel[i];
                        b.angularVelocity = _pausedAngVel[i];
                    }
                    b.WakeUp();
                }
                _hasSavedPauseVel = false;
            }
        }

        public void ResetToPose(Vector3 worldGoal, float yawDeg, float scale, bool lying)
        {
            _goal = worldGoal;
            _goalYawDeg = yawDeg;
            _hasGoal = true;
            _scale = scale > 0.05f ? scale : 0.3f;
            _spawned = false;
            _hasPrevRoot = false;
            UnsupportedTranslationM = 0f;
            MaxStanceFootSlipM = 0f;
            FallCount = 0;
            RecoveryCount = 0;
            _assistedModality = SupportModality.None;
            _assistedSupportFraction = 0f;
            _useRootLiftAbstraction = false;
            _independentUprightAttempt = false;
            MeasuredLeftHandSupportN = 0f;
            MeasuredRightHandSupportN = 0f;
            MeasuredRootLiftAbstractionN = 0f;
            CaregiverVerticalForceN = 0f;
            AppliedUprightControllerForces = false;
            LeftFootReactionN = RightFootReactionN = 0f;
            SpontaneousRepositionCount = 0;
            _repositionTimer = 0f;
            _repositionPatch = -1;
            StepCount = 0;
            TotalStrideDistanceM = 0f;
            PeakLimbExcursionDeg = 0f;
            PeakHandLiftAbovePelvisM = 0f;
            MaxHeldHeightM = 0f;
            CumulativeJointMotionRad = 0f;
            ActualLimbMotionRad = 0f;
            HeldActiveJointMotionRad = 0f;
            MaxHeldSpinalBendDeg = 0f;
            MeasuredRollAngleDeg = 0f;
            MeasuredChestLiftM = 0f;
            MeasuredCrawlDistanceM = 0f;
            LastCrawlStepDeltaM = 0f;
            _pendingCrawlDistM = 0f;
            _pendingGoalProgressM = 0f;
            _pendingCrawlSec = 0f;
            _pendingAltCycles = 0;
            _windowHadBalancedQuad = false;
            _windowHadTraction = false;
            _lastCrawlPair = 0;
            _pairDwellSec = 0f;
            _prevLimbTractionN = 0f;
            MeasuredForwardGoalProgressM = 0f;
            MeasuredCrawlTractionN = 0f;
            MeasuredWeightTransferRatio = 0f;
            PeakCrawlSpeedMps = 0f;
            AlternatingLimbCycleCount = 0;
            BalancedQuadrupedNow = false;
            MeasuredHeadMotionDeg = 0f;
            HasQuadrupedHandKneeContact = false;
            ContinuousAwakeInactivitySeconds = 0f;
            MaxAwakeInactivitySeconds = 0f;
            _careSupportWeight = 0f;
            _heldByCaregiver = false;
            _headSupported = false;
            _hasInfantCmd = false;
            _hasPrevHeadYaw = false;
            _inFall = false;
            EnsureBodies();
            PlaceAtStart(worldGoal, yawDeg, lying);
        }

        public void Offer(LocomotionSample sample, Vector3 goal, bool sleeping)
        {
            _target = sample;
            _goal = goal;
            _goalYawDeg = sample.Yaw * Mathf.Rad2Deg;
            _hasGoal = true;
            _sleeping = sleeping;
            _scale = sample.HeightScale > 0.05f ? sample.HeightScale : _scale;
            if (_bones == null)
                transform.position = new Vector3(goal.x, 0f, goal.z);
            EnsureBodies();
            if (!_spawned && _root != null)
            {
                bool lying = sleeping || sample.Stage <= MotorStage.Roll;
                PlaceAtStart(goal, _goalYawDeg, lying);
            }
        }

        void PlaceAtStart(Vector3 goal, float yawDeg, bool lying)
        {
            EnsureBodies();
            if (_root == null) return;
            float groundY = SampleSupportTopY(goal.x, goal.z, _sleeping);
            float pelvisY = DesiredSpawnPelvisY(lying, groundY);
            Vector3 startPos = new Vector3(goal.x, pelvisY, goal.z);
            Quaternion desiredRot = DesiredRootRotation(lying, yawDeg);
            BuildDefaultRelRots(lying, lying ? InfantPostureMode.Supine : InfantPostureMode.QuadrupedCrawl,
                out Quaternion[] relRots, out Vector3[] smoothDegs);
            ApplyAtomicPose(startPos, desiredRot, _scale, relRots, smoothDegs, null, null);
        }

        void FixedUpdate()
        {
            if (!DreamMachineApp.ScriptedHouseholdPhysics) StepBody();
        }

        internal void StepBody()
        {
            if (_root == null || _bones == null || _paused) return;

            Resize(_scale, force: false);
            MeasuredLeftHandSupportN = 0f;
            MeasuredRightHandSupportN = 0f;
            MeasuredRootLiftAbstractionN = 0f;
            CaregiverVerticalForceN = 0f;
            AppliedUprightControllerForces = false;
            LeftFootReactionN = RightFootReactionN = 0f;

            // Prevent PhysX Rigidbody sleep from permanently freezing developing limbs after night sleep!
            if (!_sleeping) WakeUpAllBodies();

            bool assistedUpright = !_sleeping && !_heldByCaregiver && _assistedSupportFraction > 0.001f && _assistedModality != SupportModality.None;
            bool uprightAttempt = assistedUpright || (!_sleeping && !_heldByCaregiver && _independentUprightAttempt);
            bool applyPressureResponse = uprightAttempt && _boundSkin != null;
            InfantPostureMode posture = uprightAttempt ? InfantPostureMode.Standing : (_hasInfantCmd ? _infantCmd.PostureMode : InfantPostureMode.Supine);
            bool infantDriven = _hasInfantCmd && !_sleeping;
            bool lyingOrProneFloor = _sleeping || posture == InfantPostureMode.Supine || posture == InfantPostureMode.SideLeft
                || posture == InfantPostureMode.SideRight || posture == InfantPostureMode.ProneTummyTime
                || (!infantDriven && _target.Stage <= MotorStage.Roll);
            bool crawling = !_sleeping && ((infantDriven && posture == InfantPostureMode.QuadrupedCrawl)
                || (!infantDriven && _target.Stage == MotorStage.Crawl));
            bool sitting = !_sleeping && infantDriven && posture == InfantPostureMode.Sitting;
            bool uprightStage = !_sleeping && (uprightAttempt || (infantDriven && posture == InfantPostureMode.Standing)
                || (!infantDriven && _target.Stage >= MotorStage.Stand));
            float strength = Mathf.Max(0.22f, _target.Strength > 0f ? Mathf.Clamp01(_target.Strength) : 0.25f);
            if (uprightAttempt) strength = Mathf.Max(strength, 0.78f);
            float omega = (lyingOrProneFloor || crawling || sitting) ? (13.5f + 4.0f * strength) : (8.5f + 6.5f * strength);
            float smooth = 1f - Mathf.Exp(-((lyingOrProneFloor || crawling || sitting) ? 10.5f : 7.5f) * Time.fixedDeltaTime);

            // 1. Measure real PhysX ground contact, quadruped hand/knee support, ground reaction forces, and CoM.
            float grfSum = 0f;
            bool anyContact = false;
            bool leftFootContact = false;
            bool rightFootContact = false;
            Vector3 comSum = Vector3.zero;
            float massSum = 0f;

            bool leftArmContact = false, rightArmContact = false, leftLegContact = false, rightLegContact = false;
            float leftArmGrf = 0f, rightArmGrf = 0f, leftLegGrf = 0f, rightLegGrf = 0f;
            Vector3 leftArmContactPt = Vector3.zero, rightArmContactPt = Vector3.zero, leftLegContactPt = Vector3.zero, rightLegContactPt = Vector3.zero;
            Rigidbody leftArmBody = null, rightArmBody = null, leftLegBody = null, rightLegBody = null;

            float pressureDenom = Mathf.Max(2f, _totalMass * 9.81f);

            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Body != null)
                {
                    float m = _bones[i].Body.mass;
                    comSum += _bones[i].Body.worldCenterOfMass * m;
                    massSum += m;
                }
                if (_boundSkin != null && i < BoneSkinPatch.Length)
                {
                    float patchPressure = (_bones[i].Sensor != null && _bones[i].Sensor.InContact)
                        ? Mathf.Clamp01(_bones[i].Sensor.NormalForceN / pressureDenom)
                        : 0f;
                    _boundSkin.SetPressure(BoneSkinPatch[i], patchPressure);
                }
                if (_bones[i].Sensor != null && _bones[i].Sensor.InContact)
                {
                    anyContact = true;
                    float fn = _bones[i].Sensor.NormalForceN;
                    grfSum += fn;
                    if (i == 11)
                    {
                        LeftFootReactionN = fn;
                        leftFootContact = true;
                    }
                    if (i == 14)
                    {
                        RightFootReactionN = fn;
                        rightFootContact = true;
                    }

                    if (i == 3 || i == 4 || i == 5)
                    {
                        leftArmContact = true;
                        leftArmGrf += fn;
                        if (i == 5 || (i == 4 && (leftArmBody == null || leftArmBody == _bones[3].Body)) || leftArmBody == null) { leftArmBody = _bones[i].Body; leftArmContactPt = _bones[i].Sensor.LastContactPoint; }
                    }
                    else if (i == 6 || i == 7 || i == 8)
                    {
                        rightArmContact = true;
                        rightArmGrf += fn;
                        if (i == 8 || (i == 7 && (rightArmBody == null || rightArmBody == _bones[6].Body)) || rightArmBody == null) { rightArmBody = _bones[i].Body; rightArmContactPt = _bones[i].Sensor.LastContactPoint; }
                    }
                    else if (i == 9 || i == 10 || i == 11)
                    {
                        leftLegContact = true;
                        leftLegGrf += fn;
                        if (i == 10 || leftLegBody == null) { leftLegBody = _bones[i].Body; leftLegContactPt = _bones[i].Sensor.LastContactPoint; }
                    }
                    else if (i == 12 || i == 13 || i == 14)
                    {
                        rightLegContact = true;
                        rightLegGrf += fn;
                        if (i == 13 || rightLegBody == null) { rightLegBody = _bones[i].Body; rightLegContactPt = _bones[i].Sensor.LastContactPoint; }
                    }
                }
            }
            TotalGroundReactionForceN = grfSum;
            HasGroundContact = anyContact;
            HasQuadrupedHandKneeContact = (leftArmContact || rightArmContact) && (leftLegContact || rightLegContact);
            CenterOfMassWorld = massSum > 0.01f ? comSum / massSum : _root.position;
            if (_boundSkin != null)
            {
                _boundSkin.Tick(Time.fixedDeltaTime);
                if (_repositionTimer > 0f)
                {
                    _repositionTimer = Mathf.Max(0f, _repositionTimer - Time.fixedDeltaTime);
                }
                else if (applyPressureResponse && _boundSkin.MaxParesthesia >= 0.12f)
                {
                    SpontaneousRepositionCount++;
                    _repositionPatch = _boundSkin.MostAffectedPatch;
                    _repositionTimer = 1.6f;
                }
            }

            // Compute desired posture yaw and balance error BEFORE sampling crawl movement/cycles.
            float yawDeg = _goalYawDeg;
            if (_hasGoal && !_heldByCaregiver)
            {
                Vector3 toGoalYaw = _goal - _root.position;
                toGoalYaw.y = 0f;
                if (toGoalYaw.sqrMagnitude > 0.04f) yawDeg = Mathf.Atan2(toGoalYaw.x, toGoalYaw.z) * Mathf.Rad2Deg;
            }
            float targetRoll = (_hasInfantCmd && !_sleeping) ? _infantCmd.TargetRollAngleDeg : 0f;
            float curRollDeg = Vector3.Angle(_root.transform.forward, Vector3.up);
            Vector3 sp = new Vector3(_root.transform.up.x, 0f, _root.transform.up.z);
            float curSpineYaw = sp.sqrMagnitude > 0.01f ? Mathf.Atan2(sp.x, sp.z) * Mathf.Rad2Deg : yawDeg;
            Quaternion desiredRot;
            if (_heldByCaregiver)
            {
                desiredRot = _cradleWorldRot;
            }
            else if (!_sleeping && (posture == InfantPostureMode.ProneTummyTime || posture == InfantPostureMode.QuadrupedCrawl) && curRollDeg < 135f)
            {
                // Staged longitudinal roll around current spine heading avoids the 180-deg quaternion flip singularity.
                float stageRoll = Mathf.Min(178f, curRollDeg + 68f);
                desiredRot = Quaternion.Euler(86f, curSpineYaw, 0f) * Quaternion.Euler(0f, 180f + _rollSideSign * stageRoll, 0f);
            }
            else if (!_sleeping && (posture == InfantPostureMode.ProneTummyTime || posture == InfantPostureMode.QuadrupedCrawl))
            {
                // Once belly-down on hands/knees, steer heading smoothly toward goal without abrupt 180-deg yaw jumps.
                float steeredYaw = Mathf.MoveTowardsAngle(curSpineYaw, yawDeg, 40f);
                desiredRot = DesiredPostureRootRotation(lyingOrProneFloor, steeredYaw, posture, targetRoll);
            }
            else if (!_sleeping && (posture == InfantPostureMode.SideLeft || posture == InfantPostureMode.SideRight))
            {
                desiredRot = DesiredPostureRootRotation(lyingOrProneFloor, curSpineYaw, posture, targetRoll);
            }
            else if (!_sleeping && posture == InfantPostureMode.Supine && _workingHand >= 0)
            {
                desiredRot = DesiredPostureRootRotation(lyingOrProneFloor, _reachLockYawDeg, posture, 0f);
            }
            else
            {
                desiredRot = DesiredPostureRootRotation(lyingOrProneFloor, yawDeg, posture, targetRoll);
            }
            float postureTiltDeg = (posture == InfantPostureMode.QuadrupedCrawl || posture == InfantPostureMode.ProneTummyTime)
                ? Vector3.Angle(_root.transform.forward, Vector3.down)
                : Vector3.Angle(_root.transform.up, desiredRot * Vector3.up);
            CurrentTiltErrorDeg = postureTiltDeg;
            BalancedQuadrupedNow = crawling && !_heldByCaregiver && HasQuadrupedHandKneeContact && postureTiltDeg < 52f;
            _diagDesiredRollDeg = Vector3.Angle(desiredRot * Vector3.forward, Vector3.up);
            _diagLimbContacts = $"Larm={leftArmContact}({leftArmGrf:F1}) Rarm={rightArmContact}({rightArmGrf:F1}) Lleg={leftLegContact}({leftLegGrf:F1}) Rleg={rightLegContact}({rightLegGrf:F1})";

            float leftSideGrf = leftArmGrf + leftLegGrf;
            float rightSideGrf = rightArmGrf + rightLegGrf;
            MeasuredWeightTransferRatio = (leftSideGrf + rightSideGrf > 0.1f)
                ? Mathf.Abs(leftSideGrf - rightSideGrf) / (leftSideGrf + rightSideGrf)
                : 0f;

            float diagAGrf = leftArmGrf + rightLegGrf;
            float diagBGrf = rightArmGrf + leftLegGrf;
            _pairDwellSec += Time.fixedDeltaTime;
            int dominantPair = 0;
            if (BalancedQuadrupedNow)
            {
                bool aCmd = !_hasInfantCmd || (_infantCmd.LeftArmStance && _infantCmd.RightLegStance);
                bool bCmd = !_hasInfantCmd || (_infantCmd.RightArmStance && _infantCmd.LeftLegStance);
                if (diagAGrf > 0.12f && aCmd && (!bCmd || diagAGrf >= diagBGrf)) dominantPair = 1;
                else if (diagBGrf > 0.12f && bCmd) dominantPair = -1;
                if (dominantPair != 0 && dominantPair != _lastCrawlPair && _pairDwellSec >= 0.12f)
                {
                    if (_lastCrawlPair != 0)
                    {
                        AlternatingLimbCycleCount++;
                        _pendingAltCycles++;
                    }
                    _lastCrawlPair = dominantPair;
                    _pairDwellSec = 0f;
                }
                _windowHadBalancedQuad = true;
            }

            // Measure roll angle (0=supine back-down, 90=side, 180=prone belly-down) and chest lift in tummy-time!
            MeasuredRollAngleDeg = Vector3.Angle(_root.transform.forward, Vector3.up);
            if (_bones.Length > 1 && _bones[1].Transform != null)
                MeasuredChestLiftM = Mathf.Max(0f, _bones[1].Transform.position.y - _root.position.y);

            // Measure foot-to-ground distance, stance slip, and unsupported translation honestly.
            float floorY = MentorEmbodiment.SampleGroundY(_root.position.x, _root.position.z);
            LeftFootGroundDistanceM = FootClearance(11, floorY);
            RightFootGroundDistanceM = FootClearance(14, floorY);
            TrackFootContact(11, leftFootContact, ref _prevLeftFootContact, ref _leftFootPlant);
            TrackFootContact(14, rightFootContact, ref _prevRightFootContact, ref _rightFootPlant);

            LastCrawlStepDeltaM = 0f;
            if (_hasPrevRoot)
            {
                Vector3 horizMove = _root.position - _prevRootPos;
                horizMove.y = 0f;
                if (crawling && !_heldByCaregiver && (BalancedQuadrupedNow || HasQuadrupedHandKneeContact) && (MeasuredCrawlTractionN > 0.05f || _prevLimbTractionN > 0.05f))
                {
                    float stepM = horizMove.magnitude;
                    if (stepM >= 0.00015f && stepM < 0.10f)
                    {
                        Vector3 toGoalPrev = _goal - _prevRootPos;
                        toGoalPrev.y = 0f;
                        float goalProj = toGoalPrev.sqrMagnitude > 0.0025f
                            ? Vector3.Dot(horizMove, toGoalPrev.normalized)
                            : 0f;
                        LastCrawlStepDeltaM = stepM;
                        _pendingCrawlDistM += stepM;
                        if (goalProj > 0f)
                        {
                            _pendingGoalProgressM += goalProj;
                            MeasuredForwardGoalProgressM += goalProj;
                        }
                        _pendingCrawlSec += Time.fixedDeltaTime;
                        MeasuredCrawlDistanceM += stepM;
                        float speedMps = stepM / Mathf.Max(0.005f, Time.fixedDeltaTime);
                        if (speedMps > PeakCrawlSpeedMps) PeakCrawlSpeedMps = speedMps;
                    }
                }
                if (!anyContact && !_heldByCaregiver && horizMove.magnitude > 0.001f)
                    UnsupportedTranslationM += horizMove.magnitude;
            }
            _prevLimbTractionN = MeasuredCrawlTractionN;
            MeasuredCrawlTractionN = 0f;
            if (_heldByCaregiver && _root.position.y > MaxHeldHeightM)
                MaxHeldHeightM = _root.position.y;
            _prevRootPos = _root.position;
            _hasPrevRoot = true;

            // 2. Drive internal articulated joints with critically-damped inertia-scaled torques.
            _reachWeight = Mathf.MoveTowards(_reachWeight, _workingHand >= 0 ? 1f : 0f, 12f * Time.fixedDeltaTime);
            TrySolveWorkingArmIK();
            DriveHandReach();

            float jointErrSum = 0f;
            int jointErrCount = 0;
            if (_root.angularVelocity.sqrMagnitude > 20.25f)
                _root.angularVelocity = _root.angularVelocity.normalized * 4.5f;
            float peakAngVel = _root.angularVelocity.magnitude;
            string peakBone = _bones[0].Name;
            float realLimbSpeedSum = 0f;

            for (int i = 1; i < _bones.Length; i++)
            {
                ConfigurableJoint joint = _bones[i].Joint;
                if (joint == null) continue;

                float wantX, wantY, wantZ;
                bool ikControlled = TryGetReachJointTarget(i, out wantX, out wantY, out wantZ);
                if (!ikControlled)
                {
                    TargetAnglesDegrees(i, lyingOrProneFloor, out wantX, out wantY, out wantZ);
                    if (!_sleeping)
                    {
                        if (_stimHandAmp > 0.001f && (i == 4 || i == 7 || i == 5 || i == 8))
                            wantX += Mathf.Sin(DreamMachineApp.HouseholdFixedTime * 11f + i) * _stimHandAmp * 22f;
                        if (_stimTrunkAmp > 0.001f && i == 1)
                            wantZ += Mathf.Sin(DreamMachineApp.HouseholdFixedTime * 3.8f) * _stimTrunkAmp * 12f;
                        if (_stimFootAmp > 0.001f && (i == 11 || i == 14))
                            wantX += Mathf.Sin(DreamMachineApp.HouseholdFixedTime * 8.5f + i) * _stimFootAmp * 16f;
                        if (applyPressureResponse && i < BoneSkinPatch.Length)
                        {
                            int patch = BoneSkinPatch[i];
                            float sensRel = _boundSkin.SensoryReliabilityOf(patch);
                            if (sensRel < 0.99f)
                                wantX += Mathf.Sin(DreamMachineApp.HouseholdFixedTime * 7f + i) * (1f - sensRel) * 12f;
                            if (_repositionTimer > 0f && (_repositionPatch == patch ||
                                (_repositionPatch == (int)BodySegment.LeftFoot && (i == 9 || i == 10)) ||
                                (_repositionPatch == (int)BodySegment.RightFoot && (i == 12 || i == 13)) ||
                                (_repositionPatch == (int)BodySegment.Pelvis && (i == 1 || i == 9 || i == 12))))
                            {
                                wantX += (i == 10 || i == 13) ? 26f : -22f;
                                if (i == 9 || i == 12) wantZ += (i == 9 ? -10f : 10f);
                            }
                        }
                    }
                }
                float boneSmooth = ikControlled ? 0.42f : smooth;
                float prevX = _bones[i].SmoothedX;
                _bones[i].SmoothedX = Mathf.Lerp(_bones[i].SmoothedX, wantX, boneSmooth);
                _bones[i].SmoothedY = Mathf.Lerp(_bones[i].SmoothedY, wantY, boneSmooth);
                _bones[i].SmoothedZ = Mathf.Lerp(_bones[i].SmoothedZ, wantZ, boneSmooth);
                CumulativeJointMotionRad += Mathf.Abs(_bones[i].SmoothedX - prevX) * Mathf.Deg2Rad;

                Quaternion targetLocal = Quaternion.Euler(_bones[i].SmoothedX, _bones[i].SmoothedY, _bones[i].SmoothedZ);
                joint.targetRotation = Quaternion.Inverse(targetLocal);

                Rigidbody body = _bones[i].Body;
                float inertia = body != null ? Mathf.Clamp(body.inertiaTensor.magnitude, 0.002f, 2.0f) : 0.01f;
                JointDrive slerp = joint.slerpDrive;
                bool activeFloor = lyingOrProneFloor || crawling || sitting;
                bool activeRollOrProne = lyingOrProneFloor && posture >= InfantPostureMode.SideLeft;
                float minSpring;
                float minMaxForce;
                if (crawling)
                {
                    if (i == 1) { minSpring = 2.6f; minMaxForce = 7.0f; }
                    else if (i == 3 || i == 6 || i == 9 || i == 12) { minSpring = 3.2f; minMaxForce = 8.5f; }
                    else if (i == 4 || i == 7 || i == 10 || i == 13) { minSpring = 2.0f; minMaxForce = 5.5f; }
                    else { minSpring = 0.45f; minMaxForce = 2.2f; }
                }
                else if (activeRollOrProne)
                {
                    if (i == 1) { minSpring = 1.8f; minMaxForce = 5.0f; }
                    else if (i == 3 || i == 6 || i == 9 || i == 12) { minSpring = 1.1f; minMaxForce = 3.6f; }
                    else if (i == 4 || i == 7 || i == 10 || i == 13) { minSpring = 0.75f; minMaxForce = 2.4f; }
                    else { minSpring = 0.25f; minMaxForce = 0.80f; }
                }
                else if (uprightStage)
                {
                    float massFactor = Mathf.Max(1f, _totalMass);
                    if (i == 1) { minSpring = 3.2f * massFactor; minMaxForce = 7.0f * massFactor; }
                    else if (i == 9 || i == 12) { minSpring = 4.5f * massFactor; minMaxForce = 9.0f * massFactor; }
                    else if (i == 10 || i == 13) { minSpring = 4.0f * massFactor; minMaxForce = 8.0f * massFactor; }
                    else if (i == 11 || i == 14) { minSpring = 2.0f * massFactor; minMaxForce = 4.5f * massFactor; }
                    else if (i == 3 || i == 6) { minSpring = (assistedUpright ? 2.5f : 0.8f) * massFactor; minMaxForce = (assistedUpright ? 6.0f : 2.5f) * massFactor; }
                    else if (assistedUpright && (i == 4 || i == 7)) { minSpring = 2.0f * massFactor; minMaxForce = 5.0f * massFactor; }
                    else { minSpring = 0.55f * massFactor; minMaxForce = 1.8f * massFactor; }
                }
                else
                {
                    minSpring = activeFloor ? ((i == 3 || i == 6 || i == 9 || i == 12) ? 0.36f : 0.22f) : 0.14f;
                    minMaxForce = 0.60f;
                    if (i == 1 && lyingOrProneFloor && _workingHand >= 0)
                    {
                        minSpring = 2.4f;
                        minMaxForce = 6.0f;
                    }
                }
                float spring = Mathf.Max(inertia * omega * omega, minSpring);
                float maxJointForce = Mathf.Max(spring * (crawling ? 6.5f : 4.8f), minMaxForce);
                if (applyPressureResponse && i < BoneSkinPatch.Length)
                {
                    float motRel = _boundSkin.MotorReliabilityOf(BoneSkinPatch[i]);
                    spring *= motRel;
                    maxJointForce *= motRel;
                }
                slerp.positionSpring = spring;
                slerp.positionDamper = 2.15f * Mathf.Sqrt(spring * inertia);
                slerp.maximumForce = maxJointForce;
                if (DrivesReachArm(i))
                {
                    if (_hasReachIK)
                    {
                        float armScale = Mathf.Clamp(_totalMass / 12f + .7f, 1f, 2.3f);
                        float reachSpring = i == _workingHand - 2 ? 3.2f * armScale : i == _workingHand - 1 ? 2.2f * armScale : 0.9f * armScale;
                        float reachMax = i == _workingHand - 2 ? 12f * armScale : i == _workingHand - 1 ? 8.5f * armScale : 3.5f * armScale;
                        slerp.positionSpring = Mathf.Max(spring, reachSpring);
                        slerp.positionDamper = 2.15f * Mathf.Sqrt(slerp.positionSpring * inertia);
                        slerp.maximumForce = Mathf.Max(slerp.maximumForce, reachMax);
                    }
                    else
                    {
                        slerp.positionSpring *= .16f;
                        slerp.positionDamper *= .55f;
                    }
                }
                joint.slerpDrive = slerp;

                if (body != null)
                {
                    if (body.angularVelocity.sqrMagnitude > 30.25f)
                        body.angularVelocity = body.angularVelocity.normalized * 5.5f;
                    float w = body.angularVelocity.magnitude;
                    if (w > peakAngVel)
                    {
                        peakAngVel = w;
                        peakBone = _bones[i].Name;
                    }
                    Quaternion rel = RelativeToParent(i);
                    float realDeltaRad = Quaternion.Angle(_bones[i].PrevRelRotation, rel) * Mathf.Deg2Rad;
                    _bones[i].PrevRelRotation = rel;
                    if (float.IsFinite(realDeltaRad))
                    {
                        ActualLimbMotionRad += realDeltaRad;
                        if (IsHeldByCaregiver) HeldActiveJointMotionRad += realDeltaRad;
                    }
                    if (i == 3 || i == 6 || i == 9 || i == 12) realLimbSpeedSum += w;

                    float errRad = Quaternion.Angle(rel, targetLocal) * Mathf.Deg2Rad;
                    jointErrSum += errRad;
                    jointErrCount++;

                    if (i == 3 || i == 6 || i == 9 || i == 12)
                    {
                        float excDeg = Quaternion.Angle(Quaternion.identity, rel);
                        if (excDeg > PeakLimbExcursionDeg) PeakLimbExcursionDeg = excDeg;
                    }
                    if (i == 5 || i == 8)
                    {
                        float lift = _bones[i].Transform.position.y - _root.position.y;
                        if (lift > PeakHandLiftAbovePelvisM) PeakHandLiftAbovePelvisM = lift;
                    }
                    if (i == 2)
                    {
                        float headYaw = rel.eulerAngles.y;
                        if (headYaw > 180f) headYaw -= 360f;
                        if (_hasPrevHeadYaw)
                            MeasuredHeadMotionDeg += Mathf.Abs(Mathf.DeltaAngle(_prevHeadYawDeg, headYaw));
                        _prevHeadYawDeg = headYaw;
                        _hasPrevHeadYaw = true;
                    }
                }
            }

            if (IsHeldByCaregiver && _bones.Length > 2 && _bones[1].Transform != null && _bones[2].Transform != null)
            {
                // Measure unsupported spinal & neck sagittal/lateral bend while excluding intentional social head yaw turning.
                float spineBend = Quaternion.Angle(_root.transform.rotation, _bones[1].Transform.rotation);
                Quaternion neckRel = RelativeToParent(2);
                Vector3 neckEuler = neckRel.eulerAngles;
                float neckPitch = Mathf.Abs(Mathf.DeltaAngle(0f, neckEuler.x));
                float neckRoll = Mathf.Abs(Mathf.DeltaAngle(0f, neckEuler.z));
                float bend = Mathf.Max(spineBend, Mathf.Max(neckPitch, neckRoll));
                if (bend > MaxHeldSpinalBendDeg) MaxHeldSpinalBendDeg = bend;
            }

            // Honest awake inactivity monitor based strictly on ACTUAL PhysX limb/head angular velocity!
            if (!_sleeping && !_paused)
            {
                bool activeNow = realLimbSpeedSum > 0.25f || peakAngVel > 0.16f || LastCrawlStepDeltaM > 0.002f;
                if (activeNow)
                    ContinuousAwakeInactivitySeconds = 0f;
                else
                {
                    ContinuousAwakeInactivitySeconds += Time.fixedDeltaTime;
                    if (ContinuousAwakeInactivitySeconds > MaxAwakeInactivitySeconds)
                        MaxAwakeInactivitySeconds = ContinuousAwakeInactivitySeconds;
                }
            }

            CurrentMeanJointErrorRad = jointErrCount > 0 ? jointErrSum / jointErrCount : 0f;
            CurrentPeakAngularSpeed = peakAngVel;
            PeakAngularBone = peakBone;

            // 3. Strictly contact-gated posture, 3-point caregiver physical support, rolling, or limb-driven crawling.

            if (_heldByCaregiver && _careSupportWeight > 0.01f)
            {
                float sw = _careSupportWeight;
                // Authentic continuous 3-point physical support scaled smoothly by supportWeight (progressive release!).
                for (int i = 0; i < _bones.Length; i++)
                {
                    if (_bones[i].Body == null) continue;
                    Vector3 compensation = -Physics.gravity * (_bones[i].Body.mass * sw);
                    _bones[i].Body.AddForce(compensation, ForceMode.Force);
                    CaregiverVerticalForceN += compensation.y;
                }

                // Point 1: Pelvis & lower body support.
                Vector3 pelvisErr = _cradleWorldPos - _root.position;
                Vector3 pelvisForce = (pelvisErr * (260f * _totalMass) - _root.linearVelocity * (32f * _totalMass)) * sw;
                pelvisForce = Vector3.ClampMagnitude(pelvisForce, 420f * _totalMass);
                _root.AddForce(pelvisForce, ForceMode.Force);
                CaregiverVerticalForceN += pelvisForce.y;

                // Point 2: Mid-chest & upper back support.
                if (_bones[1].Body != null)
                {
                    Vector3 chestErr = _chestSupportWorldPos - _bones[1].Body.position;
                    float chestMass = _totalMass * 0.38f;
                    Vector3 chestForce = (chestErr * (210f * chestMass) - _bones[1].Body.linearVelocity * (26f * chestMass)) * sw;
                    chestForce = Vector3.ClampMagnitude(chestForce, 280f * chestMass);
                    _bones[1].Body.AddForce(chestForce, ForceMode.Force);
                    CaregiverVerticalForceN += chestForce.y;
                }

                // Point 3: Continuous head & neck support (damps hazardous whip while STILL letting head look & turn!).
                if (_headSupported && _bones[2].Body != null)
                {
                    Vector3 headErr = _headSupportWorldPos - _bones[2].Body.position;
                    float headSupportMass = _totalMass * 0.45f;
                    Vector3 headForce = (headErr * (250f * headSupportMass) - _bones[2].Body.linearVelocity * (28f * headSupportMass)) * sw;
                    headForce = Vector3.ClampMagnitude(headForce, 340f * headSupportMass);
                    _bones[2].Body.AddForce(headForce, ForceMode.Force);
                    CaregiverVerticalForceN += headForce.y;
                }

                Quaternion rotDelta = _cradleWorldRot * Quaternion.Inverse(_root.rotation);
                if (rotDelta.w < 0f) rotDelta = new Quaternion(-rotDelta.x, -rotDelta.y, -rotDelta.z, -rotDelta.w);
                rotDelta.ToAngleAxis(out float angleDeg, out Vector3 axis);
                float bodyI = Mathf.Max(0.06f, _totalMass * 0.08f * _scale * _scale);
                if (axis.sqrMagnitude > 0.0001f && float.IsFinite(angleDeg))
                {
                    Vector3 cradleTorque = (axis.normalized * (angleDeg * Mathf.Deg2Rad * 34f * bodyI)
                        - _root.angularVelocity * (10f * bodyI)) * sw;
                    _root.AddTorque(Vector3.ClampMagnitude(cradleTorque, 52f * bodyI), ForceMode.Force);
                }
            }
            else if (lyingOrProneFloor)
            {
                // Resting/rolling/tummy-time under 100% real PhysX gravity (NO anti-gravity suspension, NO ±26° roll clamp!).
                if (anyContact)
                {
                    Vector3 curVel = new Vector3(_root.linearVelocity.x, 0f, _root.linearVelocity.z);
                    _root.AddForce(-curVel * (4.0f * _root.mass), ForceMode.Force);

                    if (posture == InfantPostureMode.Supine)
                    {
                        if (_workingHand >= 0)
                        {
                            ApplyCoreAlignmentTorque(_root, desiredRot, 72f, 12f, 110f, 0.22f);
                            if (_bones.Length > 1 && _bones[1].Body != null)
                            {
                                ApplyCoreAlignmentTorque(_bones[1].Body, desiredRot, 72f, 12f, 110f, 0.22f);
                                Vector3 chestVel = new Vector3(_bones[1].Body.linearVelocity.x, 0f, _bones[1].Body.linearVelocity.z);
                                _bones[1].Body.AddForce(-chestVel * (6.0f * _bones[1].Body.mass), ForceMode.Force);
                            }
                        }
                        else
                        {
                            ApplyCoreAlignmentTorque(_root, desiredRot, 18f, 7.5f, 44f, 0.08f);
                        }
                    }
                    else
                    {
                        ApplyCoreAlignmentTorque(_root, desiredRot, 42f, 9.5f, 72f, 0.14f);
                        if (_bones.Length > 1)
                            ApplyCoreAlignmentTorque(_bones[1].Body, desiredRot, 36f, 8.5f, 62f, 0.12f);
                    }
                }
            }
            else if (crawling && anyContact && grfSum > 0.1f)
            {
                // Quadruped orientation stabilization only (zero direct horizontal pelvis propulsion).
                ApplyCoreAlignmentTorque(_root, desiredRot, 46f, 10f, 78f, 0.14f);
                if (_bones.Length > 1)
                    ApplyCoreAlignmentTorque(_bones[1].Body, desiredRot, 38f, 9f, 65f, 0.12f);

                // Strictly limb-contact-gated stance traction applied ONLY at contacting hands & knees!
                Vector3 delta = _goal - _root.position;
                delta.y = 0f;
                Vector3 curVel = new Vector3(_root.linearVelocity.x, 0f, _root.linearVelocity.z);
                float drive = _hasInfantCmd ? Mathf.Max(0.35f, _infantCmd.CrawlDrive) : 0.6f;
                if (BalancedQuadrupedNow && delta.sqrMagnitude > 0.04f)
                {
                    Vector3 toGoalDir = delta.normalized;
                    Vector3 spineFwd = new Vector3(_root.transform.up.x, 0f, _root.transform.up.z);
                    spineFwd = spineFwd.sqrMagnitude > 0.01f ? spineFwd.normalized : toGoalDir;
                    Vector3 crawlDir = Vector3.Dot(spineFwd, toGoalDir) > 0.25f
                        ? toGoalDir
                        : Vector3.Slerp(spineFwd, toGoalDir, 0.55f).normalized;
                    float forwardSpeed = Vector3.Dot(curVel, crawlDir);
                    float speedScale = Mathf.Clamp01((0.30f - forwardSpeed) / 0.18f);
                    float tractionTotal = 0f;

                    void ApplyLimbStancePush(bool contact, float grf, bool inStance, Rigidbody body, Vector3 pt)
                    {
                        if (!contact || !inStance || grf <= 0.12f || body == null || speedScale <= 0.02f) return;
                        float pushN = Mathf.Min(1.35f * grf, _totalMass * 4.0f * drive) * speedScale;
                        body.AddForceAtPosition(crawlDir * pushN, pt, ForceMode.Force);
                        tractionTotal += pushN;
                    }

                    bool lArmS = !_hasInfantCmd || _infantCmd.LeftArmStance;
                    bool rArmS = !_hasInfantCmd || _infantCmd.RightArmStance;
                    bool lLegS = !_hasInfantCmd || _infantCmd.LeftLegStance;
                    bool rLegS = !_hasInfantCmd || _infantCmd.RightLegStance;
                    ApplyLimbStancePush(leftArmContact, leftArmGrf, lArmS, leftArmBody, leftArmContactPt);
                    ApplyLimbStancePush(rightArmContact, rightArmGrf, rArmS, rightArmBody, rightArmContactPt);
                    ApplyLimbStancePush(leftLegContact, leftLegGrf, lLegS, leftLegBody, leftLegContactPt);
                    ApplyLimbStancePush(rightLegContact, rightLegGrf, rLegS, rightLegBody, rightLegContactPt);

                    MeasuredCrawlTractionN = tractionTotal;
                    if (tractionTotal > 0.05f) _windowHadTraction = true;
                }
            }
            else if (sitting && anyContact && grfSum > 0.1f)
            {
                Quaternion rDelta = desiredRot * Quaternion.Inverse(_root.rotation);
                if (rDelta.w < 0f) rDelta = new Quaternion(-rDelta.x, -rDelta.y, -rDelta.z, -rDelta.w);
                rDelta.ToAngleAxis(out float rDeg, out Vector3 rAxis);
                float bodyI = Mathf.Max(0.04f, _totalMass * 0.08f * _scale * _scale);
                if (rAxis.sqrMagnitude > 0.0001f && float.IsFinite(rDeg))
                {
                    Vector3 sitBal = rAxis.normalized * (rDeg * Mathf.Deg2Rad * 30f * bodyI)
                        - _root.angularVelocity * (9f * bodyI);
                    _root.AddTorque(Vector3.ClampMagnitude(sitBal, 38f * bodyI), ForceMode.Force);
                }
                Vector3 curVel = new Vector3(_root.linearVelocity.x, 0f, _root.linearVelocity.z);
                _root.AddForce(-curVel * (5.0f * _root.mass), ForceMode.Force);
            }
            else if (uprightStage)
            {
                bool anyFootContact = leftFootContact || rightFootContact;
                // Detect real falls when standing/walking.
                float standPelvisY = _segmented != null ? _segmented.Dimensions.PelvisHeight : 0.7f * _scale;
                if (!_inFall && (CurrentTiltErrorDeg > 65f || _root.position.y < floorY + standPelvisY * 0.45f))
                {
                    _inFall = true;
                    FallCount++;
                }
                else if (_inFall && anyFootContact && CurrentTiltErrorDeg < 35f && _root.position.y >= floorY + standPelvisY * 0.65f)
                {
                    _inFall = false;
                    RecoveryCount++;
                }

                // Standing/walking balance & traction ONLY when at least one foot has real PhysX floor contact.
                if (anyFootContact && grfSum > 0.1f)
                {
                    AppliedUprightControllerForces = true;
                    float maxTraction = 0.35f * grfSum;
                    Vector3 targetUprightGoal = _independentUprightAttempt ? _independentUprightGoal : _goal;
                    Vector3 delta = targetUprightGoal - _root.position;
                    delta.y = 0f;
                    Vector3 wishVel = delta.sqrMagnitude > 0.02f
                        ? Vector3.ClampMagnitude(delta.normalized * (0.34f * strength * _locoPushScale), 0.45f)
                        : Vector3.zero;
                    Vector3 curVel = new Vector3(_root.linearVelocity.x, 0f, _root.linearVelocity.z);
                    Vector3 horizForce = Vector3.ClampMagnitude((wishVel - curVel) * (6f * _totalMass), maxTraction);
                    _root.AddForce(horizForce, ForceMode.Force);

                    // Contact-gated ankle/hip balance restoring torque around the stance support base.
                    Quaternion rotDelta = desiredRot * Quaternion.Inverse(_root.rotation);
                    if (rotDelta.w < 0f) rotDelta = new Quaternion(-rotDelta.x, -rotDelta.y, -rotDelta.z, -rotDelta.w);
                    rotDelta.ToAngleAxis(out float angleDeg, out Vector3 axis);
                    float pendStiff = Mathf.Max(1.5f, _totalMass * 9.81f * Mathf.Max(0.25f, standPelvisY));
                    if (axis.sqrMagnitude > 0.0001f && float.IsFinite(angleDeg))
                    {
                        Vector3 torque = axis.normalized * (angleDeg * Mathf.Deg2Rad * pendStiff * 2.2f * strength)
                            - _root.angularVelocity * (pendStiff * 0.35f);
                        _root.AddTorque(Vector3.ClampMagnitude(torque, pendStiff * 2.8f), ForceMode.Force);
                    }
                    if (_bones.Length > 1 && _bones[1].Body != null)
                    {
                        Quaternion chestDelta = desiredRot * Quaternion.Inverse(_bones[1].Body.rotation);
                        if (chestDelta.w < 0f) chestDelta = new Quaternion(-chestDelta.x, -chestDelta.y, -chestDelta.z, -chestDelta.w);
                        chestDelta.ToAngleAxis(out float chestDeg, out Vector3 chestAxis);
                        if (chestAxis.sqrMagnitude > 0.0001f && float.IsFinite(chestDeg))
                        {
                            Vector3 chestTorque = chestAxis.normalized * (chestDeg * Mathf.Deg2Rad * pendStiff * 0.95f * strength)
                                - _bones[1].Body.angularVelocity * (pendStiff * 0.16f);
                            _bones[1].Body.AddTorque(Vector3.ClampMagnitude(chestTorque, pendStiff * 1.25f), ForceMode.Force);
                        }
                    }

                    if (!_sleeping && _assistedSupportFraction > 0.001f && _assistedModality != SupportModality.None)
                    {
                        float sup = _assistedSupportFraction;
                        if (_useRootLiftAbstraction)
                        {
                            float upCap = _totalMass * 5.2f * sup;
                            float liftForce = Mathf.Clamp(-_root.linearVelocity.y * (_totalMass * 6f) + _totalMass * 3.8f * sup, 0f, upCap);
                            _root.AddForce(Vector3.up * liftForce, ForceMode.Force);
                            MeasuredRootLiftAbstractionN = liftForce;
                        }

                        float ApplyHandAnchor(int handIndex, Vector3 anchor)
                        {
                            if (_bones == null || handIndex >= _bones.Length || _bones[handIndex].Body == null) return 0f;
                            Rigidbody hb = _bones[handIndex].Body;
                            Vector3 err = anchor - hb.position;
                            Vector3 f = (err * (34f * _totalMass) - hb.linearVelocity * (5.0f * _totalMass)) * sup;
                            Vector3 clamped = Vector3.ClampMagnitude(f, _totalMass * 6.8f * sup);
                            hb.AddForce(clamped, ForceMode.Force);
                            return clamped.magnitude;
                        }

                        if (_assistedModality == SupportModality.OneHandCaregiver)
                        {
                            MeasuredRightHandSupportN = ApplyHandAnchor(8, _assistedRightHandAnchor);
                        }
                        else if (_assistedModality == SupportModality.TwoHandCaregiver ||
                                 _assistedModality == SupportModality.FurnitureCruising ||
                                 _assistedModality == SupportModality.RingTrainer ||
                                 _assistedModality == SupportModality.StationaryActivityCenter)
                        {
                            MeasuredLeftHandSupportN = ApplyHandAnchor(5, _assistedLeftHandAnchor);
                            MeasuredRightHandSupportN = ApplyHandAnchor(8, _assistedRightHandAnchor);
                        }
                    }
                }
            }

            // Keep actor label aligned above physical body without fighting Rigidbodies.
            Transform label = transform.Find("Label");
            if (label != null && _segmented != null)
                label.position = _root.position + Vector3.up * (_segmented.Dimensions.Height * 0.65f + 0.32f);

            LastOverlaps = CountOverlaps();
            if (LastOverlaps > 0 && Time.unscaledTime >= _nextReport)
            {
                _nextReport = Time.unscaledTime + 2f;
                Debug.LogWarning(name + " embodiment overlaps " + LastOverlaps, this);
            }
        }

        float FootClearance(int footBoneIndex, float floorY)
        {
            if (_bones == null || footBoneIndex >= _bones.Length || _bones[footBoneIndex].Transform == null) return 0f;
            float radius = _bones[footBoneIndex].Capsule != null
                ? _bones[footBoneIndex].Capsule.radius * _bones[footBoneIndex].Transform.lossyScale.y
                : 0.015f;
            float bottomY = _bones[footBoneIndex].Transform.position.y - radius;
            return Mathf.Max(0f, bottomY - floorY);
        }

        void TrackFootContact(int footBoneIndex, bool inContact, ref bool prevContact, ref Vector3 plantPos)
        {
            if (_bones == null || footBoneIndex >= _bones.Length || _bones[footBoneIndex].Transform == null) return;
            Vector3 pos = _bones[footBoneIndex].Transform.position;
            if (inContact && !prevContact)
            {
                if (plantPos.sqrMagnitude > 0.0001f)
                {
                    float stride = Vector3.Distance(new Vector3(plantPos.x, 0f, plantPos.z), new Vector3(pos.x, 0f, pos.z));
                    if (stride > 0.03f && stride < 1.0f)
                    {
                        StepCount++;
                        TotalStrideDistanceM += stride;
                    }
                }
                plantPos = pos;
            }
            else if (inContact)
            {
                float slip = Vector3.Distance(new Vector3(plantPos.x, 0f, plantPos.z), new Vector3(pos.x, 0f, pos.z));
                if (slip > MaxStanceFootSlipM) MaxStanceFootSlipM = slip;
            }
            prevContact = inContact;
        }

        Quaternion RelativeToParent(int index)
        {
            int p = _bones[index].ParentId;
            if (p < 0 || _bones[p].Transform == null || _bones[index].Transform == null)
                return Quaternion.identity;
            Quaternion curRel = Quaternion.Inverse(_bones[p].Transform.rotation) * _bones[index].Transform.rotation;
            return Quaternion.Inverse(_bones[index].BindRelRotation) * curRel;
        }

        public float[] MeasureExternalJointAngles()
        {
            var angles = new float[JointNames.Count];
            if (_bones == null) return angles;
            angles[JointNames.LeftHip] = ReadPitchRad("leftHip");
            angles[JointNames.LeftKnee] = ReadPitchRad("leftKnee");
            angles[JointNames.RightHip] = ReadPitchRad("rightHip");
            angles[JointNames.RightKnee] = ReadPitchRad("rightKnee");
            angles[JointNames.LeftShoulder] = ReadPitchRad("leftShoulder");
            angles[JointNames.LeftElbow] = ReadPitchRad("leftElbow");
            angles[JointNames.RightShoulder] = ReadPitchRad("rightShoulder");
            angles[JointNames.RightElbow] = ReadPitchRad("rightElbow");
            angles[JointNames.Head] = ReadYawRad("head");
            angles[JointNames.Torso] = ReadPitchRad("chest");
            return angles;
        }

        float ReadPitchRad(string boneName)
        {
            for (int i = 1; i < _bones.Length; i++)
            {
                if (_bones[i].Name != boneName || _bones[i].Transform == null) continue;
                float deg = RelativeToParent(i).eulerAngles.x;
                if (deg > 180f) deg -= 360f;
                return deg * Mathf.Deg2Rad;
            }
            return 0f;
        }

        float ReadYawRad(string boneName)
        {
            for (int i = 1; i < _bones.Length; i++)
            {
                if (_bones[i].Name != boneName || _bones[i].Transform == null) continue;
                float deg = RelativeToParent(i).eulerAngles.y;
                if (deg > 180f) deg -= 360f;
                return deg * Mathf.Deg2Rad;
            }
            return 0f;
        }

        public int CountOverlaps()
        {
            if (_bones == null) return 0;
            int count = 0;
            for (int i = 0; i < _bones.Length; i++)
            {
                for (int j = i + 1; j < _bones.Length; j++)
                {
                    if (_bones[i].Capsule == null || _bones[j].Capsule == null) continue;
                    if (AnatomicallyAdjacent(i, j)) continue;
                    if (Physics.ComputePenetration(
                        _bones[i].Capsule, _bones[i].Transform.position, _bones[i].Transform.rotation,
                        _bones[j].Capsule, _bones[j].Transform.position, _bones[j].Transform.rotation,
                        out _, out float depth) && depth > 0.004f)
                        count++;
                }
            }
            return count;
        }

        void EnsureBodies()
        {
            if (_bones != null) return;
            var drivers = GetComponents<EmbodimentDriver>();
            if (drivers.Length > 1)
            {
                for (int d = 0; d < drivers.Length; d++)
                {
                    if (drivers[d] != this)
                    {
                        Debug.LogWarning($"Removing duplicate EmbodimentDriver on {name}", this);
                        Destroy(drivers[d]);
                    }
                }
            }
            _segmented = GetComponent<SegmentedBody>();
            _bones = new Bone[BoneNames.Length];
            _rollSideSign = (name != null && name.IndexOf("Alice", System.StringComparison.OrdinalIgnoreCase) >= 0) ? -1f : 1f;

            for (int i = 0; i < BoneNames.Length; i++)
            {
                _bones[i].Name = BoneNames[i];
                _bones[i].Transform = FindBone(BoneNames[i]);
                _bones[i].Id = i;
                _bones[i].ParentId = ParentIds[i];
                _bones[i].MassWeight = MassWeights[i];
            }

            for (int i = 0; i < _bones.Length; i++)
            {
                int p = _bones[i].ParentId;
                if (_bones[i].Transform != null && p >= 0 && _bones[p].Transform != null)
                    _bones[i].BindRelRotation = Quaternion.Inverse(_bones[p].Transform.rotation) * _bones[i].Transform.rotation;
                else
                    _bones[i].BindRelRotation = Quaternion.identity;
            }

            // Flatten dynamic bones into sibling Rigidbodies under the actor root so PhysX never double-transforms them.
            for (int i = _bones.Length - 1; i >= 0; i--)
            {
                if (_bones[i].Transform != null)
                    _bones[i].Transform.SetParent(transform, worldPositionStays: true);
            }

            var limbGripMat = new PhysicsMaterial("LearnerLimbGrip")
            {
                dynamicFriction = 0.32f,
                staticFriction = 0.36f,
                bounciness = 0.0f,
                frictionCombine = PhysicsMaterialCombine.Average,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            var trunkClothMat = new PhysicsMaterial("LearnerTrunkCloth")
            {
                dynamicFriction = 0.08f,
                staticFriction = 0.10f,
                bounciness = 0.0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };

            for (int i = 0; i < _bones.Length; i++)
            {
                Transform bone = _bones[i].Transform;
                if (bone == null) continue;

                var body = bone.GetComponent<Rigidbody>();
                if (body == null) body = bone.gameObject.AddComponent<Rigidbody>();
                ConfigureBody(body, MassWeights[i]);
                if (_paused) body.isKinematic = true;

                var capsule = bone.GetComponent<CapsuleCollider>();
                if (capsule == null) capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                ComputeBaseCapsule(i, out float radius, out float height, out Vector3 center);
                capsule.radius = radius;
                capsule.height = height;
                capsule.center = center;
                capsule.direction = 1;
                capsule.sharedMaterial = (i <= 2) ? trunkClothMat : limbGripMat;

                var sensor = bone.GetComponent<GroundContactSensor>();
                if (sensor == null) sensor = bone.gameObject.AddComponent<GroundContactSensor>();

                _bones[i].Body = body;
                _bones[i].Capsule = capsule;
                _bones[i].Sensor = sensor;
                _bones[i].BaseRadius = radius;
                _bones[i].BaseHeight = height;
                _bones[i].BaseCenter = center;

                if (i == 5 || i == 8)
                {
                    var palm = bone.GetComponent<GraspPoint>();
                    if (palm == null) palm = bone.gameObject.AddComponent<GraspPoint>();
                    if (i == 5) _leftPalm = palm;
                    else _rightPalm = palm;
                }
            }
            _root = _bones[0].Body;

            for (int i = 1; i < _bones.Length; i++)
            {
                if (_bones[i].Transform == null) continue;
                int parentIdx = _bones[i].ParentId;
                Rigidbody parentBody = parentIdx >= 0 && _bones[parentIdx].Body != null ? _bones[parentIdx].Body : _root;
                var joint = _bones[i].Transform.GetComponent<ConfigurableJoint>();
                if (joint == null) joint = _bones[i].Transform.gameObject.AddComponent<ConfigurableJoint>();
                joint.connectedBody = parentBody;
                joint.autoConfigureConnectedAnchor = true;
                joint.enableCollision = false;
                joint.enablePreprocessing = false;
                joint.xMotion = ConfigurableJointMotion.Locked;
                joint.yMotion = ConfigurableJointMotion.Locked;
                joint.zMotion = ConfigurableJointMotion.Locked;
                joint.angularXMotion = ConfigurableJointMotion.Limited;
                joint.angularYMotion = ConfigurableJointMotion.Limited;
                joint.angularZMotion = ConfigurableJointMotion.Limited;
                joint.rotationDriveMode = RotationDriveMode.Slerp;
                joint.projectionMode = JointProjectionMode.PositionAndRotation;
                joint.projectionDistance = 0.015f;
                joint.projectionAngle = 8f;

                // Anatomical joint range-of-motion limits (prevents hyperextension & backwards knee/elbow bending).
                GetAnatomicalLimits(i, out float lowX, out float highX, out float limY, out float limZ);
                joint.lowAngularXLimit = new SoftJointLimit { limit = lowX };
                joint.highAngularXLimit = new SoftJointLimit { limit = highX };
                joint.angularYLimit = new SoftJointLimit { limit = limY };
                joint.angularZLimit = new SoftJointLimit { limit = limZ };
                _bones[i].Joint = joint;
                // Record exact local connectedAnchor so multi-day growth scales joint spans without pinching or binding.
                _bones[i].BaseConnectedAnchor = joint.connectedAnchor;
                joint.autoConfigureConnectedAnchor = false;
            }


            // Selective self-collision filtering: ignore ONLY anatomically adjacent / same-parent joint pairs
            // while keeping real PhysX collision active between non-adjacent limbs and torso/other limbs!
            SelectiveCollisionIgnoredPairs = 0;
            SelectiveCollisionActivePairs = 0;
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Capsule == null) continue;
                for (int j = i + 1; j < _bones.Length; j++)
                {
                    if (_bones[j].Capsule == null) continue;
                    bool ignore = AnatomicallyAdjacent(i, j);
                    Physics.IgnoreCollision(_bones[i].Capsule, _bones[j].Capsule, ignore);
                    if (ignore) SelectiveCollisionIgnoredPairs++;
                    else SelectiveCollisionActivePairs++;
                }
            }
        }

        static void GetAnatomicalLimits(int boneIndex, out float lowX, out float highX, out float limY, out float limZ)
        {
            // Note: Unity PhysX ConfigurableJoint X-limit sign is inverted relative to Transform.localEulerAngles.x
            // (e.g. local flexion -90 deg around X corresponds to joint angle +90 deg).
            switch (boneIndex)
            {
                case 1: // chest
                    lowX = -18f; highX = 18f; limY = 20f; limZ = 22f; break;
                case 2: // head
                    lowX = -28f; highX = 28f; limY = 48f; limZ = 22f; break;
                case 3:
                case 6: // shoulders: local X in [-98, +35] -> joint X in [-35, +98]
                    lowX = -35f; highX = 98f; limY = 28f; limZ = 68f; break;
                case 4:
                case 7: // elbows: local X in [-92, +6] -> joint X in [-6, +92]
                    lowX = -6f; highX = 92f; limY = 12f; limZ = 12f; break;
                case 9:
                case 12: // hips: local X in [-92, +22] -> joint X in [-22, +92]
                    lowX = -22f; highX = 92f; limY = 22f; limZ = 42f; break;
                case 10:
                case 13: // knees: local X in [-6, +96] -> joint X in [-96, +6]
                    lowX = -96f; highX = 6f; limY = 10f; limZ = 10f; break;
                default: // hands & feet
                    lowX = -32f; highX = 32f; limY = 16f; limZ = 16f; break;
            }
        }

        static void ConfigureBody(Rigidbody body, float massWeight)
        {
            body.mass = massWeight;
            body.useGravity = true;
            body.linearDamping = 1.0f;
            body.angularDamping = 1.4f;
            body.maxAngularVelocity = 5.5f;
            body.maxDepenetrationVelocity = 1.2f;
            body.sleepThreshold = 0.0005f;
            body.solverIterations = 12;
            body.solverVelocityIterations = 4;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        static void ComputeBaseCapsule(int index, out float radius, out float height, out Vector3 center)
        {
            if (index == 0) { radius = 0.045f; height = 0.095f; center = new Vector3(0f, 0.05f, 0f); }
            else if (index == 1) { radius = 0.055f; height = 0.12f; center = new Vector3(0f, 0.02f, 0f); }
            else if (index == 2) { radius = 0.06f; height = 0.125f; center = Vector3.zero; }
            else if (index == 5 || index == 8 || index == 11 || index == 14) { radius = 0.02f; height = 0.045f; center = new Vector3(0f, -0.022f, 0f); }
            else { radius = 0.026f; height = 0.11f; center = new Vector3(0f, -0.065f, 0f); }
        }

        void Resize(float scale, bool force)
        {
            float s = Mathf.Clamp(scale, 0.25f, 1.2f);
            float anatomyAge = _segmented != null ? _segmented.SampledDevelopmentDays : -1f;
            if (!force && Mathf.Abs(s - _appliedScale) <= 0.015f && anatomyAge == _appliedAnatomyAge) return;
            _appliedScale = s;
            _appliedAnatomyAge = anatomyAge;
            float massScale = Mathf.Max(0.15f, BodyGrowth.MassScale(s));
            HumanoidDimensions d = _segmented != null ? _segmented.Dimensions : default;
            bool hasDims = d.Height > 0.2f;
            float totalMass = 0f;
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Body != null)
                {
                    float m = _bones[i].MassWeight * massScale;
                    _bones[i].Body.mass = m;
                    totalMass += m;
                }
                if (_bones[i].Capsule == null || _bones[i].Transform == null) continue;
                float ls = Mathf.Max(0.2f, _bones[i].Transform.lossyScale.y);
                float worldR, worldH;
                Vector3 worldCenter;
                if (hasDims)
                {
                    DimensionCapsule(i, d, out worldR, out worldH, out worldCenter);
                }
                else
                {
                    worldR = Mathf.Max(0.010f, _bones[i].BaseRadius * s);
                    worldH = Mathf.Max(worldR * 2.02f, _bones[i].BaseHeight * s);
                    worldCenter = _bones[i].BaseCenter * s;
                }
                _bones[i].Capsule.radius = Mathf.Max(0.008f, worldR / ls);
                _bones[i].Capsule.height = Mathf.Max(_bones[i].Capsule.radius * 2.02f, worldH / ls);
                _bones[i].Capsule.center = worldCenter / ls;
                if (_bones[i].Joint != null && _bones[i].Joint.connectedBody != null)
                {
                    Vector3 offset = hasDims ? _segmented.AnatomicalJointOffset(_bones[i].Name) : Vector3.zero;
                    Transform parent = _bones[_bones[i].ParentId].Transform;
                    Vector3 parentScale = parent != null ? parent.lossyScale : Vector3.one;
                    _bones[i].Joint.anchor = Vector3.zero;
                    _bones[i].Joint.connectedAnchor = offset == Vector3.zero
                        ? _bones[i].BaseConnectedAnchor * (s / .30f)
                        : new Vector3(offset.x / parentScale.x, offset.y / parentScale.y, offset.z / parentScale.z);
                }
                if (_bones[i].Body != null)
                {
                    _bones[i].Body.ResetInertiaTensor();
                    // Trunk (pelvis/chest) requires realistic multi-segment inertia so PhysX's pre-solver maxAngularVelocity clamp
                    // never silently starves core roll/posture torque below gravity resistance (~2 N*m).
                    float minInertiaVal = (i == 0 || i == 1)
                        ? Mathf.Max(0.016f, 0.032f * massScale)
                        : Mathf.Max(0.002f, 0.005f * massScale);
                    _bones[i].Body.inertiaTensor = Vector3.Max(_bones[i].Body.inertiaTensor, Vector3.one * minInertiaVal);
                    _bones[i].Body.WakeUp();
                }
            }
            _totalMass = totalMass > 0.2f ? totalMass : 3.5f;
        }

        static void DimensionCapsule(int index, in HumanoidDimensions d, out float radius, out float height, out Vector3 center)
        {
            switch (index)
            {
                case 0:
                    radius = Mathf.Clamp(d.HipWidth * 0.28f, 0.016f, 0.055f);
                    height = Mathf.Max(radius * 2.02f, d.Torso * 0.30f);
                    center = new Vector3(0f, d.Torso * 0.22f, 0f);
                    break;
                case 1:
                    radius = Mathf.Clamp(d.ShoulderWidth * 0.24f, 0.018f, 0.062f);
                    height = Mathf.Max(radius * 2.02f, d.Torso * 0.30f);
                    center = new Vector3(0f, -d.Torso * 0.14f, 0f);
                    break;
                case 2:
                    radius = Mathf.Clamp(d.Head * 0.36f, 0.024f, 0.075f);
                    height = radius * 2.02f;
                    center = Vector3.zero;
                    break;
                case 3:
                case 6:
                    radius = Mathf.Clamp(d.ShoulderWidth * 0.09f, 0.010f, 0.028f);
                    height = Mathf.Max(radius * 2.02f, d.UpperArm * 0.62f);
                    center = new Vector3(0f, -d.UpperArm * 0.50f, 0f);
                    break;
                case 4:
                case 7:
                    radius = Mathf.Clamp(d.ShoulderWidth * 0.075f, 0.009f, 0.024f);
                    height = Mathf.Max(radius * 2.02f, d.Forearm * 0.60f);
                    center = new Vector3(0f, -d.Forearm * 0.50f, 0f);
                    break;
                case 5:
                case 8:
                    radius = Mathf.Clamp(d.Hand * 0.22f, 0.008f, 0.020f);
                    height = radius * 2.02f;
                    center = new Vector3(0f, -d.Hand * 0.45f, 0f);
                    break;
                case 9:
                case 12:
                    radius = Mathf.Clamp(d.HipWidth * 0.18f, 0.011f, 0.036f);
                    height = Mathf.Max(radius * 2.02f, d.Thigh * 0.62f);
                    center = new Vector3(0f, -d.Thigh * 0.50f, 0f);
                    break;
                case 10:
                case 13:
                    radius = Mathf.Clamp(d.HipWidth * 0.14f, 0.009f, 0.028f);
                    height = Mathf.Max(radius * 2.02f, d.Shin * 0.62f);
                    center = new Vector3(0f, -d.Shin * 0.50f, 0f);
                    break;
                default:
                    radius = Mathf.Clamp(d.AnkleHeight * 0.28f, 0.008f, 0.022f);
                    height = radius * 2.02f;
                    center = new Vector3(0f, -d.AnkleHeight * 0.45f, 0f);
                    break;
            }
        }

        float DesiredSpawnPelvisY(bool lying, float groundY)
        {
            if (_sleeping) return Mathf.Max(groundY + 0.055f, _goal.y + 0.055f);
            if (lying) return groundY + Mathf.Max(0.055f, 0.07f * _scale);
            float standH = _segmented != null && _segmented.Dimensions.PelvisHeight > 0.05f
                ? _segmented.Dimensions.PelvisHeight
                : 0.85f * _scale;
            if (_target.Stage == MotorStage.Crawl) return groundY + Mathf.Max(0.10f, standH * 0.42f);
            return groundY + Mathf.Max(0.16f, standH);
        }

        Quaternion DesiredRootRotation(bool lying, float yawDeg)
        {
            if (_sleeping) return Quaternion.Euler(-86f, 0f, 0f);
            if (lying) return Quaternion.Euler(88f, yawDeg, 0f) * Quaternion.Euler(0f, 180f, 0f);
            if (_target.Stage == MotorStage.Crawl) return Quaternion.Euler(64f, yawDeg, 0f);
            return Quaternion.Euler(0f, yawDeg, 0f);
        }

        Quaternion DesiredPostureRootRotation(bool lyingOrProne, float yawDeg, InfantPostureMode posture, float targetRollDeg)
        {
            if (_sleeping) return Quaternion.Euler(-86f, 0f, 0f);
            switch (posture)
            {
                case InfantPostureMode.SideLeft:
                case InfantPostureMode.SideRight:
                {
                    float r = Mathf.Clamp(targetRollDeg, -175f, 175f);
                    return Quaternion.Euler(88f, yawDeg, 0f) * Quaternion.Euler(0f, 180f + r, 0f);
                }
                case InfantPostureMode.ProneTummyTime:
                    // Head forward toward yawDeg with chest lifted ~22 deg off floor, belly down!
                    return Quaternion.Euler(68f, yawDeg, 0f);
                case InfantPostureMode.QuadrupedCrawl:
                    return Quaternion.Euler(74f, yawDeg, 0f);
                case InfantPostureMode.Sitting:
                    return Quaternion.Euler(8f, yawDeg, 0f);
                case InfantPostureMode.Standing:
                    return Quaternion.Euler(0f, yawDeg, 0f);
                default:
                    return lyingOrProne
                        ? Quaternion.Euler(88f, yawDeg, 0f) * Quaternion.Euler(0f, 180f + Mathf.Clamp(targetRollDeg, -175f, 175f), 0f)
                        : DesiredRootRotation(false, yawDeg);
            }
        }

        void ApplyCoreAlignmentTorque(Rigidbody body, Quaternion targetRot, float gain, float damp, float maxMult, float inertiaScale)
        {
            if (body == null) return;
            Quaternion rDelta = targetRot * Quaternion.Inverse(body.rotation);
            if (rDelta.w < 0f) rDelta = new Quaternion(-rDelta.x, -rDelta.y, -rDelta.z, -rDelta.w);
            rDelta.ToAngleAxis(out float rDeg, out Vector3 rAxis);
            float bodyI = Mathf.Max(0.06f, _totalMass * inertiaScale * _scale);
            if (rAxis.sqrMagnitude > 0.0001f && float.IsFinite(rDeg))
            {
                Vector3 torque = rAxis.normalized * (rDeg * Mathf.Deg2Rad * gain * bodyI)
                    - body.angularVelocity * (damp * bodyI);
                Vector3 applied = Vector3.ClampMagnitude(torque, maxMult * bodyI);
                body.AddTorque(applied, ForceMode.Force);
                if (body == _root)
                {
                    _diagLastRDeg = rDeg;
                    _diagLastTorqueMag = applied.magnitude;
                }
            }
        }

        public string GetCrawlDiagnosticLine()
        {
            float chestRoll = (_bones != null && _bones.Length > 1 && _bones[1].Transform != null)
                ? Vector3.Angle(_bones[1].Transform.forward, Vector3.up) : -1f;
            Vector3 av = _root != null ? _root.angularVelocity : Vector3.zero;
            Vector3 pos = _root != null ? _root.position : transform.position;
            return $"posture={(_hasInfantCmd ? _infantCmd.PostureMode.ToString() : "None")} held={_heldByCaregiver} contact={HasGroundContact} grf={TotalGroundReactionForceN:F1} roll={MeasuredRollAngleDeg:F1} chestRoll={chestRoll:F1} wantRoll={_diagDesiredRollDeg:F1} rDeg={_diagLastRDeg:F1} tau={_diagLastTorqueMag:F2} tilt={CurrentTiltErrorDeg:F1} quad={HasQuadrupedHandKneeContact} bal={BalancedQuadrupedNow} y={pos.y:F3} av={av.magnitude:F2} {_diagLimbContacts}";
        }

        void TargetAnglesDegrees(int index, bool lying, out float pitchDeg, out float yawDeg, out float rollDeg)
        {
            pitchDeg = 0f;
            yawDeg = 0f;
            rollDeg = 0f;
            string boneName = _bones[index].Name;

            if (!_heldByCaregiver && !_sleeping && ((_assistedSupportFraction > 0.001f && _assistedModality != SupportModality.None) || _independentUprightAttempt))
            {
                float stanceAbduct = 4f + _locoStanceWidth * 90f;
                float swingMag = _assistedSupportFraction > 0.001f ? 6f * _assistedSupportFraction : 8f;
                float swing = Mathf.Sin(DreamMachineApp.HouseholdFixedTime * 3.2f * _locoStrideCadence) * swingMag;
                if (boneName == "leftHip") { pitchDeg = -2f + swing; rollDeg = -stanceAbduct; }
                else if (boneName == "rightHip") { pitchDeg = -2f - swing; rollDeg = stanceAbduct; }
                else if (boneName == "leftKnee" || boneName == "rightKnee") { pitchDeg = 2f; }
                else if (boneName == "leftShoulder" || boneName == "rightShoulder") { pitchDeg = _assistedSupportFraction > 0.001f ? -35f : -12f; rollDeg = boneName == "leftShoulder" ? -12f : 12f; }
                else if (boneName == "leftElbow" || boneName == "rightElbow") { pitchDeg = -22f; }
                else if (boneName == "chest") { pitchDeg = _hasInfantCmd ? _infantCmd.ChestBreath : 0f; }
                else if (boneName == "head") { yawDeg = _hasInfantCmd ? _infantCmd.HeadYaw * 0.4f : 0f; }
                return;
            }

            // Keep multi-axis physiological & curiosity infant commands active across ALL developing floor/cradled postures!
            if (_hasInfantCmd && !_sleeping)
            {
                bool rollingOntoBelly = ((_infantCmd.PostureMode == InfantPostureMode.ProneTummyTime || _infantCmd.PostureMode == InfantPostureMode.QuadrupedCrawl)
                    || ((_infantCmd.PostureMode == InfantPostureMode.SideLeft || _infantCmd.PostureMode == InfantPostureMode.SideRight) && Mathf.Abs(_infantCmd.TargetRollAngleDeg) > 100f))
                    && MeasuredRollAngleDeg < 122f;
                if (rollingOntoBelly)
                {
                    bool rollRight = (_infantCmd.PostureMode == InfantPostureMode.SideLeft) ? false
                        : (_infantCmd.PostureMode == InfantPostureMode.SideRight) ? true
                        : _rollSideSign > 0f;
                    float rollPulse = Mathf.Sin(DreamMachineApp.HouseholdFixedTime * 3.8f);
                    // Tuck under-side arm close to body so it never jams sideways as an outrigger; lead dynamically with top-side limb.
                    if (boneName == "leftShoulder") { pitchDeg = rollRight ? (-52f + 8f * rollPulse) : -16f; rollDeg = rollRight ? -12f : -4f; }
                    else if (boneName == "rightShoulder") { pitchDeg = rollRight ? -16f : (-52f + 8f * rollPulse); rollDeg = rollRight ? 4f : 12f; }
                    else if (boneName == "leftElbow") pitchDeg = rollRight ? -48f : -22f;
                    else if (boneName == "rightElbow") pitchDeg = rollRight ? -22f : -48f;
                    else if (boneName == "leftHip") { pitchDeg = rollRight ? (-56f + 8f * rollPulse) : -22f; rollDeg = rollRight ? -10f : -4f; }
                    else if (boneName == "rightHip") { pitchDeg = rollRight ? -22f : (-56f + 8f * rollPulse); rollDeg = rollRight ? 4f : 10f; }
                    else if (boneName == "leftKnee") pitchDeg = rollRight ? (68f + 8f * rollPulse) : 32f;
                    else if (boneName == "rightKnee") pitchDeg = rollRight ? 32f : (68f + 8f * rollPulse);
                    else if (boneName == "head") { pitchDeg = 12f; yawDeg = (rollRight ? 1f : -1f) * 28f; }
                    else if (boneName == "chest") { pitchDeg = _infantCmd.ChestBreath; rollDeg = (rollRight ? 1f : -1f) * 14f; }
                    return;
                }
                if (boneName == "leftHip") { pitchDeg = _infantCmd.LeftHipPitch; rollDeg = _infantCmd.LeftHipRoll; }
                else if (boneName == "rightHip") { pitchDeg = _infantCmd.RightHipPitch; rollDeg = _infantCmd.RightHipRoll; }
                else if (boneName == "leftKnee") pitchDeg = _infantCmd.LeftKneePitch;
                else if (boneName == "rightKnee") pitchDeg = _infantCmd.RightKneePitch;
                else if (boneName == "leftShoulder") { pitchDeg = _infantCmd.LeftShoulderPitch; rollDeg = _infantCmd.LeftShoulderRoll; }
                else if (boneName == "rightShoulder") { pitchDeg = _infantCmd.RightShoulderPitch; rollDeg = _infantCmd.RightShoulderRoll; }
                else if (boneName == "leftElbow") pitchDeg = _infantCmd.LeftElbowPitch;
                else if (boneName == "rightElbow") pitchDeg = _infantCmd.RightElbowPitch;
                else if (boneName == "leftHand" || boneName == "rightHand") pitchDeg = -22f * _infantCmd.HandGrasp;
                else if (boneName == "head") { pitchDeg = _infantCmd.HeadPitch; yawDeg = _infantCmd.HeadYaw; }
                else if (boneName == "chest") { pitchDeg = _infantCmd.ChestBreath; rollDeg = _infantCmd.TrunkRoll * 0.25f; }
                return;
            }

            if (_sleeping)
            {
                pitchDeg = index >= 9 ? -18f : -14f;
                if (boneName == "leftShoulder") rollDeg = -22f;
                else if (boneName == "rightShoulder") rollDeg = 22f;
                return;
            }
            if (boneName == "leftHip") { pitchDeg = Mathf.Clamp(_target.LeftHip * Mathf.Rad2Deg, -78f, 22f); rollDeg = lying ? -16f : -(6f + _locoStanceWidth * 90f); }
            else if (boneName == "rightHip") { pitchDeg = Mathf.Clamp(_target.RightHip * Mathf.Rad2Deg, -78f, 22f); rollDeg = lying ? 16f : (6f + _locoStanceWidth * 90f); }
            else if (boneName == "leftKnee") pitchDeg = Mathf.Clamp(_target.LeftKnee * Mathf.Rad2Deg, 0f, 82f);
            else if (boneName == "rightKnee") pitchDeg = Mathf.Clamp(_target.RightKnee * Mathf.Rad2Deg, 0f, 82f);
            else if (boneName == "leftShoulder") { pitchDeg = Mathf.Clamp(_target.LeftShoulder * Mathf.Rad2Deg, -82f, 32f); rollDeg = lying ? -24f : -14f; }
            else if (boneName == "rightShoulder") { pitchDeg = Mathf.Clamp(_target.RightShoulder * Mathf.Rad2Deg, -82f, 32f); rollDeg = lying ? 24f : 14f; }
            else if (boneName == "leftElbow" || boneName == "rightElbow") pitchDeg = lying ? -32f : -22f;
            else if (boneName == "head")
            {
                pitchDeg = Mathf.Clamp(_target.HeadPitch * Mathf.Rad2Deg, -24f, 24f);
                yawDeg = Mathf.Clamp(_target.HeadYaw * Mathf.Rad2Deg, -45f, 45f);
            }
            else if (boneName == "chest")
            {
                pitchDeg = Mathf.Clamp(_target.Breath * 14f, -8f, 8f);
            }
        }

        Transform FindBone(string bone)
        {
            foreach (Transform child in GetComponentsInChildren<Transform>())
                if (child.name == bone) return child;
            return null;
        }

        static bool AnatomicallyAdjacent(int a, int b)
        {
            if (a == b) return true;
            if (ParentIds[a] == b || ParentIds[b] == a) return true;
            if (ParentIds[a] >= 0 && ParentIds[a] == ParentIds[b]) return true;
            return false;
        }
    }

    public sealed class GraspPoint : MonoBehaviour
    {
        ConfigurableJoint _grasp;
        Rigidbody _intent;
        Rigidbody _palm;
        CapsuleCollider _capsule;
        float _pressure, _holdRestoredUntil, _lastSlip;
        public int ContactCount { get; private set; }
        internal int ContactSteps { get; private set; }
        internal float PeakContactForce { get; private set; }
        internal float PeakContactDepth { get; private set; }
        internal float SkinNormalForce { get; private set; }
        internal float SkinShearForce { get; private set; }
        internal int SkinPatch { get; private set; }
        internal Rigidbody SkinContactBody { get; private set; }
        internal Vector3 SkinContactLocalPoint { get; private set; }
        internal bool HasRecentSkinContact => DreamMachineApp.HouseholdFixedTime - _skinContactTime <= Time.fixedDeltaTime * 1.5f;
        internal Vector3 LocalContactPoint { get; private set; }
        float _lastSampleTime = float.NegativeInfinity;
        float _skinContactTime = float.NegativeInfinity;
        SegmentedBody _skinOwner;
        public Rigidbody GrabbedBody => _grasp != null ? _grasp.connectedBody : null;
        public Vector3 ContactPoint => _grasp != null ? transform.TransformPoint(_grasp.anchor) : PalmCentre;
        internal Vector3 PalmCentre => transform.TransformPoint(_capsule.center);

        void Awake()
        {
            _palm = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            _skinOwner = GetComponentInParent<SegmentedBody>();
        }

        // Research installation. The original capsule remains the deep structural stop.
        public CompliantSurface[] InstallCompliantPalmCells(Transform researchRoot)
        {
            if (_skinOwner == null || researchRoot == null) throw new System.InvalidOperationException("An articulated palm and research root are required.");
            var cells = new CompliantSurface[3];
            var self = _skinOwner.GetComponentsInChildren<Collider>();
            float radius = Vector3.Distance(PalmCentre, transform.TransformPoint(_capsule.center + Vector3.forward * _capsule.radius));
            float span = Vector3.Distance(PalmCentre, transform.TransformPoint(_capsule.center + Vector3.up * _capsule.height));
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = new GameObject("Compliant palm cell " + i);
                cell.transform.SetParent(researchRoot, false);
                cell.transform.SetPositionAndRotation(PalmCentre + transform.up * ((i - 1) * span * .20f) +
                    transform.forward * (radius + (i == 1 ? .003f : .002f)), transform.rotation);
                cell.layer = gameObject.layer;
                var collider = cell.AddComponent<BoxCollider>();
                collider.size = new Vector3(radius * 1.1f, span * .16f, .004f);
                collider.contactOffset = .0006f;
                collider.sharedMaterial = _capsule.sharedMaterial;
                foreach (var ownCollider in self) Physics.IgnoreCollision(collider, ownCollider);
                for (int previous = 0; previous < i; previous++)
                    Physics.IgnoreCollision(collider, cells[previous].GetComponent<Collider>());
                var body = cell.AddComponent<Rigidbody>();
                body.mass = .003f;
                body.sleepThreshold = 0f;
                cells[i] = CompliantSurface.Fit(_palm, body, 165f, 2.5f, .004f, Vector3.forward);
                cells[i].ContactReceiver = TryClose;
                cells[i].MeasureContact = true;
            }
            return cells;
        }

        internal void CloseOn(Rigidbody body, float pressure)
        {
            if (_intent != body && GrabbedBody != null) Open();
            if (_intent != body)
            {
                ContactSteps = 0;
                PeakContactForce = 0f;
                PeakContactDepth = 0f;
                LocalContactPoint = Vector3.zero;
                _lastSampleTime = float.NegativeInfinity;
            }
            _intent = body;
            _pressure = Mathf.Clamp01(pressure);
            if (_grasp != null) ApplyGripDrive();
        }

        internal void Open()
        {
            _intent = null;
            _pressure = 0f;
            _holdRestoredUntil = 0f;
            ReleaseConstraint();
        }

        void ReleaseConstraint()
        {
            if (_grasp == null) return;
            // Disable force in this physics step, then destroy the component.
            _grasp.xDrive = _grasp.yDrive = _grasp.zDrive = default;
            _grasp.slerpDrive = default;
            Destroy(_grasp);
            _grasp = null;
        }

        void FixedUpdate()
        {
            if (!DreamMachineApp.ScriptedHouseholdPhysics) StepGrip();
        }

        internal void StepGrip()
        {
            if (_grasp == null || _palm.isKinematic || GrabbedBody == null || GrabbedBody.isKinematic) return;
            float slip = Vector3.Distance(ContactPoint, GrabbedBody.transform.TransformPoint(_grasp.connectedAnchor));
            if (slip > .032f || (_pressure < .12f && DreamMachineApp.HouseholdFixedTime >= _holdRestoredUntil))
            {
                _lastSlip = DreamMachineApp.HouseholdFixedTime;
                ReleaseConstraint();
            }
        }

        void OnCollisionEnter(Collision collision) => TryClose(collision);
        void OnCollisionStay(Collision collision) => TryClose(collision);

        void TryClose(Collision collision)
        {
            Rigidbody body = collision.rigidbody;
            if (collision.contactCount == 0) return;
            var contact = collision.GetContact(0);
            float dt = Mathf.Max(.001f, Time.fixedDeltaTime);
            float force = Mathf.Abs(Vector3.Dot(collision.impulse, contact.normal)) / dt;
            float time = DreamMachineApp.HouseholdFixedTime;
            if (force > .004f && (_skinOwner == null || collision.collider.GetComponentInParent<SegmentedBody>() != _skinOwner) &&
                (time != _skinContactTime || force > SkinNormalForce))
            {
                _skinContactTime = time;
                SkinContactBody = body;
                SkinNormalForce = force;
                SkinShearForce = Vector3.ProjectOnPlane(collision.impulse, contact.normal).magnitude / dt;
                SkinContactLocalPoint = transform.InverseTransformPoint(contact.point);
                Vector3 local = SkinContactLocalPoint - _capsule.center;
                SkinPatch = (local.x >= 0f ? 1 : 0) + (local.y >= 0f ? 2 : 0) + (local.z >= 0f ? 4 : 0);
            }
            if (body == null || body != _intent || body.isKinematic) return;
            ContactCount++;
            for (int i = 0; i < collision.contactCount; i++)
                PeakContactDepth = Mathf.Max(PeakContactDepth, -collision.GetContact(i).separation);
            if (force > PeakContactForce)
            {
                PeakContactForce = force;
                LocalContactPoint = transform.InverseTransformPoint(contact.point);
            }
            if (_lastSampleTime != time)
            {
                _lastSampleTime = time;
                ContactSteps++;
            }
            if (_grasp != null || _pressure < .12f || DreamMachineApp.HouseholdFixedTime - _lastSlip < .14f) return;
            Vector3 relativeSpeed = body.GetPointVelocity(contact.point) - _palm.GetPointVelocity(contact.point);
            if (relativeSpeed.sqrMagnitude > 1.6f || !body.TryGetComponent<HouseholdPropContact>(out var prop) ||
                !prop.TryClaimGrip(this)) return;
            Bind(body, contact.point);
        }

        internal void Restore(Rigidbody body)
        {
            if (!body.TryGetComponent<HouseholdPropContact>(out var prop) || !prop.TryClaimGrip(this)) return;
            _intent = body;
            _pressure = .65f;
            _holdRestoredUntil = DreamMachineApp.HouseholdFixedTime + .3f;
            Bind(body, PalmCentre);
        }

        void Bind(Rigidbody body, Vector3 contact)
        {
            _grasp = gameObject.AddComponent<ConfigurableJoint>();
            _grasp.connectedBody = body;
            _grasp.xMotion = _grasp.yMotion = _grasp.zMotion = ConfigurableJointMotion.Free;
            _grasp.angularXMotion = _grasp.angularYMotion = _grasp.angularZMotion = ConfigurableJointMotion.Free;
            _grasp.autoConfigureConnectedAnchor = false;
            _grasp.anchor = transform.InverseTransformPoint(contact);
            _grasp.connectedAnchor = body.transform.InverseTransformPoint(contact);
            _grasp.enableCollision = true;
            _grasp.rotationDriveMode = RotationDriveMode.Slerp;
            ApplyGripDrive();
        }

        void ApplyGripDrive()
        {
            float gripForce = _pressure < .22f
                ? Mathf.Lerp(.35f, 1.4f, _pressure / .22f)
                : Mathf.Lerp(2.4f, 9f, (_pressure - .22f) / .78f);
            var linear = new JointDrive { positionSpring = 410f, positionDamper = 5f, maximumForce = gripForce };
            _grasp.xDrive = _grasp.yDrive = _grasp.zDrive = linear;
            _grasp.slerpDrive = new JointDrive { positionSpring = 1.2f, positionDamper = .15f, maximumForce = gripForce * .022f };
        }
    }
}
