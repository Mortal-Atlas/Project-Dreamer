using System;
using System.Collections.Generic;
using DreamMachine.Interfaces;

namespace DreamMachine.Vision
{
    /// <summary>
    /// Researcher picture built only from VisualFeatures on AgentInterfaceReader's view.
    /// Summaries, labels, and placeholder cues do not contribute pixels.
    /// </summary>
    public sealed class ContentImage
    {
        public bool HasVisualFeatures;
        public int Width;
        public int Height;
        public byte[] Rgba = Array.Empty<byte>();
        public readonly List<string> PatchIds = new List<string>();
        public readonly List<string> Missing = new List<string>();
        public string Note = "";
    }

    public static class DreamContentImage
    {
        public static ContentImage From(IndividualMindView view)
        {
            var image = new ContentImage();
            if (view == null)
            {
                image.Missing.Add("agent");
                image.Missing.Add("visual-features");
                image.Note = "No mind view. No picture is drawn.";
                return image;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var patches = new List<float[]>();
            Take(view.Entities, e => e.EntityId, e => e.VisualFeatures, seen, patches, image.PatchIds);
            if (view.Dream != null)
            {
                for (int i = 0; i < view.Dream.Frames.Count; i++)
                {
                    DreamFrameView frame = view.Dream.Frames[i];
                    if (frame.VisualFeatures == null || frame.VisualFeatures.Length == 0) continue;
                    string id = "dream-frame-" + frame.Index;
                    if (!seen.Add(id)) continue;
                    patches.Add(frame.VisualFeatures);
                    image.PatchIds.Add(id);
                }
            }
            for (int i = 0; i < view.SensoryFrames.Count; i++)
            {
                SensoryFrameView frame = view.SensoryFrames[i];
                if (frame.VisualFeatures == null || frame.VisualFeatures.Length == 0) continue;
                string id = frame.EntityId != null && frame.EntityId.Length > 0 ? frame.EntityId : "sense-" + frame.Index;
                if (!seen.Add(id)) continue;
                patches.Add(frame.VisualFeatures);
                image.PatchIds.Add(id);
            }

            if (patches.Count == 0)
            {
                image.Missing.Add("visual-features");
                image.Note = "No stored visual feature map. Text summaries are not used as a picture.";
                return image;
            }

            const int cell = 4;
            image.HasVisualFeatures = true;
            image.Width = cell * patches.Count;
            image.Height = cell;
            image.Rgba = new byte[image.Width * image.Height * 4];
            for (int p = 0; p < patches.Count; p++)
            {
                float[] patch = patches[p];
                for (int y = 0; y < cell; y++)
                {
                    for (int x = 0; x < cell; x++)
                    {
                        int src = y * cell + x;
                        float value = src < patch.Length ? patch[src] : 0f;
                        if (value < -1f) value = -1f;
                        if (value > 1f) value = 1f;
                        byte gray = (byte)Math.Round((value + 1f) * 0.5f * 255f);
                        int dst = ((y * image.Width) + (p * cell + x)) * 4;
                        image.Rgba[dst] = gray;
                        image.Rgba[dst + 1] = gray;
                        image.Rgba[dst + 2] = gray;
                        image.Rgba[dst + 3] = 255;
                    }
                }
            }
            image.Note = "Content-derived " + image.Width + "x" + image.Height
                + " feature map from " + patches.Count + " VisualFeatures tensor(s). Not a video and not a text prompt.";
            return image;
        }

        public static bool AllowsExternalConditioning(ContentImage image)
            => image != null && image.HasVisualFeatures && image.Rgba != null && image.Rgba.Length > 0;

        static void Take<T>(IReadOnlyList<T> rows, Func<T, string> idOf, Func<T, float[]> patchOf,
            HashSet<string> seen, List<float[]> patches, List<string> ids)
        {
            if (rows == null) return;
            for (int i = 0; i < rows.Count; i++)
            {
                float[] patch = patchOf(rows[i]);
                if (patch == null || patch.Length == 0) continue;
                string id = idOf(rows[i]) ?? "";
                if (id.Length == 0) id = "patch-" + i;
                if (!seen.Add(id)) continue;
                patches.Add(patch);
                ids.Add(id);
            }
        }
    }

    public static class DreamRenderPresets
    {
        public static readonly string[] Names = { "lightweight", "standard", "high", "fragmented", "extended" };

        public static DreamRenderQualityConfig Create(string name)
        {
            switch (name)
            {
                case "lightweight":
                    return new DreamRenderQualityConfig { Width = 320, Height = 180, Fps = 8, DurationSeconds = 2f, QualityPreset = "lightweight" };
                case "high":
                    return new DreamRenderQualityConfig { Width = 1280, Height = 720, Fps = 16, DurationSeconds = 6f, QualityPreset = "high" };
                case "fragmented":
                    return new DreamRenderQualityConfig { Width = 640, Height = 360, Fps = 12, DurationSeconds = 2.5f, QualityPreset = "fragmented" };
                case "extended":
                    return new DreamRenderQualityConfig { Width = 640, Height = 360, Fps = 12, DurationSeconds = 12f, QualityPreset = "extended" };
                default:
                    return new DreamRenderQualityConfig { Width = 640, Height = 360, Fps = 12, DurationSeconds = 4f, QualityPreset = "standard" };
            }
        }

        public const string OwnerSteps =
            "Windows machine D:\\Games\\Project Dreamer\\Project Dreamer. Start local ComfyUI with the LTX checkpoint under models/checkpoints and the scaled FP8 T5 encoder under models/text_encoders: python main.py --listen 127.0.0.1 --port 8197 --disable-all-custom-nodes --cpu-vae --lowvram --reserve-vram 1.0. "
            + "Launch Unity with -dreamer-night-spool <folder> and let one night finish. Research hub must show a VisualFeatures map before any external job. "
            + "Then: python tools/nightly_dream.py <folder> --cli dotnet/DreamMachine.Cli/bin/Release/net8.0/DreamMachine.Cli.dll --ffmpeg <ffmpeg> --prompt \"<short cue>\" --watch. "
            + "A prompt without that feature map is not a dream video. Probe http://127.0.0.1:8197/system_stats. Until it answers, status stays unavailable.";

        public static string ExternalJobNote(string preset, bool hasImage)
        {
            DreamRenderQualityConfig cfg = Create(preset);
            string size = cfg.Width + "x" + cfg.Height + " @" + cfg.Fps + "fps " + cfg.DurationSeconds.ToString("0.0") + "s preset " + cfg.QualityPreset + ". ";
            if (!hasImage)
                return size + "Not queued. A text prompt cannot condition LTX without VisualFeatures. Status: unavailable. " + OwnerSteps;
            return size + "The external job may use the VisualFeatures map as the image condition. The preset does not change the Squire's frames. "
                + "This note is not a completed video. " + OwnerSteps;
        }
    }
}
