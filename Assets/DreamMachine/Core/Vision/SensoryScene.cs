using System;
using System.Collections.Generic;
using DreamMachine.Interfaces;

namespace DreamMachine.Vision
{
    /// <summary>
    /// Composes a scene from stored perceived patch colors and entity positions.
    /// VisualFeatures are not resampled into this image.
    /// </summary>
    public static class SensoryScene
    {
        public const int Width = 128;
        public const int Height = 96;

        public static ContentImage Compose(IndividualMindView view)
        {
            var image = new ContentImage
            {
                Width = Width,
                Height = Height,
                Rgba = new byte[Width * Height * 4]
            };
            if (view == null)
            {
                image.Missing.Add("agent");
                image.Missing.Add("perceived-frames");
                image.Note = "No mind view. No picture is drawn.";
                return image;
            }

            int painted = 0;
            for (int i = 0; i < view.PerceivedPatches.Count; i++)
            {
                PerceivedPatchView patch = view.PerceivedPatches[i];
                if (patch == null || !patch.HasColor || patch.BoundW <= 0f || patch.BoundH <= 0f) continue;
                Fill(image.Rgba, patch.BoundX, patch.BoundY, patch.BoundW, patch.BoundH, patch.R, patch.G, patch.B);
                painted++;
                if (patch.ObjectId.Length > 0) image.PatchIds.Add(patch.ObjectId);
            }

            for (int i = 0; i < view.Entities.Count; i++)
            {
                EntityIdentityView entity = view.Entities[i];
                if (entity == null || entity.EntityId.Length == 0) continue;
                PerceivedPatchView color = Match(view.PerceivedPatches, entity.EntityId);
                if (color == null) continue;
                float nx = (entity.X + 8f) / 16f;
                float ny = (entity.Z + 8f) / 16f;
                Fill(image.Rgba, nx, ny, 0.08f, 0.08f, color.R, color.G, color.B);
                painted++;
                image.PatchIds.Add(entity.EntityId);
            }

            if (painted == 0)
            {
                image.Rgba = Array.Empty<byte>();
                image.Width = 0;
                image.Height = 0;
                image.Missing.Add("perceived-frames");
                image.Note = "No stored perceived frames. VisualFeatures are not upscaled into a picture.";
                return image;
            }

            image.HasVisualFeatures = true;
            image.Note = "Composed " + Width + "x" + Height + " from " + painted
                + " perceived patch(es) and entity layout. Not a feature-map upscale and not a video.";
            return image;
        }

        static PerceivedPatchView Match(List<PerceivedPatchView> patches, string entityId)
        {
            for (int i = 0; i < patches.Count; i++)
            {
                PerceivedPatchView patch = patches[i];
                if (patch == null || !patch.HasColor) continue;
                if (string.Equals(patch.ObjectId, entityId, StringComparison.Ordinal)) return patch;
                if (patch.ObjectId.IndexOf(entityId, StringComparison.Ordinal) >= 0) return patch;
            }
            return null;
        }

        static void Fill(byte[] rgba, float x, float y, float w, float h, byte r, byte g, byte b)
        {
            int x0 = Clamp((int)Math.Floor(x * Width), 0, Width - 1);
            int y0 = Clamp((int)Math.Floor(y * Height), 0, Height - 1);
            int x1 = Clamp((int)Math.Ceiling((x + w) * Width), x0 + 1, Width);
            int y1 = Clamp((int)Math.Ceiling((y + h) * Height), y0 + 1, Height);
            for (int py = y0; py < y1; py++)
            for (int px = x0; px < x1; px++)
            {
                int o = (py * Width + px) * 4;
                rgba[o] = r;
                rgba[o + 1] = g;
                rgba[o + 2] = b;
                rgba[o + 3] = 255;
            }
        }

        static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    public static class EyeRenderBudget
    {
        public const int FastWidth = 256;
        public const int FastHeight = 144;
        public const int DetailWidth = 384;
        public const int DetailHeight = 216;
        public const int PreviousFastPixels = 96 * 64;

        public static int Pixels(bool fast) => fast ? FastWidth * FastHeight : DetailWidth * DetailHeight;

        public const string CostNote =
            "Eye cameras are 256x144 in fast mode (36864 px, 6x the previous 96x64) and 384x216 in detail (82944 px). "
            + "They render on the vision interval with bilinear filtering, not every world tick.";
    }
}
