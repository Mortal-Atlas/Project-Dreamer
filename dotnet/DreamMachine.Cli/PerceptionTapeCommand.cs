using System;
using System.IO;
using System.Numerics;
using DreamMachine.Vision;

namespace DreamMachine.Cli
{
    // The pose tape contains the sensor's rotation only. Assessment truth lives in a separate file.
    static class PerceptionTapeCommand
    {
        public static int Run(string directory, string output, bool usePose)
        {
            const int width = 48, height = 36;
            const float tangent = .7f;
            using var writer = new StreamWriter(output);
            writer.WriteLine("scene,frame,id,x,y,width,height,identity,spatial_support");
            foreach (var scene in Directory.GetDirectories(directory))
            {
                string[] frames = Directory.GetFiles(scene, "*.rgba");
                Array.Sort(frames, StringComparer.Ordinal);
                string[] rotations = File.ReadAllLines(Path.Combine(scene, "yaw.txt"));
                if (rotations.Length != frames.Length) throw new InvalidDataException("Frame and rotation counts differ.");
                var model = new CameraWorldModel();
                float previous = 0f;
                for (int frame = 0; frame < frames.Length; frame++)
                {
                    float yaw = float.Parse(rotations[frame], System.Globalization.CultureInfo.InvariantCulture);
                    var rotation = usePose && frame > 0
                        ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, (previous - yaw) * (MathF.PI / 180f))
                        : (Quaternion?)null;
                    var pixels = File.ReadAllBytes(frames[frame]);
                    model.Observe(pixels, width, height, frame, previousToCurrentRetina: rotation,
                        projectionTangent: tangent, respectRetinalMask: true);
                    previous = yaw;
                    foreach (var track in model.Tracks)
                    {
                        if (track.Tick != frame || track.MissedViews != 0) continue;
                        writer.WriteLine(FormattableString.Invariant(
                            $"{Path.GetFileName(scene)},{frame},{track.Id},{track.X:R},{track.Y:R},{track.Width:R},{track.Height:R},{track.IdentityConfidence:R},{track.SpatialSupport:R}"));
                    }
                }
            }
            return 0;
        }
    }
}
