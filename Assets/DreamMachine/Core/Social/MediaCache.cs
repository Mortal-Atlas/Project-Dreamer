using System.Collections.Generic;
using System.IO;
using DreamMachine.Util;

namespace DreamMachine.Social
{
    public sealed class MediaItem
    {
        public string Id = "";
        public string Type = "";
        public string Page = "";
        public string DownloadUrl = "";
        public string License = "";
        public string Credit = "";
        public bool AiTraining;
        public string Repo = "";
        public bool Pinned;
        public string Sha256 = "";
        public bool DeleteAfterPoseExtract;
    }

    public sealed class BlockedSource
    {
        public string Source = "";
        public string Reason = "";
    }

    /// <summary>
    /// Size-capped store for media the manifest names. Pinned ids stay. A checksum locks on first put.
    /// </summary>
    public sealed class MediaCache
    {
        public const int DefaultByteCap = 1024 * 1024;

        public readonly int ByteCap;
        public int Version;
        public string Checked = "";
        public readonly List<MediaItem> Items = new List<MediaItem>();
        public readonly List<BlockedSource> Blocked = new List<BlockedSource>();
        readonly Dictionary<string, byte[]> _data = new Dictionary<string, byte[]>();
        readonly List<string> _lru = new List<string>();
        int _bytes;

        public MediaCache(int byteCap)
        {
            ByteCap = byteCap < 1 ? 1 : byteCap;
        }

        public int StoredBytes => _bytes;
        public int StoredCount => _data.Count;

        public static MediaCache Parse(string json, int byteCap)
        {
            var cache = new MediaCache(byteCap);
            var root = MiniJson.AsObject(MiniJson.Parse(json));
            if (root.ContainsKey("version")) cache.Version = MiniJson.AsInt(root["version"]);
            if (root.ContainsKey("checked")) cache.Checked = MiniJson.AsString(root["checked"]);
            if (root.ContainsKey("items"))
            {
                var rows = MiniJson.AsArray(root["items"]);
                for (int i = 0; i < rows.Count; i++) cache.Items.Add(ReadItem(MiniJson.AsObject(rows[i])));
            }
            if (root.ContainsKey("blocked"))
            {
                var rows = MiniJson.AsArray(root["blocked"]);
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = MiniJson.AsObject(rows[i]);
                    cache.Blocked.Add(new BlockedSource
                    {
                        Source = MiniJson.AsString(row["source"]),
                        Reason = MiniJson.AsString(row["reason"])
                    });
                }
            }
            return cache;
        }

        public static MediaCache Load(string path, int byteCap)
        {
            return Parse(File.ReadAllText(path), byteCap);
        }

        public MediaItem Find(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < Items.Count; i++)
                if (Items[i].Id == id) return Items[i];
            return null;
        }

        public bool IsBlocked(string source)
        {
            if (string.IsNullOrEmpty(source)) return false;
            string text = source.ToLowerInvariant();
            for (int i = 0; i < Blocked.Count; i++)
            {
                string name = Blocked[i].Source ?? "";
                if (name.Length == 0) continue;
                if (text.IndexOf(name.ToLowerInvariant(), System.StringComparison.Ordinal) >= 0) return true;
                if (name.ToLowerInvariant().IndexOf(text, System.StringComparison.Ordinal) >= 0 && text.Length > 3) return true;
            }
            return false;
        }

        public bool TryPut(string id, byte[] data, string sha256)
        {
            MediaItem item = Find(id);
            if (item == null || data == null) return false;
            if (IsBlocked(item.License) || IsBlocked(id)) return false;
            if (string.IsNullOrEmpty(sha256)) return false;
            if (!string.IsNullOrEmpty(item.Sha256) && item.Sha256 != sha256) return false;
            if (!item.Pinned && data.Length > ByteCap) return false;
            int old = _data.ContainsKey(id) ? _data[id].Length : 0;
            while (!item.Pinned && _bytes - old + data.Length > ByteCap)
            {
                string victim = OldestUnpinned(id);
                if (victim == null) return false;
                Evict(victim);
                old = _data.ContainsKey(id) ? _data[id].Length : 0;
            }
            if (item.Pinned)
            {
                while (_bytes - old + data.Length > ByteCap)
                {
                    string victim = OldestUnpinned(id);
                    if (victim == null) break;
                    Evict(victim);
                    old = _data.ContainsKey(id) ? _data[id].Length : 0;
                }
            }
            if (_data.ContainsKey(id)) _bytes -= _data[id].Length;
            _data[id] = data;
            _bytes += data.Length;
            if (string.IsNullOrEmpty(item.Sha256)) item.Sha256 = sha256;
            Touch(id);
            return true;
        }

        public bool TryGet(string id, out byte[] data)
        {
            if (id != null && _data.TryGetValue(id, out data))
            {
                Touch(id);
                return true;
            }
            data = null;
            return false;
        }

        static MediaItem ReadItem(Dictionary<string, object> row)
        {
            var item = new MediaItem();
            if (row.ContainsKey("id")) item.Id = MiniJson.AsString(row["id"]);
            if (row.ContainsKey("type")) item.Type = MiniJson.AsString(row["type"]);
            if (row.ContainsKey("page")) item.Page = MiniJson.AsString(row["page"]);
            if (row.ContainsKey("download_url")) item.DownloadUrl = MiniJson.AsString(row["download_url"]);
            if (row.ContainsKey("license")) item.License = MiniJson.AsString(row["license"]);
            if (row.ContainsKey("credit")) item.Credit = MiniJson.AsString(row["credit"]);
            if (row.ContainsKey("ai_training")) item.AiTraining = MiniJson.AsBool(row["ai_training"]);
            if (row.ContainsKey("repo")) item.Repo = RepoText(row["repo"]);
            if (row.ContainsKey("pinned")) item.Pinned = MiniJson.AsBool(row["pinned"]);
            if (row.ContainsKey("sha256")) item.Sha256 = MiniJson.AsString(row["sha256"]);
            if (row.ContainsKey("delete_after_pose_extract"))
                item.DeleteAfterPoseExtract = MiniJson.AsBool(row["delete_after_pose_extract"]);
            return item;
        }

        static string RepoText(object value)
        {
            if (value is bool flag) return flag ? "true" : "false";
            return MiniJson.AsString(value);
        }

        string OldestUnpinned(string keep)
        {
            for (int i = 0; i < _lru.Count; i++)
            {
                string id = _lru[i];
                if (id == keep) continue;
                MediaItem item = Find(id);
                if (item != null && item.Pinned) continue;
                return id;
            }
            return null;
        }

        void Evict(string id)
        {
            if (_data.ContainsKey(id))
            {
                _bytes -= _data[id].Length;
                _data.Remove(id);
            }
            _lru.Remove(id);
        }

        void Touch(string id)
        {
            _lru.Remove(id);
            _lru.Add(id);
        }
    }
}
