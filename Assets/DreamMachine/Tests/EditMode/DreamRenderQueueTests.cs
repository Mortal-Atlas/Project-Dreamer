using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using DreamMachine.Development;
using DreamMachine.Interfaces;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class DreamRenderQueueTests
    {
        const string TinyMp4 = "AAAAIGZ0eXBpc29tAAACAGlzb21pc28yYXZjMW1wNDEAAAPybW9vdgAAAGxtdmhkAAAAAAAAAAAAAAAAAAAD6AAAB9AAAQAAAQAAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgAAAxx0cmFrAAAAXHRraGQAAAADAAAAAAAAAAAAAAABAAAAAAAAB9AAAAAAAAAAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAABAAAAAAEAAAABAAAAAAAAkZWR0cwAAABxlbHN0AAAAAAAAAAEAAAfQAAAQAAABAAAAAAKUbWRpYQAAACBtZGhkAAAAAAAAAAAAAAAAAABAAAAAgABVxAAAAAAALWhkbHIAAAAAAAAAAHZpZGUAAAAAAAAAAAAAAABWaWRlb0hhbmRsZXIAAAACP21pbmYAAAAUdm1oZAAAAAEAAAAAAAAAAAAAACRkaW5mAAAAHGRyZWYAAAAAAAAAAQAAAAx1cmwgAAAAAQAAAf9zdGJsAAAAv3N0c2QAAAAAAAAAAQAAAK9hdmMxAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAEAAQABIAAAASAAAAAAAAAABFUxhdmM2MC4zMS4xMDIgbGlieDI2NAAAAAAAAAAAAAAAGP//AAAANWF2Y0MBZAAK/+EAGGdkAAqs2UQmwEQAAAMABAAAAwBAPEiWWAEABmjr48siwP34+AAAAAAQcGFzcAAAAAEAAAABAAAAFGJ0cnQAAAAAAAAOxAAADsQAAAAYc3R0cwAAAAAAAAABAAAAEAAACAAAAAAUc3RzcwAAAAAAAAABAAAAAQAAAIhjdHRzAAAAAAAAAA8AAAABAAAQAAAAAAEAACgAAAAAAQAAEAAAAAABAAAAAAAAAAEAAAgAAAAAAQAAKAAAAAABAAAQAAAAAAEAAAAAAAAAAQAACAAAAAABAAAoAAAAAAEAABAAAAAAAQAAAAAAAAABAAAIAAAAAAEAACAAAAAAAgAACAAAAAAcc3RzYwAAAAAAAAABAAAAAQAAABAAAAABAAAAVHN0c3oAAAAAAAAAAAAAABAAAALdAAAADgAAAAwAAAAMAAAADAAAABQAAAAOAAAADAAAAAwAAAAUAAAADgAAAAwAAAAMAAAAFAAAAA4AAAAMAAAAFHN0Y28AAAAAAAAAAQAABCIAAABidWR0YQAAAFptZXRhAAAAAAAAACFoZGxyAAAAAAAAAABtZGlyYXBwbAAAAAAAAAAAAAAAAC1pbHN0AAAAJal0b28AAAAdZGF0YQAAAAEAAAAATGF2ZjYwLjE2LjEwMAAAAAhmcmVlAAADuW1kYXQAAAKtBgX//6ncRem95tlIt5Ys2CDZI+7veDI2NCAtIGNvcmUgMTY0IHIzMTA4IDMxZTE5ZjkgLSBILjI2NC9NUEVHLTQgQVZDIGNvZGVjIC0gQ29weWxlZnQgMjAwMy0yMDIzIC0gaHR0cDovL3d3dy52aWRlb2xhbi5vcmcveDI2NC5odG1sIC0gb3B0aW9uczogY2FiYWM9MSByZWY9MyBkZWJsb2NrPTE6MDowIGFuYWx5c2U9MHgzOjB4MTEzIG1lPWhleCBzdWJtZT03IHBzeT0xIHBzeV9yZD0xLjAwOjAuMDAgbWl4ZWRfcmVmPTEgbWVfcmFuZ2U9MTYgY2hyb21hX21lPTEgdHJlbGxpcz0xIDh4OGRjdD0xIGNxbT0wIGRlYWR6b25lPTIxLDExIGZhc3RfcHNraXA9MSBjaHJvbWFfcXBfb2Zmc2V0PS0yIHRocmVhZHM9MiBsb29rYWhlYWRfdGhyZWFkcz0xIHNsaWNlZF90aHJlYWRzPTAgbnI9MCBkZWNpbWF0ZT0xIGludGVybGFjZWQ9MCBibHVyYXlfY29tcGF0PTAgY29uc3RyYWluZWRfaW50cmE9MCBiZnJhbWVzPTMgYl9weXJhbWlkPTIgYl9hZGFwdD0xIGJfYmlhcz0wIGRpcmVjdD0xIHdlaWdodGI9MSBvcGVuX2dvcD0wIHdlaWdodHA9MiBrZXlpbnQ9MjUwIGtleWludF9taW49OCBzY2VuZWN1dD00MCBpbnRyYV9yZWZyZXNoPTAgcmNfbG9va2FoZWFkPTQwIHJjPWNyZiBtYnRyZWU9MSBjcmY9MjMuMCBxY29tcD0wLjYwIHFwbWluPTAgcXBtYXg9NjkgcXBzdGVwPTQgaXBfcmF0aW89MS40MCBhcT0xOjEuMDAAgAAAAChliIQAEv/+6Mn8yy155nUaiZZaD5WnHMI9HSP+uQdmS8ghwVkHi4nBAAAACkGaJGxBL/61K+8AAAAIQZ5CeIf/BMUAAAAIAZ5hdEO/BbwAAAAIAZ5jakO/Bb0AAAAQQZpoSahBaJlMCCP//rUr7wAAAApBnoZFESw//wTFAAAACAGepXRDvwW9AAAACAGep2pDvwW8AAAAEEGarEmoQWyZTAgh//6qV94AAAAKQZ7KRRUsP/8ExQAAAAgBnul0Q78FvAAAAAgBnutqQ78FvAAAABBBmu9JqEFsmUwId//+qZ01AAAACkGfDUUVLDv/Bb0AAAAIAZ8uakO/Bb0=";

        [Test]
        public void Http200DoesNotMakeAProceduralEpisodePlayableUntilItIsQueued()
        {
            AgentPersistentState state = GroundedSquire();
            DreamEpisodeRecord episode = state.Dreams.Episodes[0];
            Assert.AreEqual(DreamRenderStatus.ProceduralOnly, episode.RenderStatus);
            Assert.AreEqual(0, state.Dreams.PendingRequestCount);
            IndividualMindView mind = AgentInterfaceReader.Read(state, 10L);
            string before = ResearchHubReadout.Page("Dream", mind, SensoryScene.Compose(mind), null, "lightweight", true, "HTTP 200", "", null);
            StringAssert.Contains("video=unavailable", before);
            StringAssert.Contains("HTTP 200", before);
            var queue = new DreamRenderQueue();
            queue.Collect(state, mind, Path.GetTempPath(), false);
            Assert.AreEqual(DreamRenderStatus.Queued, episode.RenderStatus);
            Assert.AreEqual(1, state.Dreams.PendingRequestCount);
            Assert.AreEqual("queued", queue.Jobs[0].Phase);
            Assert.AreEqual(320, queue.Jobs[0].Width);
            StringAssert.Contains("lamp", queue.Jobs[0].Prompt);
        }

        [Test]
        public void SceneUsesPerceivedColorsAndDoesNotUpscaleFeatures()
        {
            AgentPersistentState state = GroundedSquire();
            state.EnsureMentalCanvas().ObserveReality("lamp", "lamp", "object", 1f, 0f, 1f, 0.5f, 0.2f, 0f, 10L);
            IndividualMindView mind = AgentInterfaceReader.Read(state, 10L);
            ContentImage scene = SensoryScene.Compose(mind);
            Assert.IsTrue(scene.HasVisualFeatures);
            Assert.AreEqual(SensoryScene.Width, scene.Width);
            Assert.AreNotEqual(4, scene.Width);
            int lamp = ((int)(0.1f * SensoryScene.Height) * SensoryScene.Width + (int)(0.1f * SensoryScene.Width)) * 4;
            Assert.Greater(scene.Rgba[lamp + 2], 100);
            int door = ((SensoryScene.Height / 3) * SensoryScene.Width + (SensoryScene.Width * 3 / 4)) * 4;
            Assert.Greater(scene.Rgba[door], scene.Rgba[door + 2]);
            ContentImage features = DreamContentImage.From(mind);
            Assert.AreNotEqual(scene.Width, features.Width);
            StringAssert.Contains("Not a feature-map upscale", scene.Note);
            var featuresOnly = AgentPersistentState.CreateNew(new PersonSpec { Id = "bare", DisplayName = "Bare", BirthSeed = 1 });
            var payload = new Mind.SensoryCanvasPayload();
            payload.VisualPatch[0] = 1f;
            featuresOnly.EnsureMentalCanvas().ObserveMultimodalReality("blob", "blob", "object", 0f, 0f, 0f, 0.4f, 0.2f, 0f, 1L, payload, "exp:blob");
            ContentImage refused = SensoryScene.Compose(AgentInterfaceReader.Read(featuresOnly, 1L));
            Assert.IsFalse(refused.HasVisualFeatures);
            StringAssert.Contains("not upscaled", refused.Note);
        }

        [Test]
        public void QueueDefersExcessBackpressuresWithoutEvictionAndBacksOff()
        {
            AgentPersistentState state = GroundedSquire();
            for (int i = 0; i < 6; i++)
                state.Dreams.RecordSleepDreamEpisode(state, 1, 10 + i, 20 + i, 0.5f, new[] { "again" }, new string[0], false);
            var queue = new DreamRenderQueue();
            IndividualMindView mind = AgentInterfaceReader.Read(state, 10L);
            queue.Collect(state, mind, Path.GetTempPath(), false);
            Assert.LessOrEqual(queue.ActiveDepth, DreamRenderQueue.MaxDepth);
            Assert.Greater(queue.DeferredCount, 0);
            Assert.AreEqual(state.Dreams.Episodes.Count, queue.Jobs.Count);

            // Re-collecting repeatedly must be strictly idempotent (zero dropped/duplicate churn).
            int prevJobs = queue.Jobs.Count;
            queue.Collect(state, mind, Path.GetTempPath(), false);
            Assert.AreEqual(prevJobs, queue.Jobs.Count);
            Assert.AreEqual(prevJobs, queue.DuplicateSubmissionsPrevented);

            var failing = new ScriptTransport(_ => new ComfyHttpResponse { Status = 0, Error = "connection refused" });
            long now = 1_000_000;
            queue.AdvanceSync(failing, "http://127.0.0.1:9", Path.GetTempPath(), now, state.Dreams);
            DreamRenderJob live = FirstLive(queue);
            Assert.AreEqual("retry-wait", live.Phase);
            Assert.AreEqual(DreamRenderJobState.Processing, live.State);
            Assert.AreEqual(1, live.Retries);
            Assert.Greater(live.NextAttemptUnixMs, now);
            queue.AdvanceSync(failing, "http://127.0.0.1:9", Path.GetTempPath(), now + 10, state.Dreams);
            Assert.AreEqual(1, live.Retries);
            queue.AdvanceSync(failing, "http://127.0.0.1:9", Path.GetTempPath(), live.NextAttemptUnixMs, state.Dreams);
            Assert.AreEqual(2, live.Retries);
        }

        [Test]
        public void LightweightWorkflowUsesTheModelTheBackendReports()
        {
            Assert.IsTrue(LtxWorkflow.TryChooseModel(
                "[\"" + LtxWorkflow.KnownCheckpoint + "\",\"other.safetensors\"]",
                LtxWorkflow.KnownCheckpoint, "ltx", out string ckpt, out string error));
            Assert.AreEqual(LtxWorkflow.KnownCheckpoint, ckpt);
            Assert.AreEqual("", error);
            Assert.IsFalse(LtxWorkflow.TryChooseModel("[]", LtxWorkflow.KnownCheckpoint, "ltx", out _, out error));
            StringAssert.Contains("no model", error);
            var job = new DreamRenderJob
            {
                EpisodeId = "son:dream:1:1", Checkpoint = ckpt, Encoder = LtxWorkflow.KnownEncoder,
                Width = 320, Height = 180, Frames = 17, Fps = 8f, Prompt = "dream lamp", UploadedName = "dream.png"
            };
            string json = LtxWorkflow.BuildPromptJson(job);
            StringAssert.Contains("320", json);
            StringAssert.Contains(LtxWorkflow.KnownCheckpoint, json);
            StringAssert.Contains("LoadImage", json);
            StringAssert.Contains("CreateVideo", json);
            StringAssert.Contains("SaveVideo", json);
            StringAssert.Contains("\"mp4\"", json);
            StringAssert.Contains("\"h264\"", json);
            StringAssert.DoesNotContain("SaveImage", json);
            Assert.AreEqual("deferred: vram free below 1.5GB on an 8GB GPU", LtxWorkflow.ResourceBlock(512L * 1024L * 1024L, 8L * 1024L * 1024L * 1024L));
            Assert.AreEqual(256 * 144, EyeRenderBudget.Pixels(true));
            Assert.Greater(EyeRenderBudget.Pixels(true), EyeRenderBudget.PreviousFastPixels);
        }

        [Test]
        public void MockComfyArchivesARealMp4AndReloadCanLoadPlayback()
        {
            byte[] mp4 = Convert.FromBase64String(TinyMp4);
            Assert.IsTrue(Mp4Check.TryRead(mp4, out int frames, out float duration, out string mediaError), mediaError);
            Assert.AreEqual(16, frames);
            Assert.AreEqual(2f, duration, 0.05f);

            int port = 18767;
            using (var server = new MockComfy(port, mp4))
            {
                server.Start();
                AgentPersistentState state = GroundedSquire();
                var queue = new DreamRenderQueue { FindArchive = _ => state.Dreams };
                string root = Path.Combine(Path.GetTempPath(), "dream-render-test-" + Guid.NewGuid().ToString("N"));
                queue.Collect(state, AgentInterfaceReader.Read(state, 10L), root, false);
                string url = "http://127.0.0.1:" + port;
                long now = 5_000_000;
                for (int step = 0; step < 12 && queue.Jobs[0].Phase != "complete"; step++)
                    queue.AdvanceSync(new HttpComfyTransport(), url, root, now + step * 1000L, state.Dreams);
                Assert.AreEqual("complete", queue.Jobs[0].Phase, queue.Jobs[0].Error + "\n" + string.Join("\n", queue.Log.ToArray()));
                Assert.IsTrue(File.Exists(queue.Jobs[0].ArchivePath));
                Assert.AreEqual(DreamRenderStatus.Completed, state.Dreams.Episodes[0].RenderStatus);
                Assert.IsTrue(DreamPlaybackCatalog.TryLoad(queue.Jobs[0].ArchivePath, out int loadedFrames, out float loadedDuration, out string loadError), loadError);
                Assert.AreEqual(16, loadedFrames);
                Assert.AreEqual(2f, loadedDuration, 0.05f);

                DreamArchive restored = DreamArchive.FromData(state.Dreams.ToData());
                string reloaded = restored.Episodes[0].Media[restored.Episodes[0].Media.Count - 1].RelativePath;
                Assert.IsTrue(DreamPlaybackCatalog.TryLoad(reloaded, out loadedFrames, out _, out loadError), loadError);
                Assert.AreEqual(16, loadedFrames);
                Assert.AreEqual("ltx-video", restored.Episodes[0].Media[restored.Episodes[0].Media.Count - 1].MediaKind);
                StringAssert.Contains("subfolder=dreamer", server.LastViewQuery);
                StringAssert.Contains("type=output", server.LastViewQuery);
            }
        }

        static DreamRenderJob FirstLive(DreamRenderQueue queue)
        {
            for (int i = 0; i < queue.Jobs.Count; i++)
                if (queue.Jobs[i].Phase != "dropped") return queue.Jobs[i];
            return null;
        }

        static byte[] Solid(int w, int h, byte r, byte g, byte b)
        {
            var rgba = new byte[w * h * 4];
            for (int i = 0; i < rgba.Length; i += 4)
            {
                rgba[i] = r; rgba[i + 1] = g; rgba[i + 2] = b; rgba[i + 3] = 255;
            }
            return rgba;
        }

        static AgentPersistentState GroundedSquire()
        {
            var state = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 9 });
            state.Library.AppendExperience("lived:room", "the lamp was beside the door", "lamp;door", 0.6f, 4, "firsthand");
            state.Observations.Add(new VisualObservation
            {
                ObjectId = "lamp", Source = DreamRecombinator.CameraSource, Color = "#2244aa",
                BoundX = 0.05f, BoundY = 0.05f, BoundW = 0.4f, BoundH = 0.45f, WorldX = 1f, WorldZ = 1f
            });
            state.Observations.Add(new VisualObservation
            {
                ObjectId = "door", Source = DreamRecombinator.CameraSource, Color = "#cc8833",
                BoundX = 0.55f, BoundY = 0.2f, BoundW = 0.35f, BoundH = 0.5f, WorldX = 2f, WorldZ = 1f
            });
            state.EnsureDreams().RecordSleepDreamEpisode(state, 1, 10, 40, 0.7f, new[] { "look at the lamp" }, new[] { "quiet" }, false);
            var memory = state.EnsureVisualKeyframes();
            memory.TryRetainKeyframe(Solid(160, 90, 220, 30, 30), 160, 90, 1000L, 1, VisualQualityProfile.Standard, 0.8f, 0.5f, 0.5f, "lived:room", out _);
            memory.TryRetainKeyframe(Solid(160, 90, 30, 40, 200), 160, 90, 2000L, 1, VisualQualityProfile.Standard, 0.8f, 0.5f, 0.5f, "lived:room", out _);
            return state;
        }

        sealed class ScriptTransport : IComfyTransport
        {
            readonly Func<ComfyHttpCall, ComfyHttpResponse> _next;
            public ScriptTransport(Func<ComfyHttpCall, ComfyHttpResponse> next) { _next = next; }
            public ComfyHttpResponse Send(string baseUrl, ComfyHttpCall call) => _next(call);
        }

        sealed class MockComfy : IDisposable
        {
            readonly HttpListener _listener = new HttpListener();
            readonly byte[] _mp4;
            Thread _thread;
            public string LastViewQuery = "";
            public MockComfy(int port, byte[] mp4)
            {
                _mp4 = mp4;
                _listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
            }
            public void Start()
            {
                _listener.Start();
                _thread = new Thread(Serve) { IsBackground = true };
                _thread.Start();
            }
            void Serve()
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext context;
                    try { context = _listener.GetContext(); }
                    catch (HttpListenerException) { return; }
                    catch (ObjectDisposedException) { return; }
                    string path = context.Request.Url.AbsolutePath;
                    byte[] body;
                    string type = "application/json";
                    if (path == "/system_stats")
                        body = Encoding.UTF8.GetBytes("{\"system\":{\"ram_free\":8000000000},\"devices\":[{\"vram_free\":5000000000}]}");
                    else if (path == "/models/checkpoints")
                        body = Encoding.UTF8.GetBytes("[\"" + LtxWorkflow.KnownCheckpoint + "\"]");
                    else if (path == "/models/text_encoders")
                        body = Encoding.UTF8.GetBytes("[\"" + LtxWorkflow.KnownEncoder + "\"]");
                    else if (path == "/upload/image")
                        body = Encoding.UTF8.GetBytes("{\"name\":\"dream.png\"}");
                    else if (path == "/prompt")
                        body = Encoding.UTF8.GetBytes("{\"prompt_id\":\"job1\"}");
                    else if (path.StartsWith("/history"))
                        body = Encoding.UTF8.GetBytes("{\"job1\":{\"status\":{\"status_str\":\"success\",\"completed\":true},\"outputs\":{\"13\":{\"images\":[{\"filename\":\"son_dream_1_1_00001_.mp4\",\"subfolder\":\"dreamer\",\"type\":\"output\"}]}}}}");
                    else
                    {
                        LastViewQuery = context.Request.Url.Query ?? "";
                        body = _mp4;
                        type = "video/mp4";
                    }
                    context.Response.StatusCode = 200;
                    context.Response.ContentType = type;
                    context.Response.ContentLength64 = body.Length;
                    context.Response.OutputStream.Write(body, 0, body.Length);
                    context.Response.OutputStream.Close();
                }
            }
            public void Dispose()
            {
                try { _listener.Stop(); } catch { }
                try { _listener.Close(); } catch { }
            }
        }
    }
}
