using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public readonly struct ArmReachResult
    {
        public readonly bool Reachable;
        public readonly float Margin;
        public readonly Vector3 ShoulderEulerDeg;
        public readonly Vector3 ElbowEulerDeg;
        public readonly Vector3 WristEulerDeg;
        public readonly Vector3 ElbowWorld;
        public readonly float DistanceM;

        public ArmReachResult(bool reachable, float margin, Vector3 shoulderDeg, Vector3 elbowDeg,
            Vector3 wristDeg, Vector3 elbowWorld, float distanceM)
        {
            Reachable = reachable;
            Margin = margin;
            ShoulderEulerDeg = shoulderDeg;
            ElbowEulerDeg = elbowDeg;
            WristEulerDeg = wristDeg;
            ElbowWorld = elbowWorld;
            DistanceM = distanceM;
        }
    }

    public sealed partial class EmbodimentDriver
    {
        Vector3 _handGoal, _ikShoulderDeg, _ikElbowDeg, _ikWristDeg;
        int _workingHand = -1;
        float _reachWeight, _reachLockYawDeg;
        bool _swingBoost, _levelWrist, _hasReachIK;
        GraspPoint _leftPalm, _rightPalm;

        internal GraspPoint Palm(bool right) => right ? _rightPalm : _leftPalm;

        internal void OfferHandTarget(GraspPoint palm, Vector3 target, Rigidbody objectBody, float pressure,
            bool swingBoost = false, bool levelWrist = false)
        {
            if (_workingHand < 0 && _root != null)
            {
                Vector3 sp = new Vector3(_root.transform.up.x, 0f, _root.transform.up.z);
                _reachLockYawDeg = sp.sqrMagnitude > .01f ? Mathf.Atan2(sp.x, sp.z) * Mathf.Rad2Deg : _goalYawDeg;
            }
            _workingHand = palm == _rightPalm ? 8 : 5;
            _handGoal = target;
            _swingBoost = swingBoost;
            _levelWrist = levelWrist;
            palm.CloseOn(objectBody, pressure);
        }

        internal void StopHandTarget(GraspPoint palm)
        {
            palm?.Open();
            _workingHand = -1;
            _swingBoost = false;
            _levelWrist = false;
            _hasReachIK = false;
        }

        bool DrivesReachArm(int bone) => _workingHand >= 0 && bone >= _workingHand - 2 && bone <= _workingHand;

        public ArmReachResult EvaluateArmReach(bool right, Vector3 worldTarget, bool levelWrist = false)
        {
            if (_bones == null || _bones.Length <= 8 || _bones[1].Transform == null)
                return default;
            int shoulderIdx = right ? 6 : 3;
            Transform chest = _bones[1].Transform;
            Transform shoulder = _bones[shoulderIdx].Transform;
            if (shoulder == null) return default;

            float sideSign = right ? 1f : -1f;
            float l1 = _segmented != null && _segmented.Dimensions.Height > .2f
                ? _segmented.Dimensions.UpperArm : .18f * _scale;
            float l2 = _segmented != null && _segmented.Dimensions.Height > .2f
                ? _segmented.Dimensions.Forearm + _segmented.Dimensions.Hand * .45f : .18f * _scale;

            Vector3 p = chest.InverseTransformVector(worldTarget - shoulder.position);
            float rawDist = p.magnitude;
            float rMin = Mathf.Max(.05f, Mathf.Abs(l1 - l2) + .04f);
            float rMax = (l1 + l2) * .97f;
            float r = Mathf.Clamp(rawDist, rMin, rMax);

            float cosGamma = Mathf.Clamp((r * r - l1 * l1 - l2 * l2) / Mathf.Max(1e-5f, 2f * l1 * l2), -1f, 1f);
            float gammaDeg = Mathf.Clamp(Mathf.Acos(cosGamma) * Mathf.Rad2Deg, 0f, 88f);
            float gammaRad = gammaDeg * Mathf.Deg2Rad;
            float a = l1 + l2 * Mathf.Cos(gammaRad);
            float b = l2 * Mathf.Sin(gammaRad);

            float sinBetaRaw = (sideSign * p.x) / Mathf.Max(1e-4f, a);
            float maxSinBeta = Mathf.Sin(64f * Mathf.Deg2Rad);
            float sinBeta = Mathf.Clamp(sinBetaRaw, -maxSinBeta, maxSinBeta);
            float betaRad = Mathf.Asin(sinBeta);
            float betaDeg = betaRad * Mathf.Rad2Deg;
            float c = a * Mathf.Cos(betaRad);
            float alphaDeg = Mathf.DeltaAngle(0f, (Mathf.Atan2(p.z, -p.y) - Mathf.Atan2(b, c)) * Mathf.Rad2Deg);
            float floorMinAlpha = -30f;
            if (chest.forward.y > .4f && shoulder.position.y < l1 + .04f)
            {
                float maxSinFloor = Mathf.Clamp((shoulder.position.y - .015f) / Mathf.Max(.05f, l1), 0f, 1f);
                floorMinAlpha = -Mathf.Asin(maxSinFloor) * Mathf.Rad2Deg;
            }
            float alphaClamped = Mathf.Clamp(alphaDeg, floorMinAlpha, 94f);

            Vector3 shoulderDeg = new Vector3(-alphaClamped, 0f, sideSign * betaDeg);
            Vector3 elbowDeg = new Vector3(-gammaDeg, 0f, 0f);
            Quaternion shoulderWorld = chest.rotation * Quaternion.Euler(shoulderDeg);
            Quaternion forearmWorld = shoulderWorld * Quaternion.Euler(elbowDeg);
            Vector3 elbowWorld = shoulder.position + shoulderWorld * new Vector3(0f, -l1, 0f);

            Vector3 wristDeg = Vector3.zero;
            if (levelWrist)
            {
                Vector3 horizDir = Vector3.ProjectOnPlane(shoulderWorld * Vector3.down, Vector3.up);
                if (horizDir.sqrMagnitude < .001f)
                    horizDir = Vector3.ProjectOnPlane(forearmWorld * Vector3.down, Vector3.up);
                if (horizDir.sqrMagnitude > .001f)
                {
                    Quaternion flatWorld = Quaternion.LookRotation(Vector3.up, -horizDir.normalized);
                    Vector3 relEuler = (Quaternion.Inverse(forearmWorld) * flatWorld).eulerAngles;
                    wristDeg = new Vector3(
                        Mathf.Clamp(Mathf.DeltaAngle(0f, relEuler.x), -30f, 30f),
                        Mathf.Clamp(Mathf.DeltaAngle(0f, relEuler.y), -14f, 14f),
                        Mathf.Clamp(Mathf.DeltaAngle(0f, relEuler.z), -14f, 14f));
                }
            }

            bool reachable = rawDist >= rMin * .85f && rawDist <= rMax &&
                Mathf.Abs(sinBetaRaw) <= maxSinBeta && alphaDeg >= -35f && alphaDeg <= 95f &&
                sideSign * p.x >= -.05f && worldTarget.y >= .005f;
            float reachSlack = (rMax - rawDist) / Mathf.Max(1e-4f, rMax);
            float betaSlack = (64f - Mathf.Abs(Mathf.Asin(Mathf.Clamp(sinBetaRaw, -1f, 1f)) * Mathf.Rad2Deg)) / 64f;
            float alphaSlack = Mathf.Min(95f - alphaDeg, alphaDeg + 35f) / 95f;
            float margin = Mathf.Min(reachSlack, Mathf.Min(betaSlack, alphaSlack));
            return new ArmReachResult(reachable, margin, shoulderDeg, elbowDeg, wristDeg, elbowWorld, rawDist);
        }

        void TrySolveWorkingArmIK()
        {
            if (_workingHand < 0 || _heldByCaregiver || _sleeping)
            {
                _hasReachIK = false;
                return;
            }
            var sol = EvaluateArmReach(_workingHand == 8, _handGoal, _levelWrist);
            _ikShoulderDeg = sol.ShoulderEulerDeg;
            _ikElbowDeg = sol.ElbowEulerDeg;
            _ikWristDeg = sol.WristEulerDeg;
            _hasReachIK = true;
        }

        bool TryGetReachJointTarget(int boneIndex, out float wantX, out float wantY, out float wantZ)
        {
            wantX = wantY = wantZ = 0f;
            if (!_hasReachIK || _workingHand < 0) return false;
            if (boneIndex == _workingHand - 2)
            {
                wantX = _ikShoulderDeg.x; wantY = _ikShoulderDeg.y; wantZ = _ikShoulderDeg.z;
                return true;
            }
            if (boneIndex == _workingHand - 1)
            {
                wantX = _ikElbowDeg.x; wantY = _ikElbowDeg.y; wantZ = _ikElbowDeg.z;
                return true;
            }
            if (boneIndex == _workingHand)
            {
                wantX = _ikWristDeg.x; wantY = _ikWristDeg.y; wantZ = _ikWristDeg.z;
                return true;
            }
            return false;
        }

        void DriveHandReach()
        {
            if (_workingHand < 0 || _heldByCaregiver || _sleeping || !HasGroundContact) return;
            int hand = _workingHand;
            Rigidbody palm = _bones[hand].Body;
            if (palm == null) return;

            // Convert the desired palm displacement to torques about the shoulder
            // and elbow while 2-bone IK joint drives execute the primary posture.
            float armScale = Mathf.Clamp(_totalMass / 12f + .7f, 1f, 2.3f);
            float trimScale = _swingBoost ? 1f : .42f;
            float pullGain = (_swingBoost ? 160f : 110f) * Mathf.Sqrt(armScale);
            Vector3 point = _bones[hand].Transform.TransformPoint(_bones[hand].Capsule.center);
            Vector3 force = Vector3.ClampMagnitude((_handGoal - point) * pullGain
                - (palm.GetPointVelocity(point) - _bones[1].Body.linearVelocity) * (6f * armScale), (18f * trimScale) * armScale) * _reachWeight;
            Vector3 musclePull = force * (_swingBoost ? .70f : .45f);
            palm.AddForceAtPosition(musclePull, point, ForceMode.Force);
            _bones[1].Body.AddForce(-musclePull, ForceMode.Force);
            for (int i = hand - 2; i < hand; i++)
            {
                Rigidbody limb = _bones[i].Body;
                Rigidbody parent = _bones[_bones[i].ParentId].Body;
                Vector3 torque = Vector3.ClampMagnitude(Vector3.Cross(point - limb.position, force),
                    (i == hand - 2 ? 2.6f : 1.4f) * armScale * trimScale);
                limb.AddTorque(torque, ForceMode.Force);
                parent.AddTorque(-torque, ForceMode.Force);
            }
        }
    }
}
