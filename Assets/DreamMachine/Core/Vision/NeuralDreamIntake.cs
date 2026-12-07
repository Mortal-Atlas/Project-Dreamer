using System;
using System.Collections.Generic;
using System.Globalization;
using DreamMachine.Libraries;

namespace DreamMachine.Vision
{
    /// <summary>
    /// Admits a researcher-verified neural dream clip into a learner's dream life as generated imagery.
    /// The clip stays a dream: it carries its own provenance, never writes waking observations, competence,
    /// milestones or physical skill, and is checked against later waking camera samples (reality monitoring).
    /// The caller must already have verified the clip digest against its manifest and bound the manifest input
    /// digest to this learner's reconstructed dream.
    /// </summary>
    public static class NeuralDreamIntake
    {
        public const string GeneratedSource = "dream-neural-video-generated";
        public const string RealityCheckSource = "waking-rgb-neural-dream-check";
        public const string HypothesisSource = "dream-hypothesis-unverified";
        public const int PatchCount = 12, MinFrames = 2, MaxFrames = 60;
        const int MinimumComparablePatches = 6;
        public const float DivergenceThreshold = 24f;
        const string PatchTag = "generatedPatches=";

        public static string DreamId(int day) => "dream:neural:day" + day;
        public static string CheckId(int day) => "wake:neural:day" + day;

        /// <summary>Fraction of earlier waking checks that agreed with generated imagery; 0.5 before any check.</summary>
        public static float ImageryTrust(LibraryThree library)
        {
            int checks = 0, differed = 0;
            foreach (BeliefRecord record in library.All())
            {
                if (record.Source != RealityCheckSource) continue;
                checks++;
                if (record.Appendices.Count > 0 && record.Appendices[0].Evidence.Contains("differs=true")) differed++;
            }
            return checks == 0 ? 0.5f : 1f - (float)differed / checks;
        }

        public static bool Ingest(LibraryThree library, int day, int tick, string inputSha256, string outputSha256,
            string seed, IList<string[]> frames, out string reason)
        {
            reason = null;
            if (day < 1 || !IsDigest(inputSha256) || !IsDigest(outputSha256) ||
                (seed != "unknown" && !ulong.TryParse(seed, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                reason = "A generated dream needs a valid episode, digests and seed.";
                return false;
            }
            BeliefRecord parent = library.GetOrNull("dream:camera:day" + day);
            if (parent == null || parent.Source != "dream-rgb-reconstruction" || parent.Appendices.Count == 0)
            {
                reason = "The learner has no reconstructed dream for that day.";
                return false;
            }
            if (library.GetOrNull(DreamId(day)) != null)
            {
                reason = "That dream already holds generated imagery; records are append-only.";
                return false;
            }
            string outputTag = "; outputSha256=" + outputSha256 + ";";
            foreach (var record in library.All())
            {
                if (record.Source != GeneratedSource || record.Appendices.Count == 0 ||
                    record.Appendices[0].Evidence.IndexOf(outputTag, StringComparison.OrdinalIgnoreCase) < 0) continue;
                reason = "This clip already belongs to another generated dream for this learner.";
                return false;
            }
            if (frames == null || frames.Count < MinFrames || frames.Count > MaxFrames)
            {
                reason = "A generated dream needs between 2 and 60 sampled frames.";
                return false;
            }

            int[][] clip = new int[frames.Count][];
            for (int f = 0; f < frames.Count; f++)
            {
                clip[f] = ReadPatches(frames[f]);
                if (clip[f] == null)
                {
                    reason = "Every sampled frame needs twelve #RRGGBB image patches.";
                    return false;
                }
            }

            byte[] source = DreamRecombinator.RenderCameraDream(parent);
            int parentCount = 0, driftSum = 0;
            for (int cell = 0; cell < PatchCount && source != null; cell++)
            {
                int offset = ((cell / 4) * 4 * DreamRecombinator.DreamWidth + (cell % 4) * 4) * 4;
                if (source[offset + 3] == 0) continue;
                parentCount++;
                int rgb = (source[offset] << 16) | (source[offset + 1] << 8) | source[offset + 2];
                driftSum += ChannelDelta(rgb, clip[0][cell]);
            }
            if (parentCount < MinimumComparablePatches)
            {
                reason = "The reconstructed dream needs at least six observed color fragments.";
                return false;
            }

            float drift = driftSum / (3f * parentCount);
            float motion = 0f;
            for (int f = 1; f < clip.Length; f++) motion += Delta(clip[f - 1], clip[f]);
            motion /= clip.Length - 1;

            var mean = new string[PatchCount];
            for (int p = 0; p < PatchCount; p++)
            {
                long r = 0, g = 0, b = 0;
                for (int f = 0; f < clip.Length; f++)
                {
                    r += (clip[f][p] >> 16) & 255; g += (clip[f][p] >> 8) & 255; b += clip[f][p] & 255;
                }
                mean[p] = string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}",
                    r / clip.Length, g / clip.Length, b / clip.Length);
            }

            // Cognitive feedback: earlier waking checks make later generated imagery count for less.
            float trust = ImageryTrust(library);
            float confidence = Math.Max(0.08f, Math.Min(0.25f, 0.25f * (0.4f + 0.6f * trust)));
            library.AppendExperience(DreamId(day), "Experienced generated moving imagery seeded by a reconstructed dream",
                string.Format(CultureInfo.InvariantCulture,
                    "parent=dream:camera:day{0}; inputSha256={1}; outputSha256={2}; seed={3}; frames={4}; seedDriftMean={5:F2}; comparedSeedPatches={6}; motionMean={7:F2}; trustPrior={8:F2}; {9}{10}",
                    day, inputSha256, outputSha256, seed, clip.Length, drift, parentCount, motion, trust, PatchTag,
                    string.Join(";", mean)),
                confidence, tick, GeneratedSource);
            if (drift >= 12f || motion >= 6f)
                library.NoteIdea("hyp:" + DreamId(day),
                    "Dream imagery can change without a change in the room.", Math.Min(0.2f, confidence),
                    tick, HypothesisSource);
            return true;
        }

