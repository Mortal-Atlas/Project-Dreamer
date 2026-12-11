using System;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    // Anatomical shoulder pitch and elbow flexion in radians, with one normalized cycle per clip.
    // Keeping the reference in joint space allows the existing grounded rig and VRM IK to share it.
    internal sealed class MentorMotionLibrary
    {
        [Serializable]
        sealed class Clip
        {
            public string name;
            public float seconds;
            public float[] frames;

            public Vector4 Sample(float phase)
            {
                int count = frames.Length / 4;
                float index = Mathf.Repeat(phase, 1f) * count;
                int a = (int)index % count;
                int b = (a + 1) % count;
                return Vector4.Lerp(Frame(a), Frame(b), index - (int)index);
            }

            Vector4 Frame(int i) => new Vector4(frames[4 * i], frames[4 * i + 1], frames[4 * i + 2], frames[4 * i + 3]);
        }

        [Serializable]
        sealed class Data
        {
            public Clip[] clips;
        }

        static MentorMotionLibrary _shared;
        static bool _attemptedLoad;
        readonly Clip _walk, _jog, _talk;

        MentorMotionLibrary(Clip walk, Clip jog, Clip talk)
        {
            _walk = walk;
            _jog = jog;
            _talk = talk;
        }

        internal static MentorMotionLibrary Shared
        {
            get
            {
                if (_attemptedLoad) return _shared;
                _attemptedLoad = true;
                var asset = Resources.Load<TextAsset>("mentor_motion");
                if (asset == null) return null;
                var data = JsonUtility.FromJson<Data>(asset.text);
                if (data?.clips == null) return null;
                Clip Find(string name) => Array.Find(data.clips, c => c != null && c.name == name &&
                    c.seconds > 0f && c.frames != null && c.frames.Length >= 8 && c.frames.Length % 4 == 0);
                var walk = Find("Walk_Loop");
                var jog = Find("Jog_Fwd_Loop");
                var talk = Find("Idle_Talking_Loop");
                if (walk != null && jog != null && talk != null)
                    _shared = new MentorMotionLibrary(walk, jog, talk);
                return _shared;
            }
        }

        internal Vector4 Sample(float gaitPhase, float speed, float poseSeconds, float talkWeight)
        {
            Vector4 idle = new Vector4(-.05f, -.18f, -.05f, -.18f);
            Vector4 locomotion = Vector4.Lerp(_walk.Sample(gaitPhase), _jog.Sample(gaitPhase),
                Mathf.InverseLerp(1.05f, 1.85f, speed));
            Vector4 moving = Vector4.Lerp(idle, locomotion, Mathf.InverseLerp(.04f, .65f, speed));
            return Vector4.Lerp(moving, _talk.Sample(poseSeconds / _talk.seconds), talkWeight * .6f);
        }
    }
}
