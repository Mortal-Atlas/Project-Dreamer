using System;
using System.Collections.Generic;
using System.Globalization;
using DreamMachine.Libraries;
using DreamMachine.Util;
using DreamMachine.World;

namespace DreamMachine.Vision
{
    public struct MaskRegion
    {
        public int NumericId;
        public int MinX;
        public int MinY;
        public int MaxX;
        public int MaxY;
        public int PixelCount;

        public int Width { get { return MaxX - MinX + 1; } }
        public int Height { get { return MaxY - MinY + 1; } }
    }

    /// <summary>
    /// Decodes a Unity Perception-style ID buffer.
    /// Red + green*256 is the object id. Black is background.
    /// A learned detector can replace this later and still emit regions.
    /// </summary>
    public interface IObjectDetector
    {
        List<MaskRegion> Detect(byte[] rgba, int width, int height);
    }

    public sealed class IdMaskDecoder : IObjectDetector
    {
        public List<MaskRegion> Detect(byte[] rgba, int width, int height)
        {
            return Decode(rgba, width, height);
        }

        public static List<MaskRegion> Decode(byte[] rgba, int width, int height)
        {
            var found = new Dictionary<int, MaskRegion>();
            if (rgba == null || width <= 0 || height <= 0) return new List<MaskRegion>();
            int pixels = width * height;
            int bytes = rgba.Length / 4;
            int n = pixels < bytes ? pixels : bytes;
            for (int p = 0; p < n; p++)
            {
                int o = p * 4;
                int id = rgba[o] + (rgba[o + 1] << 8);
                if (id == 0) continue;
                int x = p % width;
                int y = p / width;
                MaskRegion region;
                if (!found.TryGetValue(id, out region))
                {
                    region = new MaskRegion
                    {
                        NumericId = id,
                        MinX = x,
                        MinY = y,
                        MaxX = x,
                        MaxY = y,
                        PixelCount = 0
                    };
                }
                if (x < region.MinX) region.MinX = x;
                if (y < region.MinY) region.MinY = y;
                if (x > region.MaxX) region.MaxX = x;
                if (y > region.MaxY) region.MaxY = y;
                region.PixelCount++;
                found[id] = region;
            }
            var list = new List<MaskRegion>();
            foreach (var pair in found) list.Add(pair.Value);
            return list;
        }

        public static void WriteId(byte[] rgba, int width, int x, int y, int id)
        {
            int o = (y * width + x) * 4;
            rgba[o] = (byte)(id & 255);
            rgba[o + 1] = (byte)((id >> 8) & 255);
            rgba[o + 2] = 1;
            rgba[o + 3] = 255;
        }
    }

    public sealed class VisualObservation
    {
        public string ObjectId;
        public string Category;
        public string Color;
        public string Shape;
        public int Day;
        public int Trial;
        public float BoundX;
        public float BoundY;
        public float BoundW;
        public float BoundH;
        public float WorldX;
        public float WorldY;
        public float WorldZ;
        public string Appearance;
        public int PixelCount;
        public string Source;
        public float? CameraHeadingDeg;
    }

    public sealed class DreamProp
    {
        public string SourceObjectId;
        public string Shape;
        public string Color;
        public float X;
        public float Z;
        public bool Recombined;
    }

    /// <summary>
    /// Night scene. Only props the baby actually saw are rebuilt.
    /// Library II may swap their places. It may not invent a new object.
    /// </summary>
    public sealed class DreamRecombinator
    {
        public const string CameraSource = "learner-rgb-keyframe";

        public static void ObserveCamera(byte[] rgba, int width, int height, int tick, int day,
            List<VisualObservation> observations, float? headingDeg = null, bool respectRetinalMask = false)
        {
            const int columns = 4, rows = 3;
            if (rgba == null || width < columns || height < rows || (long)width * height * 4 != rgba.LongLength)
                return;
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                int startX = x * width / columns, endX = (x + 1) * width / columns;
                int startY = y * height / rows, endY = (y + 1) * height / rows;
                int r = 0, g = 0, b = 0, count = 0;
                for (int py = startY; py < endY; py++)
                for (int px = startX; px < endX; px++)
                {
                    int offset = 4 * (py * width + px);
                    if (respectRetinalMask && rgba[offset + 3] == 0) continue;
                    r += rgba[offset]; g += rgba[offset + 1]; b += rgba[offset + 2];
                    count++;
                }
                if (count == 0) continue;
                observations.Add(new VisualObservation
                {
                    ObjectId = $"camera:{x}:{y}", Category = "image patch", Shape = "",
                    Source = CameraSource, Color = $"#{r / count:X2}{g / count:X2}{b / count:X2}",
                    Trial = tick, Day = day, PixelCount = count, CameraHeadingDeg = headingDeg,
                    BoundX = (float)x / columns, BoundY = (float)y / rows,
                    BoundW = 1f / columns, BoundH = 1f / rows
                });
            }
            if (observations.Count > 64) observations.RemoveRange(0, observations.Count - 64);
        }

