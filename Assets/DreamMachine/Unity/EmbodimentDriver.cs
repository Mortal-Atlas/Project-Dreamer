using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Active body. Joint drives follow the sim target. Nothing here writes a posed transform each frame.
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
            public int Id;
            public float BaseRadius;
            public float BaseHeight;
        }

        static readonly string[] BoneNames =
        {
            "pelvis", "spine", "head",
            "leftShoulder", "leftElbow", "leftHand",
            "rightShoulder", "rightElbow", "rightHand",
            "leftHip", "leftKnee", "leftFoot",
            "rightHip", "rightKnee", "rightFoot"
        };

        Bone[] _bones;
        Rigidbody _root;
        LocomotionSample _target;
        Vector3 _goal;
        bool _hasGoal;
        bool _sleeping;
        float _scale = 1f;
        bool _spawned;
        float _nextReport;
        public int LastOverlaps { get; private set; }
        public MotorStage ShownStage => _target.Stage;

        public void Offer(LocomotionSample sample, Vector3 goal, bool sleeping)
        {
            _target = sample;
            _goal = goal;
            _hasGoal = true;
            _sleeping = sleeping;
            _scale = sample.HeightScale > 0.05f ? sample.HeightScale : _scale;
            EnsureBodies();
            if (!_spawned && _root != null)
            {
                _root.position = goal;
                _spawned = true;
            }
        }

        void FixedUpdate()
        {
            if (_root == null) return;
            float strength = _target.Strength > 0f ? _target.Strength : (_target.Scripted ? 1f : 0.2f);
            float force = 35f * strength * BodyGrowth.MassScale(_scale);
            for (int i = 0; i < _bones.Length; i++)
            {
                ConfigurableJoint joint = _bones[i].Joint;
                if (joint == null) continue;
                joint.targetRotation = Quaternion.Euler(TargetDegrees(i), 0f, 0f);
                JointDrive drive = joint.angularXDrive;
                drive.positionSpring = 40f + 140f * strength;
                drive.positionDamper = 6f + 10f * strength;
                drive.maximumForce = force;
                joint.angularXDrive = drive;
                joint.angularYZDrive = drive;
            }
            if (_hasGoal && _target.Hesitation < 0.3f)
            {
                Vector3 delta = _goal - _root.position;
                delta.y = 0f;
                Vector3 wish = delta.sqrMagnitude > 0.04f ? Vector3.ClampMagnitude(delta, _target.Traveling ? 0.55f : 0.15f) : Vector3.zero;
                _root.AddForce((wish - new Vector3(_root.linearVelocity.x, 0f, _root.linearVelocity.z)) * (8f * strength), ForceMode.Acceleration);
            }
            Vector3 upright = Vector3.Cross(_root.transform.up, _sleeping ? _root.transform.up : Vector3.up);
            if (!_sleeping) _root.AddTorque(upright * (4f * strength), ForceMode.Acceleration);
            LastOverlaps = CountOverlaps();
            if (LastOverlaps > 0 && Time.unscaledTime >= _nextReport)
            {
                _nextReport = Time.unscaledTime + 1f;
                Debug.LogWarning(name + " embodiment overlaps " + LastOverlaps, this);
            }
            Resize(_scale);
        }

        public int CountOverlaps()
        {
            int count = 0;
            for (int i = 0; i < _bones.Length; i++)
            {
                for (int j = i + 1; j < _bones.Length; j++)
                {
                    if (_bones[i].Capsule == null || _bones[j].Capsule == null) continue;
                    if (Adjacent(_bones[i].Id, _bones[j].Id)) continue;
                    if (Physics.ComputePenetration(
                        _bones[i].Capsule, _bones[i].Transform.position, _bones[i].Transform.rotation,
                        _bones[j].Capsule, _bones[j].Transform.position, _bones[j].Transform.rotation,
                        out _, out float depth) && depth > 0.001f)
                        count++;
                }
            }
            return count;
        }

        void EnsureBodies()
        {
            if (_bones != null) return;
            _bones = new Bone[BoneNames.Length];
            Transform pelvis = FindBone("pelvis");
            _root = pelvis != null ? pelvis.GetComponent<Rigidbody>() : null;
            if (pelvis != null && _root == null) _root = pelvis.gameObject.AddComponent<Rigidbody>();
            if (_root != null)
            {
                _root.mass = 8f;
                _root.linearDamping = 0.4f;
                _root.angularDamping = 0.8f;
            }
            for (int i = 0; i < BoneNames.Length; i++)
            {
                Transform bone = FindBone(BoneNames[i]);
                _bones[i].Name = BoneNames[i];
                _bones[i].Transform = bone;
                _bones[i].Id = i;
                if (bone == null) continue;
                var body = bone.GetComponent<Rigidbody>();
                if (body == null) body = bone.gameObject.AddComponent<Rigidbody>();
                body.mass = 1.2f;
                body.useGravity = true;
                body.linearDamping = 0.3f;
                var capsule = bone.GetComponent<CapsuleCollider>();
                if (capsule == null) capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                capsule.radius = 0.06f;
                capsule.height = 0.18f;
                capsule.direction = 1;
                _bones[i].Body = body;
                _bones[i].Capsule = capsule;
                _bones[i].BaseRadius = capsule.radius;
                _bones[i].BaseHeight = capsule.height;
                if (bone.name.IndexOf("Hand") >= 0 && bone.GetComponent<GraspPoint>() == null)
                    bone.gameObject.AddComponent<GraspPoint>();
                if (i == 0) continue;
                Transform parent = bone.parent;
                var parentBody = parent != null ? parent.GetComponent<Rigidbody>() : null;
                var joint = bone.GetComponent<ConfigurableJoint>();
                if (joint == null) joint = bone.gameObject.AddComponent<ConfigurableJoint>();
                joint.connectedBody = parentBody != null ? parentBody : _root;
                joint.xMotion = ConfigurableJointMotion.Locked;
                joint.yMotion = ConfigurableJointMotion.Locked;
                joint.zMotion = ConfigurableJointMotion.Locked;
                joint.angularXMotion = ConfigurableJointMotion.Limited;
                joint.angularYMotion = ConfigurableJointMotion.Limited;
                joint.angularZMotion = ConfigurableJointMotion.Limited;
                joint.rotationDriveMode = RotationDriveMode.XYAndZ;
                var limit = new SoftJointLimit { limit = 70f };
                joint.highAngularXLimit = limit;
                joint.angularYLimit = limit;
                joint.angularZLimit = limit;
                joint.lowAngularXLimit = new SoftJointLimit { limit = -70f };
                _bones[i].Joint = joint;
            }
            for (int i = 0; i < _bones.Length; i++)
            {
                for (int j = i + 1; j < _bones.Length; j++)
                {
                    if (_bones[i].Capsule == null || _bones[j].Capsule == null) continue;
                    if (Adjacent(i, j) || _bones[j].Transform == _bones[i].Transform.parent || _bones[i].Transform.parent == _bones[j].Transform)
                        Physics.IgnoreCollision(_bones[i].Capsule, _bones[j].Capsule, true);
                }
            }
        }

        void Resize(float scale)
        {
            if (_root != null) _root.mass = 8f * BodyGrowth.MassScale(scale);
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Capsule == null) continue;
                _bones[i].Capsule.radius = _bones[i].BaseRadius * scale;
                _bones[i].Capsule.height = Mathf.Max(_bones[i].Capsule.radius * 2.1f, _bones[i].BaseHeight * scale);
                if (_bones[i].Body != null && _bones[i].Body != _root)
                    _bones[i].Body.mass = 1.2f * BodyGrowth.MassScale(scale);
            }
        }

        float TargetDegrees(int index)
        {
            if (_sleeping) return index >= 9 ? 8f : -6f;
            string name = _bones[index].Name;
            if (name == "leftHip") return _target.LeftHip * Mathf.Rad2Deg;
            if (name == "rightHip") return _target.RightHip * Mathf.Rad2Deg;
            if (name == "leftKnee") return _target.LeftKnee * Mathf.Rad2Deg;
            if (name == "rightKnee") return _target.RightKnee * Mathf.Rad2Deg;
            if (name == "leftShoulder") return _target.LeftShoulder * Mathf.Rad2Deg;
            if (name == "rightShoulder") return _target.RightShoulder * Mathf.Rad2Deg;
            if (name == "head") return _target.HeadYaw * Mathf.Rad2Deg;
            return _target.Breath * 20f;
        }

        Transform FindBone(string bone)
        {
            foreach (Transform child in GetComponentsInChildren<Transform>())
                if (child.name == bone) return child;
            return null;
        }

        static bool Adjacent(int a, int b)
        {
            int d = a - b;
            if (d < 0) d = -d;
            return d == 1;
        }
    }

    public sealed class GraspPoint : MonoBehaviour
    {
        public bool Reaching;

        void OnCollisionEnter(Collision collision)
        {
            if (!Reaching || collision.rigidbody == null || collision.rigidbody.isKinematic) return;
            if (GetComponent<FixedJoint>() != null) return;
            var joint = gameObject.AddComponent<FixedJoint>();
            joint.connectedBody = collision.rigidbody;
            joint.breakForce = 40f;
        }
    }
}
