using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    public enum ExperienceStorage : byte { Full, Selective, Uniform }

    /// <summary>Checkpoint encoding for Library III. Runtime retrieval sees the original append-only records.</summary>
    internal static class ExperienceCheckpointStorage
    {
        const int MaximumDecodedBytes = 16 * 1024 * 1024;
        const string AllKey = "compressedLibrary";
        const string RoutineKey = "compressedRoutineAppendices";

        public static void Pack(Dictionary<string, object> agent, ExperienceStorage mode)
        {
            if (mode == ExperienceStorage.Full) return;
            var library = MiniJson.AsObject(agent["library"]);
            if (mode == ExperienceStorage.Uniform)
            {
                string text = MiniJson.Stringify(library);
                string packed = Encode(text);
                if (packed == null || packed.Length + AllKey.Length >= Encoding.UTF8.GetByteCount(text)) return;
                agent.Remove("library");
                agent[AllKey] = packed;
                return;
            }
            if (mode != ExperienceStorage.Selective) throw new ArgumentOutOfRangeException(nameof(mode));

            var cold = new Dictionary<string, object>();
            var replacements = new List<(Dictionary<string, object> Row, List<object> Tail)>();
            int originalCost = 0, tailCost = 0;
            foreach (object item in MiniJson.AsArray(library["beliefs"]))
            {
                var row = MiniJson.AsObject(item);
                string id = MiniJson.AsString(row["id"]);
                if (MiniJson.AsString(row["source"]) != "lifetime-witnessed-lesson" && id != "sleep:consolidation") continue;
                var entries = MiniJson.AsArray(row["appendices"]);
                if (entries.Count <= 2) continue;
                var hot = entries.GetRange(entries.Count - 2, 2);
                cold.Add(id, entries.GetRange(0, entries.Count - 2));
                originalCost += Encoding.UTF8.GetByteCount(MiniJson.Stringify(entries));
                tailCost += Encoding.UTF8.GetByteCount(MiniJson.Stringify(hot));
                replacements.Add((row, hot));
            }
            if (cold.Count == 0) return;
            string encoded = Encode(MiniJson.Stringify(cold));
            if (encoded == null || encoded.Length + RoutineKey.Length + 8 + tailCost >= originalCost) return;
            foreach (var replacement in replacements) replacement.Row["appendices"] = replacement.Tail;
            agent[RoutineKey] = encoded;
        }

        public static void Unpack(Dictionary<string, object> agent)
        {
            if (agent.TryGetValue(AllKey, out object full))
            {
                if (agent.ContainsKey("library") || agent.ContainsKey(RoutineKey))
                    throw new FormatException("Conflicting Library III checkpoint encodings.");
                agent["library"] = Decode(full);
            }
            if (!agent.TryGetValue(RoutineKey, out object cold)) return;
            var packed = Decode(cold);
            var library = MiniJson.AsObject(agent["library"]);
            foreach (object item in MiniJson.AsArray(library["beliefs"]))
            {
                var row = MiniJson.AsObject(item);
                string id = MiniJson.AsString(row["id"]);
                if (!packed.TryGetValue(id, out object appendices)) continue;
                var prior = MiniJson.AsArray(appendices);
                prior.AddRange(MiniJson.AsArray(row["appendices"]));
                row["appendices"] = prior;
                packed.Remove(id);
            }
            if (packed.Count != 0) throw new FormatException("Missing routine experience record.");
        }

        static string Encode(string text)
        {
            byte[] raw = Encoding.UTF8.GetBytes(text);
            if (raw.Length > MaximumDecodedBytes) return null;
            using var output = new MemoryStream();
            using (var zip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
                zip.Write(raw, 0, raw.Length);
            return Convert.ToBase64String(output.ToArray());
        }

        static Dictionary<string, object> Decode(object encoded)
        {
            var bytes = Convert.FromBase64String(MiniJson.AsString(encoded));
            using var input = new MemoryStream(bytes, writable: false);
            using var zip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[8192];
            int count;
            while ((count = zip.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + count > MaximumDecodedBytes) throw new InvalidDataException("Library III expansion exceeds its limit.");
                output.Write(buffer, 0, count);
            }
            return MiniJson.AsObject(MiniJson.Parse(Encoding.UTF8.GetString(output.ToArray())));
        }
    }
}