        public static void ReconstructAtNight(IList<VisualObservation> memory, LibraryThree library, int day, int tick)
        {
            int newest = -1, previous = -1;
            float? newestHeading = null, previousHeading = null;
            for (int i = memory.Count - 1; i >= 0; i--)
            {
                var sample = memory[i];
                if (sample.Source != CameraSource) continue;
                if (newest < 0)
                {
                    newest = sample.Trial;
                    newestHeading = sample.CameraHeadingDeg;
                }
                else if (sample.Trial != newest)
                {
                    previous = sample.Trial;
                    previousHeading = sample.CameraHeadingDeg;
                    break;
                }
            }
            if (newest < 0) return;
            string episode = $"dream:camera:day{day}";
            if (library.GetOrNull(episode) != null) return;

            var fragments = new List<string>(12);
            int changed = 0;
            for (int i = 0; i < memory.Count; i++)
            {
                var recent = memory[i];
                if (recent.Source != CameraSource || recent.Trial != newest) continue;
                var older = recent;
                if (previous >= 0)
                {
                    for (int j = 0; j < i; j++)
                    {
                        var candidate = memory[j];
                        if (candidate.Source == CameraSource && candidate.Trial == previous &&
                            candidate.ObjectId == recent.ObjectId)
                            older = candidate;
                    }
                }
                bool varies = older.Color != recent.Color;
                if (varies) changed++;
                var fragment = varies && (fragments.Count + day) % 2 == 0 ? older : recent;
                fragments.Add($"{fragment.ObjectId}={fragment.Color}@{fragment.Trial}");
            }
            library.AppendExperience(episode, "Experienced reconstructed imagery",
                string.Join(";", fragments), 0.35f, tick, "dream-rgb-reconstruction");
            if (changed > 0 && newestHeading.HasValue && previousHeading.HasValue &&
                HeadingDifference(newestHeading.Value, previousHeading.Value) >= 12f)
                library.NoteIdea($"hyp:{episode}", "A change of viewing direction may alter the camera image.",
                    0.2f, tick, "dream-hypothesis-unverified");
        }

        public static void CompareWakingCameraViews(IList<VisualObservation> memory, LibraryThree library, int day)
        {
            string hypothesis = $"hyp:dream:camera:day{day}";
            string result = $"wake:camera:day{day}";
            if (library.GetOrNull(hypothesis)?.Source != "dream-hypothesis-unverified" ||
                library.GetOrNull(result) != null)
                return;

            int recent = -1, comparison = -1;
            float recentHeading = 0f, angle = 0f;
            for (int i = memory.Count - 1; i >= 0; i--)
            {
                var patch = memory[i];
                if (patch.Source != CameraSource || patch.Day != day || !patch.CameraHeadingDeg.HasValue) continue;
                if (recent < 0)
                {
                    recent = patch.Trial;
                    recentHeading = patch.CameraHeadingDeg.Value;
                }
                else if (patch.Trial != recent)
                {
                    angle = HeadingDifference(recentHeading, patch.CameraHeadingDeg.Value);
                    if (angle < 12f) continue;
                    comparison = patch.Trial;
                    break;
                }
            }
            if (comparison < 0) return;

            int count = 0, difference = 0;
            for (int i = 0; i < memory.Count; i++)
            {
                var patch = memory[i];
                if (patch.Source != CameraSource || patch.Trial != recent || patch.Day != day) continue;
                for (int j = 0; j < i; j++)
                {
                    var other = memory[j];
                    if (other.Source != CameraSource || other.Trial != comparison || other.Day != day ||
                        other.ObjectId != patch.ObjectId || !TryReadColor(patch.Color, out int p) ||
                        !TryReadColor(other.Color, out int q)) continue;
                    for (int channel = 0; channel < 3; channel++)
                        difference += Math.Abs(((p >> (channel * 8)) & 255) - ((q >> (channel * 8)) & 255));
                    count++;
                    break;
                }
            }
            if (count != 12) return;
            float meanChannelDelta = difference / (3f * count);
            library.AppendExperience(result,
                meanChannelDelta >= 12f ? "The waking views differed in color" : "The waking views had similar colors",
                FormattableString.Invariant($"hypothesis={hypothesis}; ticks={comparison},{recent}; headingDeltaDeg={angle:F1}; meanChannelDelta={meanChannelDelta:F2}"),
                .35f, recent, "waking-rgb-viewpoint-observation");
        }

