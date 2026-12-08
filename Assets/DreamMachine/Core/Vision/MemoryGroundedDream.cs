using System;
using System.Collections.Generic;
using System.Reflection;
using DreamMachine.Interfaces;
using DreamMachine.Mind;

namespace DreamMachine.Vision
{
    public enum ImageProvenance
    {
        Recalled = 0,
        Imagined = 1,
        External = 2
    }

    public sealed class GroundedDreamFrame
    {
        public ImageProvenance Provenance;
        public int Width;
        public int Height;
        public byte[] Rgba = Array.Empty<byte>();
        public readonly List<string> EntityIds = new List<string>();
        public string Note = "";
    }

    public sealed class GroundedDreamSequence
    {
        public GroundedDreamFrame Recalled;
        public readonly List<GroundedDreamFrame> Imagined = new List<GroundedDreamFrame>();
        public string Diagnosis = "";
        public bool LowFidelityFallback;
    }

    /// <summary>
    /// Builds dream frames only from retained eye keyframes and ids already stored on the canvas.
    /// It has no path to a live camera or the world simulation.
    /// </summary>
    public static class MemoryGroundedDream
    {
        public const int FrameCount = 4;

        public static GroundedDreamSequence Build(VisualKeyframeMemory memory, IndividualMindView mind, SharedMentalCanvas canvas)
        {
            var sequence = new GroundedDreamSequence();
            if (memory == null || memory.Keyframes.Count == 0)
            {
                sequence.Diagnosis = "No retained eye keyframes. Sleep did not queue a render. HTTP 200 does not create a job. Active dream session is separate and may still be missing.";
                sequence.LowFidelityFallback = true;
                return sequence;
            }

            var decoded = new List<DecodedKeyframe>();
            for (int i = 0; i < memory.Keyframes.Count; i++)
            {
                VisualKeyframeRecord rec = memory.Keyframes[i];
                if (rec == null || string.IsNullOrEmpty(rec.PngBase64)) continue;
                byte[] png;
                try { png = Convert.FromBase64String(rec.PngBase64); }
                catch (FormatException) { continue; }
                if (!DreamMediaVerifier.TryDecodeAndValidatePng(png, out int w, out int h, out byte[] rgba, out _)) continue;
                decoded.Add(new DecodedKeyframe { Record = rec, Width = w, Height = h, Rgba = rgba });
            }
            if (decoded.Count == 0)
            {
                sequence.Diagnosis = "Keyframes are listed but none of the stored PNGs decoded. No render was queued.";
                return sequence;
            }

            DecodedKeyframe newest = decoded[decoded.Count - 1];
            sequence.Recalled = new GroundedDreamFrame
            {
                Provenance = ImageProvenance.Recalled,
                Width = newest.Width,
                Height = newest.Height,
                Rgba = (byte[])newest.Rgba.Clone(),
                Note = "RECALLED " + newest.Record.KeyframeId
            };
            if (!string.IsNullOrEmpty(newest.Record.LinkedMemoryId))
                sequence.Recalled.EntityIds.Add(newest.Record.LinkedMemoryId);

            int width = newest.Width;
            int height = newest.Height;
            var segments = Segments(decoded);
            bool recombined = decoded.Count > 1;
            for (int f = 0; f < FrameCount; f++)
            {
                float slide = recombined ? f / (float)(FrameCount - 1) : f * 0.08f;
                var frame = new GroundedDreamFrame
                {
                    Provenance = recombined ? ImageProvenance.Imagined : ImageProvenance.Recalled,
                    Width = width,
                    Height = height,
                    Rgba = new byte[width * height * 4],
                    Note = recombined ? "IMAGINED composite " + f : "RECALLED pan " + f + " (only one keyframe; no second memory to recombine)"
                };
                Paint(frame, decoded, segments, slide);
                sequence.Imagined.Add(frame);
            }
            if (canvas != null) Project(sequence, canvas);
            if (!recombined)
                sequence.Diagnosis = "One retained keyframe. Frames are a pan of that memory, tagged RECALLED. An imagined composite needs a second retained keyframe. LTX is not given rectangle blocks.";
            else
                sequence.Diagnosis = "Imagined sequence uses " + decoded.Count + " retained keyframes. LTX is conditioned on those frames.";
            return sequence;
        }

