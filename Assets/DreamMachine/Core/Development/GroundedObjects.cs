using System;
using System.Collections.Generic;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    [Flags]
    public enum ObjectSenses : byte { None = 0, Visual = 1, Touch = 2, Sound = 4 }
    public enum ObjectTrial : byte { KeepDroppedItem, LiftClearance, ResistAppliedImpulse }

    public readonly struct ObjectPercept
    {
        public readonly ObjectSenses Senses;
        public readonly SensoryFeatureCue Visual;
        public readonly float Recess, Yield, Resonance;

        public ObjectPercept(ObjectSenses senses, in SensoryFeatureCue visual, float recess, float yield, float resonance)
        {
            Senses = senses;
            Visual = (senses & ObjectSenses.Visual) != 0 ? visual : default;
            Recess = (senses & ObjectSenses.Visual) != 0 ? Bounded(recess) : 0f;
            Yield = (senses & ObjectSenses.Touch) != 0 ? Bounded(yield) : 0f;
            Resonance = (senses & ObjectSenses.Sound) != 0 ? Bounded(resonance) : 0f;
        }

        internal int FeatureBits => (Recess >= .42f ? 1 : 0) | (Yield >= .46f ? 2 : 0) |
            (Resonance >= .55f ? 4 : 0) | (Visual.Roundness >= .65f ? 8 : 0);

        static float Bounded(float value) => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;
    }

    /// <summary>A learner's working observation. Durable object evidence belongs to Library III.</summary>
    public sealed class GroundedObjectAttention
    {
        public int Focus { get; private set; } = -1;
        public int Samples { get; private set; }
        public int LastTick { get; private set; } = -1;
        public int Encoded { get; private set; }
        public int ObservedOutcomes { get; internal set; }
        public float LastPrediction { get; internal set; } = .5f;
        public float LastOutcomeError { get; internal set; }
        public float LastUncertainty { get; internal set; }
        public string RecalledEvidence { get; internal set; } = "";
        public string LastEvidence { get; internal set; } = "";
        public string LastTouchEvidence { get; internal set; } = "";
        public string LastEffectEvidence { get; internal set; } = "";
        internal int LastEncodedTick = -1;
        internal string LastTrialEvidence = "";
        public ObjectPercept Percept { get; internal set; }

        internal bool Attend(int track, int tick, in ObjectPercept percept, float alignment)
        {
            if (track < 0 || tick <= LastTick || !(alignment >= .55f) || percept.Senses == ObjectSenses.None) return false;
            if (Focus != track || tick - LastTick > 12)
            {
                Focus = track;
                Samples = 0;
            }
            LastTick = tick;
            Percept = percept;
            Samples = Math.Min(4, Samples + 1);
            if (Samples != 3) return false;
            Encoded++;
            LastEncodedTick = tick;
            return true;
        }

        public int ReinspectionTarget(int tick)
        {
            if (Samples < 3 || LastEncodedTick < 0 || tick - LastEncodedTick > 36 ||
                LastEvidence == LastTrialEvidence || (Percept.Senses & ObjectSenses.Visual) == 0) return -1;
            return Focus;
        }

        internal bool IsAttending(int track, int tick) => track == Focus && Samples >= 3 && tick - LastTick <= 12;

        internal void Maintain(int track, int tick)
        {
            if (tick > LastTick && IsAttending(track, tick)) LastTick = tick;
        }

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["focus"] = Focus, ["samples"] = Samples, ["tick"] = LastTick, ["encoded"] = Encoded,
            ["trials"] = ObservedOutcomes, ["prediction"] = LastPrediction, ["error"] = LastOutcomeError,
            ["uncertainty"] = LastUncertainty, ["recall"] = RecalledEvidence,
            ["encodedTick"] = LastEncodedTick, ["touchSource"] = LastTouchEvidence, ["effectSource"] = LastEffectEvidence,
            ["source"] = LastEvidence, ["lastTrial"] = LastTrialEvidence, ["senses"] = (int)Percept.Senses,
            ["visual"] = ExpressiveDevelopment.CueData(Percept.Visual),
            ["recess"] = Percept.Recess, ["yield"] = Percept.Yield, ["resonance"] = Percept.Resonance
        };

        internal static GroundedObjectAttention FromData(Dictionary<string, object> data) => new GroundedObjectAttention
        {
            Focus = MiniJson.AsInt(data["focus"]), Samples = MiniJson.AsInt(data["samples"]), LastTick = MiniJson.AsInt(data["tick"]),
            Encoded = MiniJson.AsInt(data["encoded"]), ObservedOutcomes = MiniJson.AsInt(data["trials"]),
            LastPrediction = MiniJson.AsFloat(data["prediction"]), LastOutcomeError = MiniJson.AsFloat(data["error"]),
            LastUncertainty = MiniJson.AsFloat(data["uncertainty"]), RecalledEvidence = MiniJson.AsString(data["recall"]),
            LastEncodedTick = data.TryGetValue("encodedTick", out var encodedTick) ? MiniJson.AsInt(encodedTick) : -1,
            LastTouchEvidence = data.TryGetValue("touchSource", out var touchSource) ? MiniJson.AsString(touchSource) : "",
            LastEffectEvidence = data.TryGetValue("effectSource", out var effectSource) ? MiniJson.AsString(effectSource) : "",
            LastTrialEvidence = MiniJson.AsString(data["lastTrial"]),
            LastEvidence = MiniJson.AsString(data["source"]), Percept = new ObjectPercept((ObjectSenses)MiniJson.AsInt(data["senses"]),
                ExpressiveDevelopment.ReadCue(data["visual"]), MiniJson.AsFloat(data["recess"]),
                MiniJson.AsFloat(data["yield"]), MiniJson.AsFloat(data["resonance"]))
        };
    }
}
