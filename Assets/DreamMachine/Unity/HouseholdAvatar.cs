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
        float _reachWeight;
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

            public void Follow(Transform spin, Transform root)
            {
                Aim(root, spin.InverseTransformDirection(Mid.Source.position - Top.Source.position),
                    spin.InverseTransformDirection(End.Source.position - Mid.Source.position));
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

            public void Reach(Transform root, Vector3 wrist, Quaternion rotation)
            {
                Vector3 shoulder = root.InverseTransformPoint(Top.Target.position);
                Vector3 target = root.InverseTransformPoint(wrist) - shoulder;
                if (target.sqrMagnitude < .0001f) return;
                Vector3 axis = target.normalized;
                Vector3 elbowSide = root.InverseTransformPoint(Mid.Target.position) - shoulder;
                Vector3 bend = Vector3.ProjectOnPlane(elbowSide, axis).normalized;
                if (bend.sqrMagnitude < .01f) bend = Vector3.ProjectOnPlane(Vector3.right, axis).normalized;
                float distance = Mathf.Clamp(target.magnitude, Mathf.Abs(UpperLength - LowerLength) + .001f, UpperLength + LowerLength - .002f);
                float along = (UpperLength * UpperLength + distance * distance - LowerLength * LowerLength) / (2f * distance);
                Vector3 elbow = axis * along + bend * Mathf.Sqrt(Mathf.Max(0f, UpperLength * UpperLength - along * along));
                Aim(root, elbow, axis * distance - elbow);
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
            bool reaching = contact.HasValue && !seated && !sleeping && !_body.Walking;
            _reachWeight = Mathf.MoveTowards(_reachWeight, reaching ? 1f : 0f, 5f * dt);
            float mentorCrouch = mentor != null ? mentor.CrouchWeight : 0f;
            float crouch = Mathf.Max(_reachWeight * dimensions.Height * .26f, mentorCrouch * dimensions.Height * .24f) / scale;
            // A few millimetres of flexion avoids straight-leg locking at the imported leg length.
            _hips.Target.position = _root.TransformPoint(_restHips + Vector3.up * (lift - .004f - crouch));
            _hips.Rotate(_spin, _root);
            _spine.Rotate(_spin, _root);
            _spine.Target.rotation = Quaternion.AngleAxis(24f * Mathf.Max(_reachWeight, mentorCrouch), _root.right) * _spine.Target.rotation;
            _chest.Rotate(_spin, _root);
            _neck.Rotate(_spin, _root);
            _head.Rotate(_spin, _root);
            _leftArm.Follow(_spin, _root);
            _rightArm.Follow(_spin, _root);
            if (reaching)
            {
                Transform wrist = _rightArm.End.Target;
                Vector3 palm = wrist.TransformPoint(_rightPalm);
                Vector3 intent = contact.Value - _rightArm.Top.Target.position;
                Quaternion pose = wrist.rotation;
                if (_rightPalm.sqrMagnitude > .0001f && intent.sqrMagnitude > .0001f)
                    pose = Quaternion.Slerp(pose, Quaternion.FromToRotation(wrist.TransformDirection(_rightPalm), intent) * pose, _reachWeight);
                Vector3 goal = Vector3.Lerp(palm, contact.Value, _reachWeight) - pose * (_rightPalm * scale);
                _rightArm.Reach(_root, goal, pose);
            }
            if (sleeping || seated)
            {
                _leftLeg.Follow(_spin, _root);
                _rightLeg.Follow(_spin, _root);
            }
            else if (mentor != null)
            {
                // World-locked stance foot IK keeps VRoid shoes planted flush on the floor with zero sliding.
                _leftLeg.GroundAtWorld(_spin, _root, mentor.LeftPlantWorld, _ground);
                _rightLeg.GroundAtWorld(_spin, _root, mentor.RightPlantWorld, _ground);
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
            if (attention.HasValue && !sleeping)
                _runtime.LookAt.LookAtInput = new LookAtInput { WorldPosition = attention.Value };
            else
                _runtime.LookAt.SetYawPitchManually(0f, 0f);
            float openness = _body.RigPivot("leftEye").localScale.y;
            _runtime.Expression.SetWeight(ExpressionKey.Blink, Mathf.Clamp01((1f - openness) / .88f));
            _runtime.Expression.SetWeight(ExpressionKey.Aa, consuming ? .18f + .12f * Mathf.Sin(14f * time) : 0f);
            if (mentor != null)
                _runtime.Expression.SetWeight(ExpressionKey.Happy, mentor.GestureWeight * 0.25f);
            _runtime.Process();
        }
    }
}
