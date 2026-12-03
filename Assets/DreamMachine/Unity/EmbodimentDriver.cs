using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>Measures real Unity PhysX floor/support contact and normal reaction force on a bone.</summary>
    public sealed class GroundContactSensor : MonoBehaviour
    {
        public bool InContact { get; private set; }
        public float NormalForceN { get; private set; }
        public Vector3 LastContactPoint { get; private set; }
        int _contactFrames;

        void FixedUpdate()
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
            if (colName != "Ground" && colName != "Floor" && colName != "Play mat" && colName != "Linen" && colName != "Bed frame")
                return;
            _contactFrames = 2;
            InContact = true;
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
    public sealed class EmbodimentDriver : MonoBehaviour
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
            public float SmoothedX;
            public float SmoothedY;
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

        static readonly float[] MassWeights =
        {
            4.0f, 3.0f, 1.6f,
            1.2f, 1.0f, 0.8f,
            1.2f, 1.0f, 0.8f,
            1.4f, 1.1f, 0.8f,
            1.4f, 1.1f, 0.8f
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
        float _scale = 0.30f;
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

        public int LastOverlaps { get; private set; }
        public MotorStage ShownStage => _target.Stage;
        public float CurrentMeanJointErrorRad { get; private set; }
        public float CurrentPeakAngularSpeed { get; private set; }
        public string PeakAngularBone { get; private set; } = "";
        public float CurrentTiltErrorDeg { get; private set; }
        public float CumulativeJointMotionRad { get; private set; }
        public float TotalGroundReactionForceN { get; private set; }
        public bool HasGroundContact { get; private set; }
        public float LeftFootGroundDistanceM { get; private set; }
        public float RightFootGroundDistanceM { get; private set; }
        public float MaxStanceFootSlipM { get; private set; }
        public float UnsupportedTranslationM { get; private set; }
        public Vector3 CenterOfMassWorld { get; private set; }
        public int FallCount { get; private set; }
        public int RecoveryCount { get; private set; }
        public int StepCount { get; private set; }
        public float TotalStrideDistanceM { get; private set; }
        public float MeanStrideLengthM => StepCount > 0 ? TotalStrideDistanceM / StepCount : 0f;
        public bool IsPhysicallyStable => CurrentPeakAngularSpeed < 5.5f && CurrentTiltErrorDeg < 50f && LastOverlaps == 0;
        public Vector3 WorldPosition => _root != null ? _root.position : transform.position;
        public bool HasRoot => _root != null;

        public void SetPaused(bool paused)
        {
            _paused = paused;
            if (!paused || _bones == null) return;
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Body == null) continue;
                _bones[i].Body.linearVelocity = Vector3.zero;
                _bones[i].Body.angularVelocity = Vector3.zero;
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
            StepCount = 0;
            TotalStrideDistanceM = 0f;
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
            if (_root == null) return;
            Resize(_scale, force: true);
            float groundY = MentorEmbodiment.SampleGroundY(goal.x, goal.z);
            float pelvisY = DesiredSpawnPelvisY(lying, groundY);
            Vector3 startPos = new Vector3(goal.x, pelvisY, goal.z);
            Quaternion desiredRot = DesiredRootRotation(lying, yawDeg);
            Vector3 oldRootPos = _root.position;
            Quaternion rotDelta = desiredRot * Quaternion.Inverse(_root.rotation);
            _root.position = startPos;
            _root.rotation = desiredRot;
            _root.linearVelocity = Vector3.zero;
            _root.angularVelocity = Vector3.zero;
            for (int i = 1; i < _bones.Length; i++)
            {
                if (_bones[i].Body == null) continue;
                Vector3 rel = _bones[i].Body.position - oldRootPos;
                _bones[i].Body.position = startPos + rotDelta * rel;
                _bones[i].Body.rotation = rotDelta * _bones[i].Body.rotation;
                _bones[i].Body.linearVelocity = Vector3.zero;
                _bones[i].Body.angularVelocity = Vector3.zero;
                _bones[i].SmoothedX = 0f;
                _bones[i].SmoothedY = 0f;
            }
            _prevRootPos = startPos;
            _hasPrevRoot = true;
            _spawned = true;
        }

        void FixedUpdate()
        {
            if (_root == null || _bones == null) return;
            if (_paused)
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    if (_bones[i].Body == null) continue;
                    _bones[i].Body.linearVelocity = Vector3.zero;
                    _bones[i].Body.angularVelocity = Vector3.zero;
                }
                return;
            }

            if (Mathf.Abs(_scale - _appliedScale) > 0.015f) Resize(_scale, force: false);

            bool lying = _sleeping || _target.Stage <= MotorStage.Roll;
            bool crawling = !lying && _target.Stage == MotorStage.Crawl;
            bool uprightStage = !lying && !crawling;
            float strength = _target.Strength > 0f ? Mathf.Clamp01(_target.Strength) : 0.2f;
            float omega = 6.0f + 7.0f * strength;
            float smooth = 1f - Mathf.Exp(-7f * Time.fixedDeltaTime);

            // 1. Measure real PhysX ground contact, ground reaction forces, and full-body Center of Mass.
            float grfSum = 0f;
            bool anyContact = false;
            bool anyHandOrKneeContact = false;
            bool leftFootContact = false;
            bool rightFootContact = false;
            Vector3 comSum = Vector3.zero;
            float massSum = 0f;

            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Body != null)
                {
                    float m = _bones[i].Body.mass;
                    comSum += _bones[i].Body.worldCenterOfMass * m;
                    massSum += m;
                }
                if (_bones[i].Sensor != null && _bones[i].Sensor.InContact)
                {
                    anyContact = true;
                    grfSum += _bones[i].Sensor.NormalForceN;
                    if (i == 5 || i == 8 || i == 10 || i == 13) anyHandOrKneeContact = true;
                    if (i == 11) leftFootContact = true;
                    if (i == 14) rightFootContact = true;
                }
            }
            TotalGroundReactionForceN = grfSum;
            HasGroundContact = anyContact;
            CenterOfMassWorld = massSum > 0.01f ? comSum / massSum : _root.position;

            // Measure foot-to-ground distance, stance slip, and unsupported translation honestly.
            float floorY = MentorEmbodiment.SampleGroundY(_root.position.x, _root.position.z);
            LeftFootGroundDistanceM = FootClearance(11, floorY);
            RightFootGroundDistanceM = FootClearance(14, floorY);
            TrackFootContact(11, leftFootContact, ref _prevLeftFootContact, ref _leftFootPlant);
            TrackFootContact(14, rightFootContact, ref _prevRightFootContact, ref _rightFootPlant);

            if (_hasPrevRoot)
            {
                Vector3 horizMove = _root.position - _prevRootPos;
                horizMove.y = 0f;
                if (!anyContact && horizMove.magnitude > 0.001f)
                    UnsupportedTranslationM += horizMove.magnitude;
            }
            _prevRootPos = _root.position;
            _hasPrevRoot = true;

            // 2. Drive internal articulated joints purely with inertia-scaled critically-damped torques.
            float jointErrSum = 0f;
            int jointErrCount = 0;
            float peakAngVel = _root.angularVelocity.magnitude;
            string peakBone = _bones[0].Name;

            for (int i = 1; i < _bones.Length; i++)
            {
                ConfigurableJoint joint = _bones[i].Joint;
                if (joint == null) continue;

                TargetAnglesDegrees(i, lying, out float wantX, out float wantY, out float wantZ);
                float prevX = _bones[i].SmoothedX;
                _bones[i].SmoothedX = Mathf.Lerp(_bones[i].SmoothedX, wantX, smooth);
                _bones[i].SmoothedY = Mathf.Lerp(_bones[i].SmoothedY, wantY, smooth);
                CumulativeJointMotionRad += Mathf.Abs(_bones[i].SmoothedX - prevX) * Mathf.Deg2Rad;

                Quaternion targetLocal = Quaternion.Euler(_bones[i].SmoothedX, _bones[i].SmoothedY, wantZ);
                joint.targetRotation = Quaternion.Inverse(targetLocal);

                Rigidbody body = _bones[i].Body;
                float inertia = body != null ? Mathf.Clamp(body.inertiaTensor.magnitude, 0.002f, 2.0f) : 0.01f;
                JointDrive slerp = joint.slerpDrive;
                slerp.positionSpring = inertia * omega * omega;
                slerp.positionDamper = 2.0f * inertia * omega;
                slerp.maximumForce = slerp.positionSpring * 2.5f;
                joint.slerpDrive = slerp;

                if (body != null)
                {
                    if (body.angularVelocity.sqrMagnitude > 16f)
                        body.angularVelocity = body.angularVelocity.normalized * 4.0f;
                    float w = body.angularVelocity.magnitude;
                    if (w > peakAngVel)
                    {
                        peakAngVel = w;
                        peakBone = _bones[i].Name;
                    }
                    Quaternion rel = RelativeToParent(i);
                    float errRad = Quaternion.Angle(rel, targetLocal) * Mathf.Deg2Rad;
                    jointErrSum += errRad;
                    jointErrCount++;
                }
            }

            CurrentMeanJointErrorRad = jointErrCount > 0 ? jointErrSum / jointErrCount : 0f;
            CurrentPeakAngularSpeed = peakAngVel;
            PeakAngularBone = peakBone;

            // 3. Strictly contact-gated posture & locomotion — ZERO artificial mid-air suspension!
            float yawDeg = _goalYawDeg;
            if (_hasGoal && !lying)
            {
                Vector3 toGoal = _goal - _root.position;
                toGoal.y = 0f;
                if (toGoal.sqrMagnitude > 0.04f) yawDeg = Mathf.Atan2(toGoal.x, toGoal.z) * Mathf.Rad2Deg;
            }
            Quaternion desiredRot = DesiredRootRotation(lying, yawDeg);
            Vector3 desiredUp = desiredRot * Vector3.up;
            CurrentTiltErrorDeg = Vector3.Angle(_root.transform.up, desiredUp);

            if (lying)
            {
                // Lying newborns & sleeping learners rest 100% on the real PhysX floor collider under gravity.
                // Zero vertical anti-gravity force and zero horizontal propulsion — only gentle supine rotational damping.
                if (anyContact)
                {
                    Vector3 curVel = new Vector3(_root.linearVelocity.x, 0f, _root.linearVelocity.z);
                    _root.AddForce(-curVel * (4f * _root.mass), ForceMode.Force);
                }
            }
            else if (crawling && anyHandOrKneeContact && grfSum > 0.1f)
            {
                // Crawling traction is strictly bounded by actual Coulomb floor friction (mu * GRF).
                Vector3 delta = _goal - _root.position;
                delta.y = 0f;
                if (delta.sqrMagnitude > 0.02f)
                {
                    float maxTraction = 0.65f * grfSum;
                    Vector3 wishVel = Vector3.ClampMagnitude(delta.normalized * (0.28f * strength), 0.30f);
                    Vector3 curVel = new Vector3(_root.linearVelocity.x, 0f, _root.linearVelocity.z);
                    Vector3 force = Vector3.ClampMagnitude((wishVel - curVel) * (6f * _totalMass), maxTraction);
                    _root.AddForce(force, ForceMode.Force);
                }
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
                    float maxTraction = 0.75f * grfSum;
                    Vector3 delta = _goal - _root.position;
                    delta.y = 0f;
                    Vector3 wishVel = delta.sqrMagnitude > 0.02f
                        ? Vector3.ClampMagnitude(delta.normalized * (0.45f * strength), 0.45f)
                        : Vector3.zero;
                    Vector3 curVel = new Vector3(_root.linearVelocity.x, 0f, _root.linearVelocity.z);
                    Vector3 horizForce = Vector3.ClampMagnitude((wishVel - curVel) * (6f * _totalMass), maxTraction);
                    _root.AddForce(horizForce, ForceMode.Force);

                    // Contact-gated ankle/hip balance restoring torque around the stance support base.
                    Quaternion rotDelta = desiredRot * Quaternion.Inverse(_root.rotation);
                    if (rotDelta.w < 0f) rotDelta = new Quaternion(-rotDelta.x, -rotDelta.y, -rotDelta.z, -rotDelta.w);
                    rotDelta.ToAngleAxis(out float angleDeg, out Vector3 axis);
                    float bodyInertia = Mathf.Max(0.05f, _totalMass * 0.08f * _scale * _scale);
                    if (axis.sqrMagnitude > 0.0001f && float.IsFinite(angleDeg))
                    {
                        Vector3 torque = axis.normalized * (angleDeg * Mathf.Deg2Rad * 32f * bodyInertia * strength)
                            - _root.angularVelocity * (10f * bodyInertia);
                        _root.AddTorque(Vector3.ClampMagnitude(torque, 35f * bodyInertia), ForceMode.Force);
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
            _segmented = GetComponent<SegmentedBody>();
            _bones = new Bone[BoneNames.Length];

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

            var frictionMat = new PhysicsMaterial("LearnerSkin")
            {
                dynamicFriction = 0.75f,
                staticFriction = 0.85f,
                bounciness = 0.0f,
                frictionCombine = PhysicsMaterialCombine.Maximum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };

            for (int i = 0; i < _bones.Length; i++)
            {
                Transform bone = _bones[i].Transform;
                if (bone == null) continue;

                var body = bone.GetComponent<Rigidbody>();
                if (body == null) body = bone.gameObject.AddComponent<Rigidbody>();
                ConfigureBody(body, MassWeights[i]);

                var capsule = bone.GetComponent<CapsuleCollider>();
                if (capsule == null) capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                ComputeBaseCapsule(i, out float radius, out float height, out Vector3 center);
                capsule.radius = radius;
                capsule.height = height;
                capsule.center = center;
                capsule.direction = 1;
                capsule.sharedMaterial = frictionMat;

                var sensor = bone.GetComponent<GroundContactSensor>();
                if (sensor == null) sensor = bone.gameObject.AddComponent<GroundContactSensor>();

                _bones[i].Body = body;
                _bones[i].Capsule = capsule;
                _bones[i].Sensor = sensor;
                _bones[i].BaseRadius = radius;
                _bones[i].BaseHeight = height;
                _bones[i].BaseCenter = center;

                if (bone.name.IndexOf("Hand") >= 0 && bone.GetComponent<GraspPoint>() == null)
                    bone.gameObject.AddComponent<GraspPoint>();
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

                float limX = (i == 4 || i == 7 || i == 10 || i == 13) ? 65f : 55f;
                float limY = i == 2 ? 45f : 22f;
                float limZ = 22f;
                joint.highAngularXLimit = new SoftJointLimit { limit = limX };
                joint.lowAngularXLimit = new SoftJointLimit { limit = -limX };
                joint.angularYLimit = new SoftJointLimit { limit = limY };
                joint.angularZLimit = new SoftJointLimit { limit = limZ };
                _bones[i].Joint = joint;
            }

            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Capsule == null) continue;
                for (int j = i + 1; j < _bones.Length; j++)
                {
                    if (_bones[j].Capsule == null) continue;
                    Physics.IgnoreCollision(_bones[i].Capsule, _bones[j].Capsule, true);
                }
            }
        }

        static void ConfigureBody(Rigidbody body, float massWeight)
        {
            body.mass = massWeight;
            body.useGravity = true;
            body.linearDamping = 2.0f;
            body.angularDamping = 6.5f;
            body.maxAngularVelocity = 4.0f;
            body.maxDepenetrationVelocity = 1.2f;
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
            if (!force && Mathf.Abs(s - _appliedScale) <= 0.015f) return;
            _appliedScale = s;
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
                if (_bones[i].Body != null)
                {
                    _bones[i].Body.ResetInertiaTensor();
                    Vector3 minI = Vector3.one * (0.003f * massScale);
                    _bones[i].Body.inertiaTensor = Vector3.Max(_bones[i].Body.inertiaTensor, minI);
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
            if (_sleeping) return Mathf.Max(groundY + 0.24f, _goal.y + 0.04f);
            if (lying) return groundY + Mathf.Max(0.055f, 0.07f * _scale);
            float standH = _segmented != null && _segmented.Dimensions.PelvisHeight > 0.05f
                ? _segmented.Dimensions.PelvisHeight
                : 0.85f * _scale;
            if (_target.Stage == MotorStage.Crawl) return groundY + Mathf.Max(0.10f, standH * 0.42f);
            return groundY + Mathf.Max(0.16f, standH);
        }

        Quaternion DesiredRootRotation(bool lying, float yawDeg)
        {
            if (_sleeping) return Quaternion.Euler(-86f, yawDeg, 0f);
            if (lying) return Quaternion.Euler(-88f, yawDeg, 0f);
            if (_target.Stage == MotorStage.Crawl) return Quaternion.Euler(52f, yawDeg, 0f);
            return Quaternion.Euler(0f, yawDeg, 0f);
        }

        void TargetAnglesDegrees(int index, bool lying, out float pitchDeg, out float yawDeg, out float rollDeg)
        {
            pitchDeg = 0f;
            yawDeg = 0f;
            rollDeg = 0f;
            if (_sleeping)
            {
                pitchDeg = index >= 9 ? 10f : -6f;
                return;
            }
            string boneName = _bones[index].Name;
            if (boneName == "leftHip") { pitchDeg = Mathf.Clamp(_target.LeftHip * Mathf.Rad2Deg, -55f, 55f); rollDeg = lying ? -12f : -4f; }
            else if (boneName == "rightHip") { pitchDeg = Mathf.Clamp(_target.RightHip * Mathf.Rad2Deg, -55f, 55f); rollDeg = lying ? 12f : 4f; }
            else if (boneName == "leftKnee") pitchDeg = Mathf.Clamp(_target.LeftKnee * Mathf.Rad2Deg, -10f, 65f);
            else if (boneName == "rightKnee") pitchDeg = Mathf.Clamp(_target.RightKnee * Mathf.Rad2Deg, -10f, 65f);
            else if (boneName == "leftShoulder") { pitchDeg = Mathf.Clamp(_target.LeftShoulder * Mathf.Rad2Deg, -55f, 55f); rollDeg = lying ? -18f : -8f; }
            else if (boneName == "rightShoulder") { pitchDeg = Mathf.Clamp(_target.RightShoulder * Mathf.Rad2Deg, -55f, 55f); rollDeg = lying ? 18f : 8f; }
            else if (boneName == "leftElbow" || boneName == "rightElbow") pitchDeg = lying ? -14f : -18f;
            else if (boneName == "head")
            {
                pitchDeg = Mathf.Clamp(_target.HeadPitch * Mathf.Rad2Deg, -20f, 20f);
                yawDeg = Mathf.Clamp(_target.HeadYaw * Mathf.Rad2Deg, -42f, 42f);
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
        public bool Reaching;
        public bool HasContact { get; private set; }
        public string LastContactName { get; private set; }

        void OnCollisionEnter(Collision collision)
        {
            if (collision != null && collision.collider != null)
            {
                HasContact = true;
                LastContactName = collision.collider.name;
            }
            if (!Reaching || collision == null || collision.rigidbody == null || collision.rigidbody.isKinematic) return;
            if (GetComponent<FixedJoint>() != null) return;
            var joint = gameObject.AddComponent<FixedJoint>();
            joint.connectedBody = collision.rigidbody;
            joint.breakForce = 40f;
        }

        void OnCollisionExit(Collision collision)
        {
            HasContact = false;
        }
    }
}
