using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Draws kernel bone joints as child transforms. Does not step the sim or size the body.
    /// When a VRM is attached, spring-bone and cloth colliders must reuse BodyClearance capsules.
    /// </summary>
    public sealed class ProceduralRigView : MonoBehaviour
    {
        Transform[] _bones;
        Rigidbody _body;

        public void Show(ProceduralMotor motor)
        {
            if (motor == null) return;
            EnsureBones();
            for (int i = 0; i < ProceduralRig.BoneCount; i++)
                _bones[i].localPosition = new Vector3(-motor.JointZ[i], motor.JointY[i], motor.JointX[i]);
            if (_body != null)
            {
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
                _body.linearDamping = 0f;
            }
        }

        void EnsureBones()
        {
            if (_bones != null) return;
            _bones = new Transform[ProceduralRig.BoneCount];
            for (int i = 0; i < _bones.Length; i++)
            {
                var marker = new GameObject("proc-" + ProceduralRig.Names[i]);
                marker.transform.SetParent(transform, false);
                _bones[i] = marker.transform;
            }
            _body = GetComponent<Rigidbody>();
        }
    }
}
