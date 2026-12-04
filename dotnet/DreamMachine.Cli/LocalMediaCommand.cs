using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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

        public static int AnalyzeGenerated(string input, string manifest, string ffmpeg)
        {
            try
            {
                using var manifestStream = File.OpenRead(manifest);
                using var document = JsonDocument.Parse(manifestStream);
                var metadata = document.RootElement;
                using var video = File.OpenRead(input);
                string hash = Convert.ToHexString(SHA256.HashData(video));
                if (metadata.GetProperty("provenance").GetString() != "generated-neural-video" ||
                    !string.Equals(metadata.GetProperty("outputSha256").GetString(), hash,
                        StringComparison.OrdinalIgnoreCase))
                {
                    Console.Error.WriteLine("The media does not match its neural generation manifest.");
                    return 2;
                }
                int fps = metadata.GetProperty("framesPerSecond").GetInt32();
                if (fps < 1 || fps > 60) return 2;
                return Run(input, ffmpeg, fps, metadata);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or
                                          KeyNotFoundException or InvalidOperationException or FormatException)
            {
                Console.Error.WriteLine(error.Message);
                return 2;
            }
        }

        public static int Run(string input, string ffmpeg) => Run(input, ffmpeg, 1, null);

        static int Run(string input, string ffmpeg, int samplesPerSecond, JsonElement? generation)
        {
            const int width = 32, height = 24, limit = 60;
            if (!File.Exists(input))
            {
                Console.Error.WriteLine("Supply a local image or video file.");
                return 2;
            }

            input = Path.GetFullPath(input);
            string extension = Path.GetExtension(input).ToLowerInvariant();
            bool still = generation == null && extension is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".ppm" or ".webp";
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
                "-an", "-sn", "-dn", "-vf", (still ? "" : $"fps={samplesPerSecond}:start_time=0,") +
                    $"scale={width}:{height}",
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
                var model = new CameraWorldModel();
                var frames = new List<object>();
                Stream output = process.StandardOutput.BaseStream;
                int firstByte;
                while (frames.Count < limit && (firstByte = output.ReadByte()) >= 0)
                {
                    bytes[0] = (byte)firstByte;
                    output.ReadExactly(bytes.AsSpan(1));
                    features.Clear();
                    DreamRecombinator.ObserveCamera(bytes, width, height, frames.Count, 0, features);
                    model.Observe(bytes, width, height, frames.Count);
                    frames.Add(new
                    {
                        sampleSeconds = (double)frames.Count / samplesPerSecond,
                        patches = features.Select(patch => new
                        {
                            x = patch.BoundX, y = patch.BoundY,
                            width = patch.BoundW, height = patch.BoundH,
                            color = patch.Color
                        }).ToArray(),
                        tracks = model.Tracks.Select(track => new
                        {
                            id = track.Id,
                            lastSampleSeconds = (double)track.Tick / samplesPerSecond,
                            x = track.X,
                            y = track.Y,
                            dxPerSecond = track.DxPerTick * samplesPerSecond,
                            dyPerSecond = track.DyPerTick * samplesPerSecond,
                            width = track.Width,
                            height = track.Height,
                            rgb = track.Rgb,
                            confidence = track.Confidence,
                            predictedFromSampleSeconds = (double?)track.PredictionSourceTick / samplesPerSecond,
                            imagePredictionError = track.ImagePredictionError,
                            missedSamples = track.MissedViews,
                            reappearances = track.Reappearances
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
                    provenance = generation == null ? "researcher-supplied-media" : "generated-neural-video",
                    generation,
                    input = Path.GetFileName(input),
                    featureType = "mean-rgb-image-patches",
                    trackType = "image-plane-hypotheses-inferred-from-rgb",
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