        public static void Project(GroundedDreamSequence sequence, SharedMentalCanvas canvas)
        {
            if (sequence == null || canvas == null) return;
            for (int f = 0; f < sequence.Imagined.Count; f++)
            {
                GroundedDreamFrame frame = sequence.Imagined[f];
                canvas.ProjectInternalExperience(
                    CanvasSourceKind.Dream,
                    "dream-frame-" + f,
                    frame.Provenance.ToString(),
                    frame.Note,
                    f / (float)Math.Max(1, FrameCount - 1), 0.5f, 0.2f,
                    0.7f, 0.4f, 0f,
                    f * 250L,
                    frame.EntityIds.Count > 0 ? frame.EntityIds[0] : "",
                    frame.Provenance.ToString());
            }
        }

        public static bool ApiTouchesLiveCapture()
        {
            MethodInfo method = typeof(MemoryGroundedDream).GetMethod("Build");
            ParameterInfo[] parameters = method.GetParameters();
            for (int i = 0; i < parameters.Length; i++)
            {
                string name = parameters[i].ParameterType.Name;
                if (name.Contains("Camera") || name.Contains("WorldSimulation") || name.Contains("Transform"))
                    return true;
            }
            return false;
        }

        static void Paint(GroundedDreamFrame frame, List<DecodedKeyframe> decoded, List<Segment> segments, float slide)
        {
            int width = frame.Width;
            int height = frame.Height;
            Array.Clear(frame.Rgba, 0, frame.Rgba.Length);
            segments.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            for (int s = 0; s < segments.Count; s++)
            {
                Segment seg = segments[s];
                DecodedKeyframe source = decoded[Math.Min(seg.Source, decoded.Count - 1)];
                int shift = (int)(slide * width * 0.15f);
                BlitCell(frame.Rgba, width, height, source, seg, shift);
                if (!frame.EntityIds.Contains(seg.Id)) frame.EntityIds.Add(seg.Id);
            }
        }

        static void BlitCell(byte[] dst, int dw, int dh, DecodedKeyframe source, Segment seg, int shift)
        {
            int x0 = Clamp((int)(seg.X * dw) + shift, 0, dw - 1);
            int y0 = Clamp((int)(seg.Y * dh), 0, dh - 1);
            int x1 = Clamp(x0 + Math.Max(1, (int)(seg.W * dw)), x0 + 1, dw);
            int y1 = Clamp(y0 + Math.Max(1, (int)(seg.H * dh)), y0 + 1, dh);
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int sx = Clamp((int)(seg.X * source.Width) + (x - x0), 0, source.Width - 1);
                int sy = Clamp((int)(seg.Y * source.Height) + (y - y0), 0, source.Height - 1);
                int so = (sy * source.Width + sx) * 4;
                int dO = (y * dw + x) * 4;
                dst[dO] = source.Rgba[so];
                dst[dO + 1] = source.Rgba[so + 1];
                dst[dO + 2] = source.Rgba[so + 2];
                dst[dO + 3] = 255;
            }
        }

        static List<Segment> Segments(List<DecodedKeyframe> decoded)
        {
            var list = new List<Segment>();
            const int grid = 4;
            for (int s = 0; s < decoded.Count; s++)
            {
                DecodedKeyframe frame = decoded[s];
                for (int gy = 0; gy < grid; gy++)
                for (int gx = 0; gx < grid; gx++)
                {
                    int r = 0, g = 0, b = 0, n = 0;
                    int x0 = gx * frame.Width / grid;
                    int x1 = (gx + 1) * frame.Width / grid;
                    int y0 = gy * frame.Height / grid;
                    int y1 = (gy + 1) * frame.Height / grid;
                    for (int y = y0; y < y1; y += 2)
                    for (int x = x0; x < x1; x += 2)
                    {
                        int o = (y * frame.Width + x) * 4;
                        r += frame.Rgba[o];
                        g += frame.Rgba[o + 1];
                        b += frame.Rgba[o + 2];
                        n++;
                    }
                    if (n == 0) continue;
                    int bucket = ((r / n) / 32) * 10000 + ((g / n) / 32) * 100 + ((b / n) / 32);
                    list.Add(new Segment
                    {
                        Id = "seg:" + bucket,
                        Source = s,
                        X = gx / (float)grid,
                        Y = gy / (float)grid,
                        W = 1f / grid,
                        H = 1f / grid,
                        Depth = gy / (float)grid
                    });
                }
            }
            return list;
        }

        static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        sealed class DecodedKeyframe
        {
            public VisualKeyframeRecord Record;
            public int Width;
            public int Height;
            public byte[] Rgba;
        }

        sealed class Segment
        {
            public string Id;
            public int Source;
            public float X, Y, W, H, Depth;
        }
    }
}
