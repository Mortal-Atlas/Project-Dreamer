using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DreamMachine.Sim;
using DreamMachine.Util;

namespace DreamMachine.Vision
{
    /// <summary>Publishes a finite, episode-bound request for the optional local generation worker.</summary>
    public static class LocalDreamSpool
    {
        public const int MaximumRequests = 4;
        const string Source = "dream-rgb-reconstruction";

        public static string Request(WorldSimulation world, int day, string directory)
        {
            var children = world.Children.Where(child => child.Spec.Role == DreamMachine.Social.MemberRole.Baby).ToArray();
            var learners = new List<string>(children.Length);
            var binding = new StringBuilder();
            foreach (var child in children)
            {
                var library = child.State.Library;
                var source = library.GetOrNull($"dream:camera:day{day}");
                if (source?.Source != Source || source.Appendices.Count == 0 ||
                    library.GetOrNull(NeuralDreamIntake.DreamId(day)) != null) continue;
                var bytes = DreamRecombinator.RenderCameraDream(source);
                if (bytes == null) continue;
                int patches = 0;
                for (int y = 0; y < DreamRecombinator.DreamHeight; y += 4)
                    for (int x = 0; x < DreamRecombinator.DreamWidth; x += 4)
                        if (bytes[(y * DreamRecombinator.DreamWidth + x) * 4 + 3] != 0) patches++;
                if (patches < 6) continue;
                learners.Add(child.Spec.Id);
                binding.Append(child.Spec.Id).Append('|').Append(child.Spec.BirthSeed).Append('|')
                    .Append(source.Id).Append('|').Append(source.Appendices[0].Timestamp).Append('|')
                    .Append(source.Appendices[0].Evidence).Append('\n');
            }
            if (learners.Count == 0) return null;

            string root = Path.GetFullPath(directory);
            Directory.CreateDirectory(root);
            string name = "night-" + Digest(Encoding.UTF8.GetBytes(binding.ToString()));
            string target = Path.Combine(root, name);
            using var writer = File.Open(Path.Combine(root, "writer.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            if (Directory.Exists(target) || Directory.EnumerateDirectories(root, "night-*").Take(MaximumRequests).Count() >= MaximumRequests)
                return null;

            byte[] checkpoint = world.CaptureCheckpoint();
            string stage = Path.Combine(root, "stage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            string snapshotPath = Path.Combine(stage, "source.checkpoint");
            string requestPath = Path.Combine(stage, "request.json");
            try
            {
                File.WriteAllBytes(snapshotPath, checkpoint);
                File.WriteAllText(requestPath, MiniJson.Stringify(new Dictionary<string, object>
                {
                    ["version"] = 1, ["day"] = day, ["tick"] = world.TickCount, ["episodeBinding"] = name,
                    ["source"] = Source, ["snapshotSha256"] = Digest(checkpoint), ["learners"] = learners
                }));
                Directory.Move(stage, target);
            }
            finally
            {
                if (Directory.Exists(stage))
                {
                    File.Delete(snapshotPath);
                    File.Delete(requestPath);
                    Directory.Delete(stage);
                }
            }
            return target;
        }

        static string Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}
