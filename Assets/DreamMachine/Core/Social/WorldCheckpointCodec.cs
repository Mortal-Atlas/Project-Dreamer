using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using DreamMachine.Util;

namespace DreamMachine.Social
{
    public sealed class WorldCheckpointActorRow
    {
        public int Seat;
        public float X;
        public float Y;
        public float Z;
        public float Yaw;
    }

    public sealed class WorldCheckpointResidentRow
    {
        public string Id = "";
        public string LocationId = "town_center";
        public float X;
        public float Z;
        public int SocialEncounters;
    }

    public sealed class WorldCheckpointPayload
    {
        public int SchemaVersion = 2;
        public int CheckpointGeneration = 1;
        public int SimTick;
        public int SimDay;
        public string DestinationId = "home";
        public int OutingPhase;
        public bool KernelEmbodied;
        public float OutingDwell;
        public int SpeechSequence;
        public int SpeechGeneration = 1;
        public Dictionary<string, object> InventoryData = new Dictionary<string, object>();
        public Dictionary<string, object> AdaptiveLeaf;
        public Dictionary<string, object> ParkLeaf;
        public readonly List<string> VisitedIds = new List<string>();
        public readonly List<WorldCheckpointActorRow> Actors = new List<WorldCheckpointActorRow>();
        public readonly List<WorldCheckpointResidentRow> Residents = new List<WorldCheckpointResidentRow>();
        public readonly Dictionary<string, int> Cooldowns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// PD3.5 hardened world/outing checkpoint serializer, full 64-hex SHA-256 verifier,
    /// two-phase validate-then-apply loader, and atomic replacement publisher preserving
    /// the verified previous generation in .bak.
    /// </summary>
    public static class WorldCheckpointCodec
    {
        public const int CurrentSchemaVersion = 2;
        public const int Sha256HexLength = 64;

