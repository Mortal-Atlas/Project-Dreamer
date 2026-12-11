using System;
using System.Collections.Generic;
using DreamMachine.Body;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    /// <summary>
    /// Perceptual-only feature cue experienced by a learner (color, coarse size, roundness, motion, contact).
    /// Never carries authoritative object enum IDs or hidden simulator labels.
    /// </summary>
    public struct SensoryFeatureCue
    {
        public float ColorR;
        public float ColorG;
        public float ColorB;
        public float SizeBucket;
        public float Roundness;
        public float MotionDeltaY;
        public float ContactForceN;
        public float VisualSalience;

        public SensoryFeatureCue(float r, float g, float b, float sizeBucket, float roundness,
            float motionDeltaY = 0f, float contactForceN = 0f, float salience = 1f)
        {
            ColorR = Clamp01(r);
            ColorG = Clamp01(g);
            ColorB = Clamp01(b);
            SizeBucket = Clamp01(sizeBucket);
            Roundness = Clamp01(roundness);
            MotionDeltaY = Clamp01(motionDeltaY);
            ContactForceN = Clamp01(contactForceN);
            VisualSalience = Clamp01(salience);
        }

        public readonly float Similarity(in SensoryFeatureCue other)
        {
            float dc = (Math.Abs(ColorR - other.ColorR) + Math.Abs(ColorG - other.ColorG) + Math.Abs(ColorB - other.ColorB)) / 3f;
            float ds = Math.Abs(SizeBucket - other.SizeBucket);
            float dr = Math.Abs(Roundness - other.Roundness);
            float dm = Math.Abs(MotionDeltaY - other.MotionDeltaY);
            float dist = dc * 0.36f + dr * 0.34f + ds * 0.22f + dm * 0.08f;
            float sim = 1f - dist;
            return sim < 0f ? 0f : (sim > 1f ? 1f : sim);
        }

        public readonly int FeatureKey()
        {
            int r = (int)Math.Round(ColorR * 3f);
            int g = (int)Math.Round(ColorG * 3f);
            int b = (int)Math.Round(ColorB * 3f);
            int s = (int)Math.Round(SizeBucket * 3f);
            int rnd = (int)Math.Round(Roundness * 3f);
            return (r * 256) + (g * 64) + (b * 16) + (s * 4) + rnd;
        }

        static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    /// <summary>
    /// Maps spoken English utterances deterministically into articulatory phoneme tokens and acoustic signatures.
    /// NOTE: This is a deterministic acoustic-token abstraction (segmenting phoneme tokens on rest pauses),
    /// not raw-audio waveform recognition or general natural-language comprehension.
    /// </summary>
    public static class PhonemeWordCodec
    {
        public static byte MapCharToPhonemeToken(char c)
        {
            char lc = char.ToLowerInvariant(c);
            switch (lc)
            {
                case 'a': return 1;
                case 'e': return 2;
                case 'i': case 'y': return 3;
                case 'o': return 4;
                case 'u': return 5;
                case 'm': return 6;
                case 'n': return 7;
                case 'p': case 'b': return 8;
                case 't': case 'd': return 9;
                case 'k': case 'g': case 'c': case 'q': return 10;
                case 'f': case 'v': return 11;
                case 's': case 'z': case 'x': return 12;
                case 'l': case 'r': return 13;
                case 'w': case 'h': case 'j': return 14;
                default: return 0;
            }
        }

        public static PhonemeClass ClassForToken(byte token)
        {
            if (token == 0) return PhonemeClass.Rest;
            if (token <= 5) return PhonemeClass.Vowel;
            if (token <= 7) return PhonemeClass.Nasal;
            if (token <= 10) return PhonemeClass.Stop;
            return PhonemeClass.Fricative;
        }

        public static byte[] EncodePhrase(string text, int maxPhonemes = 32)
        {
            if (string.IsNullOrEmpty(text) || maxPhonemes <= 0) return Array.Empty<byte>();
            var list = new List<byte>(Math.Min(maxPhonemes, text.Length));
            byte prev = 0;
            for (int i = 0; i < text.Length && list.Count < maxPhonemes; i++)
            {
                byte tok = MapCharToPhonemeToken(text[i]);
                if (tok == 0)
                {
                    if (prev != 0 && list.Count > 0)
                    {
                        list.Add(0);
                        prev = 0;
                    }
                    continue;
                }
                if (tok == prev) continue;
                list.Add(tok);
                prev = tok;
            }
            return list.ToArray();
        }

        public static uint ComputeWordSignature(string word)
        {
            if (string.IsNullOrEmpty(word)) return 0u;
            uint hash = 2166136261u;
            byte prev = 0;
            int count = 0;
            for (int i = 0; i < word.Length; i++)
            {
                byte tok = MapCharToPhonemeToken(word[i]);
                if (tok == 0 || tok == prev) continue;
                hash ^= tok;
                hash *= 16777619u;
                prev = tok;
                count++;
            }
            return count == 0 ? 0u : hash;
        }

        public static uint[] SegmentAcousticWords(byte[] phonemes)
        {
            if (phonemes == null || phonemes.Length == 0) return Array.Empty<uint>();
            var signatures = new List<uint>(6);
            uint hash = 2166136261u;
            int length = 0;
            foreach (byte token in phonemes)
            {
                if (token == 0)
                {
                    if (length >= 2) signatures.Add(hash);
                    length = 0;
                    hash = 2166136261u;
                }
                else
                {
                    hash = (hash ^ token) * 16777619u;
                    length++;
                }
            }
            if (length >= 2) signatures.Add(hash);
            return signatures.ToArray();
        }

        public static IEnumerable<(uint Signature, byte[] Tokens)> SegmentAcousticForms(byte[] phonemes)
        {
            if (phonemes == null || phonemes.Length == 0) yield break;
            uint hash = 2166136261u;
            int start = 0;
            for (int i = 0; i < phonemes.Length; i++)
            {
                byte tok = phonemes[i];
                if (tok == 0)
                {
                    if (i - start >= 2) yield return (hash, CopyTokens(phonemes, start, i - start));
                    hash = 2166136261u;
                    start = i + 1;
                    continue;
                }
                hash ^= tok;
                hash *= 16777619u;
            }
            if (phonemes.Length - start >= 2) yield return (hash, CopyTokens(phonemes, start, phonemes.Length - start));
        }

        static byte[] CopyTokens(byte[] input, int start, int length)
        {
            var copy = new byte[length];
            Array.Copy(input, start, copy, 0, length);
            return copy;
        }
    }

    public sealed class LexiconEntry
    {
        public uint PhonemeSignature;
        public string DebugHint = "";
        public SensoryFeatureCue Prototype;
        public int CoOccurrences;
        public int DistractorExposures;
        public float EvidenceWeight;
        public float Specificity;
        public bool Acquired;
        public bool VerifiedPostSleep;
        public int LastSeenTick;
        internal SensoryFeatureCue MinCue;
        internal SensoryFeatureCue MaxCue;
        internal int CueSamples;

        internal float ColorSpread => (MaxCue.ColorR - MinCue.ColorR + MaxCue.ColorG - MinCue.ColorG +
            MaxCue.ColorB - MinCue.ColorB) / 3f;
        internal float ShapeSpread => MaxCue.Roundness - MinCue.Roundness;
        internal bool GroundsColor => CueSamples >= 4 && ColorSpread <= .12f && ShapeSpread >= .36f;
        internal bool GroundsShape => CueSamples >= 4 && ColorSpread >= .30f && ShapeSpread <= .12f;

        internal float ColorMatch(in SensoryFeatureCue cue) => 1f -
            (Math.Abs(cue.ColorR - Prototype.ColorR) + Math.Abs(cue.ColorG - Prototype.ColorG) +
             Math.Abs(cue.ColorB - Prototype.ColorB)) / 3f;
        internal float ShapeMatch(in SensoryFeatureCue cue) => 1f - Math.Abs(cue.Roundness - Prototype.Roundness);

        internal void ObserveVariation(in SensoryFeatureCue cue)
        {
            if (CueSamples == 0) MinCue = MaxCue = cue;
            else
            {
                MinCue = new SensoryFeatureCue(Math.Min(MinCue.ColorR, cue.ColorR), Math.Min(MinCue.ColorG, cue.ColorG),
                    Math.Min(MinCue.ColorB, cue.ColorB), 0f, Math.Min(MinCue.Roundness, cue.Roundness));
                MaxCue = new SensoryFeatureCue(Math.Max(MaxCue.ColorR, cue.ColorR), Math.Max(MaxCue.ColorG, cue.ColorG),
                    Math.Max(MaxCue.ColorB, cue.ColorB), 0f, Math.Max(MaxCue.Roundness, cue.Roundness));
            }
            CueSamples++;
        }
    }

    /// <summary>
    /// Learner-owned grounded lexicon mapping heard acoustic phoneme-token signatures onto sensory perceptual prototypes.
    /// This models acoustic-to-perceptual grounding abstraction rather than raw-audio phoneme decoding or fluent grammar.
    /// Acquisition requires repeated grounded co-occurrence with joint attention, never a single lesson or label.
    /// </summary>
    public sealed class GroundedLexicon
    {
        public const int MinCoOccurrences = 3;
        public const float MinEvidenceWeight = 0.65f;
        public const float MinSpecificity = 0.60f;

        readonly List<LexiconEntry> _entries = new List<LexiconEntry>();

        public IReadOnlyList<LexiconEntry> Entries => _entries;

        public int VocabularyCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _entries.Count; i++)
                    if (_entries[i].Acquired) count++;
                return count;
            }
        }

        public int RetainedVocabularyCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _entries.Count; i++)
                    if (_entries[i].Acquired && _entries[i].VerifiedPostSleep) count++;
                return count;
            }
        }

        public LexiconEntry FindBySignature(uint phonemeSignature)
        {
            for (int i = 0; i < _entries.Count; i++)
                if (_entries[i].PhonemeSignature == phonemeSignature) return _entries[i];
            return null;
        }

        public bool ObserveGroundedUtterance(int tick, uint phonemeSig, float acousticLevel,
            in SensoryFeatureCue attendedCue, bool hasJointAttention,
            SensoryFeatureCue[] distractors = null, string debugHint = null)
        {
            if (phonemeSig == 0u || acousticLevel < 0.25f || !hasJointAttention || attendedCue.VisualSalience < 0.15f)
                return false;

            LexiconEntry entry = FindBySignature(phonemeSig);
            if (entry == null)
            {
                entry = new LexiconEntry
                {
                    PhonemeSignature = phonemeSig,
                    DebugHint = debugHint ?? "",
                    Prototype = attendedCue,
                    Specificity = 0.72f,
                    LastSeenTick = tick
                };
                _entries.Add(entry);
            }
            else if (string.IsNullOrEmpty(entry.DebugHint) && !string.IsNullOrEmpty(debugHint))
            {
                entry.DebugHint = debugHint;
            }

            bool conflictingReferent = entry.CoOccurrences > 0 && entry.Prototype.Similarity(attendedCue) < 0.68f;
            if (!conflictingReferent) entry.ObserveVariation(attendedCue);
            float alpha = conflictingReferent ? 0.12f : 1f / (entry.CoOccurrences + 1f);
            entry.Prototype = BlendCue(entry.Prototype, attendedCue, Math.Max(0.12f, alpha));
            entry.CoOccurrences++;
            entry.LastSeenTick = tick;

            float levelGain = 0.30f * Math.Min(1f, acousticLevel);
            if (conflictingReferent)
            {
                entry.DistractorExposures++;
                entry.EvidenceWeight = Math.Max(0f, entry.EvidenceWeight * 0.65f);
                entry.Specificity = Math.Max(0.15f, entry.Specificity - 0.18f);
            }
            else
            {
                entry.EvidenceWeight = Math.Min(1f, entry.EvidenceWeight + levelGain);
            }

            float maxDistractorSim = 0f;
            if (distractors != null)
            {
                for (int i = 0; i < distractors.Length; i++)
                {
                    float sim = entry.Prototype.Similarity(distractors[i]);
                    if (sim > maxDistractorSim) maxDistractorSim = sim;
                }
            }
            if (maxDistractorSim > 0.90f)
            {
                entry.DistractorExposures++;
                entry.Specificity = Math.Max(0.25f, entry.Specificity - 0.12f);
            }
            else if (!conflictingReferent)
            {
                entry.Specificity = Math.Min(1f, entry.Specificity + 0.08f);
            }

            entry.Acquired = entry.CoOccurrences >= MinCoOccurrences &&
                entry.EvidenceWeight >= MinEvidenceWeight &&
                entry.Specificity >= MinSpecificity;
            return true;
        }

        public bool EvaluateComprehension(uint phonemeSig, SensoryFeatureCue[] candidates,
            out int bestIndex, out float confidence)
        {
            bestIndex = -1;
            confidence = 0f;
            if (phonemeSig == 0u || candidates == null || candidates.Length == 0) return false;
            LexiconEntry entry = FindBySignature(phonemeSig);
            if (entry == null || !entry.Acquired) return false;

            float bestScore = float.NegativeInfinity;
            float secondScore = float.NegativeInfinity;
            for (int i = 0; i < candidates.Length; i++)
            {
                float score = entry.Prototype.Similarity(candidates[i]) * entry.EvidenceWeight * entry.Specificity;
                if (score > bestScore)
                {
                    secondScore = bestScore;
                    bestScore = score;
                    bestIndex = i;
                }
                else if (score > secondScore)
                {
                    secondScore = score;
                }
            }

            float margin = candidates.Length > 1 ? Math.Max(0f, bestScore - secondScore) : bestScore;
            confidence = Math.Max(0f, Math.Min(1f, bestScore * 0.85f + margin * 0.45f));
            return bestIndex >= 0 && bestScore >= 0.45f && (candidates.Length == 1 || margin >= 0.03f);
        }

        public bool TryChooseSpokenReferent(uint[] heardWords, SensoryFeatureCue[] visibleCandidates,
            out int selected, out bool recognized, out float confidence)
        {
            selected = -1;
            recognized = false;
            confidence = 0f;
            if (heardWords == null) return false;
            bool enoughCandidates = visibleCandidates != null && visibleCandidates.Length >= 2;
            if (enoughCandidates)
            {
                bool compound = SelectComposition(heardWords, visibleCandidates, out selected, out confidence, out bool attempted);
                if (attempted)
                {
                    recognized = true;
                    return compound;
                }
            }
            foreach (uint word in heardWords)
            {
                var known = FindBySignature(word);
                if (known == null) continue;
                recognized = true;
                if (!enoughCandidates) return false;
                if (!EvaluateComprehension(word, visibleCandidates, out int choice, out float score))
                {
                    if (known.Acquired) { selected = -1; confidence = 0f; return false; }
                    continue;
                }
                if (selected >= 0 && choice != selected) { selected = -1; confidence = 0f; return false; }
                selected = choice;
                confidence = Math.Max(confidence, score);
            }
            return selected >= 0;
        }

        bool SelectComposition(uint[] words, SensoryFeatureCue[] candidates, out int selected, out float confidence, out bool attempted)
        {
            selected = -1;
            confidence = 0f;
            attempted = false;
            if (words == null || candidates == null || candidates.Length < 2) return false;
            LexiconEntry color = null, shape = null;
            foreach (uint word in words)
            {
                var entry = FindBySignature(word);
                if (entry?.Acquired != true) continue;
                if (entry.GroundsColor)
                {
                    if (color != null && color != entry) return false;
                    color = entry;
                }
                else if (entry.GroundsShape)
                {
                    if (shape != null && shape != entry) return false;
                    shape = entry;
                }
                else return false;
            }
            if (color == null || shape == null) return false;
            attempted = true;
            float second = 0f;
            for (int i = 0; i < candidates.Length; i++)
            {
                var cue = candidates[i];
                float score = Math.Min(color.ColorMatch(cue), shape.ShapeMatch(cue));
                if (score > confidence) { second = confidence; selected = i; confidence = score; }
                else second = Math.Max(second, score);
            }
            if (selected >= 0 && confidence >= .78f && confidence - second >= .07f) return true;
            selected = -1;
            return false;
        }

        public List<LexiconEntry> ConsolidateOvernight(int tick)
        {
            var consolidated = new List<LexiconEntry>();
            for (int i = 0; i < _entries.Count; i++)
            {
                LexiconEntry e = _entries[i];
                if (!e.Acquired)
                {
                    e.EvidenceWeight *= 0.88f;
                    continue;
                }
                e.LastSeenTick = Math.Max(e.LastSeenTick, tick);
                consolidated.Add(e);
            }
            return consolidated;
        }

        public bool VerifyPostSleepComprehension(uint phonemeSig, SensoryFeatureCue[] candidates, int expectedIndex)
        {
            if (expectedIndex < 0 || candidates == null || expectedIndex >= candidates.Length) return false;
            if (!EvaluateComprehension(phonemeSig, candidates, out int chosen, out float conf)) return false;
            if (chosen != expectedIndex || conf < 0.55f) return false;
            LexiconEntry entry = FindBySignature(phonemeSig);
            if (entry != null) entry.VerifiedPostSleep = true;
            return true;
        }

        public List<object> ToData()
        {
            var rows = new List<object>(_entries.Count);
            for (int i = 0; i < _entries.Count; i++)
            {
                LexiconEntry e = _entries[i];
                rows.Add(new Dictionary<string, object>
                {
                    { "sig", e.PhonemeSignature.ToString() },
                    { "hint", e.DebugHint ?? "" },
                    { "r", e.Prototype.ColorR },
                    { "g", e.Prototype.ColorG },
                    { "b", e.Prototype.ColorB },
                    { "size", e.Prototype.SizeBucket },
                    { "round", e.Prototype.Roundness },
                    { "mot", e.Prototype.MotionDeltaY },
                    { "sal", e.Prototype.VisualSalience },
                    { "co", e.CoOccurrences },
                    { "dist", e.DistractorExposures },
                    { "ev", e.EvidenceWeight },
                    { "spec", e.Specificity },
                    { "acq", e.Acquired },
                    { "ret", e.VerifiedPostSleep },
                    { "tick", e.LastSeenTick },
                    { "cueSamples", e.CueSamples },
                    { "cueMin", new List<object> { e.MinCue.ColorR, e.MinCue.ColorG, e.MinCue.ColorB, e.MinCue.Roundness } },
                    { "cueMax", new List<object> { e.MaxCue.ColorR, e.MaxCue.ColorG, e.MaxCue.ColorB, e.MaxCue.Roundness } }
                });
            }
            return rows;
        }

        public void LoadData(List<object> rows)
        {
            _entries.Clear();
            if (rows == null) return;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = MiniJson.AsObject(rows[i]);
                if (!row.TryGetValue("sig", out object sigObj)) continue;
                if (!uint.TryParse(MiniJson.AsString(sigObj), out uint sig)) continue;
                var entry = new LexiconEntry
                {
                    PhonemeSignature = sig,
                    DebugHint = row.TryGetValue("hint", out object h) ? MiniJson.AsString(h) : "",
                    Prototype = new SensoryFeatureCue(
                        row.TryGetValue("r", out object r) ? MiniJson.AsFloat(r) : 0f,
                        row.TryGetValue("g", out object g) ? MiniJson.AsFloat(g) : 0f,
                        row.TryGetValue("b", out object b) ? MiniJson.AsFloat(b) : 0f,
                        row.TryGetValue("size", out object sz) ? MiniJson.AsFloat(sz) : 0f,
                        row.TryGetValue("round", out object rn) ? MiniJson.AsFloat(rn) : 0f,
                        row.TryGetValue("mot", out object mt) ? MiniJson.AsFloat(mt) : 0f,
                        0f,
                        row.TryGetValue("sal", out object sl) ? MiniJson.AsFloat(sl) : 1f),
                    CoOccurrences = row.TryGetValue("co", out object co) ? MiniJson.AsInt(co) : 0,
                    DistractorExposures = row.TryGetValue("dist", out object ds) ? MiniJson.AsInt(ds) : 0,
                    EvidenceWeight = row.TryGetValue("ev", out object ev) ? MiniJson.AsFloat(ev) : 0f,
                    Specificity = row.TryGetValue("spec", out object sp) ? MiniJson.AsFloat(sp) : 0.7f,
                    Acquired = row.TryGetValue("acq", out object acq) && MiniJson.AsBool(acq),
                    VerifiedPostSleep = row.TryGetValue("ret", out object ret) && MiniJson.AsBool(ret),
                    LastSeenTick = row.TryGetValue("tick", out object tk) ? MiniJson.AsInt(tk) : 0
                };
                if (row.TryGetValue("cueSamples", out object samples) &&
                    row.TryGetValue("cueMin", out object min) && row.TryGetValue("cueMax", out object max))
                {
                    entry.CueSamples = MiniJson.AsInt(samples);
                    entry.MinCue = ReadVariation(min);
                    entry.MaxCue = ReadVariation(max);
                }
                _entries.Add(entry);
            }
        }

        static SensoryFeatureCue ReadVariation(object data)
        {
            var raw = MiniJson.AsArray(data);
            if (raw == null || raw.Count != 4) return default;
            return new SensoryFeatureCue(MiniJson.AsFloat(raw[0]), MiniJson.AsFloat(raw[1]), MiniJson.AsFloat(raw[2]),
                0f, MiniJson.AsFloat(raw[3]));
        }

        static SensoryFeatureCue BlendCue(in SensoryFeatureCue a, in SensoryFeatureCue b, float t)
        {
            float u = 1f - t;
            return new SensoryFeatureCue(
                a.ColorR * u + b.ColorR * t,
                a.ColorG * u + b.ColorG * t,
                a.ColorB * u + b.ColorB * t,
                a.SizeBucket * u + b.SizeBucket * t,
                a.Roundness * u + b.Roundness * t,
                a.MotionDeltaY * u + b.MotionDeltaY * t,
                a.ContactForceN * u + b.ContactForceN * t,
                a.VisualSalience * u + b.VisualSalience * t);
        }
    }
}
