using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.UnityBridge;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

[InitializeOnLoad]
internal static class ActivePerceptionStudy
{
    const string Key = "Dreamer.H14.Gaze";
    static readonly (int Actor, float Bearing, float Range, float Yaw, ImpactMaterial Material, float Fit, float Height)[] Held =
    {
        (2, -24f, .86f, 11f, ImpactMaterial.Reference, 3.12f, .23f),
        (3, 25f, 1.04f, -9f, ImpactMaterial.Wood, 3.54f, .27f),
        (3, -20f, .94f, 8f, ImpactMaterial.Wood, 2.85f, .29f),
        (2, 27f, 1.10f, -6f, ImpactMaterial.Reference, 3.68f, .31f),
        (2, -14f, 1.17f, 8f, ImpactMaterial.Wood, 3.38f, .34f),
        (3, 18f, .73f, -14f, ImpactMaterial.Reference, 2.44f, .22f)
    };

    static ActivePerceptionStudy()
    { if (!string.IsNullOrEmpty(SessionState.GetString(Key, ""))) EditorApplication.playModeStateChanged += Changed; }
    public static void Develop() => Start("development");
    public static void HeldOut() => Start("heldout");
    public static void Supplement() => Start("supplement");
    public static void Household() => Start("household");

    static void Start(string phase)
    {
        if (Application.productName != "Dreamer Audit Isolated Smoke") throw new InvalidOperationException("Guarded scratch only.");
        VisualPlacementStudy.VerifySources(phase);
        SessionState.SetString(Key, phase);
        if (phase == "household")
        {
            var fresh = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 37);
            fresh.EnableHouseholdLife();
            fresh.SaveCheckpoint(Path.Combine(Application.persistentDataPath, "world.checkpoint"));
            EditorSceneManager.OpenScene("Assets/Scenes/DreamMachine.unity");
        }
        else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }

    static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode) { SessionState.EraseString(Key); EditorApplication.Exit(0); }
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        if (SessionState.GetString(Key, "") == "household")
        {
            if (Object.FindAnyObjectByType<DreamMachineApp>() == null)
                new GameObject("DreamMachine").AddComponent<DreamMachineApp>();
            EditorApplication.update += VerifyHousehold;
            return;
        }
        try { Run(SessionState.GetString(Key, "")); EditorApplication.ExitPlaymode(); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static T Read<T>(DreamMachineApp app, string name) => (T)typeof(DreamMachineApp).GetField(name, Private).GetValue(app);
    static void Call(DreamMachineApp app, string name) => typeof(DreamMachineApp).GetMethod(name, Private).Invoke(app, null);
    static void Click(string text) => Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Single(b => b.name == text).onClick.Invoke();

    static void VerifyHousehold()
    {
        var app = Object.FindAnyObjectByType<DreamMachineApp>();
        if (app == null || !Read<bool>(app, "_ready")) return;
        EditorApplication.update -= VerifyHousehold;
        try
        {
            Read<TimeGovernor>(app, "_governor").Paused = true;
            if (Read<Text>(app, "_practiceText") != null) Click("Physical development");
            Click("Physical development");
            Click("Hear wood impact");
            var trial = Read<NativeActivePerception>(app, "_activeLook");
            var world = Read<WorldSimulation>(app, "_sim");
            var skin = Read<NativeHeadSkin>(app, "_activeLookSkin").Renderer;
            if (trial.Individual != "son" || trial.Tick != 0 || skin.bones.Length != 2)
                throw new InvalidOperationException("The household trial did not start paused on Arthur's two-bone skin.");
            using var meshes = new MeshWitness(skin);
            int startTick = world.TickCount;
            Click("Physical development");
            for (int i = 0; i < 80 && !trial.Complete; i++)
            {
                Call(app, "AdvanceHouseholdTick");
                if (world.TickCount != startTick + i + 1 || trial.Tick != i + 1)
                    throw new InvalidOperationException("The household clock and native scene did not each advance one tick.");
            }
            if (!trial.Complete || trial.Outcome != ImpactConfirmation.Seen)
                throw new InvalidOperationException("The household trial did not confirm the wood block.");
            byte[] closed = world.CaptureCheckpoint();
            Click("Physical development");
            if (!closed.SequenceEqual(world.CaptureCheckpoint()))
                throw new InvalidOperationException("Opening the tray changed the settled checkpoint.");
            float displacement = meshes.Compare();
            if (!(displacement > .010f) || !Read<Text>(app, "_practiceText").text.Contains("Seen"))
                throw new InvalidOperationException("The measured motion did not deform the skin or display the outcome.");
            CaptureHousehold(skin);
            Click("Clear preview");
            if (Read<NativeHeadSkin>(app, "_activeLookSkin") != null || !closed.SequenceEqual(world.CaptureCheckpoint()))
                throw new InvalidOperationException("Dismissing the view did not release it independently of the world.");
            Debug.Log($"H14_HOUSEHOLD_COMPLETE {trial.Tick} ticks, {closed.Length} bytes, skin displacement {displacement:F4}m");
            EditorApplication.ExitPlaymode();
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    sealed class MeshWitness : IDisposable
    {
        readonly SkinnedMeshRenderer _renderer;
        readonly Mesh _before = new Mesh(), _after = new Mesh();
        public MeshWitness(SkinnedMeshRenderer renderer) { _renderer = renderer; renderer.BakeMesh(_before); }
        public float Compare()
        {
            _renderer.BakeMesh(_after);
            var a = _before.vertices;
            var b = _after.vertices;
            return a.Select((v, i) => Vector3.Distance(v, b[i])).Max();
        }
        public void Dispose() { Object.DestroyImmediate(_before); Object.DestroyImmediate(_after); }
    }

    static void CaptureHousehold(SkinnedMeshRenderer skin)
    {
        Camera camera = Camera.main;
        Vector3 head = skin.bones[1].position;
        camera.transform.position = head + new Vector3(-.68f, .58f, 1.22f);
        camera.transform.LookAt(head + new Vector3(-.13f, -.23f, .33f));
        camera.transform.position += camera.transform.right * .40f;
        var target = new RenderTexture(1280, 720, 24);
        var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        var old = RenderTexture.active;
        var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
            .Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
        try
        {
            camera.targetTexture = target;
            foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = camera; c.planeDistance = .44f; }
            Canvas.ForceUpdateCanvases();
            camera.Render();
            long timestamp = Stopwatch.GetTimestamp();
            for (int i = 0; i < 8; i++) camera.Render();
            Debug.Log(FormattableString.Invariant($"H14_RENDER {1000d * (Stopwatch.GetTimestamp() - timestamp) / Stopwatch.Frequency / 8d:F3}ms CPU submission per frame"));
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(Path.Combine(Application.persistentDataPath, "phase-h14-household.png"), pixels.EncodeToPNG());
        }
        finally
        {
            foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
            camera.targetTexture = null;
            RenderTexture.active = old;
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(pixels);
        }
    }

    static void Run(string phase)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string prefix = Path.Combine(Application.persistentDataPath, "phase-h14-" + phase);
        File.Copy(Environment.GetEnvironmentVariable("DREAMER_H8_SOURCE_MANIFEST"), prefix + "-source.txt", true);
        using var summary = File.CreateText(prefix + "-summary.csv");
        using var trace = File.CreateText(prefix + "-trace.csv");
        summary.WriteLine("trial,individual,seed,material,exposure,active,memory,bearing_deg,range_m,initial_deg,fit_days,drop_m,world_start,impact_tick,impulse_ns,approach_ms,heard,bearing_observed,uncertainty,duration,first_visible,outcome,ticks,first_target,final_yaw,corrections,candidate,peak_torque_nm,peak_speed_rads,free_object,tick_us");
        trace.WriteLine("trial,tick,head_yaw_deg,head_x,head_y,head_z,eye_x,eye_y,eye_z,object_x,object_y,object_z,azimuth_deg,target_deg,neck_x_nm,neck_y_nm,neck_z_nm");
        var baseline = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 37);
        baseline.EnableHouseholdLife();
        if (phase == "development")
        {
            Trial("pilot-ball", baseline, 2, new ActivePerceptionSetup(20f, .90f, -8f, ImpactMaterial.Reference), summary, trace);
            Trial("pilot-wood", baseline, 3, new ActivePerceptionSetup(-23f, 1.00f, 8f, ImpactMaterial.Wood), summary, trace);
            Trial("pilot-screen", baseline, 2, new ActivePerceptionSetup(20f, .90f, -8f, ImpactMaterial.Reference,
                exposure: ImpactExposure.OpaqueScreen), summary, trace);
        }
        else if (phase == "heldout")
        {
            byte[] sameStart = baseline.CaptureCheckpoint();
            for (int i = 0; i < Held.Length; i++)
            {
                var row = Held[i];
                for (int j = 0; j < 2; j++)
                {
                    bool active = (i + j) % 2 == 0;
                    Trial("paired-" + i + (active ? "-active" : "-static"), WorldSimulation.RestoreCheckpoint(sameStart), row.Actor,
                        new ActivePerceptionSetup(row.Bearing, row.Range, row.Yaw, row.Material, active, dropHeight: row.Height, fitDays: row.Fit),
                        summary, trace);
                }
            }
            foreach (var exposure in new[] { ImpactExposure.Silent, ImpactExposure.AcousticBarrier, ImpactExposure.OpaqueScreen })
                Trial("control-" + exposure, WorldSimulation.RestoreCheckpoint(sameStart), 3,
                    new ActivePerceptionSetup(-24f, 1.05f, 9f, ImpactMaterial.Wood, exposure: exposure, fitDays: 3.26f), summary, trace);
        }
        else
        {
            string checkpoint = Path.Combine(Application.persistentDataPath, "phase-h14-retention.checkpoint");
            var timer = Stopwatch.StartNew();
            var initial = WorldSimulation.LoadCheckpoint(checkpoint);
            timer.Stop();
            if (initial?.Find("son").State.Library.GetOrNull("active:h14:result:1")?.Statement != "dull:seen")
                throw new InvalidDataException("Expected independently acquired wood sighting after a fresh Unity process.");
            byte[] restored = initial.CaptureCheckpoint();
            if (!restored.SequenceEqual(File.ReadAllBytes(checkpoint)))
                throw new InvalidDataException("The restored world changed settled checkpoint bytes.");
            Debug.Log($"H14 restored {restored.Length} bytes in {timer.Elapsed.TotalMilliseconds:F2}ms at tick {initial.TickCount}.");
            string id = initial.Home.PersonId(2);
            int seed = initial.Population.Find(id).BirthSeed;
            var first = initial.Find(id).State.Library.GetOrNull("active:h14:result:1");
            foreach (var memory in new[] { ImpactMemory.Retained, ImpactMemory.Masked, ImpactMemory.Unified })
            {
                var branch = WorldSimulation.RestoreCheckpoint(restored);
                Trial(memory.ToString(), branch, 2, new ActivePerceptionSetup(-26f, .97f, 11f, ImpactMaterial.Wood,
                    memory: memory, exposure: ImpactExposure.OpaqueScreen), summary, trace);
                string content = branch.Find(id).State.Library.GetOrNull("active:h14:plan:2").Appendices[0].Evidence;
                Debug.Log($"H14 restored {id} {seed} {first.Statement} {memory} {content}");
            }
        }
        if (phase == "development")
        {
            var retention = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 37);
            retention.EnableHouseholdLife();
            Trial("retention-wood", retention, 2, new ActivePerceptionSetup(-19f, .89f, 1f, ImpactMaterial.Wood), summary, trace);
            retention.SaveCheckpoint(Path.Combine(Application.persistentDataPath, "phase-h14-retention.checkpoint"));
        }
        Debug.Log("H14_GAZE_COMPLETE " + phase);
    }

    static void Trial(string trial, WorldSimulation world, int actor, ActivePerceptionSetup setup, TextWriter summary, TextWriter trace)
    {
        using var run = new NativeActivePerception(world, actor, setup);
        var timer = Stopwatch.StartNew();
        long elapsed = 0;
        while (!run.Complete)
        {
            long stamp = timer.ElapsedTicks;
            run.Step();
            elapsed += timer.ElapsedTicks - stamp;
            var posture = run.Posture;
            var head = posture.Head;
            var eye = posture.Eye;
            var obj = run.ObjectPosition;
            var torque = run.NeckTorque;
            trace.WriteLine($"{trial},{world.TickCount},{run.ActualYaw:F4},{head.x:F5},{head.y:F5},{head.z:F5},{eye.x:F5},{eye.y:F5},{eye.z:F5},{obj.x:F5},{obj.y:F5},{obj.z:F5},{run.LocalSighting:F3},{run.Plan?.RequestedYaw:F3},{torque.x:F6},{torque.y:F6},{torque.z:F6}");
        }
        var impact = run.Impact;
        var cue = run.Cue;
        double micros = 1e6 * elapsed / Stopwatch.Frequency / run.Tick;
        summary.WriteLine($"{trial},{run.Individual},{world.Population.Find(run.Individual).BirthSeed},{setup.Material},{setup.Exposure},{setup.Active},{setup.Memory},{setup.Bearing:F2},{setup.Range:F3},{setup.InitialYaw:F2},{setup.FitDays:F2},{setup.DropHeight:F2},{run.StartTick},{impact?.Tick},{impact?.Impulse:F5},{impact?.ApproachSpeed:F5},{cue.HasValue},{cue?.Bearing:F2},{cue?.Uncertainty:F2},{cue?.Duration:F3},{run.FirstVisibleTick},{run.Outcome},{run.Tick},{run.Plan?.BearingTarget:F2},{run.ActualYaw:F2},{run.Plan?.Corrections},{run.Plan?.Candidate},{run.PeakNeckTorque:F4},{run.PeakAngularSpeed:F4},{run.FreeObject},{micros:F2}");
    }
}