        // Legacy schema 2 predates checkpoint generations. Inspect it without admitting it to live restore.
        public static bool TryInspectLegacyOuting(string path, out int tick, out int day, out string error)
        {
            tick = day = -1;
            error = "";
            try
            {
                string raw = File.ReadAllText(path, Encoding.UTF8).Trim();
                var envelope = MiniJson.AsObject(MiniJson.Parse(raw));
                if (envelope == null || envelope.Count != 3 || !envelope.TryGetValue("schemaVersion", out var schema) ||
                    MiniJson.AsInt(schema) != 2 || !envelope.TryGetValue("checksum", out var digest) ||
                    !envelope.TryGetValue("payload", out var data))
                {
                    error = "Unrecognized legacy outing envelope";
                    return false;
                }
                var payload = MiniJson.AsObject(data);
                string checksum = MiniJson.AsString(digest);
                string prefix = "{\"schemaVersion\":2,\"checksum\":\"" + checksum + "\",\"payload\":";
                // The retired writer hashed its serialized payload bytes. Numeric parsing and reformatting
                // can change a float's decimal spelling on a different runtime.
                if (payload == null || checksum?.Length != 16 ||
                    !raw.StartsWith(prefix, StringComparison.Ordinal) || !raw.EndsWith("}}", StringComparison.Ordinal) ||
                    !string.Equals(checksum, ComputeFullSha256(raw.Substring(prefix.Length, raw.Length - prefix.Length - 1)).Substring(0, 16),
                        StringComparison.OrdinalIgnoreCase))
                {
                    error = "Legacy outing checksum mismatch";
                    return false;
                }
                if (!payload.TryGetValue("schemaVersion", out var payloadSchema) || MiniJson.AsInt(payloadSchema) != 2 ||
                    payload.ContainsKey("checkpointGeneration") || !payload.TryGetValue("simTick", out var time) ||
                    !payload.TryGetValue("simDay", out var date) || MiniJson.AsInt(time) < 0 || MiniJson.AsInt(date) < 0)
                {
                    error = "Invalid legacy outing version or time";
                    return false;
                }
                tick = MiniJson.AsInt(time);
                day = MiniJson.AsInt(date);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static string ComputeFullSha256(string canonicalPayload)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(canonicalPayload ?? ""));
                var sb = new StringBuilder(Sha256HexLength);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string SerializeEnvelope(WorldCheckpointPayload payload)
        {
            if (payload == null) throw new ArgumentNullException(nameof(payload));

            var actors = new List<object>(payload.Actors.Count);
            for (int i = 0; i < payload.Actors.Count; i++)
            {
                var a = payload.Actors[i];
                actors.Add(new Dictionary<string, object>
                {
                    { "seat", a.Seat },
                    { "x", a.X },
                    { "y", a.Y },
                    { "z", a.Z },
                    { "yaw", a.Yaw }
                });
            }

            var residents = new List<object>(payload.Residents.Count);
            for (int i = 0; i < payload.Residents.Count; i++)
            {
                var r = payload.Residents[i];
                residents.Add(new Dictionary<string, object>
                {
                    { "id", r.Id ?? "" },
                    { "loc", r.LocationId ?? "town_center" },
                    { "x", r.X },
                    { "z", r.Z },
                    { "enc", r.SocialEncounters }
                });
            }

            var visited = new List<object>(payload.VisitedIds.Count);
            for (int i = 0; i < payload.VisitedIds.Count; i++)
                visited.Add(payload.VisitedIds[i]);

            var cooldowns = new Dictionary<string, object>();
            foreach (var kv in payload.Cooldowns)
                cooldowns[kv.Key] = kv.Value;

            var payloadDict = new Dictionary<string, object>
            {
                { "schemaVersion", CurrentSchemaVersion },
                { "checkpointGeneration", payload.CheckpointGeneration },
                { "simTick", payload.SimTick },
                { "simDay", payload.SimDay },
                { "dest", payload.DestinationId ?? "home" },
                { "phase", payload.OutingPhase },
                { "kernel", payload.KernelEmbodied },
                { "dwell", payload.OutingDwell },
                { "speechSeq", payload.SpeechSequence },
                { "speechGen", payload.SpeechGeneration },
                { "inventory", payload.InventoryData ?? new Dictionary<string, object>() },
                { "visited", visited },
                { "actors", actors },
                { "residents", residents },
                { "cooldowns", cooldowns }
            };

            if (payload.AdaptiveLeaf != null) payloadDict.Add("adaptiveLeaf", payload.AdaptiveLeaf);
            if (payload.ParkLeaf != null) payloadDict.Add("parkLeaf", payload.ParkLeaf);
            string canonicalPayload = MiniJson.Stringify(payloadDict);
            string checksum = ComputeFullSha256(canonicalPayload);
            var envelope = new Dictionary<string, object>
            {
                { "schemaVersion", CurrentSchemaVersion },
                { "checkpointGeneration", payload.CheckpointGeneration },
                { "checksum", checksum },
                { "payload", payloadDict }
            };
            return MiniJson.Stringify(envelope);
        }

        public static void AtomicWriteWithBackup(string path, string content)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Checkpoint path is required.", nameof(path));
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string tmpPath = path + ".tmp";
            string bakPath = path + ".bak";
            byte[] bytes = Encoding.UTF8.GetBytes(content ?? "");

            using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }

            if (File.Exists(path))
                File.Replace(tmpPath, path, bakPath, ignoreMetadataErrors: true);
            else
                File.Move(tmpPath, path);
        }

        public static bool TryReadAndValidate(
            string path,
            int expectedMinGeneration,
            out WorldCheckpointPayload validated,
            out string error,
            int? expectedSimTick = null,
            int? expectedSimDay = null)
        {
            validated = null;
            error = "";
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                error = "Checkpoint file missing";
                return false;
            }

