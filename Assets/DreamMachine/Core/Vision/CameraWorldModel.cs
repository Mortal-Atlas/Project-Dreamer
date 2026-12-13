using System;
using System.Collections.Generic;
using System.Numerics;
using DreamMachine.Util;

namespace DreamMachine.Vision
{
    /// <summary>Persistent, uncertain image-plane tracks inferred exclusively from RGB frames.</summary>
    public sealed class CameraWorldModel
    {
        public const int MaxTracks = 8;
        public const string Source = "inferred-from-learner-rgb";
        readonly List<ImageTrack> _tracks = new List<ImageTrack>(MaxTracks);
        int _nextId;
        int _lastTick = -1;
        public IReadOnlyList<ImageTrack> Tracks => _tracks;
        public int LastObservedTick => _lastTick;

        public sealed class ImageTrack
        {
            public int Id { get; internal set; }
            public int Tick { get; internal set; }
            public float X { get; internal set; }
            public float Y { get; internal set; }
            public float Width { get; internal set; }
            public float Height { get; internal set; }
            public float DxPerTick { get; internal set; }
            public float DyPerTick { get; internal set; }
            public int Rgb { get; internal set; }
            public float IdentityConfidence => Confidence;
            public float Confidence { get; internal set; }
            // Fraction of the detected bounding box supported by observed component pixels.
            public float SpatialSupport { get; internal set; }
            public int MissedViews { get; internal set; }
            public int Reappearances { get; internal set; }
            public int? PredictionSourceTick { get; internal set; }
            public float? ImagePredictionError { get; internal set; }
            public float? EstimatedDepth { get; internal set; }
            public float DepthConfidence { get; internal set; }
        }

        public void Observe(byte[] pixels, int width, int height, int tick, BinocularVision stereo = null,
            Quaternion? previousToCurrentRetina = null, float projectionTangent = 0f, bool respectRetinalMask = false)
        {
            if (tick <= _lastTick || pixels == null || width < 4 || height < 4 ||
                (long)width * height > 4096 || pixels.LongLength != (long)width * height * 4)
                return;
            int previousTick = _lastTick;
            _lastTick = tick;
            var regions = FindRegions(pixels, width, height, stereo != null || respectRetinalMask);
            int existing = _tracks.Count;
            var matched = new bool[existing];
            var aligned = new Vector2[existing];
            for (int i = 0; i < existing; i++)
            {
                var track = _tracks[i];
                aligned[i] = previousToCurrentRetina.HasValue && projectionTangent > 0f && track.Tick == previousTick
                    ? RotateRetinalPoint(track.X, track.Y, previousToCurrentRetina.Value, projectionTangent, (float)width / height)
                    : new Vector2(track.X, track.Y);
            }
            var newRegions = new List<ImageTrack>(MaxTracks);
            foreach (var region in regions)
            {
                if (stereo != null && stereo.TryDepthAt(region.X, region.Y, out float depth, out float confidence))
                {
                    region.EstimatedDepth = depth;
                    region.DepthConfidence = confidence;
                }
                int best = -1;
                float bestCost = .32f;
                float nextCost = .32f;
                float bestPredictionError = 0f;
                for (int i = 0; i < existing; i++)
                {
                    if (matched[i]) continue;
                    var track = _tracks[i];
                    float dt = tick - track.Tick;
                    float predictX = aligned[i].X + LimitMotion(track.DxPerTick * dt);
                    float predictY = aligned[i].Y + LimitMotion(track.DyPerTick * dt);
                    int colorDistance = ColorDistance(region.Rgb, track.Rgb);
                    if (colorDistance > 84) continue;
                    float dx = region.X - predictX, dy = region.Y - predictY;
                    float cost = MathF.Abs(dx) + MathF.Abs(dy) +
                        .35f * (MathF.Abs(region.Width - track.Width) + MathF.Abs(region.Height - track.Height)) +
                        colorDistance / 900f;
                    if (cost >= bestCost)
                    {
                        nextCost = MathF.Min(nextCost, cost);
                        continue;
                    }
                    nextCost = bestCost;
                    bestCost = cost;
                    best = i;
                    bestPredictionError = MathF.Sqrt(dx * dx + dy * dy);
                }

                if (best < 0)
                {
                    newRegions.Add(region);
                    continue;
                }

                matched[best] = true;
                var previous = _tracks[best];
                float dtSeen = tick - previous.Tick;
                region.Id = previous.Id;
                region.Tick = tick;
                region.DxPerTick = (region.X - aligned[best].X) / dtSeen;
                region.DyPerTick = (region.Y - aligned[best].Y) / dtSeen;
                region.PredictionSourceTick = previous.Tick;
                region.ImagePredictionError = bestPredictionError;
                float separation = MathF.Min(1f, (nextCost - bestCost) / .08f);
                region.Confidence = MathF.Min(.85f,
                    previous.Confidence * (.8f + .2f * separation) + .12f * separation);
                region.Reappearances = previous.Reappearances + (previous.MissedViews > 0 ? 1 : 0);
                _tracks[best] = region;
            }

            for (int i = existing - 1; i >= 0; i--)
            {
                if (matched[i]) continue;
                var missing = _tracks[i];
                missing.MissedViews++;
                missing.Confidence *= .7f;
                if (missing.MissedViews > 2) _tracks.RemoveAt(i);
            }

            // Retain occluded hypotheses while there is space. A previous prediction
            // cannot monopolize a slot over independently detected current evidence.
            foreach (var region in newRegions)
            {
                if (_tracks.Count >= MaxTracks)
                {
                    int evict = -1;
                    for (int i = 0; i < _tracks.Count; i++)
                    {
                        var track = _tracks[i];
                        if (track.MissedViews == 0) continue;
                        if (evict < 0 || track.MissedViews > _tracks[evict].MissedViews ||
                            (track.MissedViews == _tracks[evict].MissedViews && track.Confidence < _tracks[evict].Confidence))
                            evict = i;
                    }
                    if (evict < 0) break;
                    _tracks.RemoveAt(evict);
                }
                region.Id = ++_nextId;
                region.Tick = tick;
                region.Confidence = .30f;
                _tracks.Add(region);
            }
        }

