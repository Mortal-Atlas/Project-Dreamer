using System;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>Transfers pigment only where the moving tool tip touches the assigned sheet in PhysX.</summary>
    public sealed class NativeDrawingTool : MonoBehaviour
    {
        BoxCollider _paper;
        SphereCollider _tip;
        HouseholdPropContact _grip;
        Func<float, float, float, bool> _deposit;
        Rigidbody _body;
        bool _continuousContact;
        Vector3 _lastPoint;

        public Vector3 TipPosition => _tip.bounds.center;

        public void Configure(BoxCollider paper, SphereCollider tip, Func<float, float, float, bool> deposit,
            HouseholdPropContact grippableTool = null)
        {
            _paper = paper;
            _tip = tip;
            _deposit = deposit;
            _grip = grippableTool;
            _body = GetComponent<Rigidbody>();
            _continuousContact = false;
        }

        void OnCollisionEnter(Collision collision) => SampleContact(collision);
        void OnCollisionStay(Collision collision) => SampleContact(collision);
        void OnCollisionExit(Collision collision)
        {
            if (collision.collider == _paper) _continuousContact = false;
        }

        void SampleContact(Collision collision)
        {
            if (collision.collider != _paper || _tip == null || _deposit == null ||
                (_grip != null && _grip.AttachmentIdentity == 0)) return;
            var surface = _paper.transform;
            float force = Vector3.Dot(collision.impulse, surface.up) / Time.fixedDeltaTime;
            if (force < .025f) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                if (contact.thisCollider != _tip || Vector3.Dot(contact.normal, surface.up) < .65f) continue;
                Vector3 local = surface.InverseTransformPoint(contact.point) - _paper.center;
                float x = local.x / _paper.size.x + .5f;
                float y = local.z / _paper.size.z + .5f;
                if (x < 0f || x > 1f || y < 0f || y > 1f) continue;
                if (!_continuousContact) _lastPoint = contact.point;
                _continuousContact = true;
                var travel = Vector3.ProjectOnPlane(contact.point - _lastPoint, surface.up);
                var velocity = Vector3.ProjectOnPlane(_body.GetPointVelocity(contact.point), surface.up);
                if (travel.sqrMagnitude < .0000014f || velocity.sqrMagnitude < .0001f) return;
                if (_deposit(x, y, Mathf.Clamp(force / .65f, .12f, 1f))) _lastPoint = contact.point;
                return;
            }
        }
    }
}
