using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using DreamMachine.Vision;

namespace DreamMachine.Cli
{
    static class LocalMediaCommand
    {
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