        /// <summary>Compares the generated dream colors with the newest waking camera sample of the given day.</summary>
        public static void CheckAgainstWaking(IList<VisualObservation> memory, LibraryThree library, int day)
        {
            BeliefRecord dream = library.GetOrNull(DreamId(day));
            if (dream?.Source != GeneratedSource || library.GetOrNull(CheckId(day)) != null ||
                dream.Appendices.Count == 0)
                return;

            string evidence = dream.Appendices[0].Evidence;
            int tag = evidence.IndexOf(PatchTag, StringComparison.Ordinal);
            if (tag < 0) return;
            int[] generated = ReadFragments(evidence.Substring(tag + PatchTag.Length));
            if (generated == null) return;

            int newest = -1;
            for (int i = memory.Count - 1; i >= 0; i--)
            {
                VisualObservation patch = memory[i];
                if (patch != null && patch.Source == DreamRecombinator.CameraSource && patch.Day == day &&
                    patch.Trial > dream.Appendices[0].Timestamp)
                    newest = Math.Max(newest, patch.Trial);
            }
            if (newest < 0) return;

            var waking = new int[PatchCount];
            var seen = new bool[PatchCount];
            for (int i = 0; i < memory.Count; i++)
            {
                VisualObservation patch = memory[i];
                if (patch == null || patch.Source != DreamRecombinator.CameraSource || patch.Day != day ||
                    patch.Trial != newest || !DreamRecombinator.TryCameraPatchCell(patch.ObjectId.AsSpan(), out int cell) ||
                    !TryReadColor(patch.Color, out int rgb)) continue;
                waking[cell] = rgb;
                seen[cell] = true;
            }
            int count = 0, sum = 0;
            for (int i = 0; i < PatchCount; i++)
            {
                if (!seen[i]) continue;
                count++;
                sum += ChannelDelta(generated[i], waking[i]);
            }
            if (count < MinimumComparablePatches) return;
            float delta = sum / (3f * count);
            bool differs = delta >= DivergenceThreshold;
            library.AppendExperience(CheckId(day),
                differs ? "Waking colors differed from the generated dream colors"
                        : "Waking colors stayed near the generated dream colors",
                string.Format(CultureInfo.InvariantCulture,
                    "dreamRecord={0}; wakingTick={1}; comparablePatches={2}; meanChannelDelta={3:F2}; differs={4}",
                    DreamId(day), newest, count, delta, differs ? "true" : "false"),
                0.35f, newest, RealityCheckSource);
        }

        static int[] ReadPatches(string[] colors)
        {
            if (colors == null || colors.Length != PatchCount) return null;
            var result = new int[PatchCount];
            for (int i = 0; i < PatchCount; i++) if (!TryReadColor(colors[i], out result[i])) return null;
            return result;
        }

        static int[] ReadFragments(string evidence)
        {
            string[] fragments = evidence.Split(';');
            if (fragments.Length != PatchCount) return null;
            var result = new int[PatchCount];
            for (int i = 0; i < PatchCount; i++)
            {
                int start = fragments[i].IndexOf('#');
                if (start < 0 || fragments[i].Length < start + 7 ||
                    !int.TryParse(fragments[i].Substring(start + 1, 6), NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out result[i]))
                    return null;
            }
            return result;
        }

        static bool TryReadColor(string hex, out int color)
        {
            color = 0;
            return hex != null && hex.Length == 7 && hex[0] == '#' &&
                   int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out color);
        }

        static bool IsDigest(string value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char digit in value)
                if (!(digit >= '0' && digit <= '9') && !(digit >= 'a' && digit <= 'f') &&
                    !(digit >= 'A' && digit <= 'F')) return false;
            return true;
        }

        static float Delta(int[] a, int[] b)
        {
            int sum = 0;
            for (int i = 0; i < PatchCount; i++) sum += ChannelDelta(a[i], b[i]);
            return sum / (3f * PatchCount);
        }

        static int ChannelDelta(int a, int b) => Math.Abs((a >> 16) - (b >> 16)) +
            Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) + Math.Abs((a & 255) - (b & 255));
    }
}
