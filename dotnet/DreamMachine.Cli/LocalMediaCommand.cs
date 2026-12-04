using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Text;
using DreamMachine.Sim;
using DreamMachine.Vision;

namespace DreamMachine.Cli
{
    static class LocalMediaCommand
    {
        public static int RenderDream(string checkpoint, string learnerId, int day, string outputPath)
        {
            try
            {
                var world = WorldSimulation.LoadPrimaryCheckpoint(checkpoint);
                var learner = world?.Find(learnerId);
                var dream = learner?.State.Library.GetOrNull($"dream:camera:day{day}");
                byte[] pixels = DreamRecombinator.RenderCameraDream(dream);
                if (pixels == null)
                {
                    Console.Error.WriteLine("No reconstructible RGB dream for that learner and day.");
                    return 2;
                }

                const int width = DreamRecombinator.DreamWidth, height = DreamRecombinator.DreamHeight;
                using (FileStream output = new FileStream(outputPath, FileMode.CreateNew))
                {
                    output.Write(Encoding.ASCII.GetBytes($"P6\n{width} {height}\n255\n"));
                    for (int row = height - 1; row >= 0; row--)
                    for (int x = 0; x < width; x++)
                        output.Write(pixels, 4 * (row * width + x), 3);
                }

                // Analyze the rendered pixels with the same extractor as the cameras.
                var detected = new List<VisualObservation>(12);
                DreamRecombinator.ObserveCamera(pixels, width, height, 0, day, detected);
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    provenance = "dream-rgb-reconstruction",
                    learner = learnerId,
                    day,
                    image = Path.GetFileName(outputPath),
                    inputFragments = dream.Appendices[0].Evidence,
                    detectedPatches = detected.Select(patch => new { x = patch.BoundX, y = patch.BoundY, color = patch.Color })
                }, new JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
        }

        public static int Run(string input, string ffmpeg)
        {
            const int width = 16, height = 12, limit = 60;
            if (!File.Exists(input))
            {
                Console.Error.WriteLine("Supply a local image or video file.");
                return 2;
            }

            input = Path.GetFullPath(input);
            string extension = Path.GetExtension(input).ToLowerInvariant();
            bool still = extension is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".ppm" or ".webp";
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo(ffmpeg)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                }
            };
            foreach (string argument in new[]
            {
                "-nostdin", "-loglevel", "error", "-protocol_whitelist", "file,pipe", "-i", input,
                "-an", "-sn", "-dn", "-vf", still ? "scale=16:12" : "fps=1:start_time=0,scale=16:12",
                "-frames:v", still ? "1" : limit.ToString(), "-pix_fmt", "rgba", "-f", "rawvideo", "pipe:1"
            })
                process.StartInfo.ArgumentList.Add(argument);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            ConsoleCancelEventHandler cancel = (_, args) => { args.Cancel = true; timeout.Cancel(); };
            Console.CancelKeyPress += cancel;
            try
            {
                process.Start();
                using var stopDecoder = timeout.Token.Register(() =>
                {
                    try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                    catch (InvalidOperationException) { }
                });
                var bytes = new byte[width * height * 4];
                var features = new List<VisualObservation>(12);
                var frames = new List<object>();
                Stream output = process.StandardOutput.BaseStream;
                int firstByte;
                while (frames.Count < limit && (firstByte = output.ReadByte()) >= 0)
                {
                    bytes[0] = (byte)firstByte;
                    output.ReadExactly(bytes.AsSpan(1));
                    features.Clear();
                    DreamRecombinator.ObserveCamera(bytes, width, height, frames.Count, 0, features);
                    frames.Add(new
                    {
                        sampleSeconds = frames.Count,
                        patches = features.Select(patch => new
                        {
                            x = patch.BoundX, y = patch.BoundY,
                            width = patch.BoundW, height = patch.BoundH,
                            color = patch.Color
                        }).ToArray()
                    });
                }
                process.WaitForExit();
                if (timeout.IsCancellationRequested || process.ExitCode != 0 || frames.Count == 0)
                {
                    Console.Error.WriteLine("The media decoder did not return a complete sample.");
                    return 1;
                }
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    provenance = "researcher-supplied-media",
                    input = Path.GetFileName(input),
                    featureType = "mean-rgb-image-patches",
                    frames
                }, new JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }
            catch (Exception error) when (error is Win32Exception || error is IOException)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
            finally
            {
                Console.CancelKeyPress -= cancel;
            }
        }
    }
}
