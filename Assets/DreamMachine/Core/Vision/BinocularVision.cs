using System;

namespace DreamMachine.Vision
{
    /// <summary>Matches calibrated, rectified retinal images without scene geometry or object labels.</summary>
    public sealed class BinocularVision
    {
        public const int Width = 48, Height = 36;
        const int Area = Width * Height;
        public readonly byte[] Fused = new byte[Area * 4];
        public readonly float[] Disparity = new float[Area];
        public readonly float[] Depth = new float[Area];
        public readonly byte[] Confidence = new byte[Area];
        public float FusionConfidence { get; private set; }
        public bool HasUnfusedViews { get; private set; }
        public bool RightReference { get; private set; }

        public void Observe(byte[] left, byte[] right, float baseline, float focalPixels, bool canFuse, bool preferRight = false)
        {
            if (left?.Length != Fused.Length || right?.Length != Fused.Length)
                throw new ArgumentException("Expected two rectified RGBA retinas.");
            Array.Clear(Disparity, 0, Area);
            Array.Clear(Depth, 0, Area);
            Array.Clear(Confidence, 0, Area);
            bool leftAvailable = HasImage(left);
            HasUnfusedViews = !canFuse && leftAvailable && HasImage(right);
            bool useRight = !leftAvailable || (HasUnfusedViews && preferRight);
            RightReference = useRight;
            Buffer.BlockCopy(useRight ? right : left, 0, Fused, 0, Fused.Length);
            FusionConfidence = 0f;
            if (!canFuse || !leftAvailable || baseline <= 0f || focalPixels <= 0f) return;

            int evidenced = 0;
            int textured = 0;
            for (int y = 1; y < Height - 1; y += 2)
            for (int x = 1; x < Width - 1; x += 2)
            {
                if (!HasTexture(left, x, y)) continue;
                textured++;
                int match = Match(left, right, x, y, -1, out int margin);
                if (match < 0 || Match(right, left, match, y, 1, out _) != x) continue;
                evidenced++;
                int disparity = x - match;
                for (int dy = 0; dy <= 1; dy++)
                for (int dx = 0; dx <= 1; dx++)
                {
                    int target = (y + dy) * Width + x + dx;
                    int peer = target - disparity;
                    if (left[target * 4 + 3] == 0 || right[peer * 4 + 3] == 0) continue;
                    Disparity[target] = disparity;
                    Depth[target] = disparity == 0 ? 0f : baseline * focalPixels / disparity;
                    Confidence[target] = (byte)Math.Min(255, margin / 2);
                    for (int channel = 0; channel < 3; channel++)
                        Fused[target * 4 + channel] = (byte)((left[target * 4 + channel] + right[peer * 4 + channel]) / 2);
                }
            }
            FusionConfidence = textured == 0 ? 0f : (float)evidenced / textured;
        }

        static bool HasImage(byte[] pixels)
        {
            for (int i = 3; i < pixels.Length; i += 4)
                if (pixels[i] != 0) return true;
            return false;
        }

        public static bool TryMeasureDetail(byte[] retinal, float x, float y, out float detail)
        {
            int px = Math.Clamp((int)(x * Width), 4, Width - 6);
            int py = Math.Clamp((int)(y * Height), 4, Height - 5);
            int valid = 0, changes = 0;
            for (int dy = -4; dy <= 4; dy++)
            for (int dx = -4; dx <= 4; dx++)
            {
                int i = ((py + dy) * Width + px + dx) * 4;
                if (retinal[i + 3] == 0 || retinal[i + 7] == 0) continue;
                valid++;
                for (int c = 0; c < 3; c++) changes += Math.Abs(retinal[i + c] - retinal[i + 4 + c]);
            }
            detail = valid == 0 ? 0f : changes / (valid * 765f);
            return valid >= 60;
        }