        public bool TryImageOffset(int firstId, int secondId, out float dx, out float dy)
        {
            dx = dy = 0f;
            ImageTrack first = null, second = null;
            foreach (var track in _tracks)
            {
                if (track.MissedViews != 0) continue;
                if (track.Id == firstId) first = track;
                if (track.Id == secondId) second = track;
            }
            if (first == null || second == null || firstId == secondId) return false;
            dx = second.X - first.X;
            dy = second.Y - first.Y;
            return true;
        }

        static float LimitMotion(float value) => Math.Max(-.18f, Math.Min(.18f, value));
        static Vector2 RotateRetinalPoint(float x, float y, Quaternion rotation, float tangent, float aspect)
        {
            var ray = Vector3.Transform(new Vector3((2f * x - 1f) * tangent * aspect, (2f * y - 1f) * tangent, 1f), rotation);
            if (ray.Z <= .01f) return new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            return new Vector2(.5f + ray.X / (2f * ray.Z * tangent * aspect),
                .5f + ray.Y / (2f * ray.Z * tangent));
        }

        static int ColorDistance(int a, int b) => Math.Abs((a >> 16) - (b >> 16)) +
            Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) + Math.Abs((a & 255) - (b & 255));

        static List<ImageTrack> FindRegions(byte[] pixels, int width, int height, bool respectRetinalMask)
        {
            int area = width * height;
            int[] colors = new int[area];
            for (int i = 0; i < area; i++)
                colors[i] = (pixels[i * 4] << 16) | (pixels[i * 4 + 1] << 8) | pixels[i * 4 + 2];

            var seen = new bool[area];
            var queue = new int[area];
            var candidates = new List<(int Population, ImageTrack Track)>();
            for (int seed = 0; seed < area; seed++)
            {
                if (seen[seed] || (respectRetinalMask && pixels[seed * 4 + 3] == 0)) continue;
                seen[seed] = true;
                queue[0] = seed;
                int count = 1, minX = width, maxX = 0, minY = height, maxY = 0;
                int sumR = 0, sumG = 0, sumB = 0;
                for (int read = 0; read < count; read++)
                {
                    int index = queue[read], x = index % width, y = index / width, color = colors[index];
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                    sumR += color >> 16; sumG += (color >> 8) & 255; sumB += color & 255;
                    if (x > 0) Add(index - 1);
                    if (x + 1 < width) Add(index + 1);
                    if (y > 0) Add(index - width);
                    if (y + 1 < height) Add(index + width);
                }
                if (count >= 4 && count <= area / 3 && minX > 0 && minY > 0 && maxX + 1 < width && maxY + 1 < height)
                    candidates.Add((count, new ImageTrack
                    {
                        X = (minX + maxX + 1f) / (2f * width),
                        Y = (minY + maxY + 1f) / (2f * height),
                        Width = (maxX - minX + 1f) / width,
                        Height = (maxY - minY + 1f) / height,
                        SpatialSupport = count / (float)((maxX - minX + 1) * (maxY - minY + 1)),
                        Rgb = ((sumR / count) << 16) | ((sumG / count) << 8) | (sumB / count)
                    }));

                void Add(int index)
                {
                    if (seen[index] || (respectRetinalMask && pixels[index * 4 + 3] == 0) ||
                        ColorDistance(colors[seed], colors[index]) > 64) return;
                    seen[index] = true;
                    queue[count++] = index;
                }
            }

            candidates.Sort((a, b) => b.Population.CompareTo(a.Population));
            var regions = new List<ImageTrack>(MaxTracks);
            for (int i = 0; i < Math.Min(candidates.Count, MaxTracks); i++) regions.Add(candidates[i].Track);
            return regions;
        }

