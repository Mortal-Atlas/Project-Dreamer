using DreamMachine.Body;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Draws kernel bone joints as toon capsules. Does not step the sim or size the body.
    /// When a VRM is attached, spring-bone and cloth colliders must reuse BodyClearance capsules.
    /// </summary>
    public sealed class ProceduralRigView : MonoBehaviour
    {
        Transform[] _bones;
        Transform[] _caps;
        Rigidbody _body;
        Material _material;
        Color _color = new Color(0.75f, 0.62f, 0.48f);

        public void SetColor(Color color)
        {
            _color = color;
            if (_material == null) return;
            if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", color);
            if (_material.HasProperty("_Color")) _material.SetColor("_Color", color);
        }

        public void Show(ProceduralMotor motor)
        {
            if (motor == null) return;
            EnsureBones();
            for (int i = 0; i < ProceduralRig.BoneCount; i++)
            {
                Vector3 joint = new Vector3(-motor.JointZ[i], motor.JointY[i], motor.JointX[i]);
                Vector3 end = new Vector3(-motor.EndZ[i], motor.EndY[i], motor.EndX[i]);
                _bones[i].localPosition = joint;
                Vector3 span = end - joint;
                float length = span.magnitude;
                if (length < 0.001f) length = 0.001f;
                _caps[i].localPosition = joint + span * 0.5f;
                _caps[i].localRotation = Quaternion.FromToRotation(Vector3.up, span);
                float radius = BodyClearance.Radius(motor.Rig, i);
                if (radius < 0.004f) radius = 0.004f;
                _caps[i].localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
            }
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
            Shader shader = Shader.Find("DreamMachine/Toon");
            if (shader == null) shader = Shader.Find("DreamMachine/ColorUnlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            _material = new Material(shader);
            SetColor(_color);
            _bones = new Transform[ProceduralRig.BoneCount];
            _caps = new Transform[ProceduralRig.BoneCount];
            for (int i = 0; i < _bones.Length; i++)
            {
                var marker = new GameObject("proc-" + ProceduralRig.Names[i]);
                marker.transform.SetParent(transform, false);
                _bones[i] = marker.transform;
                var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                capsule.name = "skin-" + ProceduralRig.Names[i];
                var collider = capsule.GetComponent<Collider>();
                if (collider != null) Destroy(collider);
                capsule.transform.SetParent(transform, false);
                capsule.GetComponent<Renderer>().sharedMaterial = _material;
                _caps[i] = capsule.transform;
            }
            _body = GetComponent<Rigidbody>();
        }
    }
}
