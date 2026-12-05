using System.Collections.Generic;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Stylized low-poly person. Limbs are rigid capsules and boxes, not a skinned mesh.
    /// Looks come from AppearanceProfile so they can be edited or replaced later.
    /// </summary>
    public sealed class SegmentedBody : MonoBehaviour
    {
        public string PersonId;
        public bool IsLeader;
        readonly Dictionary<string, Transform> _pivots = new Dictionary<string, Transform>();
        TextMesh _label;
        Transform _rootSpin;
        Transform _pelvis, _chest, _neck, _head, _torsoMesh, _neckMesh;
        GameObject _infantClothes, _toddlerClothes;
        readonly List<Limb> _limbs = new List<Limb>(4);
        HumanoidAnatomy _anatomy;
        float _sampledAge = -1f;
        Transform _leftHip, _leftKnee, _leftAnkle, _rightHip, _rightKnee, _rightAnkle;
        float _seatAmount, _sleepAmount;

        public HumanoidDimensions Dimensions { get; private set; }
        public int AnatomySeed => _anatomy.BirthSeed;
        public float SampledDevelopmentDays => _sampledAge;
        public bool Walking { get; private set; }
        public bool LeftSupport { get; private set; }
        public bool RightSupport { get; private set; }
        public float LastDisplacementMetres { get; private set; }

        internal sealed class Limb
        {
            public bool Arm;
            public float Side;
            public Transform Root, Hinge, End, Grip, FirstMesh, SecondMesh, EndMesh;
            public Transform[] Digits;
            public Transform Sole;
        }

        internal void BindAnatomy(HumanoidAnatomy anatomy, Transform pelvis, Transform chest, Transform neck,
            Transform head, Transform torsoMesh, Transform neckMesh)
        {
            _anatomy = anatomy;
            _pelvis = pelvis;
            _chest = chest;
            _neck = neck;
            _head = head;
            _torsoMesh = torsoMesh;
            _neckMesh = neckMesh;
        }

        internal void AddLimb(Limb limb) => _limbs.Add(limb);

        internal void BindEarlyClothes(GameObject infant, GameObject toddler)
        {
            _infantClothes = infant;
            _toddlerClothes = toddler;
        }

        internal void ShowEarlyClothes(bool living)
        {
            if (_infantClothes == null) return;
            bool infant = living && _sampledAge < WorldSimulation.AgeOf(LifeStage.Toddler);
            bool toddler = living && !infant && _sampledAge < WorldSimulation.AgeOf(LifeStage.Child);
            if (_infantClothes.activeSelf != infant) _infantClothes.SetActive(infant);
            if (_toddlerClothes.activeSelf != toddler) _toddlerClothes.SetActive(toddler);
        }

        /// <summary>View-only sampling. The kernel owns age and the anatomy curve.</summary>
        public void ApplyDevelopmentAge(float developmentDays)
        {
            float age = Mathf.Floor(Mathf.Clamp(developmentDays, 0f, HumanoidAnatomy.AdultAgeDays) * 64f) / 64f;
            if (age == _sampledAge) return;
            _sampledAge = age;
            HumanoidDimensions d = _anatomy.AtAge(age);
            Dimensions = d;
            bool physicsDriven = GetComponent<EmbodimentDriver>() != null && _pelvis.GetComponent<Rigidbody>() != null;
            if (!physicsDriven)
            {
                _pelvis.localPosition = Vector3.up * d.PelvisHeight;
                _chest.localPosition = Vector3.up * (d.Torso * 0.82f);
                _neck.localPosition = Vector3.up * (d.Torso * 0.18f);
                _head.localPosition = Vector3.up * (d.Neck + d.Head * 0.5f);
            }
            _head.localScale = Vector3.one * (d.Head / 0.24f);
            _torsoMesh.localScale = new Vector3(d.ShoulderWidth, d.Torso, d.HipWidth);
            _neckMesh.localPosition = Vector3.up * (d.Neck * 0.5f);
            _neckMesh.localScale = new Vector3(d.Head * 0.42f, d.Neck * 0.5f, d.Head * 0.42f);
            if (_label != null && !physicsDriven)
            {
                Vector3 labelAt = _label.transform.localPosition;
                _label.transform.localPosition = new Vector3(labelAt.x, d.Height + 0.22f, 0f);
            }
            foreach (Limb limb in _limbs)
            {
                float first = limb.Arm ? d.UpperArm : d.Thigh;
                float second = limb.Arm ? d.Forearm : d.Shin;
                if (!physicsDriven)
                {
                    // Place shoulder pivots cleanly outside the torso capsule half-width so resting arms never clip the ribcage/waist.
                    float lateral = limb.Arm ? d.ShoulderWidth * 0.56f : d.HipWidth * 0.52f;
                    limb.Root.localPosition = Vector3.right * (limb.Side * lateral);
                    limb.Hinge.localPosition = Vector3.down * first;
                    limb.End.localPosition = Vector3.down * second;
                }
                ResizeCapsule(limb.FirstMesh, first, limb.Arm ? d.ShoulderWidth * 0.19f : d.HipWidth * 0.46f);
                ResizeCapsule(limb.SecondMesh, second, limb.Arm ? d.ShoulderWidth * 0.15f : d.HipWidth * 0.32f);
                if (limb.Arm)
                {
                    limb.EndMesh.localPosition = Vector3.down * (d.Hand * 0.5f);
                    limb.EndMesh.localScale = new Vector3(d.Hand * 0.58f, d.Hand, d.Hand * 0.44f);
                    limb.Grip.localPosition = limb.EndMesh.localPosition;
                    for (int i = 0; i < limb.Digits.Length; i++)
                    {
                        float x = limb.Side * (i - 2) * d.Hand * 0.11f;
                        limb.Digits[i].localPosition = new Vector3(x, -d.Hand * (i == 0 ? 0.48f : 0.86f), 0f);
                    }
                }
                else
                {
                    limb.EndMesh.localPosition = new Vector3(0f, -d.AnkleHeight * 0.5f, d.Foot * 0.24f);
                    limb.EndMesh.localScale = new Vector3(d.Foot * 0.47f, d.AnkleHeight, d.Foot);
                    limb.Sole.localPosition = new Vector3(0f, -d.AnkleHeight, d.Foot * 0.24f);
                }
            }
        }

        internal Vector3 AnatomicalJointOffset(string name)
        {
            HumanoidDimensions d = Dimensions;
            switch (name)
            {
                case "chest": return Vector3.up * (d.Torso * .82f);
                case "head": return Vector3.up * (d.Torso * .18f + d.Neck + d.Head * .5f);
            }
            foreach (Limb limb in _limbs)
            {
                if (limb.Root.name == name)
                    return Vector3.right * (limb.Side * (limb.Arm ? d.ShoulderWidth * .56f : d.HipWidth * .52f));
                if (limb.Hinge.name == name) return Vector3.down * (limb.Arm ? d.UpperArm : d.Thigh);
                if (limb.EndMesh.parent.name == name) return Vector3.down * (limb.Arm ? d.Forearm : d.Shin);
            }
            return Vector3.zero;
        }

        static void ResizeCapsule(Transform mesh, float length, float diameter)
        {
            mesh.localPosition = Vector3.down * (length * 0.5f);
            mesh.localScale = new Vector3(diameter, length * 0.5f, diameter);
        }

        public Transform RigPivot(string joint) => _pivots.TryGetValue(joint, out Transform pivot) ? pivot : null;

        public void Bind(Transform rootSpin, TextMesh label)
        {
            _rootSpin = rootSpin;
            _label = label;
        }

        public void SetPivot(string joint, Transform pivot)
        {
            _pivots[joint] = pivot;
        }

        public void Apply(float[] radians, float yawDegrees)
        {
            if (_rootSpin != null)
            {
                _rootSpin.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            }
            if (radians == null) return;
            for (int i = 0; i < radians.Length && i < JointNames.All.Length; i++)
            {
                SetJoint(JointNames.All[i], radians[i]);
            }
        }

        public void ApplyGroundedGait(float distance, float displacement, float yaw)
        {
            if (_leftHip == null)
            {
                _leftHip = RigPivot("leftHip"); _leftKnee = RigPivot("leftKnee"); _leftAnkle = RigPivot("leftAnkle");
                _rightHip = RigPivot("rightHip"); _rightKnee = RigPivot("rightKnee"); _rightAnkle = RigPivot("rightAnkle");
            }
            LastDisplacementMetres = displacement;
            Walking = displacement > 0.0001f;
            _rootSpin.localRotation = Quaternion.Euler(0f, yaw, 0f);
            _pelvis.localPosition = Vector3.up * GroundedGait.PelvisHeight(Dimensions, Walking);
            var left = GroundedGait.Sample(Dimensions, distance, Walking, true);
            var right = GroundedGait.Sample(Dimensions, distance, Walking, false);
            LeftSupport = left.Supports;
            RightSupport = right.Supports;
            SetLeg(_leftHip, _leftKnee, _leftAnkle, left);
            SetLeg(_rightHip, _rightKnee, _rightAnkle, right);
            if (Walking)
            {
                float stride = GroundedGait.Stride(Dimensions);
                float leftSwing = Mathf.Clamp(left.Forward / stride * 0.95f, -0.75f, 0.75f);
                float rightSwing = Mathf.Clamp(right.Forward / stride * 0.95f, -0.75f, 0.75f);
                SetShoulderAbducted("leftShoulder", leftSwing, -14f);
                SetShoulderAbducted("rightShoulder", rightSwing, 14f);
                SetJoint("leftElbow", -0.22f);
                SetJoint("rightElbow", -0.22f);
            }
            else
            {
                // Natural relaxed outward shoulder clearance at idle so arms never penetrate waist or skirt.
                SetShoulderAbducted("leftShoulder", -0.05f, -15f);
                SetShoulderAbducted("rightShoulder", -0.05f, 15f);
                SetJoint("leftElbow", -0.18f);
                SetJoint("rightElbow", -0.18f);
            }
        }

        internal void PlantFeet(Vector3 leftSole, Vector3 rightSole)
        {
            var leftSolePivot = RigPivot("leftSole");
            var rightSolePivot = RigPivot("rightSole");
            float extraReach = Mathf.Max(RequiredPelvisDrop(_leftHip, _leftAnkle, leftSolePivot, leftSole),
                RequiredPelvisDrop(_rightHip, _rightAnkle, rightSolePivot, rightSole));
            _pelvis.localPosition -= Vector3.up * Mathf.Min(.15f, extraReach);
            PlantFoot(_leftHip, _leftKnee, _leftAnkle, leftSolePivot, leftSole);
            PlantFoot(_rightHip, _rightKnee, _rightAnkle, rightSolePivot, rightSole);
        }

        float RequiredPelvisDrop(Transform hip, Transform ankle, Transform sole, Vector3 target)
        {
            if (hip == null || ankle == null || sole == null) return 0f;
            Vector3 span = hip.position - target + _rootSpin.rotation * ankle.InverseTransformPoint(sole.position);
            float legLength = Dimensions.Thigh + Dimensions.Shin - .002f;
            float reachableHeight = Mathf.Sqrt(Mathf.Max(0f, legLength * legLength - span.x * span.x - span.z * span.z));
            return Mathf.Max(0f, span.y - reachableHeight);
        }

        void PlantFoot(Transform hip, Transform knee, Transform ankle, Transform sole, Vector3 target)
        {
            if (hip == null || knee == null || ankle == null || sole == null) return;
            var upright = _rootSpin.rotation;
            Vector3 ankleTarget = target - upright * ankle.InverseTransformPoint(sole.position);
            Vector3 span = ankleTarget - hip.position;
            if (span.sqrMagnitude < .0001f) return;
            float thigh = Dimensions.Thigh, shin = Dimensions.Shin;
            float distance = Mathf.Clamp(span.magnitude, Mathf.Abs(thigh - shin) + .001f, thigh + shin - .001f);
            Vector3 along = span.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(_rootSpin.forward, along).normalized;
            float kneeAlong = (thigh * thigh + distance * distance - shin * shin) / (2f * distance);
            float kneeOut = Mathf.Sqrt(Mathf.Max(0f, thigh * thigh - kneeAlong * kneeAlong));
            Vector3 kneeTarget = hip.position + along * kneeAlong + bend * kneeOut;
            hip.rotation = Quaternion.FromToRotation(upright * Vector3.down, kneeTarget - hip.position) * upright;
            knee.rotation = Quaternion.FromToRotation(upright * Vector3.down, hip.position + along * distance - knee.position) * upright;
            ankle.rotation = upright;
        }

        public void SetShoulderAbducted(string joint, float pitchRad, float rollDeg, float yawDeg = 0f)
        {
            if (!_pivots.TryGetValue(joint, out Transform pivot) || pivot == null) return;
            float pitchDeg = Mathf.Clamp(pitchRad * Mathf.Rad2Deg, -115f, 55f);
            pivot.localRotation = Quaternion.Euler(pitchDeg, yawDeg, rollDeg);
        }

        static void SetLeg(Transform hip, Transform knee, Transform ankle, GroundedGait.Leg pose)
        {
            hip.localRotation = Quaternion.Euler(pose.Hip * Mathf.Rad2Deg, 0f, 0f);
            knee.localRotation = Quaternion.Euler(pose.Knee * Mathf.Rad2Deg, 0f, 0f);
            ankle.localRotation = Quaternion.Euler(pose.Ankle * Mathf.Rad2Deg, 0f, 0f);
        }

        public void ApplyHouseholdPose(Vector3? target, bool reach, bool seated, bool sleeping, float dt, float time)
            => ApplyHouseholdPose(target, reach, seated, sleeping, dt, time, -1f);

        public void ApplyHouseholdPose(Vector3? target, bool reach, bool seated, bool sleeping, float dt, float time,
            float seatSurfaceY, Vector3? handTarget = null, float handWeight = 1f)
        {
            float blend = 1f - Mathf.Exp(-8f * dt);
            _seatAmount = Mathf.Lerp(_seatAmount, seated ? 1f : 0f, blend);
            _sleepAmount = Mathf.Lerp(_sleepAmount, sleeping ? 1f : 0f, blend);
            if (!Walking)
            {
                float seatedHeight = seatSurfaceY > 0.05f ? seatSurfaceY + 0.055f : (Dimensions.AnkleHeight + Dimensions.Shin);
                _pelvis.localPosition = Vector3.up * Mathf.Lerp(Mathf.Lerp(_pelvis.localPosition.y, seatedHeight, _seatAmount), .09f, _sleepAmount);
                float bend = _seatAmount * (1f - _sleepAmount);
                _leftHip.localRotation = Quaternion.Slerp(_leftHip.localRotation, Quaternion.Euler(-86f, 0f, -5f), bend);
                _rightHip.localRotation = Quaternion.Slerp(_rightHip.localRotation, Quaternion.Euler(-86f, 0f, 5f), bend);
                _leftKnee.localRotation = Quaternion.Slerp(_leftKnee.localRotation, Quaternion.Euler(86f, 0f, 0f), bend);
                _rightKnee.localRotation = Quaternion.Slerp(_rightKnee.localRotation, Quaternion.Euler(86f, 0f, 0f), bend);
                if (_seatAmount > 0.2f && _sleepAmount < 0.2f)
                {
                    SetShoulderAbducted("leftShoulder", -0.26f, -15f);
                    SetShoulderAbducted("rightShoulder", -0.26f, 15f);
                    SetJoint("leftElbow", -0.68f);
                    SetJoint("rightElbow", -0.68f);
                }
            }
            _pelvis.localRotation = Quaternion.Euler(-88f * _sleepAmount, 0f, 0f);
            Quaternion head = Quaternion.identity;
            if (target.HasValue && !sleeping)
            {
                Vector3 aim = _head.parent.InverseTransformDirection(target.Value - _head.position);
                if (aim.sqrMagnitude > .0001f)
                {
                    float yaw = Mathf.Clamp(Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg, -58f, 58f);
                    float pitch = Mathf.Clamp(-Mathf.Atan2(aim.y, new Vector2(aim.x, aim.z).magnitude) * Mathf.Rad2Deg, -20f, 32f);
                    head = Quaternion.Euler(pitch, yaw, 0f);
                }
            }
            Vector3? reachPoint = handTarget ?? target;
            if (reach && !Walking && reachPoint.HasValue)
            {
                Transform shoulder = RigPivot("rightShoulder");
                Vector3 handAim = shoulder.parent.InverseTransformDirection(reachPoint.Value - shoulder.position);
                handAim.x = Mathf.Max(.04f, handAim.x);
                handAim.z = Mathf.Max(.08f, handAim.z);
                shoulder.localRotation = Quaternion.Slerp(shoulder.localRotation,
                    Quaternion.FromToRotation(Vector3.down, handAim.normalized), .72f * handWeight);
                SetJoint("rightElbow", Mathf.Lerp(-.18f, -.42f, handWeight));
            }
            _head.localRotation = Quaternion.Slerp(_head.localRotation, head, blend);
            float blinkTime = Mathf.Repeat(time + (AnatomySeed % 11) * .29f, 4.7f);
            float blink = sleeping ? .12f : blinkTime < .14f ? Mathf.Lerp(.12f, 1f, Mathf.Abs(blinkTime - .07f) / .07f) : 1f;
            RigPivot("leftEye").localScale = new Vector3(1f, blink, 1f);
            RigPivot("rightEye").localScale = new Vector3(1f, blink, 1f);
        }

        public void ApplyAgeGait(LocomotionSample sample)
        {
            Walking = sample.Traveling;
            if (_rootSpin != null)
                _rootSpin.localRotation = Quaternion.Euler(0f, sample.Yaw * Mathf.Rad2Deg, 0f);
            if (_pelvis != null)
            {
                float ground = 0f;
                Vector3 origin = transform.position + Vector3.up * 0.6f;
                if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 2.5f)) ground = hit.point.y;
                float hip = sample.HipHeight > 0.05f ? sample.HipHeight : Dimensions.PelvisHeight;
                if (sample.Gait == AgeGait.Crawl) hip *= 0.55f;
                _pelvis.localPosition = Vector3.up * Mathf.Max(0.08f, hip + ground - transform.position.y);
                float pitch = sample.Gait == AgeGait.Crawl ? 68f : sample.Breath * 35f;
                _pelvis.localRotation = Quaternion.Euler(pitch, 0f, sample.Gait == AgeGait.Cruise ? sample.Yaw * 8f : 0f);
            }
            if (_chest != null)
            {
                float breath = 1f + sample.Breath;
                _chest.localScale = new Vector3(1f, breath, 1f);
            }
            SetJoint("leftHip", sample.LeftHip);
            SetJoint("rightHip", sample.RightHip);
            SetJoint("leftKnee", sample.LeftKnee);
            SetJoint("rightKnee", sample.RightKnee);
            SetJoint("leftShoulder", sample.LeftShoulder);
            SetJoint("rightShoulder", sample.RightShoulder);
            if (_head != null)
                _head.localRotation = Quaternion.Euler(sample.HeadPitch * Mathf.Rad2Deg, sample.HeadYaw * Mathf.Rad2Deg, 0f);
        }

        public void ApplyBedPose(BedSlot bed, float settled, float yaw = 0f)
        {
            Walking = false;
            if (settled < 0f) settled = 0f;
            if (settled > 1f) settled = 1f;
            if (_rootSpin != null)
                _rootSpin.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (_pelvis != null)
            {
                float standH = Dimensions.PelvisHeight > 0.1f ? Dimensions.PelvisHeight : 0.85f;
                _pelvis.localPosition = Vector3.up * Mathf.Lerp(standH * 0.48f, 0.085f, settled);
                // The hips and legs settle along the mattress. The head tilt keeps the face toward the ceiling.
                _pelvis.localRotation = Quaternion.Euler(-90f * settled, 0f, bed.OnSide ? 24f * settled : 0f);
            }
            if (_neck != null) _neck.localRotation = Quaternion.identity;
            if (_head != null) _head.localRotation = Quaternion.Euler(14f * settled, 0f, 0f);
            SetJoint("leftHip", -.07f * settled);
            SetJoint("rightHip", -.07f * settled);
            SetJoint("leftKnee", .08f * settled);
            SetJoint("rightKnee", .08f * settled);
            SetJoint("leftAnkle", 0f);
            SetJoint("rightAnkle", 0f);
            SetShoulderAbducted("leftShoulder", -0.10f * settled, -14f);
            SetShoulderAbducted("rightShoulder", -0.10f * settled, 14f);
            SetJoint("leftElbow", -0.24f * settled);
            SetJoint("rightElbow", -0.24f * settled);
            Transform lEye = RigPivot("leftEye");
            Transform rEye = RigPivot("rightEye");
            if (lEye != null) lEye.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.12f, settled), 1f);
            if (rEye != null) rEye.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.12f, settled), 1f);
        }

        public void SetJoint(string joint, float radians)
        {
            Transform pivot;
            if (!_pivots.TryGetValue(joint, out pivot) || pivot == null) return;
            pivot.localRotation = Quaternion.Euler(radians * Mathf.Rad2Deg, 0f, 0f);
        }

        /// <summary>
        /// What another mind is allowed to perceive: bone angles, not animation parameters.
        /// </summary>
        public float[] Measure()
        {
            var angles = new float[JointNames.Count];
            for (int i = 0; i < JointNames.All.Length; i++)
            {
                Transform pivot;
                if (!_pivots.TryGetValue(JointNames.All[i], out pivot) || pivot == null) continue;
                float degrees = pivot.localEulerAngles.x;
                if (degrees > 180f) degrees -= 360f;
                angles[i] = degrees * Mathf.Deg2Rad;
            }
            return angles;
        }

        public void SetCaption(string text, Color color)
        {
            if (_label == null) return;
            _label.text = text;
            _label.color = color;
        }

    }

    public static class CharacterFactory
    {
        public static SegmentedBody Build(Transform parent, AppearanceProfile look, Material source,
            HumanoidAnatomy anatomy, float developmentDays)
        {
            var root = new GameObject(look.DisplayName);
            root.transform.SetParent(parent, false);
            var body = root.AddComponent<SegmentedBody>();
            body.PersonId = look.Id;
            body.IsLeader = look.IsLeader;

            var spin = new GameObject("Spin").transform;
            spin.SetParent(root.transform, false);
            body.Bind(spin, null);

            const float headR = 0.12f;
            Color skin = Hex(look.Skin);
            Color hair = Hex(look.Hair);
            Color cloth = Hex(look.Cloth);
            Color accent = Hex(look.Accent);

            Transform pelvis = Pivot(body, spin, "pelvis", Vector3.zero);
            Transform torso = Pivot(body, pelvis, "torso", Vector3.zero);
            Transform chest = Pivot(body, torso, "chest", Vector3.zero);
            Transform neck = Pivot(body, chest, "neck", Vector3.zero);
            Transform torsoGeometry = Pivot(body, torso, "torsoGeometry", Vector3.zero);
            Primitive(torsoGeometry, PrimitiveType.Capsule, source, cloth, Vector3.up * 0.51f,
                new Vector3(0.92f, 0.49f, 0.58f), 0, true);
            if (look.Outfit == "wrap" || look.Outfit == "robe")
            {
                Transform skirt = Primitive(torsoGeometry, PrimitiveType.Capsule, source, cloth,
                    new Vector3(0f, 0.16f, 0f), new Vector3(0.94f, 0.22f, 0.62f), 0);
                skirt.gameObject.AddComponent<SpringSway>().Bind(0.5f, 0.22f, true);
            }
            if (look.IsLeader)
            {
                Primitive(torsoGeometry, PrimitiveType.Capsule, source, accent, new Vector3(0f, 0.50f, -0.30f), new Vector3(0.72f, 0.5f, 0.08f), 0);
                Primitive(torsoGeometry, PrimitiveType.Capsule, source, accent, new Vector3(0f, 0.58f, 0.32f), new Vector3(0.22f, 0.36f, 0.08f), 0);
            }
            if (look.IsBaby)
            {
                var infant = new GameObject("Infant sleeper");
                infant.transform.SetParent(torsoGeometry, false);
                var toddler = new GameObject("Toddler overalls");
                toddler.transform.SetParent(torsoGeometry, false);
                Color seam = Color.Lerp(cloth, accent, .55f);
                Primitive(infant.transform, PrimitiveType.Capsule, source, cloth, new Vector3(0f, .49f, .04f),
                    new Vector3(.97f, .50f, .64f), 0);
                Primitive(infant.transform, PrimitiveType.Capsule, source, seam, new Vector3(0f, .49f, .36f),
                    new Vector3(.05f, .30f, .05f), 0);
                Transform bib = Primitive(toddler.transform, PrimitiveType.Capsule, source, seam, new Vector3(0f, .44f, .34f),
                    new Vector3(.42f, .28f, .06f), 0);
                bib.gameObject.AddComponent<SpringSway>().Bind(0.45f, 0.18f, true);
                foreach (float side in new[] { -.22f, .22f })
                    Primitive(toddler.transform, PrimitiveType.Capsule, source, seam, new Vector3(side, .70f, .31f),
                        new Vector3(.07f, .18f, .05f), 0);
                infant.SetActive(false);
                toddler.SetActive(false);
                body.BindEarlyClothes(infant, toddler);
            }

            Transform head = Pivot(body, neck, "head", Vector3.zero);
            Transform neckMesh = Primitive(neck, PrimitiveType.Capsule, source, skin, Vector3.zero, Vector3.one, 0, true);
            Primitive(head, PrimitiveType.Sphere, source, skin, Vector3.zero, Vector3.one * headR * 2f, 0, true);
            AddFace(body, head, source, skin, hair, headR, look);
            AddHair(head, source, hair, accent, headR, look);

            BuildLimb(body, chest, source, skin, cloth, "left", -1f, true);
            BuildLimb(body, chest, source, skin, cloth, "right", 1f, true);
            BuildLimb(body, pelvis, source, skin, cloth, "left", -1f, false);
            BuildLimb(body, pelvis, source, skin, cloth, "right", 1f, false);

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root.transform, false);
            float nameShift = look.Id == "mother" ? 0.28f : look.Id == "father" ? -0.28f : look.Id == "daughter" ? 0.16f : -0.16f;
            labelGo.transform.localPosition = new Vector3(nameShift, 2.15f, 0f);
            var label = labelGo.AddComponent<TextMesh>();
            label.text = look.IsLeader ? look.DisplayName + "  ★" : look.DisplayName;
            label.characterSize = 0.025f;
            label.fontSize = 64;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.color = look.IsLeader ? accent : Color.white;
            body.Bind(spin, label);

            body.BindAnatomy(anatomy, pelvis, chest, neck, head, torsoGeometry, neckMesh);
            body.ApplyDevelopmentAge(developmentDays);
            return body;
        }

        static void BuildLimb(SegmentedBody body, Transform parent, Material source, Color skin, Color cloth,
            string side, float sign, bool arm)
        {
            if (arm) parent = Pivot(body, parent, side + "Clavicle", Vector3.zero);
            Transform root = Pivot(body, parent, side + (arm ? "Shoulder" : "Hip"), Vector3.zero);
            Transform hinge = Pivot(body, root, side + (arm ? "Elbow" : "Knee"), Vector3.zero);
            Transform end = Pivot(body, hinge, side + (arm ? "Wrist" : "Ankle"), Vector3.zero);
            Transform tip = Pivot(body, end, side + (arm ? "Hand" : "Foot"), Vector3.zero);
            Transform[] palms = null;
            if (arm)
            {
                string[] digitNames = { "Thumb", "Index", "Middle", "Ring", "Little" };
                palms = new Transform[digitNames.Length];
                for (int i = 0; i < palms.Length; i++)
                    palms[i] = Pivot(body, tip, side + digitNames[i], Vector3.zero);
            }
            body.AddLimb(new SegmentedBody.Limb
            {
                Arm = arm, Side = sign, Root = root, Hinge = hinge, End = end,
                Digits = palms,
                Sole = arm ? null : Pivot(body, tip, side + "Sole", Vector3.zero),
                Grip = arm ? Pivot(body, tip, side + "Grip", Vector3.zero) : null,
                FirstMesh = Primitive(root, PrimitiveType.Capsule, source, cloth, Vector3.zero, Vector3.one, 0, true),
                SecondMesh = Primitive(hinge, PrimitiveType.Capsule, source, skin, Vector3.zero, Vector3.one, 0, true),
                EndMesh = Primitive(tip, PrimitiveType.Sphere, source,
                    arm ? skin : Hex("#3A3330"), Vector3.zero, Vector3.one, 0, true)
            });
        }

        static void AddFace(SegmentedBody body, Transform head, Material source, Color skin, Color hair, float headR, AppearanceProfile look)
        {
            Color eyeWhite = Hex("#F7F4EF");
            Color pupil = Hex("#1B1B1B");
            Color mouth = Hex("#8C3B4A");
            float z = headR * 0.78f;
            Pivot(body, head, "gaze", new Vector3(0f, headR * 0.12f, headR * 1.06f));
            Pivot(body, head, "leftEar", Vector3.left * headR);
            Pivot(body, head, "rightEar", Vector3.right * headR);
            Transform jaw = Pivot(body, head, "jaw", new Vector3(0f, -headR * 0.28f, z));
            Transform leftEye = Pivot(body, head, "leftEye", new Vector3(-headR * 0.32f, headR * 0.12f, z));
            Transform rightEye = Pivot(body, head, "rightEye", new Vector3(headR * 0.32f, headR * 0.12f, z));
            foreach (Transform eye in new[] { leftEye, rightEye })
            {
                Primitive(eye, PrimitiveType.Sphere, source, eyeWhite, Vector3.zero, Vector3.one * headR * 0.38f, 0);
                Primitive(eye, PrimitiveType.Sphere, source, pupil, Vector3.forward * (headR * 0.12f), Vector3.one * headR * 0.18f, 0);
            }
            Primitive(head, PrimitiveType.Capsule, source, hair, new Vector3(-headR * 0.32f, headR * 0.38f, z), new Vector3(headR * 0.16f, headR * 0.05f, headR * 0.08f), 0);
            Primitive(head, PrimitiveType.Capsule, source, hair, new Vector3(headR * 0.32f, headR * 0.38f, z), new Vector3(headR * 0.16f, headR * 0.05f, headR * 0.08f), 0);
            Primitive(jaw, PrimitiveType.Capsule, source, mouth, Vector3.zero, new Vector3(headR * 0.34f, headR * 0.07f, headR * 0.08f), 0);
            if (look.FacialHair == "short-beard")
            {
                Primitive(head, PrimitiveType.Sphere, source, hair, new Vector3(0f, -headR * 0.55f, z * 0.7f), new Vector3(headR * 0.7f, headR * 0.28f, headR * 0.35f), 0);
            }
        }

        static void AddHair(Transform head, Material source, Color hair, Color accent, float headR, AppearanceProfile look)
        {
            string style = look.HairStyle ?? "crop";
            if (style == "crown" || look.IsLeader)
            {
                for (int i = 0; i < 8; i++)
                {
                    float a = i / 8f * Mathf.PI * 2f;
                    var pos = new Vector3(Mathf.Cos(a) * headR * 0.95f, headR * 0.55f, Mathf.Sin(a) * headR * 0.95f);
                    Primitive(head, PrimitiveType.Sphere, source, accent, pos, Vector3.one * headR * 0.22f, 0);
                }
            }
            if (style == "long")
            {
                HairStrand(head, source, hair, new Vector3(0f, headR * 0.2f, -headR * 0.2f), new Vector3(headR * 1.35f, headR * 0.28f, headR * 0.9f));
                HairStrand(head, source, hair, new Vector3(-headR * 0.7f, -headR * 0.55f, -headR * 0.1f), new Vector3(headR * 0.22f, headR * 0.9f, headR * 0.22f));
                HairStrand(head, source, hair, new Vector3(headR * 0.7f, -headR * 0.55f, -headR * 0.1f), new Vector3(headR * 0.22f, headR * 0.9f, headR * 0.22f));
            }
            else if (style == "bob")
            {
                HairStrand(head, source, hair, new Vector3(0f, headR * 0.15f, 0f), new Vector3(headR * 1.9f, headR * 0.45f, headR * 1.9f));
            }
            else if (style == "bun")
            {
                Primitive(head, PrimitiveType.Sphere, source, hair, new Vector3(0f, headR * 1.05f, -headR * 0.1f), Vector3.one * headR * 0.7f, 0);
                HairStrand(head, source, hair, new Vector3(0f, headR * 0.45f, -headR * 0.15f), new Vector3(headR * 1.6f, headR * 0.28f, headR * 1.4f));
            }
            else if (style == "swept")
            {
                HairStrand(head, source, hair, new Vector3(headR * 0.15f, headR * 0.75f, 0f), new Vector3(headR * 1.4f, headR * 0.22f, headR * 1.2f));
            }
            else
            {
                HairStrand(head, source, hair, new Vector3(0f, headR * 0.72f, 0f), new Vector3(headR * 1.55f, headR * 0.26f, headR * 1.55f));
            }
        }

        static void HairStrand(Transform head, Material source, Color hair, Vector3 local, Vector3 scale)
        {
            Transform strand = Primitive(head, PrimitiveType.Capsule, source, hair, local, scale, 0);
            strand.gameObject.AddComponent<SpringSway>().Bind(0.5f, 0.18f, false);
        }

        static Transform Pivot(SegmentedBody body, Transform parent, string joint, Vector3 localPos)
        {
            var go = new GameObject(joint);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            body.SetPivot(joint, go.transform);
            return go.transform;
        }

        public static Transform Primitive(Transform parent, PrimitiveType type, Material source, Color color,
            Vector3 localPos, Vector3 localScale, int numericId, bool anatomyEnvelope = false, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = type.ToString();
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                if (keepCollider) collider.isTrigger = false;
                else if (anatomyEnvelope) collider.enabled = false;
                else
                {
                    collider.enabled = false;
                    Object.Destroy(collider);
                }
            }
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = MakeMaterial(source, color, numericId);
            return go.transform;
        }

        public static Material MakeMaterial(Material source, Color color, int numericId)
        {
            var mat = new Material(source);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_IdColor")) mat.SetColor("_IdColor", numericId <= 0 ? Color.black : IdColor(numericId));
            return mat;
        }

        public static Color IdColor(int id)
        {
            return new Color32((byte)(id & 255), (byte)((id >> 8) & 255), 1, 255);
        }

        public static Color Hex(string hex)
        {
            Color color;
            if (!ColorUtility.TryParseHtmlString(hex, out color)) color = Color.gray;
            return color;
        }
    }
}