        static float HeadingDifference(float a, float b) =>
            Math.Abs((a - b + 540f) % 360f - 180f);

        static bool TryReadColor(string hex, out int color)
        {
            color = 0;
            return hex != null && hex.Length == 7 && hex[0] == '#' &&
                int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out color);
        }

        public const int DreamWidth = 16, DreamHeight = 12;

        public static byte[] RenderCameraDream(BeliefRecord dream)
        {
            if (dream?.Source != "dream-rgb-reconstruction" || dream.Appendices.Count == 0)
                return null;
            var pixels = new byte[DreamWidth * DreamHeight * 4];
            string[] fragments = dream.Appendices[0].Evidence.Split(';');
            if (fragments.Length > 12) return null;
            foreach (string fragment in fragments)
            {
                if (!TryCameraPatchCell(fragment.AsSpan(0, Math.Max(0, fragment.IndexOf('='))), out int cell))
                    return null;
                int colorStart = fragment.IndexOf('#');
                if (colorStart < 0 || fragment.Length < colorStart + 7 ||
                    !int.TryParse(fragment.Substring(colorStart + 1, 6), NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out int rgb))
                    return null;
                int originX = (cell % 4) * 4, originY = (cell / 4) * 4;
                for (int y = originY; y < originY + 4; y++)
                for (int x = originX; x < originX + 4; x++)
                {
                    int offset = 4 * (y * DreamWidth + x);
                    pixels[offset] = (byte)(rgb >> 16);
                    pixels[offset + 1] = (byte)(rgb >> 8);
                    pixels[offset + 2] = (byte)rgb;
                    pixels[offset + 3] = 255;
                }
            }
            return pixels;
        }

        internal static bool TryCameraPatchCell(ReadOnlySpan<char> id, out int cell)
        {
            cell = 0;
            if (id.Length != 10 || !id.StartsWith("camera:".AsSpan(), StringComparison.Ordinal) ||
                id[8] != ':' || id[7] < '0' || id[7] > '3' || id[9] < '0' || id[9] > '2')
                return false;
            cell = (id[9] - '0') * 4 + id[7] - '0';
            return true;
        }

        public List<DreamProp> Remix(IList<VisualObservation> memory, LibraryTwo library, SeededRandom rng)
        {
            var props = new List<DreamProp>();
            if (memory == null || memory.Count == 0) return props;
            var seen = new List<VisualObservation>();
            var used = new HashSet<string>();
            for (int i = 0; i < memory.Count; i++)
            {
                if (memory[i] == null || memory[i].Source == CameraSource || string.IsNullOrEmpty(memory[i].ObjectId)) continue;
                if (!used.Add(memory[i].ObjectId)) continue;
                seen.Add(memory[i]);
            }
            for (int i = 0; i < seen.Count; i++)
            {
                VisualObservation obs = seen[i];
                props.Add(new DreamProp
                {
                    SourceObjectId = obs.ObjectId,
                    Shape = obs.Shape,
                    Color = obs.Color,
                    X = obs.WorldX,
                    Z = obs.WorldZ,
                    Recombined = false
                });
            }
            if (props.Count >= 2 && rng.NextFloat() < 0.75f)
            {
                int a = rng.NextInt(props.Count);
                int b = rng.NextInt(props.Count);
                if (a != b)
                {
                    float x = props[a].X;
                    float z = props[a].Z;
                    props[a].X = props[b].X;
                    props[a].Z = props[b].Z;
                    props[b].X = x;
                    props[b].Z = z;
                    props[a].Recombined = true;
                    props[b].Recombined = true;
                }
            }
            // Library II is consulted so the dream is a formulation, not a copy.
            // The sentences are not turned into new objects.
            if (library != null && seen.Count > 0)
            {
                var standIn = new ObjectInstance
                {
                    Id = seen[0].ObjectId,
                    Color = seen[0].Color,
                    Shape = seen[0].Shape,
                    Mark = "None"
                };
                library.Generate(standIn, null, rng.NextInt(100000));
            }
            return props;
        }
    }
}
