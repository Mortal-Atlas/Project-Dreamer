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
                    output.Write(DreamPpm(pixels, learner, dream));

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

        static byte[] DreamPpm(byte[] pixels, SimChild learner, DreamMachine.Libraries.BeliefRecord dream)
        {
            const int width = DreamRecombinator.DreamWidth, height = DreamRecombinator.DreamHeight;
            using var stream = new MemoryStream();
            var origin = JsonSerializer.SerializeToUtf8Bytes(new
            {
                learner.Spec.Id,
                learner.Spec.BirthSeed,
                episode = dream.Id,
                dream.Appendices[0].Timestamp,
                dream.Appendices[0].Evidence
            });
            string binding = Convert.ToHexString(SHA256.HashData(origin));
            stream.Write(Encoding.ASCII.GetBytes($"P6\n# dreamer-origin {binding}\n{width} {height}\n255\n"));
            for (int row = height - 1; row >= 0; row--)
            for (int x = 0; x < width; x++)
                stream.Write(pixels, 4 * (row * width + x), 3);
            return stream.ToArray();
        }

        /// <summary>
        /// Admits a verified neural clip into one learner's dream life. The clip must match its manifest and the
        /// manifest input must be this learner's own reconstructed dream image. The source checkpoint is never
        /// modified; a new checkpoint is written.
        /// </summary>
        public static int IngestDreamVideo(string checkpoint, string learnerId, int day, string clip, string manifest,
            string outputCheckpoint, string ffmpeg)
        {
            try
            {
                if (File.Exists(outputCheckpoint))
                {
                    Console.Error.WriteLine("The output checkpoint already exists; it is never overwritten.");
                    return 2;
                }
                var world = WorldSimulation.LoadPrimaryCheckpoint(checkpoint);
                var learner = world?.Find(learnerId);
                var dream = learner?.State.Library.GetOrNull($"dream:camera:day{day}");
                byte[] pixels = DreamRecombinator.RenderCameraDream(dream);
                if (pixels == null)
                {
                    Console.Error.WriteLine("No reconstructible RGB dream for that learner and day.");
                    return 2;
                }

                using var manifestStream = File.OpenRead(manifest);
                using var document = JsonDocument.Parse(manifestStream);
                var metadata = document.RootElement;
                using var clipStream = File.OpenRead(clip);
                string clipHash = Convert.ToHexString(SHA256.HashData(clipStream));
                string dreamHash = Convert.ToHexString(SHA256.HashData(DreamPpm(pixels, learner, dream)));
                if (metadata.GetProperty("provenance").GetString() != "generated-neural-video" ||
                    metadata.GetProperty("inputProvenance").GetString() != "dream-rgb-reconstruction" ||
                    !string.Equals(metadata.GetProperty("outputSha256").GetString(), clipHash, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(metadata.GetProperty("inputSha256").GetString(), dreamHash, StringComparison.OrdinalIgnoreCase))
                {
                    Console.Error.WriteLine("The clip is not a verified generation from this learner's reconstructed dream.");
                    return 2;
                }
                int fps = metadata.GetProperty("framesPerSecond").GetInt32();
                if (fps < 1 || fps > 60) return 2;
                string seed = "unknown";
                if (metadata.TryGetProperty("seed", out var seedValue) && seedValue.TryGetUInt64(out ulong topLevelSeed))
                    seed = topLevelSeed.ToString(System.Globalization.CultureInfo.InvariantCulture);
                else if (metadata.TryGetProperty("workflow", out var workflow) &&
                    workflow.TryGetProperty("10", out var sampler) &&
                    sampler.GetProperty("inputs").TryGetProperty("noise_seed", out var workflowSeed) &&
                    workflowSeed.TryGetUInt64(out ulong embeddedSeed))
                    seed = embeddedSeed.ToString(System.Globalization.CultureInfo.InvariantCulture);

                List<string[]> frames = DecodePatches(clip, ffmpeg, fps);
                if (frames == null)
                {
                    Console.Error.WriteLine("The media decoder did not return a complete sample.");
                    return 1;
                }
                if (!NeuralDreamIntake.Ingest(learner.State.Library, day, world.TickCount, dreamHash, clipHash, seed,
                        frames, out string reason))
                {
                    Console.Error.WriteLine(reason);
                    return 2;
                }

                WorldSimulation.PublishCheckpoint(outputCheckpoint, world.CaptureCheckpoint(),
                    path => WorldSimulation.LoadPrimaryCheckpoint(path) != null, replaceExisting: false);
                var record = learner.State.Library.GetOrNull(NeuralDreamIntake.DreamId(day));
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    provenance = NeuralDreamIntake.GeneratedSource,
                    learner = learnerId,
                    day,
                    sampledFrames = frames.Count,
                    record = record.Id,
                    confidence = record.Confidence,
                    evidence = record.Appendices[0].Evidence,
                    checkpoint = Path.GetFileName(outputCheckpoint)
                }, new JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or
                                          KeyNotFoundException or InvalidOperationException or FormatException or
                                          Win32Exception)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
        }

        static List<string[]> DecodePatches(string input, string ffmpeg, int samplesPerSecond)
        {
            const int width = 32, height = 24, limit = 60;
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true }
            };
            foreach (string argument in new[]
            {
                "-nostdin", "-loglevel", "error", "-protocol_whitelist", "file,pipe", "-i", Path.GetFullPath(input),
                "-an", "-sn", "-dn", "-vf", $"fps={samplesPerSecond}:start_time=0,scale={width}:{height},vflip",
                "-frames:v", limit.ToString(), "-pix_fmt", "rgba", "-f", "rawvideo", "pipe:1"
            })
                process.StartInfo.ArgumentList.Add(argument);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            process.Start();
            using var stopDecoder = timeout.Token.Register(() =>
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
            });
            var bytes = new byte[width * height * 4];
            var features = new List<VisualObservation>(12);
            var frames = new List<string[]>();
            Stream output = process.StandardOutput.BaseStream;
            int firstByte;
            while (frames.Count < limit && (firstByte = output.ReadByte()) >= 0)
            {
                bytes[0] = (byte)firstByte;
                output.ReadExactly(bytes.AsSpan(1));
                features.Clear();
                DreamRecombinator.ObserveCamera(bytes, width, height, frames.Count, 0, features);
                frames.Add(features.Select(patch => patch.Color).ToArray());
            }
            process.WaitForExit();
            return timeout.IsCancellationRequested || process.ExitCode != 0 || frames.Count == 0 ? null : frames;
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
