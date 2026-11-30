namespace DreamMachine.Body
{
    /// <summary>
    /// Video or MediaPipe pose teacher. Writes perceived joint radians only.
    /// No decoder, reward, or parent state lives behind this stub.
    /// </summary>
    public interface IPoseTeacher
    {
        /// <summary>Write <see cref="JointNames.Count"/> radians in joint order. Return false when no frame is available.</summary>
        bool TryCopyObservedPose(float[] destination);
    }

    public sealed class UnavailablePoseTeacher : IPoseTeacher
    {
        public bool TryCopyObservedPose(float[] destination) => false;
    }

    /// <summary>Where an NPC may later attach a physics joint. The offset is a fraction along the bone from joint to end.</summary>
    public readonly struct GrabSite
    {
        public readonly ProceduralBone Bone;
        public readonly float Along;

        public GrabSite(ProceduralBone bone, float along)
        {
            Bone = bone;
            Along = along;
        }
    }

    public interface IGrabAnchor
    {
        GrabSite Site { get; }
    }

    public sealed class FixedGrabAnchor : IGrabAnchor
    {
        public GrabSite Site { get; }
        public FixedGrabAnchor(GrabSite site) { Site = site; }
    }

    public static class GrabSites
    {
        public static readonly GrabSite Torso = new GrabSite(ProceduralBone.Spine, 0.5f);
        public static readonly GrabSite LeftHand = new GrabSite(ProceduralBone.LeftHand, 1f);
        public static readonly GrabSite RightHand = new GrabSite(ProceduralBone.RightHand, 1f);
        public static readonly GrabSite HeadSupport = new GrabSite(ProceduralBone.Head, 0.35f);
    }

    /// <summary>Limb proprioception feed. Effort stays empty until muscles exist. Senses do not call this yet.</summary>
    public interface ILimbSense
    {
        void CopyLimbState(float[] angles, float[] effort);
    }
}