        internal Dictionary<string, object> ToData()
        {
            var rows = new List<object>(_tracks.Count);
            foreach (var track in _tracks)
            {
                var row = new Dictionary<string, object>
                {
                    ["id"] = track.Id, ["tick"] = track.Tick, ["x"] = track.X, ["y"] = track.Y,
                    ["width"] = track.Width, ["height"] = track.Height, ["rgb"] = track.Rgb,
                    ["dx"] = track.DxPerTick, ["dy"] = track.DyPerTick, ["confidence"] = track.Confidence,
                    ["missed"] = track.MissedViews, ["returned"] = track.Reappearances
                };
                if (track.SpatialSupport > 0f) row["spatialSupport"] = track.SpatialSupport;
                if (track.PredictionSourceTick.HasValue)
                {
                    row["predictionTick"] = track.PredictionSourceTick.Value;
                    row["predictionError"] = track.ImagePredictionError.Value;
                }
                if (track.EstimatedDepth.HasValue)
                {
                    row["stereoDepth"] = track.EstimatedDepth.Value;
                    row["stereoConfidence"] = track.DepthConfidence;
                }
                rows.Add(row);
            }
            return new Dictionary<string, object>
            {
                ["source"] = Source, ["nextId"] = _nextId, ["lastTick"] = _lastTick, ["tracks"] = rows
            };
        }

        internal static CameraWorldModel FromData(Dictionary<string, object> data)
        {
            var model = new CameraWorldModel { _nextId = MiniJson.AsInt(data["nextId"]), _lastTick = MiniJson.AsInt(data["lastTick"]) };
            foreach (object raw in MiniJson.AsArray(data["tracks"]))
            {
                if (model._tracks.Count == MaxTracks) break;
                var row = MiniJson.AsObject(raw);
                var track = new ImageTrack
                {
                    Id = MiniJson.AsInt(row["id"]), Tick = MiniJson.AsInt(row["tick"]),
                    X = MiniJson.AsFloat(row["x"]), Y = MiniJson.AsFloat(row["y"]),
                    Width = MiniJson.AsFloat(row["width"]), Height = MiniJson.AsFloat(row["height"]),
                    Rgb = MiniJson.AsInt(row["rgb"]), DxPerTick = MiniJson.AsFloat(row["dx"]), DyPerTick = MiniJson.AsFloat(row["dy"]),
                    Confidence = MiniJson.AsFloat(row["confidence"]), MissedViews = MiniJson.AsInt(row["missed"]),
                    Reappearances = MiniJson.AsInt(row["returned"])
                };
                if (row.TryGetValue("spatialSupport", out object support))
                    track.SpatialSupport = MiniJson.AsFloat(support);
                if (row.TryGetValue("predictionTick", out object origin) &&
                    row.TryGetValue("predictionError", out object error))
                {
                    track.PredictionSourceTick = MiniJson.AsInt(origin);
                    track.ImagePredictionError = MiniJson.AsFloat(error);
                }
                if (row.TryGetValue("stereoDepth", out object depth) &&
                    row.TryGetValue("stereoConfidence", out object confidence))
                {
                    track.EstimatedDepth = MiniJson.AsFloat(depth);
                    track.DepthConfidence = MiniJson.AsFloat(confidence);
                }
                model._tracks.Add(track);
            }
            return model;
        }
    }
}
