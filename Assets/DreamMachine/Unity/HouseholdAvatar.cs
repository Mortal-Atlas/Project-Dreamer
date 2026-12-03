using System.Collections.Generic;
using DreamMachine.Body;
using UniVRM10;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    // Private presentation driven by the same seeded skeleton as the procedural view.
    internal sealed class HouseholdAvatar
    {
        readonly SegmentedBody _body;
        readonly Transform _root, _spin, _sourcePelvis;
        readonly Vrm10Instance _vrm;
        readonly Vrm10Runtime _runtime;
        readonly Renderer[] _procedural;
        readonly Renderer[] _headRenderers;
        readonly Transform _leftEyeBone, _rightEyeBone;
        readonly Bone _hips, _spine, _chest, _neck, _head;
        readonly Chain _leftArm, _rightArm, _leftLeg, _rightLeg;
        readonly Vector3 _restHips;
        readonly Vector3 _rightPalm;
        readonly float _height, _ground;
        float _reachWeight, _mouthOpen, _animationTime;
        Vector3 _reachTarget, _lookDirection;
        bool? _visible;

        struct Bone
        {
            public Transform Source, Target;
            public Quaternion Rest;

            public Bone(Transform source, Transform target, Transform root)
            {
                Source = source;
                Target = target;
                Rest = target != null ? Quaternion.Inverse(root.rotation) * target.rotation : Quaternion.identity;
            }

            public void Rotate(Transform spin, Transform root)
            {
                if (Target != null) Target.rotation = root.rotation * Quaternion.Inverse(spin.rotation) * Source.rotation * Rest;
            }
        }

        sealed class Chain
        {
            public Bone Top, Mid, End;
            public Vector3 UpperDirection, LowerDirection, RestEnd;
            public float UpperLength, LowerLength, SoleHeight;
            readonly Quaternion _restEndLocal;

            public Chain(Bone top, Bone mid, Bone end, Transform root)
            {
                Top = top;
                Mid = mid;
                End = end;
                Vector3 upper = root.InverseTransformVector(mid.Target.position - top.Target.position);
                Vector3 lower = root.InverseTransformVector(end.Target.position - mid.Target.position);
                UpperLength = upper.magnitude;
                LowerLength = lower.magnitude;
                UpperDirection = upper.normalized;
                LowerDirection = lower.normalized;
                RestEnd = root.InverseTransformPoint(end.Target.position);
                _restEndLocal = end.Target.localRotation;
            }

            void Aim(Transform root, Vector3 upper, Vector3 lower)
            {
                Top.Target.rotation = root.rotation * Quaternion.FromToRotation(UpperDirection, upper) * Top.Rest;
                Mid.Target.rotation = root.rotation * Quaternion.FromToRotation(LowerDirection, lower) * Mid.Rest;
            }

            public void Follow(Transform spin, Transform root, float armSideSign = 0f, float minAbductionX = 0f)
            {
                Vector3 upper = spin.InverseTransformDirection(Mid.Source.position - Top.Source.position);
                Vector3 lower = spin.InverseTransformDirection(End.Source.position - Mid.Source.position);
                if (armSideSign != 0f && minAbductionX > 0f)
                {
                    // Enforce anatomical outward lateral clearance so VRoid upper arms and forearms never clip waist/chest/skirt.
                    if (upper.sqrMagnitude > 0.0001f)
                    {
                        Vector3 u = upper.normalized;
                        if (u.x * armSideSign < minAbductionX)
                        {
                            u.x = armSideSign * minAbductionX;
                            upper = u.normalized;
                        }
                    }
                    if (lower.sqrMagnitude > 0.0001f)
                    {
                        Vector3 l = lower.normalized;
                        if (l.x * armSideSign < minAbductionX * 0.65f && l.z < 0.25f)
                        {
                            l.x = armSideSign * (minAbductionX * 0.65f);
                            lower = l.normalized;
                        }
                    }
                }
                Aim(root, upper, lower);
                // Preserve the avatar's bind twist relative to the rotated forearm.
                End.Target.localRotation = _restEndLocal * End.Source.localRotation;
            }

            public void Ground(Transform spin, Transform root, float scale, float sourceAnkle, float ground)
            {
                Vector3 expressed = spin.InverseTransformPoint(End.Source.position);
                Vector3 target = new Vector3(RestEnd.x, ground + SoleHeight + (expressed.y - sourceAnkle) / scale,
                    RestEnd.z + expressed.z / scale);
                SolveLegLocal(spin, root, target);
            }

            public void GroundAtWorld(Transform spin, Transform root, Vector3 worldFootPoint, float ground)
            {
                Vector3 localFoot = root.InverseTransformPoint(worldFootPoint);
                Vector3 target = new Vector3(localFoot.x, Mathf.Max(ground + SoleHeight, localFoot.y + SoleHeight), localFoot.z);
                SolveLegLocal(spin, root, target);
            }

            void SolveLegLocal(Transform spin, Transform root, Vector3 target)
            {
                Vector3 hip = root.InverseTransformPoint(Top.Target.position);
                Vector3 toward = target - hip;
                float distance = Mathf.Clamp(toward.magnitude, Mathf.Abs(UpperLength - LowerLength) + .001f, UpperLength + LowerLength - .001f);
                Vector3 axis = toward.normalized;
                Vector3 bend = Vector3.ProjectOnPlane(Vector3.forward, axis).normalized;
                float along = (UpperLength * UpperLength + distance * distance - LowerLength * LowerLength) / (2f * distance);
                Vector3 knee = axis * along + bend * Mathf.Sqrt(Mathf.Max(0f, UpperLength * UpperLength - along * along));
                Aim(root, knee, axis * distance - knee);
                End.Rotate(spin, root);
            }

            public void Reach(Transform root, Vector3 wrist, Quaternion rotation, float armSideSign = 1f, bool cradleNaturalWrist = false)
            {
                Vector3 shoulder = root.InverseTransformPoint(Top.Target.position);
                Vector3 localWrist = root.InverseTransformPoint(wrist);
                // Clamp reach wrist cleanly outside torso cylinder so forearm/hand cannot cut through the chest or abdomen.
                float minForward = 0.16f;
                if (localWrist.z < minForward && Mathf.Abs(localWrist.x) < 0.22f)
                {
                    if (localWrist.z > -0.05f) localWrist.z = minForward;
                    else localWrist.x = armSideSign * Mathf.Max(0.24f, Mathf.Abs(localWrist.x));
                }
                Vector3 target = localWrist - shoulder;
                if (target.sqrMagnitude < .0001f) return;
                Vector3 axis = target.normalized;
                // Anatomical outward-and-back elbow pole prevents the elbow from ever folding inward through the ribcage.
                Vector3 preferredPole = new Vector3(armSideSign * 0.88f, -0.25f, -0.40f).normalized;
                Vector3 bend = Vector3.ProjectOnPlane(preferredPole, axis);
                if (bend.sqrMagnitude < .01f) bend = Vector3.ProjectOnPlane(Vector3.right * armSideSign, axis);
                bend.Normalize();
                float distance = Mathf.Clamp(target.magnitude, Mathf.Abs(UpperLength - LowerLength) + .001f, UpperLength + LowerLength - .002f);
                float along = (UpperLength * UpperLength + distance * distance - LowerLength * LowerLength) / (2f * distance);
                Vector3 elbow = axis * along + bend * Mathf.Sqrt(Mathf.Max(0f, UpperLength * UpperLength - along * along));
                Aim(root, elbow, axis * distance - elbow);
                if (cradleNaturalWrist)
                    End.Target.localRotation = _restEndLocal * Quaternion.Euler(0f, armSideSign * -18f, armSideSign * 14f);
                else
                    End.Target.rotation = rotation;
            }
        }

        public static HouseholdAvatar Load(SegmentedBody body)
        {
            string name = body.PersonId switch
            {
                "father" => "Merlin",
                "mother" => "Marie",
                "son" => "Arthur",
                "daughter" => "Alice",
                _ => null
            };
            if (name == null) return null;
            GameObject prefab = null;
#if UNITY_EDITOR
            string assetPath = "Assets/DreamMachineLocalAvatars/" + name + ".vrm";
            prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null && System.IO.File.Exists(System.IO.Path.Combine(Application.dataPath, "DreamMachineLocalAvatars", name + ".vrm")))
            {
                UnityEditor.AssetDatabase.ImportAsset(assetPath, UnityEditor.ImportAssetOptions.ForceUpdate);
                prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            }
#endif
            if (prefab == null) prefab = Resources.Load<GameObject>("DreamerLocalAvatars/" + name);
            if (prefab == null)
            {
                Debug.LogWarning("Local VRM avatar asset not loaded for " + name + " (" + body.PersonId + ").");
                return null;
            }
            var procedural = new List<Renderer>();
            foreach (var renderer in body.GetComponentsInChildren<Renderer>())
                if (!renderer.TryGetComponent<TextMesh>(out _)) procedural.Add(renderer);

            var model = Object.Instantiate(prefab, body.transform, false);
            model.name = name + " (local avatar)";
            var avatar = model.GetComponent<Vrm10Instance>();
            var animator = model.GetComponentInChildren<Animator>();
            if (avatar == null || animator == null || animator.avatar == null || !animator.avatar.isValid ||
                !animator.avatar.isHuman || model.GetComponentsInChildren<SkinnedMeshRenderer>().Length == 0)
            {
                Debug.LogWarning("Could not bind a skinned humanoid for " + body.PersonId);
                Object.Destroy(model);
                return null;
            }
            return new HouseholdAvatar(body, avatar, animator, procedural.ToArray());
        }

        HouseholdAvatar(SegmentedBody body, Vrm10Instance vrm, Animator animator, Renderer[] procedural)
        {
            _body = body;
            _vrm = vrm;
            _root = vrm.transform;
            _sourcePelvis = body.RigPivot("pelvis");
            _spin = _sourcePelvis.parent;
            _procedural = procedural;

            Bone Map(BodySegment segment, HumanBodyBones bone) =>
                new Bone(body.RigPivot(AnatomicalFrames.ProceduralPivot(segment)), animator.GetBoneTransform(bone), _root);
            _hips = Map(BodySegment.Pelvis, HumanBodyBones.Hips);
            _spine = Map(BodySegment.Torso, HumanBodyBones.Spine);
            _chest = new Bone(body.RigPivot("chest"), animator.GetBoneTransform(HumanBodyBones.Chest), _root);
            _neck = Map(BodySegment.Neck, HumanBodyBones.Neck);
            _head = Map(BodySegment.Head, HumanBodyBones.Head);
            _restHips = _root.InverseTransformPoint(_hips.Target.position);
            _leftLeg = new Chain(Map(BodySegment.LeftThigh, HumanBodyBones.LeftUpperLeg), Map(BodySegment.LeftShin, HumanBodyBones.LeftLowerLeg),
                Map(BodySegment.LeftFoot, HumanBodyBones.LeftFoot), _root);
            _rightLeg = new Chain(Map(BodySegment.RightThigh, HumanBodyBones.RightUpperLeg), Map(BodySegment.RightShin, HumanBodyBones.RightLowerLeg),
                Map(BodySegment.RightFoot, HumanBodyBones.RightFoot), _root);
            _leftArm = new Chain(Map(BodySegment.LeftUpperArm, HumanBodyBones.LeftUpperArm), Map(BodySegment.LeftForearm, HumanBodyBones.LeftLowerArm),
                Map(BodySegment.LeftHand, HumanBodyBones.LeftHand), _root);
            _rightArm = new Chain(Map(BodySegment.RightUpperArm, HumanBodyBones.RightUpperArm), Map(BodySegment.RightForearm, HumanBodyBones.RightLowerArm),
                Map(BodySegment.RightHand, HumanBodyBones.RightHand), _root);
            _leftEyeBone = animator.GetBoneTransform(HumanBodyBones.LeftEye);
            _rightEyeBone = animator.GetBoneTransform(HumanBodyBones.RightEye);
            var headRends = new List<Renderer>();
            foreach (var r in vrm.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("face") || n.Contains("hair") || n.Contains("head") || n.Contains("eye") || n.Contains("brow"))
                    headRends.Add(r);
            }
            _headRenderers = headRends.ToArray();
            var knuckle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            _rightPalm = knuckle == null ? Vector3.zero : _rightArm.End.Target.InverseTransformPoint(knuckle.position);
            (_ground, _height) = MeasureMesh();
            vrm.UpdateType = Vrm10Instance.UpdateTypes.None;
            vrm.LookAtTarget = null;
            _runtime = vrm.Runtime;
            animator.enabled = false;
        }

        public bool IsVisible => _visible == true && _vrm != null && _vrm.gameObject.activeSelf;
        public Vector3 HipsWorldPosition => _hips.Target != null ? _hips.Target.position : Vector3.zero;
        public Vector3 HeadWorldPosition => _head.Target != null ? _head.Target.position : Vector3.zero;
        public Vector3 LeftFootWorldPosition => _leftLeg != null && _leftLeg.End.Target != null ? _leftLeg.End.Target.position : Vector3.zero;
        public Vector3 RightFootWorldPosition => _rightLeg != null && _rightLeg.End.Target != null ? _rightLeg.End.Target.position : Vector3.zero;
        public Vector3 TorsoUpWorld => (_head.Target != null && _hips.Target != null) ? (_head.Target.position - _hips.Target.position).normalized : Vector3.up;

        public bool TryGetEyePose(out Vector3 position, out Quaternion rotation)
        {
            if (_leftEyeBone != null && _rightEyeBone != null)
            {
                position = (_leftEyeBone.position + _rightEyeBone.position) * 0.5f;
                Transform refHead = _head.Target != null ? _head.Target : _root;
                rotation = refHead.rotation;
                position += rotation * Vector3.forward * 0.03f;
                return true;
            }
            if (_head.Target != null)
            {
                rotation = _head.Target.rotation;
                position = _head.Target.position + rotation * new Vector3(0f, 0.04f, 0.09f);
                return true;
            }
            position = Vector3.zero;
            rotation = Quaternion.identity;
            return false;
        }

        public void SetSelfHeadVisible(bool visible)
        {
            if (_headRenderers == null) return;
            for (int i = 0; i < _headRenderers.Length; i++)
                if (_headRenderers[i] != null) _headRenderers[i].enabled = visible;
        }

        // Sample the actual bind-pose soles, including the shoes' offset below each foot bone.
        (float ground, float height) MeasureMesh()
        {
            float left = float.PositiveInfinity, right = float.PositiveInfinity, top = float.NegativeInfinity;
            var vertices = new List<Vector3>();
            var baked = new Mesh();
            foreach (var skin in _root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.BakeMesh(baked, useScale: true);
                baked.GetVertices(vertices);
                foreach (var vertex in vertices)
                {
                    Vector3 point = _root.InverseTransformPoint(skin.transform.TransformPoint(vertex));
                    top = Mathf.Max(top, point.y);
                    if (Mathf.Abs(point.x - _leftLeg.RestEnd.x) < Mathf.Abs(point.x - _rightLeg.RestEnd.x))
                        left = Mathf.Min(left, point.y);
                    else right = Mathf.Min(right, point.y);
                }
            }
            Object.Destroy(baked);
            float ground = Mathf.Min(left, right);
            _leftLeg.SoleHeight = _leftLeg.RestEnd.y - left;
            _rightLeg.SoleHeight = _rightLeg.RestEnd.y - right;
            return (ground, Mathf.Max(.1f, top - ground));
        }

        public void SetVisible(bool visible)
        {
            if (visible == _visible) return;
            _visible = visible;
            foreach (Renderer renderer in _procedural) renderer.enabled = !visible;
            _vrm.gameObject.SetActive(visible);
        }

        public void Follow(Vector3? attention, Vector3? contact, bool seated, bool sleeping, bool consuming, float time, float dt, MentorEmbodiment mentor = null)
        {
            var dimensions = _body.Dimensions;
            float scale = dimensions.Height / _height;
            _root.localScale = Vector3.one * scale;
            _root.localPosition = Vector3.up * (-_ground * scale);
            _root.rotation = _spin.rotation;
            float stand = GroundedGait.PelvisHeight(dimensions, false);
            float lift = (_sourcePelvis.localPosition.y - stand) / scale;
            float sleepRecline = mentor != null ? mentor.SleepReclineWeight : (sleeping ? 1f : 0f);
            float seatedWeight = mentor != null ? mentor.SeatedWeight : (seated ? 1f : 0f);
            float seatSurfY = mentor != null && mentor.ActiveSeatSurfaceY > 0.05f ? mentor.ActiveSeatSurfaceY : 0.40f;
            bool reaching = contact.HasValue && seatedWeight < 0.25f && sleepRecline < 0.1f && !sleeping && !_body.Walking;
            if (mentor != null)
            {
                _reachTarget = mentor.ReachTarget;
                _reachWeight = mentor.ReachWeight;
            }
            else
            {
                if (reaching)
                    _reachTarget = _reachWeight < .001f ? _rightArm.End.Target.position :
                        Vector3.MoveTowards(_reachTarget, contact.Value, 1.25f * dt);
                _reachWeight = Mathf.MoveTowards(_reachWeight, reaching ? 1f : 0f, 5f * dt);
            }
            _animationTime += dt;
            float mentorCrouch = mentor != null ? mentor.CrouchWeight : 0f;
            // Avoid double-subtracting crouch drop (MentorEmbodiment already lowers _sourcePelvis, which enters lift).
            float extraCrouch = mentor != null ? 0f : (_reachWeight * dimensions.Height * .26f) / scale;
            float standHipY = Mathf.Max(_ground + 0.34f, _restHips.y + lift - .004f - extraCrouch);
            float seatedHipY = _ground + (seatSurfY + 0.085f) / scale;
            float sleepHipY = _ground + 0.135f / scale;
            float hipY = Mathf.Lerp(Mathf.Lerp(standHipY, seatedHipY, seatedWeight), sleepHipY, sleepRecline);
            _hips.Target.position = _root.TransformPoint(new Vector3(_restHips.x, hipY, _restHips.z));
            _hips.Rotate(_spin, _root);
            _spine.Rotate(_spin, _root);
            float leanForwardDeg = (mentor != null ? 18f * mentorCrouch : 24f * _reachWeight) * (1f - sleepRecline);
            _spine.Target.rotation = Quaternion.AngleAxis(leanForwardDeg, _root.right) * _spine.Target.rotation;
            _chest.Rotate(_spin, _root);
            _neck.Rotate(_spin, _root);
            _head.Rotate(_spin, _root);
            if (sleepRecline > 0.05f && _head.Target != null)
            {
                // Tilt the face slightly toward the room while the head is supported by the pillow.
                _head.Target.rotation = Quaternion.AngleAxis(14f * sleepRecline, _root.right) * _head.Target.rotation;
            }
            // Enforce natural lateral shoulder abduction clearance on VRoid arms so hands/forearms never clip hips/waist/chest.
            float minAbduct = sleepRecline > 0.2f ? 0.16f : (seatedWeight > 0.3f ? 0.20f : 0.24f);
            _leftArm.Follow(_spin, _root, -1f, minAbduct);
            _rightArm.Follow(_spin, _root, 1f, minAbduct);
            bool holdingInfant = mentor != null && mentor.HoldWeight > 0.05f && sleepRecline < 0.1f && !sleeping;
            if (holdingInfant)
            {
                float hw = mentor.HoldWeight;
                Vector3 curLeft = _leftArm.End.Target.position;
                Vector3 curRight = _rightArm.End.Target.position;
                Vector3 leftGoal = Vector3.Lerp(curLeft, mentor.LeftHandSupportWorld, hw);
                Vector3 rightGoal = Vector3.Lerp(curRight, mentor.RightHandSupportWorld, hw);
                _leftArm.Reach(_root, leftGoal, Quaternion.identity, -1f, cradleNaturalWrist: true);
                _rightArm.Reach(_root, rightGoal, Quaternion.identity, 1f, cradleNaturalWrist: true);
            }
            else if (_reachWeight > .001f)
            {
                Transform wrist = _rightArm.End.Target;
                Vector3 palm = wrist.TransformPoint(_rightPalm);
                Vector3 intent = _reachTarget - _rightArm.Top.Target.position;
                Quaternion pose = wrist.rotation;
                if (_rightPalm.sqrMagnitude > .0001f && intent.sqrMagnitude > .0001f)
                    pose = Quaternion.Slerp(pose, Quaternion.FromToRotation(wrist.TransformDirection(_rightPalm), intent) * pose, _reachWeight);
                Vector3 goal = Vector3.Lerp(palm, _reachTarget, _reachWeight) - pose * (_rightPalm * scale);
                // Keep reaching right hand/forearm outside the avatar's own torso core cylinder.
                Vector3 localGoal = _root.InverseTransformPoint(goal);
                float minLat = 0.20f / Mathf.Max(0.4f, scale);
                float minFwd = 0.26f / Mathf.Max(0.4f, scale);
                if (localGoal.x < minLat && localGoal.z < minFwd)
                {
                    localGoal.x = Mathf.Max(localGoal.x, minLat);
                    localGoal.z = Mathf.Max(localGoal.z, minFwd);
                    goal = _root.TransformPoint(localGoal);
                }
                _rightArm.Reach(_root, goal, pose, 1f);
            }
            if (sleepRecline > 0.15f || sleeping)
            {
                _leftLeg.Follow(_spin, _root);
                _rightLeg.Follow(_spin, _root);
            }
            else if (mentor != null)
            {
                // World-locked stance foot IK keeps VRoid shoes planted flush on the floor (walking, idle, or sitting).
                _leftLeg.GroundAtWorld(_spin, _root, mentor.LeftPlantWorld, _ground);
                _rightLeg.GroundAtWorld(_spin, _root, mentor.RightPlantWorld, _ground);
            }
            else if (seated)
            {
                _leftLeg.Follow(_spin, _root);
                _rightLeg.Follow(_spin, _root);
            }
            else if (_sourcePelvis.localPosition.y < stand * .9f)
            {
                _leftLeg.Follow(_spin, _root);
                _rightLeg.Follow(_spin, _root);
            }
            else
            {
                _leftLeg.Ground(_spin, _root, scale, dimensions.AnkleHeight, _ground);
                _rightLeg.Ground(_spin, _root, scale, dimensions.AnkleHeight, _ground);
            }
            Vector3 look = attention.HasValue && !sleeping && sleepRecline < .25f
                ? (attention.Value - _head.Target.position).normalized : _head.Target.forward;
            if (_lookDirection.sqrMagnitude < .01f) _lookDirection = _head.Target.forward;
            _lookDirection = Vector3.RotateTowards(_lookDirection, look, 2.5f * dt, 0f);
            _runtime.LookAt.LookAtInput = new LookAtInput { WorldPosition = _head.Target.position + _lookDirection * 2f };
            float openness = _body.RigPivot("leftEye").localScale.y;
            float blinkVal = Mathf.Clamp01((1f - openness) / .88f);
            if (sleepRecline > 0.25f || sleeping) blinkVal = Mathf.Max(blinkVal, Mathf.Clamp01(sleepRecline));
            _runtime.Expression.SetWeight(ExpressionKey.Blink, blinkVal);
            _mouthOpen = Mathf.MoveTowards(_mouthOpen,
                consuming ? .18f + .12f * Mathf.Sin(14f * _animationTime) : 0f, 3f * dt);
            _runtime.Expression.SetWeight(ExpressionKey.Aa, _mouthOpen);
            if (mentor != null)
                _runtime.Expression.SetWeight(ExpressionKey.Happy, sleepRecline > 0.25f ? 0f : Mathf.Max(mentor.GestureWeight * 0.25f, mentor.HoldWeight * 0.45f));
            _runtime.Process();
        }

        /// <summary>
        /// Measures actual VRoid skinned-skeleton arm clearance from the torso core (hips-to-chest segment).
        /// Positive clearance confirms VRoid arms/elbows/hands are not penetrating the avatar's own torso.
        /// </summary>
        public float MeasureMinArmTorsoClearanceM()
        {
            if (_hips.Target == null || _chest.Target == null) return 0f;
            Vector3 a = _hips.Target.position;
            Vector3 b = _chest.Target.position;
            float torsoCoreRadius = _body != null ? _body.Dimensions.ShoulderWidth * 0.28f : 0.11f;
            Transform[] bones = { _leftArm.Mid.Target, _rightArm.Mid.Target, _leftArm.End.Target, _rightArm.End.Target };
            float minClear = float.MaxValue;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                Vector3 ab = b - a;
                float lenSq = Mathf.Max(0.0001f, ab.sqrMagnitude);
                float u = Mathf.Clamp01(Vector3.Dot(bones[i].position - a, ab) / lenSq);
                Vector3 closest = a + ab * u;
                float clear = Vector3.Distance(bones[i].position, closest) - torsoCoreRadius;
                if (clear < minClear) minClear = clear;
            }
            return minClear == float.MaxValue ? 0f : minClear;
        }
    }
}
