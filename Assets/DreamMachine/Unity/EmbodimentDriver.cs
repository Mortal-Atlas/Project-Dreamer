using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Physically driven articulated body. Joint drives follow the sim's procedural motor targets
    /// with inertia-scaled, critically damped drives and grounded root support.
    /// Nothing here overwrites joint transforms with scripted animations.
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
            public Quaternion BindLocalRotation;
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
        float _scale = 1f;
        float _appliedScale = -1f;
        bool _spawned;
        float _nextReport;

        public int LastOverlaps { get; private set; }
        public MotorStage ShownStage => _target.Stage;
        public float CurrentMeanJointErrorRad { get; private set; }
        public float CurrentPeakAngularSpeed { get; private set; }
        public float CurrentTiltErrorDeg { get; private set; }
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
            EnsureBodies();
            if (!_spawned && _root != null)
            {
                bool lying = sleeping || (!sample.Scripted && sample.Stage <= MotorStage.Roll);
                PlaceAtStart(goal, _goalYawDeg, lying);
            }
        }

        void PlaceAtStart(Vector3 goal, float yawDeg, bool lying)
        {
            if (_root == null) return;
            Resize(_scale, force: true);
            float pelvisY = DesiredPelvisY(lying);
            Vector3 startPos = new Vector3(goal.x, pelvisY, goal.z);
            Quaternion desiredRot = DesiredRootRotation(lying, yawDeg);
            Vector3 delta = startPos - _root.position;
            _root.position = startPos;
            _root.rotation = desiredRot;
            _root.linearVelocity = Vector3.zero;
            _root.angularVelocity = Vector3.zero;
            for (int i = 1; i < _bones.Length; i++)
            {
                if (_bones[i].Body == null) continue;
                _bones[i].Body.position += delta;
                _bones[i].Body.linearVelocity = Vector3.zero;
                _bones[i].Body.angularVelocity = Vector3.zero;
                _bones[i].SmoothedX = 0f;
                _bones[i].SmoothedY = 0f;
            }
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

            bool lying = _sleeping || (!_target.Scripted && _target.Stage <= MotorStage.Roll);
            bool crawling = !lying && _target.Gait == AgeGait.Crawl && !_target.Scripted;
            float strength = _target.Strength > 0f ? Mathf.Clamp01(_target.Strength) : (_target.Scripted ? 1f : 0.25f);
            float massScale = Mathf.Max(0.15f, BodyGrowth.MassScale(_scale));
            float inertiaScale = massScale * Mathf.Max(0.14f, _scale * _scale);
            float smooth = 1f - Mathf.Exp(-8f * Time.fixedDeltaTime);

            float jointErrSum = 0f;
            int jointErrCount = 0;
            float peakAngVel = _root.angularVelocity.magnitude;

            for (int i = 1; i < _bones.Length; i++)
            {
                ConfigurableJoint joint = _bones[i].Joint;
                if (joint == null) continue;

                TargetAnglesDegrees(i, lying, out float wantX, out float wantY);
                _bones[i].SmoothedX = Mathf.Lerp(_bones[i].SmoothedX, wantX, smooth);
                _bones[i].SmoothedY = Mathf.Lerp(_bones[i].SmoothedY, wantY, smooth);

                Quaternion targetLocal = Quaternion.Euler(_bones[i].SmoothedX, _bones[i].SmoothedY, 0f);
                // ConfigurableJoint.targetRotation is the inverse of the desired local offset from bind pose.
                joint.targetRotation = Quaternion.Inverse(targetLocal);

                JointDrive slerp = joint.slerpDrive;
                float boneInertia = inertiaScale * (_bones[i].MassWeight * 0.5f);
                slerp.positionSpring = (16f + 36f * strength) * boneInertia;
                slerp.positionDamper = (6f + 12f * strength) * boneInertia;
                slerp.maximumForce = (22f + 48f * strength) * boneInertia;
                joint.slerpDrive = slerp;

                if (_bones[i].Body != null)
                {
                    float w = _bones[i].Body.angularVelocity.magnitude;
                    if (w > peakAngVel) peakAngVel = w;
                    Quaternion rel = Quaternion.Inverse(_bones[i].BindLocalRotation) * _bones[i].Transform.localRotation;
                    float errRad = Quaternion.Angle(rel, targetLocal) * Mathf.Deg2Rad;
                    jointErrSum += errRad;
                    jointErrCount++;
                }
            }

            CurrentMeanJointErrorRad = jointErrCount > 0 ? jointErrSum / jointErrCount : 0f;
            CurrentPeakAngularSpeed = peakAngVel;

            // Grounded vertical pelvis support (critically damped so limbs rest cleanly without bouncing or falling through floor).
            float targetY = DesiredPelvisY(lying);
            float yErr = targetY - _root.position.y;
            float ay = Mathf.Clamp(yErr * 42f - _root.linearVelocity.y * 12f + 9.81f, -12f, 22f);

            // Gentle horizontal velocity-damped steering toward sim goal (lying newborns stay on their mat).
            Vector3 axz = Vector3.zero;
            if (_hasGoal && !lying && !_sleeping)
            {
                Vector3 delta = _goal - _root.position;
                delta.y = 0f;
                float maxSpeed = _target.Scripted ? 0.72f : crawling ? 0.30f : 0.45f;
                Vector3 wishVel = delta.sqrMagnitude > 0.01f
                    ? Vector3.ClampMagnitude(delta * 2.2f, maxSpeed)
                    : Vector3.zero;
                Vector3 curVel = new Vector3(_root.linearVelocity.x, 0f, _root.linearVelocity.z);
                axz = Vector3.ClampMagnitude((wishVel - curVel) * 6.5f, 6f);
            }
            else
            {
                Vector3 curVel = new Vector3(_root.linearVelocity.x, 0f, _root.linearVelocity.z);
                axz = Vector3.ClampMagnitude(-curVel * 8f, 6f);
            }
            _root.AddForce(new Vector3(axz.x, ay, axz.z), ForceMode.Acceleration);

            // Critically-damped root orientation support (supine for lying/sleeping, upright for crawling/standing/walking).
            float yawDeg = _goalYawDeg;
            if (_hasGoal && !lying)
            {
                Vector3 toGoal = _goal - _root.position;
                toGoal.y = 0f;
                if (toGoal.sqrMagnitude > 0.04f) yawDeg = Mathf.Atan2(toGoal.x, toGoal.z) * Mathf.Rad2Deg;
            }
            Quaternion desiredRot = DesiredRootRotation(lying, yawDeg);
            Quaternion rotDelta = desiredRot * Quaternion.Inverse(_root.rotation);
            rotDelta.ToAngleAxis(out float angleDeg, out Vector3 axis);
            if (angleDeg > 180f) angleDeg -= 360f;
            CurrentTiltErrorDeg = Mathf.Abs(angleDeg);
            if (axis.sqrMagnitude > 0.0001f && float.IsFinite(angleDeg))
            {
                Vector3 desiredAngAcc = axis.normalized * (angleDeg * Mathf.Deg2Rad * 28f) - _root.angularVelocity * 9.5f;
                _root.AddTorque(Vector3.ClampMagnitude(desiredAngAcc, 14f), ForceMode.Acceleration);
            }

            // Keep actor label aligned above physical body without fighting Rigidbodies.
            Transform label = transform.Find("Label");
            if (label != null && _segmented != null)
            {
                Vector3 lp = _root.position + Vector3.up * (_segmented.Dimensions.Height * 0.65f + 0.35f);
                label.position = lp;
            }

            LastOverlaps = CountOverlaps();
            if (LastOverlaps > 0 && Time.unscaledTime >= _nextReport)
            {
                _nextReport = Time.unscaledTime + 2f;
                Debug.LogWarning(name + " embodiment overlaps " + LastOverlaps, this);
            }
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
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Name != boneName || _bones[i].Transform == null) continue;
                Quaternion rel = Quaternion.Inverse(_bones[i].BindLocalRotation) * _bones[i].Transform.localRotation;
                float deg = rel.eulerAngles.x;
                if (deg > 180f) deg -= 360f;
                return deg * Mathf.Deg2Rad;
            }
            return 0f;
        }

        float ReadYawRad(string boneName)
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Name != boneName || _bones[i].Transform == null) continue;
                Quaternion rel = Quaternion.Inverse(_bones[i].BindLocalRotation) * _bones[i].Transform.localRotation;
                float deg = rel.eulerAngles.y;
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
            Transform pelvis = FindBone("pelvis");
            _root = pelvis != null ? pelvis.GetComponent<Rigidbody>() : null;
            if (pelvis != null && _root == null) _root = pelvis.gameObject.AddComponent<Rigidbody>();
            if (_root != null) ConfigureBody(_root, MassWeights[0]);

            for (int i = 0; i < BoneNames.Length; i++)
            {
                Transform bone = FindBone(BoneNames[i]);
                _bones[i].Name = BoneNames[i];
                _bones[i].Transform = bone;
                _bones[i].Id = i;
                _bones[i].ParentId = ParentIds[i];
                _bones[i].MassWeight = MassWeights[i];
                if (bone == null) continue;

                _bones[i].BindLocalRotation = bone.localRotation;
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

                _bones[i].Body = body;
                _bones[i].Capsule = capsule;
                _bones[i].BaseRadius = radius;
                _bones[i].BaseHeight = height;
                _bones[i].BaseCenter = center;

                if (bone.name.IndexOf("Hand") >= 0 && bone.GetComponent<GraspPoint>() == null)
                    bone.gameObject.AddComponent<GraspPoint>();
            }

            // Wire each ConfigurableJoint to its actual anatomical parent Rigidbody.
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

            // Disable intra-body PhysX solver collisions to prevent stacked limb capsules from blasting apart;
            // external world/prop/floor/agent collisions remain active and CountOverlaps still audits geometry.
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
            body.linearDamping = 3.5f;
            body.angularDamping = 6.0f;
            body.maxAngularVelocity = 6.0f;
            body.maxDepenetrationVelocity = 1.5f;
            body.solverIterations = 12;
            body.solverVelocityIterations = 4;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        static void ComputeBaseCapsule(int index, out float radius, out float height, out Vector3 center)
        {
            if (index == 0) // pelvis
            {
                radius = 0.065f; height = 0.14f; center = new Vector3(0f, 0.04f, 0f);
            }
            else if (index == 1) // chest
            {
                radius = 0.075f; height = 0.18f; center = new Vector3(0f, 0.04f, 0f);
            }
            else if (index == 2) // head
            {
                radius = 0.07f; height = 0.14f; center = Vector3.zero;
            }
            else if (index == 5 || index == 8 || index == 11 || index == 14) // hands / feet
            {
                radius = 0.028f; height = 0.07f; center = new Vector3(0f, -0.025f, 0f);
            }
            else // upper/lower limbs
            {
                radius = 0.036f; height = 0.15f; center = new Vector3(0f, -0.075f, 0f);
            }
        }

        void Resize(float scale, bool force)
        {
            float s = Mathf.Clamp(scale, 0.25f, 1.2f);
            if (!force && Mathf.Abs(s - _appliedScale) <= 0.015f) return;
            _appliedScale = s;
            float massScale = Mathf.Max(0.15f, BodyGrowth.MassScale(s));
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Body != null)
                    _bones[i].Body.mass = _bones[i].MassWeight * massScale;
                if (_bones[i].Capsule == null) continue;
                _bones[i].Capsule.radius = Mathf.Max(0.014f, _bones[i].BaseRadius * s);
                _bones[i].Capsule.height = Mathf.Max(_bones[i].Capsule.radius * 2.05f, _bones[i].BaseHeight * s);
                _bones[i].Capsule.center = _bones[i].BaseCenter * s;
            }
        }

        float DesiredPelvisY(bool lying)
        {
            if (_sleeping) return Mathf.Max(0.26f, _goal.y + 0.06f);
            if (lying) return Mathf.Max(0.08f, 0.13f * _scale);
            float standH = _segmented != null && _segmented.Dimensions.PelvisHeight > 0.05f
                ? _segmented.Dimensions.PelvisHeight
                : 0.85f * _scale;
            if (_target.Gait == AgeGait.Crawl && !_target.Scripted) return Mathf.Max(0.14f, standH * 0.45f);
            return Mathf.Max(0.18f, standH);
        }

        Quaternion DesiredRootRotation(bool lying, float yawDeg)
        {
            if (_sleeping) return Quaternion.Euler(-86f, yawDeg, 0f);
            if (lying) return Quaternion.Euler(-84f, yawDeg, 0f);
            if (_target.Gait == AgeGait.Crawl && !_target.Scripted) return Quaternion.Euler(52f, yawDeg, 0f);
            return Quaternion.Euler(0f, yawDeg, 0f);
        }

        void TargetAnglesDegrees(int index, bool lying, out float pitchDeg, out float yawDeg)
        {
            pitchDeg = 0f;
            yawDeg = 0f;
            if (_sleeping)
            {
                pitchDeg = index >= 9 ? 10f : -6f;
                return;
            }
            string boneName = _bones[index].Name;
            if (boneName == "leftHip") pitchDeg = Mathf.Clamp(_target.LeftHip * Mathf.Rad2Deg, -55f, 55f);
            else if (boneName == "rightHip") pitchDeg = Mathf.Clamp(_target.RightHip * Mathf.Rad2Deg, -55f, 55f);
            else if (boneName == "leftKnee") pitchDeg = Mathf.Clamp(_target.LeftKnee * Mathf.Rad2Deg, -10f, 65f);
            else if (boneName == "rightKnee") pitchDeg = Mathf.Clamp(_target.RightKnee * Mathf.Rad2Deg, -10f, 65f);
            else if (boneName == "leftShoulder") pitchDeg = Mathf.Clamp(_target.LeftShoulder * Mathf.Rad2Deg, -55f, 55f);
            else if (boneName == "rightShoulder") pitchDeg = Mathf.Clamp(_target.RightShoulder * Mathf.Rad2Deg, -55f, 55f);
            else if (boneName == "leftElbow" || boneName == "rightElbow") pitchDeg = lying ? -14f : -18f;
            else if (boneName == "head")
            {
                pitchDeg = Mathf.Clamp(_target.HeadPitch * Mathf.Rad2Deg, -20f, 20f);
                yawDeg = Mathf.Clamp(_target.HeadYaw * Mathf.Rad2Deg, -42f, 42f);
            }
            else if (boneName == "chest")
            {
                pitchDeg = Mathf.Clamp(_target.Breath * 16f, -8f, 8f);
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
            // Same-parent sibling joints at pelvis/chest (left/right hip, left/right shoulder, head/shoulder).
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
