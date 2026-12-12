using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    public enum ExpressionDisposition : byte
    {
        None, Inhibited, Unformed, Ambiguous, Articulated, Cooed
    }

    public enum ResponseEvidence : byte { None, Awaiting, Matching, Different, NoObservedResponse, Unobservable }

    /// <summary>Current recalled percept and practiced vocal forms. Autobiographical events live in Library III.</summary>
    public sealed class ExpressiveDevelopment
    {
        sealed class Form
        {
            public byte[] Sounds;
            public int Practices;
            public float Expectation = .5f;
        }

        readonly Dictionary<uint, Form> _forms = new Dictionary<uint, Form>();
        public string SourceMemoryId { get; private set; } = "";
        public SensoryFeatureCue RecalledCue { get; private set; }
        public int ObservedTick { get; private set; } = -1;
        public int LastOpportunityTick { get; private set; } = -1;
        public int AttemptCount { get; private set; }
        public int ArticulatedCount { get; private set; }
        public int ReceivedFeedbackCount { get; private set; }
        public int PracticedForms => _forms.Count;
        public int PendingUtterance { get; private set; }
        public int PendingRecipient { get; private set; } = -1;
        public uint PendingSignature { get; private set; }
        public uint PendingCompanionSignature { get; private set; }
        public float PendingConfidence { get; private set; }
        public bool PendingSpontaneous { get; private set; }
        public string PendingSource { get; private set; } = "";
        public int ResponseStartTick { get; private set; }
        public int ResponseDeadlineTick { get; private set; }
        public int VisibleResponseSamples { get; private set; }
        public int LastResponseWatchTick { get; private set; } = -1;
        public ResponseEvidence ResponseEvidence { get; private set; }
        public ExpressionDisposition LastDisposition { get; private set; }
        public bool LastAcknowledgement { get; private set; }
        public ReflectiveExchange Reflection { get; private set; } = new ReflectiveExchange();
        SensoryFeatureCue _pendingCue;

        internal void Remember(string record, in SensoryFeatureCue cue, int tick)
        {
            SourceMemoryId = record;
            RecalledCue = cue;
            ObservedTick = tick;
        }

        internal void Practice(uint signature, byte[] heard)
        {
            if (heard.Length > 16) return;
            if (!_forms.TryGetValue(signature, out var form))
            {
                if (_forms.Count >= 128) return;
                form = new Form { Sounds = heard };
                _forms.Add(signature, form);
            }
            form.Practices = Math.Min(255, form.Practices + 1);
        }

        internal ExpressionDisposition Plan(GroundedLexicon lexicon, float neuralConfidence,
            out uint signature, out byte[] sounds, out float confidence) =>
            Plan(lexicon, RecalledCue, neuralConfidence, out signature, out sounds, out confidence);

        internal ExpressionDisposition Plan(GroundedLexicon lexicon, in SensoryFeatureCue cue, float neuralConfidence,
            out uint signature, out byte[] sounds, out float confidence)
        {
            signature = 0;
            sounds = null;
            confidence = 0f;
            float alternative = 0f;
            (uint Signature, byte[] Sounds, float Score) color = default, shape = default;
            float nextColor = 0f, nextShape = 0f;
            foreach (LexiconEntry entry in lexicon.Entries)
            {
                if (!entry.Acquired || !_forms.TryGetValue(entry.PhonemeSignature, out var form) ||
                    form.Practices < GroundedLexicon.MinCoOccurrences) continue;
                if (entry.GroundsColor) RememberCandidate(entry.PhonemeSignature, form.Sounds, entry.ColorMatch(cue), ref color, ref nextColor);
                if (entry.GroundsShape) RememberCandidate(entry.PhonemeSignature, form.Sounds, entry.ShapeMatch(cue), ref shape, ref nextShape);
                float similarity = entry.Prototype.Similarity(cue);
                if (similarity < .77f) continue;
                float score = similarity * entry.EvidenceWeight * entry.Specificity *
                    (.8f + .20f * form.Expectation) + neuralConfidence * .15f;
                if (score > confidence)
                {
                    alternative = confidence;
                    signature = entry.PhonemeSignature;
                    sounds = form.Sounds;
                    confidence = score;
                }
                else alternative = Math.Max(alternative, score);
            }
            if (color.Score >= .84f && shape.Score >= .84f && color.Score - nextColor >= .07f &&
                shape.Score - nextShape >= .07f && color.Sounds.Length + shape.Sounds.Length <= 31)
            {
                signature = color.Signature;
                sounds = new byte[color.Sounds.Length + 1 + shape.Sounds.Length];
                Array.Copy(color.Sounds, sounds, color.Sounds.Length);
                Array.Copy(shape.Sounds, 0, sounds, color.Sounds.Length + 1, shape.Sounds.Length);
                confidence = Math.Clamp(Math.Min(color.Score, shape.Score) * .86f + neuralConfidence * .15f, 0f, 1f);
                return ExpressionDisposition.Articulated;
            }
            if (confidence < .48f) return ExpressionDisposition.Unformed;
            return confidence - alternative < .045f ? ExpressionDisposition.Ambiguous : ExpressionDisposition.Articulated;
        }

        static void RememberCandidate(uint signature, byte[] sounds, float score,
            ref (uint Signature, byte[] Sounds, float Score) best, ref float second)
        {
            if (score > best.Score) { second = best.Score; best = (signature, sounds, score); }
            else second = Math.Max(second, score);
        }

        internal bool TryDescribeDifference(GroundedLexicon lexicon, in SensoryFeatureCue intended,
            uint failedForm, uint failedCompanion, in SensoryFeatureCue observed,
            out uint signature, out byte[] sounds, out float confidence)
        {
            signature = 0;
            sounds = null;
            confidence = 0f;
            float bestContrast = .15f;
            foreach (var entry in lexicon.Entries)
            {
                uint candidate = entry.PhonemeSignature;
                if (!entry.Acquired || candidate == failedForm || candidate == failedCompanion ||
                    !_forms.TryGetValue(candidate, out var form) || form.Practices < GroundedLexicon.MinCoOccurrences) continue;
                if (!entry.GroundsColor && !entry.GroundsShape) continue;
                float match = entry.GroundsColor ? entry.ColorMatch(intended) : entry.ShapeMatch(intended);
                float perceived = entry.GroundsColor ? entry.ColorMatch(observed) : entry.ShapeMatch(observed);
                float contrast = match - perceived;
                if (match < .84f || contrast <= bestContrast) continue;
                bestContrast = contrast;
                signature = candidate;
                sounds = form.Sounds;
                confidence = match * (.65f + .25f * form.Expectation);
            }
            return signature != 0;
        }

        internal static float MeasureReferentFit(GroundedLexicon lexicon, uint form, in SensoryFeatureCue cue)
        {
            var word = lexicon.FindBySignature(form);
            if (word == null) return 0f;
            float resemblance = word.GroundsColor ? word.ColorMatch(cue) :
                word.GroundsShape ? word.ShapeMatch(cue) : word.Prototype.Similarity(cue);
            return resemblance * word.EvidenceWeight * word.Specificity;
        }

        internal void Record(int tick, ExpressionDisposition disposition, int utterance, int recipient,
            uint signature, uint companion, float confidence, in SensoryFeatureCue cue, bool spontaneous,
            string source, int responseStart)
        {
            LastOpportunityTick = tick;
            LastDisposition = disposition;
            AttemptCount++;
            if (disposition == ExpressionDisposition.Articulated) ArticulatedCount++;
            PendingUtterance = utterance;
            PendingRecipient = recipient;
            PendingSignature = signature;
            PendingCompanionSignature = companion;
            PendingConfidence = confidence;
            _pendingCue = cue;
            PendingSpontaneous = spontaneous;
            PendingSource = source ?? "";
            ResponseStartTick = responseStart;
            ResponseDeadlineTick = utterance == 0 ? 0 : responseStart + 140;
            VisibleResponseSamples = 0;
            LastResponseWatchTick = -1;
            ResponseEvidence = utterance == 0 ? ResponseEvidence.None : ResponseEvidence.Awaiting;
        }

        internal bool CanObserveResponse(int tick) => PendingUtterance > 0 &&
            (ResponseDeadlineTick == 0 || (tick >= ResponseStartTick && tick < ResponseDeadlineTick));

        internal void WatchResponse(int tick)
        {
            if (!CanObserveResponse(tick) || tick <= LastResponseWatchTick) return;
            LastResponseWatchTick = tick;
            VisibleResponseSamples++;
        }

        internal int ExpireResponse(int tick)
        {
            if (PendingUtterance <= 0 || ResponseDeadlineTick == 0 || tick < ResponseDeadlineTick) return 0;
            int utterance = PendingUtterance;
            PendingUtterance = 0;
            ResponseEvidence = VisibleResponseSamples >= 25 &&
                LastResponseWatchTick >= ResponseDeadlineTick - 20
                ? ResponseEvidence.NoObservedResponse : ResponseEvidence.Unobservable;
            return utterance;
        }

        internal bool Acknowledge(int tick, int utterance, int recipient, in SensoryFeatureCue perceivedResponse, bool learn)
        {
            if (!CanObserveResponse(tick) || utterance != PendingUtterance || recipient != PendingRecipient) return false;
            PendingUtterance = 0;
            ReceivedFeedbackCount++;
            LastAcknowledgement = _pendingCue.Similarity(perceivedResponse) >= .84f;
            ResponseEvidence = LastAcknowledgement ? ResponseEvidence.Matching : ResponseEvidence.Different;
            if (learn && _forms.TryGetValue(PendingSignature, out var form))
                form.Expectation = .8f * form.Expectation + .2f * (LastAcknowledgement ? 1f : 0f);
            if (learn && _forms.TryGetValue(PendingCompanionSignature, out var companion))
                companion.Expectation = .8f * companion.Expectation + .2f * (LastAcknowledgement ? 1f : 0f);
            return true;
        }

        public bool HasEvidence => AttemptCount > 0 || _forms.Count > 0 || ObservedTick >= 0;

        internal Dictionary<string, object> ToData()
        {
            var forms = new List<object>(_forms.Count);
            foreach (var pair in _forms)
                forms.Add(new Dictionary<string, object> {
                    ["sig"] = pair.Key.ToString(CultureInfo.InvariantCulture), ["sounds"] = Convert.ToBase64String(pair.Value.Sounds),
                    ["practice"] = pair.Value.Practices, ["expect"] = pair.Value.Expectation
                });
            var data = new Dictionary<string, object> {
                ["memory"] = SourceMemoryId, ["cue"] = CueData(RecalledCue), ["pendingCue"] = CueData(_pendingCue),
                ["observed"] = ObservedTick, ["opportunity"] = LastOpportunityTick,
                ["attempts"] = AttemptCount, ["articulated"] = ArticulatedCount, ["feedback"] = ReceivedFeedbackCount,
                ["pending"] = PendingUtterance, ["recipient"] = PendingRecipient,
                ["signature"] = PendingSignature.ToString(CultureInfo.InvariantCulture),
                ["companion"] = PendingCompanionSignature.ToString(CultureInfo.InvariantCulture),
                ["confidence"] = PendingConfidence, ["disposition"] = (int)LastDisposition,
                ["spontaneous"] = PendingSpontaneous,
                ["source"] = PendingSource, ["responseStart"] = ResponseStartTick, ["responseDeadline"] = ResponseDeadlineTick,
                ["responseSamples"] = VisibleResponseSamples, ["lastWatch"] = LastResponseWatchTick, ["responseEvidence"] = (int)ResponseEvidence,
                ["ack"] = LastAcknowledgement, ["forms"] = forms
            };
            if (Reflection.Outcome != ResponseEvidence.None) data["reflection"] = Reflection.ToData();
            return data;
        }

        internal static ExpressiveDevelopment FromData(Dictionary<string, object> data)
        {
            var state = new ExpressiveDevelopment
            {
                SourceMemoryId = MiniJson.AsString(data["memory"]),
                RecalledCue = ReadCue(data["cue"]),
                _pendingCue = ReadCue(data["pendingCue"]),
                ObservedTick = MiniJson.AsInt(data["observed"]), LastOpportunityTick = MiniJson.AsInt(data["opportunity"]),
                AttemptCount = MiniJson.AsInt(data["attempts"]), ArticulatedCount = MiniJson.AsInt(data["articulated"]),
                ReceivedFeedbackCount = MiniJson.AsInt(data["feedback"]), PendingUtterance = MiniJson.AsInt(data["pending"]),
                PendingRecipient = MiniJson.AsInt(data["recipient"]), PendingConfidence = MiniJson.AsFloat(data["confidence"]),
                LastDisposition = (ExpressionDisposition)MiniJson.AsInt(data["disposition"]), LastAcknowledgement = MiniJson.AsBool(data["ack"])
            };
            uint.TryParse(MiniJson.AsString(data["signature"]), out uint signature);
            state.PendingSignature = signature;
            if (data.TryGetValue("reflection", out var reflection))
                state.Reflection = ReflectiveExchange.FromData(MiniJson.AsObject(reflection));
            state.PendingSpontaneous = data.TryGetValue("spontaneous", out var origin) && MiniJson.AsBool(origin);
            if (data.TryGetValue("responseEvidence", out var evidence))
            {
                state.ResponseEvidence = (ResponseEvidence)MiniJson.AsInt(evidence);
                state.PendingSource = MiniJson.AsString(data["source"]);
                state.ResponseStartTick = MiniJson.AsInt(data["responseStart"]);
                state.ResponseDeadlineTick = MiniJson.AsInt(data["responseDeadline"]);
                state.VisibleResponseSamples = MiniJson.AsInt(data["responseSamples"]);
                state.LastResponseWatchTick = MiniJson.AsInt(data["lastWatch"]);
            }
            else if (state.PendingUtterance > 0)
            {
                state.ResponseStartTick = state.LastOpportunityTick;
                state.ResponseDeadlineTick = state.LastOpportunityTick + 180;
                state.ResponseEvidence = ResponseEvidence.Awaiting;
            }
            if (data.TryGetValue("companion", out var other) &&
                uint.TryParse(MiniJson.AsString(other), out uint companion))
                state.PendingCompanionSignature = companion;
            foreach (object row in MiniJson.AsArray(data["forms"]))
            {
                var form = MiniJson.AsObject(row);
                if (!uint.TryParse(MiniJson.AsString(form["sig"]), out uint sig)) continue;
                byte[] sounds = Convert.FromBase64String(MiniJson.AsString(form["sounds"]));
                if (sounds.Length < 2 || sounds.Length > 16 || sounds.Any(sound => sound == 0 || sound > 14)) continue;
                state._forms[sig] = new Form { Sounds = sounds, Practices = MiniJson.AsInt(form["practice"]),
                    Expectation = MiniJson.AsFloat(form["expect"]) };
            }
            return state;
        }

        internal static List<object> CueData(in SensoryFeatureCue cue) => new List<object> {
            cue.ColorR, cue.ColorG, cue.ColorB, cue.SizeBucket, cue.Roundness, cue.MotionDeltaY, cue.VisualSalience
        };

        internal static SensoryFeatureCue ReadCue(object value)
        {
            var cue = MiniJson.AsArray(value);
            return new SensoryFeatureCue(MiniJson.AsFloat(cue[0]), MiniJson.AsFloat(cue[1]), MiniJson.AsFloat(cue[2]),
                MiniJson.AsFloat(cue[3]), MiniJson.AsFloat(cue[4]), MiniJson.AsFloat(cue[5]), salience: MiniJson.AsFloat(cue[6]));
        }
    }
}
