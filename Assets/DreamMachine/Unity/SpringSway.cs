using UnityEngine;

namespace DreamMachine.UnityBridge
{
    /// <summary>
    /// Lightweight stand-in for spring bones. Drag and gravity stay inside the VISUALS.md ranges.
    /// </summary>
    public sealed class SpringSway : MonoBehaviour
    {
        float _drag = 0.5f;
        float _gravity = 0.18f;
        bool _cloth;
        Vector3 _rest;
        Vector3 _velocity;
        bool _ready;

        public void Bind(float drag, float gravity, bool cloth)
        {
            if (drag < 0.4f) drag = 0.4f;
            if (drag > 0.6f) drag = 0.6f;
            if (gravity < 0.1f) gravity = 0.1f;
            if (gravity > 0.3f) gravity = 0.3f;
            _drag = drag;
            _gravity = gravity;
            _cloth = cloth;
        }

        void LateUpdate()
        {
            if (!_ready)
            {
                _rest = transform.localPosition;
                _ready = true;
            }
            float hang = _cloth ? 0.08f : 0.045f;
            Vector3 target = _rest + Vector3.down * (_gravity * hang);
            _velocity += (target - transform.localPosition) * (1f - _drag);
            _velocity *= _drag;
            if (_velocity.sqrMagnitude > 0.04f) _velocity *= 0.5f;
            transform.localPosition += _velocity;
        }
    }
}