        public bool TryDepthAt(float x, float y, out float depth, out float confidence)
        {
            depth = 0f;
            confidence = 0f;
            int px = Math.Clamp((int)(x * Width), 2, Width - 3);
            int py = Math.Clamp((int)(y * Height), 2, Height - 3);
            int weight = 0;
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int i = (py + dy) * Width + px + dx;
                if (Depth[i] <= 0f) continue;
                weight += Confidence[i];
                depth += Confidence[i] * Depth[i];
            }
            if (weight == 0) return false;
            depth /= weight;
            confidence = weight / (25f * 255f);
            return true;
        }

        public void ApplyOptics(byte[] source, byte[] output, OcularState state, float tangent, int eye = 0)
        {
            const int width = BinocularVision.Width, height = BinocularVision.Height;
            float yaw = eye < 0 ? state.LeftYaw : eye > 0 ? state.RightYaw : (state.LeftYaw + state.RightYaw) * .5f;
            float pitch = eye < 0 ? state.LeftPitch : eye > 0 ? state.RightPitch : (state.LeftPitch + state.RightPitch) * .5f;
            float cx = .5f + .5f * MathF.Tan(yaw * (MathF.PI / 180f)) / (tangent * width / height);
            float cy = .5f - .5f * MathF.Tan(pitch * (MathF.PI / 180f)) / tangent;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x, a = i * 4;
                output[a + 3] = source[a + 3];
                float eccentricity = Math.Max(MathF.Abs((x + .5f) / width - cx), MathF.Abs((y + .5f) / height - cy));
                float depth = Depth[i];
                float defocus = depth > 0f ? MathF.Abs(1f / depth - state.FocusDiopters) * (.45f + state.Pupil) : 0f;
                int radius = eccentricity > .29f || defocus > .65f ? 1 : 0;
                if (eccentricity > .48f || defocus > 1.7f) radius = 2;
                int left = (y * width + Math.Max(0, x - radius)) * 4;
                int right = (y * width + Math.Min(width - 1, x + radius)) * 4;
                int down = (Math.Max(0, y - radius) * width + x) * 4;
                int up = (Math.Min(height - 1, y + radius) * width + x) * 4;
                int aa = source[left + 3] != 0 ? left : a, bb = source[right + 3] != 0 ? right : a;
                int cc = source[down + 3] != 0 ? down : a, dd = source[up + 3] != 0 ? up : a;
                for (int c = 0; c < 3; c++)
                    output[a + c] = (byte)((2 * source[a + c] + source[aa + c] + source[bb + c] + source[cc + c] + source[dd + c]) / 6);
            }
        }

        static bool HasTexture(byte[] pixels, int x, int y)
        {
            int a = (y * Width + x) * 4;
            if (pixels[a + 3] == 0) return false;
            int contrast = 0;
            for (int offset = -1; offset <= 1; offset += 2)
            for (int channel = 0; channel < 3; channel++)
            {
                contrast += Math.Abs(pixels[a + channel] - pixels[a + offset * 4 + channel]);
                contrast += Math.Abs(pixels[a + channel] - pixels[a + offset * Width * 4 + channel]);
            }
            return contrast >= 60;
        }

        static int Match(byte[] source, byte[] target, int x, int y, int direction, out int margin)
        {
            int best = int.MaxValue, second = int.MaxValue, winner = -1;
            for (int disparity = 0; disparity <= 9; disparity++)
            {
                int candidate = x + direction * disparity;
                if (candidate < 1 || candidate >= Width - 1) break;
                int cost = Cost(source, target, x, candidate, y);
                if (cost < best) { second = best; best = cost; winner = candidate; }
                else if (cost < second) second = cost;
            }
            margin = second == int.MaxValue ? 0 : second - best;
            return best <= 420 && margin >= 72 ? winner : -1;
        }

        static int Cost(byte[] source, byte[] target, int x, int peer, int y)
        {
            int cost = 0;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int a = ((y + dy) * Width + x + dx) * 4;
                int b = ((y + dy) * Width + peer + dx) * 4;
                if (source[a + 3] == 0 || target[b + 3] == 0) return int.MaxValue;
                for (int c = 0; c < 3; c++) cost += Math.Abs(source[a + c] - target[b + c]);
            }
            return cost;
        }
    }
}
