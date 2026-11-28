using System.Numerics;

namespace DreamMachine.Body
{
    public enum TouchReceptor : byte { RightThumbPad, RightIndexPad, LeftSole, RightSole, PelvisSurface, TorsoSurface }

    public readonly struct AnatomicalTouch
    {
        public readonly string Individual;
        public readonly int Tick;
        public readonly TouchReceptor Receptor;
        public readonly BodySegment Segment;
        public readonly Vector3 LocalPoint;
        public readonly float NormalForce, TangentialForce, ContactSeconds, WindowSeconds;
        public readonly float? SlipSpeed, CalibrationUncertainty;

        public AnatomicalTouch(string individual, int tick, TouchReceptor receptor, BodySegment segment, Vector3 localPoint,
            float normalForce, float tangentialForce, float contactSeconds, float windowSeconds, float? slipSpeed,
            float? calibrationUncertainty)
        {
            Individual = individual; Tick = tick; Receptor = receptor; Segment = segment; LocalPoint = localPoint;
            NormalForce = normalForce; TangentialForce = tangentialForce; ContactSeconds = contactSeconds;
            WindowSeconds = windowSeconds; SlipSpeed = slipSpeed; CalibrationUncertainty = calibrationUncertainty;
        }
    }
}