            try
            {
                string raw = File.ReadAllText(path, Encoding.UTF8);
                var fileObj = MiniJson.AsObject(MiniJson.Parse(raw));
                if (fileObj == null)
                {
                    error = "Checkpoint root is not a JSON object";
                    return false;
                }

                if (!fileObj.TryGetValue("schemaVersion", out var verObj))
                {
                    error = "Missing schemaVersion";
                    return false;
                }
                int schemaVersion = MiniJson.AsInt(verObj);
                if (schemaVersion < CurrentSchemaVersion)
                {
                    error = $"Unsupported checkpoint schemaVersion={schemaVersion} (requires >= {CurrentSchemaVersion})";
                    return false;
                }

                if (!fileObj.TryGetValue("checksum", out var csObj))
                {
                    error = "Missing required full SHA-256 checksum";
                    return false;
                }
                string expectedChecksum = MiniJson.AsString(csObj);
                if (string.IsNullOrEmpty(expectedChecksum) || expectedChecksum.Length != Sha256HexLength)
                {
                    error = $"Invalid SHA-256 checksum length ({expectedChecksum?.Length ?? 0}, expected {Sha256HexLength})";
                    return false;
                }

                if (!fileObj.TryGetValue("payload", out var payloadObj))
                {
                    error = "Missing checkpoint payload";
                    return false;
                }
                var payloadDict = MiniJson.AsObject(payloadObj);
                if (payloadDict == null)
                {
                    error = "Checkpoint payload is not a JSON object";
                    return false;
                }

                string actualChecksum = ComputeFullSha256(MiniJson.Stringify(payloadDict));
                if (!string.Equals(expectedChecksum, actualChecksum, StringComparison.OrdinalIgnoreCase))
                {
                    error = $"Checksum mismatch in {Path.GetFileName(path)}";
                    return false;
                }

                int envGen = fileObj.TryGetValue("checkpointGeneration", out var egObj) ? MiniJson.AsInt(egObj) : 0;
                int payGen = payloadDict.TryGetValue("checkpointGeneration", out var pgObj) ? MiniJson.AsInt(pgObj) : 0;
                if (envGen <= 0 || envGen != payGen)
                {
                    error = $"Checkpoint generation mismatch (envelope={envGen}, payload={payGen})";
                    return false;
                }
                if (payGen < expectedMinGeneration)
                {
                    error = $"Stale checkpoint generation {payGen} < expected minimum {expectedMinGeneration}";
                    return false;
                }

                int simTick = payloadDict.TryGetValue("simTick", out var stObj) ? MiniJson.AsInt(stObj) : -1;
                int simDay = payloadDict.TryGetValue("simDay", out var sdObj) ? MiniJson.AsInt(sdObj) : -1;
                if (simTick < 0 || simDay < 0)
                {
                    error = $"Invalid simTick/simDay ({simTick}/{simDay})";
                    return false;
                }
                if (expectedSimTick.HasValue && simTick != expectedSimTick.Value)
                {
                    error = $"Checkpoint simTick mismatch (file={simTick}, expected={expectedSimTick.Value})";
                    return false;
                }
                if (expectedSimDay.HasValue && simDay != expectedSimDay.Value)
                {
                    error = $"Checkpoint simDay mismatch (file={simDay}, expected={expectedSimDay.Value})";
                    return false;
                }

                var parsed = new WorldCheckpointPayload
                {
                    SchemaVersion = schemaVersion,
                    CheckpointGeneration = payGen,
                    SimTick = simTick,
                    SimDay = simDay,
                    DestinationId = payloadDict.TryGetValue("dest", out var dObj) ? MiniJson.AsString(dObj) : "home",
                    OutingPhase = payloadDict.TryGetValue("phase", out var phObj) ? MiniJson.AsInt(phObj) : 0,
                    KernelEmbodied = payloadDict.TryGetValue("kernel", out var knObj) && MiniJson.AsBool(knObj),
                    OutingDwell = payloadDict.TryGetValue("dwell", out var dwObj) ? MiniJson.AsFloat(dwObj) : 0f,
                    SpeechSequence = payloadDict.TryGetValue("speechSeq", out var ssObj) ? MiniJson.AsInt(ssObj) : 0,
                    SpeechGeneration = payloadDict.TryGetValue("speechGen", out var sgObj) ? MiniJson.AsInt(sgObj) : 1
                };

                if (payloadDict.TryGetValue("adaptiveLeaf", out var leaf) && leaf != null)
                    parsed.AdaptiveLeaf = MiniJson.AsObject(leaf);
                if (payloadDict.TryGetValue("parkLeaf", out var parkLeaf) && parkLeaf != null)
                    parsed.ParkLeaf = MiniJson.AsObject(parkLeaf);
                if (payloadDict.TryGetValue("inventory", out var invObj) && invObj != null)
                {
                    var invDict = MiniJson.AsObject(invObj);
                    if (invDict != null) parsed.InventoryData = invDict;
                }

                if (payloadDict.TryGetValue("visited", out var visObj) && visObj is List<object> visList)
                {
                    for (int i = 0; i < visList.Count; i++)
                    {
                        string id = MiniJson.AsString(visList[i]);
                        if (!string.IsNullOrEmpty(id)) parsed.VisitedIds.Add(id);
                    }
                }

                if (payloadDict.TryGetValue("cooldowns", out var cdObj) && cdObj != null)
                {
                    var cdDict = MiniJson.AsObject(cdObj);
                    if (cdDict != null)
                    {
                        foreach (var kv in cdDict)
                            parsed.Cooldowns[kv.Key] = MiniJson.AsInt(kv.Value);
                    }
                }

                if (payloadDict.TryGetValue("actors", out var actsObj) && actsObj is List<object> actList)
                {
                    for (int i = 0; i < actList.Count; i++)
                    {
                        var row = MiniJson.AsObject(actList[i]);
                        int seat = row.TryGetValue("seat", out var sObj) ? MiniJson.AsInt(sObj) : -1;
                        if (seat < 0 || seat > 3)
                        {
                            error = $"Invalid actor seat index {seat}";
                            return false;
                        }
                        float x = MiniJson.AsFloat(row["x"]);
                        float y = MiniJson.AsFloat(row["y"]);
                        float z = MiniJson.AsFloat(row["z"]);
                        float yaw = MiniJson.AsFloat(row["yaw"]);
                        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) || !float.IsFinite(yaw))
                        {
                            error = $"Non-finite transform in actor seat {seat}";
                            return false;
                        }
                        parsed.Actors.Add(new WorldCheckpointActorRow { Seat = seat, X = x, Y = y, Z = z, Yaw = yaw });
                    }
                }

