using System;
using System.Collections.Generic;
using System.Numerics;
using DreamMachine.Libraries;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    public enum SketchStage : byte { Observing, Imagining, Drawing, Revising, Completed, Abandoned }

    public readonly struct SketchMark
    {
        public readonly float X, Y, Pressure;
        public SketchMark(float x, float y, float pressure) { X = x; Y = y; Pressure = pressure; }
    }

    /// <summary>One learner's first drawing study. The artifact stores deposited marks, apart from the planned outline.</summary>
    public sealed class CreativeSketch
    {
        readonly List<SketchMark> _marks = new List<SketchMark>();
        readonly List<SketchMark> _nativeMarks = new List<SketchMark>();
        SensoryFeatureCue _first, _second;
        Vector2 _tip = new Vector2(.5f, .5f), _velocity;
        int _steps, _lastTick = -1;
        public string FirstSource { get; private set; } = "";
        public string SecondSource { get; private set; } = "";
        public SensoryFeatureCue Possibility { get; private set; }
        public SketchStage Stage { get; private set; }
        public int Revisions { get; private set; }
        public int ProposalTick { get; private set; } = -1;
        public float LastMotorError { get; private set; }
        public IReadOnlyList<SketchMark> Marks => _marks;
        public IReadOnlyList<SketchMark> NativeMarks => _nativeMarks;
        public bool HasEvidence => FirstSource.Length > 0;
        public string IdeaId => FormattableString.Invariant($"sketch:possibility:{ProposalTick}");

        internal bool DepositNativeMark(float x, float y, float pressure)
        {
            if (!(x >= 0f && x <= 1f && y >= 0f && y <= 1f && pressure > 0f) || _nativeMarks.Count >= 2048)
                return false;
            _nativeMarks.Add(new SketchMark(x, y, Math.Min(pressure, 1f)));
            return true;
        }

        internal void Observe(string record, in SensoryFeatureCue cue)
        {
            if (Stage != SketchStage.Observing) return;
            if (!HasEvidence)
            {
                FirstSource = record;
                _first = cue;
            }
            else if (FirstSource != record && _first.Similarity(cue) < .88f && SecondSource.Length == 0)
            {
                SecondSource = record;
                _second = cue;
            }
        }

        internal bool Propose(int tick, float curiosity, float energy, float valence, bool memoryAvailable, bool recombine)
        {
            if (Stage != SketchStage.Observing || !memoryAvailable || !recombine || SecondSource.Length == 0 ||
                curiosity < .30f || energy < .30f) return false;
            var first = LibraryTwo.RecombineVisualFeatures(_first, _second);
            var second = LibraryTwo.RecombineVisualFeatures(_second, _first);
            // Prefer a salient outline that can be executed with the current movement budget.
            float firstCost = .22f * (1f - _second.Roundness) * (1f - energy);
            float secondCost = .22f * (1f - _first.Roundness) * (1f - energy);
            float pleasant = Math.Clamp(.5f + valence, .1f, .9f);
            float firstScore = _second.VisualSalience + pleasant * _first.ColorG * .14f - firstCost;
            float secondScore = _first.VisualSalience + pleasant * _second.ColorG * .14f - secondCost;
            Possibility = firstScore >= secondScore ? first : second;
            ProposalTick = tick;
            Stage = SketchStage.Imagining;
            return true;
        }

        internal bool Step(int tick, float motorPrecision, bool paperPresent, bool canDraw)
        {
            if (_lastTick == tick || !paperPresent || !canDraw ||
                Stage is SketchStage.Observing or SketchStage.Completed or SketchStage.Abandoned) return false;
            _lastTick = tick;
            if (Stage == SketchStage.Imagining) Stage = SketchStage.Drawing;
            int duration = Stage == SketchStage.Revising ? 64 : 44;
            bool lifting = _steps < 7;
            float theta = (_steps - 7f) / (duration - 8f) * 2f * MathF.PI;
            float scale = .22f + .13f * Possibility.SizeBucket;
            float radiusX = scale;
            float radiusY = scale * (.68f + .3f * Possibility.Roundness);
            float power = .55f + .45f * Possibility.Roundness;
            if (lifting) theta = 0f;
            float x = SignedPower(MathF.Cos(theta), power) * radiusX;
            float y = SignedPower(MathF.Sin(theta), power) * radiusY;
            var goal = new Vector2(.5f + x, .5f + y);
            float precision = Math.Clamp(motorPrecision, .05f, 1f);
            float correction = Stage == SketchStage.Revising ? .34f : .22f + .10f * precision;
            _velocity = _velocity * .54f + (goal - _tip) * correction;
            _tip += _velocity;
            LastMotorError = Vector2.Distance(goal, _tip);
            float pressure = lifting ? 0f : Math.Clamp(.70f - LastMotorError * 4f, 0f, 1f);
            if (pressure >= .18f && _tip.X >= 0f && _tip.X <= 1f && _tip.Y >= 0f && _tip.Y <= 1f)
                _marks.Add(new SketchMark(_tip.X, _tip.Y, pressure));
            if (++_steps < duration) return false;

            int passStart = Stage == SketchStage.Revising ? _revisionMarkStart : 0;
            int count = _marks.Count - passStart;
            bool traceClosed = count >= 24 && MarkGap(_marks[passStart], _marks[_marks.Count - 1]) <= .16f;
            if (traceClosed) { Stage = SketchStage.Completed; return true; }
            if (Stage == SketchStage.Revising) { Stage = SketchStage.Abandoned; return true; }
            Revisions++;
            _steps = 0;
            _revisionMarkStart = _marks.Count;
            Stage = SketchStage.Revising;
            return false;
        }

        int _revisionMarkStart;
        static float SignedPower(float value, float power) => MathF.Sign(value) * MathF.Pow(MathF.Abs(value), power);
        static float MarkGap(in SketchMark a, in SketchMark b) => Vector2.Distance(new Vector2(a.X, a.Y), new Vector2(b.X, b.Y));

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["first"] = FirstSource, ["second"] = SecondSource, ["firstCue"] = ExpressiveDevelopment.CueData(_first),
            ["secondCue"] = ExpressiveDevelopment.CueData(_second), ["possibility"] = ExpressiveDevelopment.CueData(Possibility),
            ["stage"] = (int)Stage, ["proposalTick"] = ProposalTick, ["lastTick"] = _lastTick,
            ["revisions"] = Revisions, ["steps"] = _steps, ["revisionStart"] = _revisionMarkStart,
            ["x"] = _tip.X, ["y"] = _tip.Y, ["vx"] = _velocity.X, ["vy"] = _velocity.Y,
            ["error"] = LastMotorError, ["marks"] = _marks.ConvertAll<object>(m => new List<object> { m.X, m.Y, m.Pressure }),
            ["nativeMarks"] = _nativeMarks.ConvertAll<object>(m => new List<object> { m.X, m.Y, m.Pressure })
        };

        internal static CreativeSketch FromData(Dictionary<string, object> data)
        {
            var sketch = new CreativeSketch
            {
                FirstSource = MiniJson.AsString(data["first"]), SecondSource = MiniJson.AsString(data["second"]),
                _first = ExpressiveDevelopment.ReadCue(data["firstCue"]), _second = ExpressiveDevelopment.ReadCue(data["secondCue"]),
                Possibility = ExpressiveDevelopment.ReadCue(data["possibility"]), Stage = (SketchStage)MiniJson.AsInt(data["stage"]),
                ProposalTick = MiniJson.AsInt(data["proposalTick"]), _lastTick = MiniJson.AsInt(data["lastTick"]),
                Revisions = MiniJson.AsInt(data["revisions"]), _steps = MiniJson.AsInt(data["steps"]),
                _revisionMarkStart = MiniJson.AsInt(data["revisionStart"]),
                _tip = new Vector2(MiniJson.AsFloat(data["x"]), MiniJson.AsFloat(data["y"])),
                _velocity = new Vector2(MiniJson.AsFloat(data["vx"]), MiniJson.AsFloat(data["vy"])),
                LastMotorError = MiniJson.AsFloat(data["error"])
            };
            CopyMarks(data["marks"], sketch._marks);
            if (data.TryGetValue("nativeMarks", out var native)) CopyMarks(native, sketch._nativeMarks);
            return sketch;
        }

        static void CopyMarks(object data, List<SketchMark> marks)
        {
            foreach (object value in MiniJson.AsArray(data))
            {
                var mark = MiniJson.AsArray(value);
                marks.Add(new SketchMark(MiniJson.AsFloat(mark[0]), MiniJson.AsFloat(mark[1]), MiniJson.AsFloat(mark[2])));
            }
        }

        public byte[] RenderPaper(int width, int height, bool native = false)
        {
            var rgba = new byte[checked(width * height * 4)];
            for (int i = 0; i < rgba.Length; i += 4)
            {
                rgba[i] = 249; rgba[i + 1] = 245; rgba[i + 2] = 226; rgba[i + 3] = 255;
            }
            float red = native ? .22f : Possibility.ColorR;
            float green = native ? .15f : Possibility.ColorG;
            float blue = native ? .12f : Possibility.ColorB;
            foreach (var mark in native ? _nativeMarks : _marks)
            {
                int x = (int)(mark.X * (width - 1));
                int y = (int)(mark.Y * (height - 1));
                int radius = Math.Max(1, (int)(mark.Pressure * Math.Min(width, height) / 35f));
                for (int s = Math.Max(0, y - radius); s <= Math.Min(height - 1, y + radius); s++)
                for (int t = Math.Max(0, x - radius); t <= Math.Min(width - 1, x + radius); t++)
                {
                    if ((x - t) * (x - t) + (y - s) * (y - s) > radius * radius) continue;
                    int index = (s * width + t) * 4;
                    float alpha = .36f * mark.Pressure;
                    rgba[index] = (byte)(rgba[index] * (1f - alpha) + red * 255f * alpha);
                    rgba[index + 1] = (byte)(rgba[index + 1] * (1f - alpha) + green * 255f * alpha);
                    rgba[index + 2] = (byte)(rgba[index + 2] * (1f - alpha) + blue * 255f * alpha);
                }
            }
            return rgba;
        }
    }
}
