using System.Numerics;

namespace DreamMachine.Body
{
    public readonly struct AnatomicalFrame
    {
        public readonly BodySegment Segment;
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;

        public AnatomicalFrame(BodySegment segment, Vector3 position, Quaternion rotation)
        { Segment = segment; Position = position; Rotation = rotation; }
    }

    public static class AnatomicalFrames
    {
        public static string ProceduralPivot(BodySegment segment) => segment switch
        {
            BodySegment.Pelvis => "pelvis", BodySegment.Torso => "torso", BodySegment.Neck => "neck", BodySegment.Head => "head",
            BodySegment.LeftUpperArm => "leftShoulder", BodySegment.LeftForearm => "leftElbow", BodySegment.LeftHand => "leftWrist",
            BodySegment.RightUpperArm => "rightShoulder", BodySegment.RightForearm => "rightElbow", BodySegment.RightHand => "rightWrist",
            BodySegment.LeftThigh => "leftHip", BodySegment.LeftShin => "leftKnee", BodySegment.LeftFoot => "leftAnkle",
            BodySegment.RightThigh => "rightHip", BodySegment.RightShin => "rightKnee", BodySegment.RightFoot => "rightAnkle",
            _ => null
        };
    }
}