                if (payloadDict.TryGetValue("residents", out var resObj) && resObj is List<object> resList)
                {
                    for (int i = 0; i < resList.Count; i++)
                    {
                        var row = MiniJson.AsObject(resList[i]);
                        string rid = row.TryGetValue("id", out var idObj) ? MiniJson.AsString(idObj) : "";
                        if (string.IsNullOrWhiteSpace(rid))
                        {
                            error = "Resident identity missing in checkpoint";
                            return false;
                        }
                        parsed.Residents.Add(new WorldCheckpointResidentRow
                        {
                            Id = rid,
                            LocationId = row.TryGetValue("loc", out var lObj) ? MiniJson.AsString(lObj) : "town_center",
                            X = row.TryGetValue("x", out var rxObj) ? MiniJson.AsFloat(rxObj) : 0f,
                            Z = row.TryGetValue("z", out var rzObj) ? MiniJson.AsFloat(rzObj) : 0f,
                            SocialEncounters = row.TryGetValue("enc", out var eObj) ? MiniJson.AsInt(eObj) : 0
                        });
                    }
                }

                validated = parsed;
                return true;
            }
            catch (Exception ex)
            {
                error = "Checkpoint validation failed: " + ex.Message;
                return false;
            }
        }

        public static bool TryLoadWithBackupFallback(
            string primaryPath,
            int expectedMinGeneration,
            out WorldCheckpointPayload validated,
            out bool usedBackup,
            out string error,
            int? expectedSimTick = null,
            int? expectedSimDay = null)
        {
            usedBackup = false;
            if (TryReadAndValidate(primaryPath, expectedMinGeneration, out validated, out string primaryErr, expectedSimTick, expectedSimDay))
            {
                error = "";
                return true;
            }

            string bakPath = primaryPath + ".bak";
            if (File.Exists(bakPath) && TryReadAndValidate(bakPath, expectedMinGeneration, out validated, out string bakErr, expectedSimTick, expectedSimDay))
            {
                usedBackup = true;
                error = $"Primary checkpoint failed ({primaryErr}); recovered cleanly from .bak.";
                return true;
            }

            validated = null;
            error = primaryErr;
            return false;
        }
    }
}
