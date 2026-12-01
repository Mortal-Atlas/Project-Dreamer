using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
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
internal static class HouseholdBallSmoke
{
    const string Key = "Dreamer.H5.HouseholdBall";
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const string BaselineMemory = "phase-h5-baseline";
    static string WorldPath => Path.Combine(Application.persistentDataPath, "world.checkpoint");

    static HouseholdBallSmoke()
    {
        if (SessionState.GetString(Key, "") != "") EditorApplication.playModeStateChanged += Changed;
    }

    public static void Pilot() => Start("pilot");
    public static void PilotReturn() => Start("pilot-return");
    public static void Run() => Start("run");
    public static void Unobserved() => Start("unobserved");
    public static void Failure() => Start("failure");
    public static void Feedback() => Start("feedback");
    public static void Restart() => Start("restart");
    public static void RestartFailure() => Start("restart-failure");
    public static void H12Develop() => Start("h12-develop");
    public static void H12HeldOut() => Start("h12-compare");
    public static void H12Supplement() => Start("h12-restore");
    public static void H13Develop() => Start("h13-native");
    public static void H13HeldOut() => Start("h13-compare");
    public static void H13Supplement() => Start("h13-muted");

    static string H12File(string name) => Path.Combine(Application.persistentDataPath, "phase-h12-" + name);
    static string H13File(string name) => Path.Combine(Application.persistentDataPath, "phase-h13-" + name);

    static void Start(string mode)
    {
        if (Application.productName != "Dreamer Audit Isolated Smoke") throw new InvalidOperationException("Guarded scratch only.");
        bool h12 = mode.StartsWith("h12-", StringComparison.Ordinal);
        bool h13 = mode.StartsWith("h13-", StringComparison.Ordinal);
        if (h12 || h13)
        {
            string manifest = Environment.GetEnvironmentVariable("DREAMER_H8_SOURCE_MANIFEST");
            VisualPlacementStudy.VerifySources(mode == "h12-develop" || mode == "h13-native" ? "development" : "heldout");
            if (!string.IsNullOrEmpty(manifest))
                File.Copy(manifest, h12 ? H12File(mode + "-source.txt") : H13File(mode + "-source.txt"), true);
        }
        if (mode == "h12-compare" || mode == "h12-restore")
        {
            byte[] bytes = File.ReadAllBytes(H12File(mode == "h12-compare" ? "relocated.checkpoint" : "corrected.checkpoint"));
            WorldSimulation.PublishCheckpoint(WorldPath, bytes, candidate => WorldSimulation.LoadCheckpoint(candidate) != null);
        }
        else if (mode == "h13-compare")
        {
            byte[] bytes = File.ReadAllBytes(H13File("floor.checkpoint"));
            WorldSimulation.PublishCheckpoint(WorldPath, bytes, candidate => WorldSimulation.LoadCheckpoint(candidate) != null);
        }
        else if (mode.StartsWith("restart", StringComparison.Ordinal))
        {
            var archive = Archive(mode == "restart-failure" ? "failure" : "run");
            if (!File.Exists(archive)) throw new InvalidOperationException("Recorded native checkpoint is required.");
            var saved = File.ReadAllBytes(archive);
            if (WorldSimulation.RestoreCheckpoint(saved)?.Home?.BallTransferCount != 2)
                throw new InvalidDataException("The native H5 archive must contain two transfers.");
            WorldSimulation.PublishCheckpoint(WorldPath, saved, candidate => WorldSimulation.LoadCheckpoint(candidate) != null);
        }
        else
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 37);
            world.EnableHouseholdLife();
            world.Find("son").State.Library.NoteIdea(BaselineMemory, "Existing Arthur record", .3f, 0, "test-setup");
            string backup = WorldPath + ".before-h5";
            if (File.Exists(WorldPath) && !File.Exists(backup)) File.Copy(WorldPath, backup);
            world.SaveCheckpoint(WorldPath);
        }
        PlayerPrefs.DeleteKey("DreamMachine.Workspace.v1.household.physical-practice");
        SessionState.SetString(Key, mode);
        EditorSceneManager.OpenScene("Assets/Scenes/DreamMachine.unity");
        EditorApplication.EnterPlaymode();
    }

    static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode) { SessionState.EraseString(Key); EditorApplication.Exit(0); }
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        var app = Object.FindAnyObjectByType<DreamMachineApp>();
        if (app == null) app = new GameObject("DreamMachine").AddComponent<DreamMachineApp>();
        Get<TimeGovernor>(app, "_governor").Paused = true;
        EditorApplication.update += Verify;
    }

    static T Get<T>(DreamMachineApp app, string name) => (T)typeof(DreamMachineApp).GetField(name, Private).GetValue(app);
    static void Call(DreamMachineApp app, string name, params object[] args) =>
        typeof(DreamMachineApp).GetMethod(name, Private).Invoke(app, args);
    static void Click(string name) => Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Single(button => button.name == name).onClick.Invoke();

    static void Verify()
    {
        var app = Object.FindAnyObjectByType<DreamMachineApp>();
        if (app == null || !Get<bool>(app, "_ready")) return;
        EditorApplication.update -= Verify;
        try
        {
            var world = Get<WorldSimulation>(app, "_sim");
            if (Get<Text>(app, "_practiceText") != null) Click("Physical development");
            Click("Physical development");
            Click("Ball / switch learner");
            string mode = SessionState.GetString(Key, "");
            string prefix = mode.StartsWith("h12-", StringComparison.Ordinal) || mode.StartsWith("h13-", StringComparison.Ordinal)
                ? "phase-" + mode : "phase-h5-" + mode;
            using var trace = File.CreateText(Path.Combine(Application.persistentDataPath, prefix + "-trace.csv"));
            trace.WriteLine("label,tick,phase,palm_x_m,palm_y_m,palm_z_m,ball_x_m,ball_y_m,ball_z_m,x_q,y_q,z_q,w_q,ball_speed_m_s,ball_angular_rad_s,left_n,right_n,support_n,clearance_m,peak_penetration_m,work_j,effort_ns,controlled_place,held_ticks,wrist_angle_deg,grip_cap_n,corrections");
            if (mode == "h12-develop") PrepareH12(app, world, trace);
            else if (mode == "h12-compare") CompareH12(app, world);
            else if (mode == "h12-restore") RestoreH12(app, world);
            else if (mode == "h13-native" || mode == "h13-muted") LiveH13(app, world, trace, mode == "h13-muted");
            else if (mode == "h13-compare") CompareH13(app, world);
            else if (mode.StartsWith("restart", StringComparison.Ordinal))
                VerifyRestart(app, world, mode, trace);
            else if (mode == "run" || mode == "unobserved" || mode == "failure")
                VerifyNew(app, world, mode, trace);
            else if (mode == "feedback")
            {
                var result = Transfer(app, world, "arthur-feedback", false, trace, capture: true, feedback: true);
                if (result.Corrections < 1) throw new InvalidOperationException("No native pad feedback was applied.");
            }
            else
            {
                Transfer(app, world, "pilot-fixed", false, trace);
                if (mode == "pilot-return")
                {
                    Click("Ball / switch learner");
                    Transfer(app, world, "pilot-alice-return", false, trace);
                    Click("Ball / switch learner");
                    CheckBelief(world, requireCorrect: false);
                }
                else Transfer(app, world, "pilot-light", true, trace);
            }
            Debug.Log($"H5_COMPLETE mode={mode} tick={world.TickCount} records={world.Home.BallTransferCount}");
            EditorApplication.ExitPlaymode();
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    static string Archive(string phase) => Path.Combine(Application.persistentDataPath, "phase-h5-" + phase + ".checkpoint");

    static void LiveH13(DreamMachineApp app, WorldSimulation world, TextWriter trace, bool muted)
    {
        bool previous = AudioListener.pause;
        AudioListener.pause = muted;
        try
        {
            using var table = File.CreateText(H13File(muted ? "muted.csv" : "native.csv"));
            table.WriteLine("site,actor,finish_tick,impact_tick,substep,x,y,z,nx,ny,nz,impulse_ns,approach_ms,surface,strength,decay_s,heard,receiver,investigation,visual_result,expectation,prior,checkpoint_sha");
            foreach (var site in new[] { "shelf", "floor" })
            {
                int actor = site == "shelf" ? 2 : 3;
                if (actor == 3) Click("Ball / switch learner");
                var moved = Transfer(app, world, "h13-" + site, false, trace, rendering: !muted, hearing: true);
                if (!moved.Success) throw new InvalidOperationException("Native transfer did not complete for " + site);
                var impact = Get<SurfaceImpact?>(app, "_lastBallImpact");
                var result = Get<ImpactInvestigation?>(app, actor == 2 ? "_arthurImpactLook" : "_aliceImpactLook");
                byte[] checkpoint = world.CaptureCheckpoint();
                if (muted)
                {
                    if (!checkpoint.SequenceEqual(File.ReadAllBytes(H13File(site + ".checkpoint"))) ||
                        !ImpactText(impact).Equals(File.ReadAllText(H13File(site + ".impact")), StringComparison.Ordinal))
                        throw new InvalidOperationException("Camera/audio suppression changed the world or impact evidence.");
                }
                else
                {
                    world.SaveCheckpoint(H13File(site + ".checkpoint"));
                    File.WriteAllText(H13File(site + ".impact"), ImpactText(impact));
                    if (result.HasValue) Capture(app, "phase-h13-" + site + "-investigation");
                }
                string row = FormattableString.Invariant(
                    $"{site},{actor},{world.TickCount},{ImpactText(impact)},{result.HasValue},{result?.Cue.Receiver},{result?.Site},{result?.Outcome},{result?.Expectation:F3},{result?.RetrievedId},{Digest(checkpoint)}");
                table.WriteLine(row);
                double us = Get<long>(app, "_auditoryCpuTicks") * 1000000d / Stopwatch.Frequency;
                Debug.Log(FormattableString.Invariant($"H13_NATIVE {row} perception_cognition_us={us:F2}"));
            }
        }
        finally { AudioListener.pause = previous; }
    }

    static string ImpactText(SurfaceImpact? impact)
    {
        if (!impact.HasValue) return ",,,,,,,,,,,,";
        var i = impact.Value;
        return FormattableString.Invariant($"{i.Tick},{i.Substep},{i.Point.X:R},{i.Point.Y:R},{i.Point.Z:R},{i.Normal.X:R},{i.Normal.Y:R},{i.Normal.Z:R},{i.Impulse:R},{i.ApproachSpeed:R},{i.Surface},{i.Strength:R},{i.DecaySeconds:R}");
    }

    static SurfaceImpact ReadImpact(string site)
    {
        string[] fields = File.ReadAllText(H13File(site + ".impact")).Split(',');
        if (string.IsNullOrEmpty(fields[0])) throw new InvalidDataException("No measured support impact for " + site);
        float F(int field) => float.Parse(fields[field], CultureInfo.InvariantCulture);
        return new SurfaceImpact(int.Parse(fields[0]), int.Parse(fields[1]),
            new System.Numerics.Vector3(F(2), F(3), F(4)), new System.Numerics.Vector3(F(5), F(6), F(7)),
            F(8), F(9), Enum.Parse<ImpactSurface>(fields[10]));
    }

    static void CompareH13(DreamMachineApp app, WorldSimulation world)
    {
        byte[] floor = File.ReadAllBytes(H13File("floor.checkpoint"));
        if (!world.CaptureCheckpoint().SequenceEqual(floor))
            throw new InvalidOperationException("Fresh process did not restore hearing and world records.");
        AssertPassive(app, world);
        using var table = File.CreateText(H13File("comparison.csv"));
        table.WriteLine("context,actor,exposure,memory,heard,local_deg,uncertainty_deg,level,selected,outcome,expectation,prior,stimulus_tick,decision_tick,checkpoint_sha,microseconds");
        var conditions = new[] {
            (ImpactExposure.Natural, ImpactMemory.Retained), (ImpactExposure.Silent, ImpactMemory.Retained),
            (ImpactExposure.AcousticBarrier, ImpactMemory.Retained), (ImpactExposure.OpaqueScreen, ImpactMemory.Retained),
            (ImpactExposure.Natural, ImpactMemory.Masked), (ImpactExposure.Natural, ImpactMemory.Unified) };
        foreach (var site in new[] { "shelf", "floor" })
        {
            var source = ReadImpact(site);
            byte[] checkpoint = File.ReadAllBytes(H13File(site + ".checkpoint"));
            int actor = site == "shelf" ? 2 : 3;
            foreach (var condition in conditions)
            {
                var trial = WorldSimulation.RestoreCheckpoint(checkpoint);
                var startPose = trial.Home.ReadBallPose();
                long start = Stopwatch.GetTimestamp();
                var result = trial.Home.ReviewImpact(actor, source, condition.Item1, condition.Item2);
                double us = (Stopwatch.GetTimestamp() - start) * 1000000d / Stopwatch.Frequency;
                if (!trial.Home.ReadBallPose().Equals(startPose) || (result.HasValue && !result.Value.Assigned) ||
                    (condition.Item1 == ImpactExposure.Silent && result.HasValue) ||
                    (condition.Item1 == ImpactExposure.OpaqueScreen && result?.Outcome == ImpactConfirmation.Seen))
                    throw new InvalidOperationException("Exposure changed authoritative state or invented confirmation.");
                string row = FormattableString.Invariant(
                    $"{site},{actor},{condition.Item1},{condition.Item2},{result.HasValue},{result?.Cue.Bearing:F2},{result?.Cue.Uncertainty:F2},{result?.Cue.Level:F6},{result?.Site},{result?.Outcome},{result?.Expectation:F3},{result?.RetrievedId},{source.Tick},{trial.TickCount},{Digest(checkpoint)},{us:F2}");
                table.WriteLine(row);
                Debug.Log("H13_COMPARE " + row);
            }
        }
        var stale = ReadImpact("shelf");
        var staleTrial = WorldSimulation.RestoreCheckpoint(floor);
        long staleStart = Stopwatch.GetTimestamp();
        var wrongCue = staleTrial.Home.ReviewImpact(2, stale, ImpactExposure.Natural, ImpactMemory.Retained);
        double staleUs = (Stopwatch.GetTimestamp() - staleStart) * 1000000d / Stopwatch.Frequency;
        table.WriteLine(FormattableString.Invariant(
            $"stale-shelf-replay,2,Natural,Retained,{wrongCue.HasValue},{wrongCue?.Cue.Bearing:F2},{wrongCue?.Cue.Uncertainty:F2},{wrongCue?.Cue.Level:F6},{wrongCue?.Site},{wrongCue?.Outcome},{wrongCue?.Expectation:F3},{wrongCue?.RetrievedId},{stale.Tick},{staleTrial.TickCount},{Digest(floor)},{staleUs:F2}"));
        if (!world.CaptureCheckpoint().SequenceEqual(floor))
            throw new InvalidOperationException("Matched acoustic controls changed the original world.");
        ProbeH13Touch();
    }

    static void ProbeH13Touch()
    {
        using var table = File.CreateText(H13File("tactile.csv"));
        table.WriteLine("learner,tick,receptor,segment,local_x,local_y,local_z,normal_n,tangent_n,contact_s,window_s,slip_ms");
        var goal = new Vector3(-.266f, .05f, .006f);
        using var lab = new NativeHandLab(303, HouseholdLife.BallMass, HouseholdLife.BallRadius, HouseholdLife.BallFriction, 3.2f,
            placement: true, household: new HouseholdHandSetup(new Vector3(-.56f, 0f, 1.88f),
                new Vector3(0f, .125f, 0f), Quaternion.identity, goal, goal, 0f),
            articulated: new ArmBenchSetup(true, developmentDays: 3f), coordinated: true,
            visual: new VisualBenchSetup(VisualFeedback.Fused),
            seated: new SeatedBenchSetup(SeatedSupportMode.Reactive, pelvic: new PelvisBenchSetup(PelvicSupportMode.Reactive)));
        lab.EnableAnatomicalTouch();
        var patches = (TouchReceptor[])Enum.GetValues(typeof(TouchReceptor));
        var seen = new bool[patches.Length];
        int count = 0;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < 135; i++)
        {
            lab.Step();
            foreach (var patch in patches)
            {
                if (seen[(int)patch]) continue;
                var sample = lab.ReadAnatomicalTouch("son", lab.Tick, patch);
                if (!sample.HasValue || sample.Value.ContactSeconds <= 0f) continue;
                var t = sample.Value;
                seen[(int)patch] = true;
                table.WriteLine(FormattableString.Invariant(
                    $"{t.Individual},{t.Tick},{t.Receptor},{t.Segment},{t.LocalPoint.X:F6},{t.LocalPoint.Y:F6},{t.LocalPoint.Z:F6},{t.NormalForce:F5},{t.TangentialForce:F5},{t.ContactSeconds:F3},{t.WindowSeconds:F3},{t.SlipSpeed:F6}"));
                count++;
            }
        }
        if (!seen[(int)TouchReceptor.LeftSole] || !seen[(int)TouchReceptor.RightSole] || !seen[(int)TouchReceptor.PelvisSurface])
            throw new InvalidOperationException("Tactile probe did not see bilateral soles and pelvis.");
        Debug.Log(FormattableString.Invariant($"H13_TOUCH {count}/{patches.Length} active regions; instrumented_us_per_tick={(Stopwatch.GetTimestamp() - start) * 1000000d / Stopwatch.Frequency / lab.Tick:F2}"));
    }

    static void PrepareH12(DreamMachineApp app, WorldSimulation world, TextWriter trace)
    {
        var shelf = Transfer(app, world, "h12-arthur-shelf", false, trace);
        AssertPassive(app, world);
        Click("Choose look");
        Step(app);
        Click("Choose look");
        var arthur = world.Find("son").State.Library;
        if (!shelf.Success || arthur.GetOrNull("space:h12:look:1")?.Statement != "Floor:miss" ||
            arthur.GetOrNull("space:h12:look:2")?.Statement != "Shelf:seen")
            throw new InvalidOperationException("Training did not observe the two predicted windows on the native shelf outcome.");
        world.SaveCheckpoint(H12File("shelf.checkpoint"));
        Click("Ball / switch learner");
        var moved = Transfer(app, world, "h12-alice-floor", false, trace);
        if (!moved.Success || moved.Intent.Actor != 3 || !moved.Intent.Before.Equals(shelf.After) ||
            arthur.GetOrNull("space:h12:look:3") != null)
            throw new InvalidOperationException("Expected a native relocation without updating Arthur's personal look.");
        world.SaveCheckpoint(H12File("relocated.checkpoint"));
        Debug.Log($"H12_TRAIN {Digest(world.CaptureCheckpoint())} tick={world.TickCount}");
    }

    static void CompareH12(DreamMachineApp app, WorldSimulation world)
    {
        byte[] relocated = File.ReadAllBytes(H12File("relocated.checkpoint"));
        if (!world.CaptureCheckpoint().SequenceEqual(relocated)) throw new InvalidOperationException("Relocation restore changed bytes.");
        using var file = File.CreateText(H12File("decisions.csv"));
        file.WriteLine("context,condition,start_hash,tick,site,floor_p,shelf_p,seen,brier,source,prediction,outcome,x_m,y_m,z_m,microseconds");
        foreach (var name in new[] { "shelf", "relocated" })
        {
            byte[] checkpoint = File.ReadAllBytes(H12File(name + ".checkpoint"));
            var expected = name == "shelf" ? BallLookSite.Shelf : BallLookSite.Floor;
            foreach (var policy in new[] { BallLookPolicy.Retained, BallLookPolicy.Masked, BallLookPolicy.Unified })
            {
                var branch = WorldSimulation.RestoreCheckpoint(checkpoint);
                var pose = branch.Home.ReadBallPose();
                long start = Stopwatch.GetTimestamp();
                var result = branch.Home.ChooseBallLook(2, policy) ?? throw new InvalidOperationException("Inspection unavailable.");
                double us = (Stopwatch.GetTimestamp() - start) * 1000000d / Stopwatch.Frequency;
                var library = branch.Find("son").State.Library;
                var predicted = library.GetOrNull(result.PredictionId);
                var outcome = library.GetOrNull(result.OutcomeId);
                if (predicted?.Source != "h12-preaction-prediction" || outcome?.Source != "firsthand-h12-visual" ||
                    predicted.Appendices[0].Timestamp != result.Tick || !outcome.Appendices[0].Evidence.Contains(result.PredictionId) ||
                    !branch.Home.ReadBallPose().Equals(pose) || branch.Find("daughter").State.Library.GetOrNull(result.OutcomeId) != null ||
                    result.Seen != (expected == result.Site))
                    throw new InvalidOperationException("Linked first-person prediction or outcome failed.");
                if (policy == BallLookPolicy.Masked ? result.Site != BallLookSite.Floor || result.RetrievedId.Length != 0
                    : result.Site != BallLookSite.Shelf || result.RetrievedId != "space:h12:look:2")
                    throw new InvalidOperationException("Matched condition used unexpected evidence.");
                WriteH12(file, name, policy.ToString(), Digest(checkpoint), result, pose, us);
            }
        }

        if (!world.CaptureCheckpoint().SequenceEqual(relocated)) throw new InvalidOperationException("Counterfactuals altered the live world.");
        var arthur = world.Find("son").State.Library;
        Click("Choose look");
        if (arthur.GetOrNull("space:h12:look:3")?.Statement != "Shelf:miss")
            throw new InvalidOperationException("Live expectation did not encounter contradiction.");
        Step(app);
        Click("Choose look");
        if (arthur.GetOrNull("space:h12:look:4")?.Statement != "Floor:seen" ||
            !arthur.GetOrNull("space:h12:prediction:4").Appendices[0].Evidence.Contains("space:h12:look:3"))
            throw new InvalidOperationException("The contradiction did not redirect the live investigation.");
        Capture(app, "phase-h12-corrected-look");
        world.SaveCheckpoint(H12File("corrected.checkpoint"));
        using var record = File.CreateText(H12File("live-records.txt"));
        for (int i = 1; i <= 4; i++)
            foreach (var kind in new[] { "prediction", "look" })
            {
                var item = arthur.GetOrNull("space:h12:" + kind + ":" + i);
                var entry = item.Appendices[0];
                record.WriteLine($"{entry.Timestamp} {item.Id} {item.Source} | {item.Statement} | {entry.Evidence}");
            }
        Debug.Log($"H12_CORRECTION tick={world.TickCount} sha={Digest(world.CaptureCheckpoint())}");
    }

    static void WriteH12(TextWriter file, string name, string policy, string checkpoint, BallLookResult result,
        HouseholdBallPose pose, double us)
    {
        float error = (result.Seen ? 1f : 0f) - result.SelectedChance;
        file.WriteLine(FormattableString.Invariant($"{name},{policy},{checkpoint},{result.Tick},{result.Site},{result.FloorChance:F2},{result.ShelfChance:F2},{result.Seen},{error * error:F4},{result.RetrievedId},{result.PredictionId},{result.OutcomeId},{pose.X:F5},{pose.Y:F5},{pose.Z:F5},{us:F2}"));
    }

    static void RestoreH12(DreamMachineApp app, WorldSimulation world)
    {
        byte[] checkpoint = File.ReadAllBytes(H12File("corrected.checkpoint"));
        var arthur = world.Find("son");
        var alice = world.Find("daughter");
        var pose = world.Home.ReadBallPose();
        if (!world.CaptureCheckpoint().SequenceEqual(checkpoint) || arthur.Spec.BirthSeed != 303 || alice.Spec.BirthSeed != 404 ||
            arthur.State.Library.GetOrNull("space:h12:look:2")?.Statement != "Shelf:seen" ||
            arthur.State.Library.GetOrNull("space:h12:look:3")?.Statement != "Shelf:miss" ||
            alice.State.Library.GetOrNull("space:h12:look:4") != null || !pose.Equals(world.Home.BallTransfer(1).After))
            throw new InvalidOperationException("H12 restored world was incomplete.");
        AssertPassive(app, world);
        Camera.main.enabled = false;
        Click("Physical development");
        Call(app, "Update");
        if (!world.CaptureCheckpoint().SequenceEqual(checkpoint))
            throw new InvalidOperationException("The paused camera-off frame changed the restored world.");
        var result = world.Home.ChooseBallLook(2) ?? throw new InvalidOperationException("Restored inspection unavailable.");
        if (!result.Seen || result.Site != BallLookSite.Floor || result.RetrievedId != "space:h12:look:4" ||
            !world.Home.ReadBallPose().Equals(pose))
            throw new InvalidOperationException("Fresh camera-off process did not use the corrected firsthand evidence.");
        using var record = File.CreateText(H12File("restore.txt"));
        record.WriteLine($"H12_RESTORE tick={result.Tick} site={result.Site} seen={result.Seen} p={result.SelectedChance:F2} prior={result.RetrievedId} bytes={checkpoint.Length} sha={Digest(checkpoint)}");
        Debug.Log("H12_RESTORE passed");
    }

    static void VerifyNew(DreamMachineApp app, WorldSimulation world, string mode, TextWriter trace)
    {
        bool rendering = mode != "unobserved";
        var before = world.CaptureCheckpoint();
        var first = Transfer(app, world, "arthur-to-table", false, trace, rendering, capture: mode == "run");
        if (!first.Success || !first.Seen || Math.Abs(first.After.X - first.Intent.Before.X) < .20f ||
            first.After.Y < first.Intent.Before.Y + .045f)
            throw new InvalidOperationException("Arthur did not physically place the household ball on its table.");
        if (mode != "failure") Click("Ball / switch learner");
        var prior = world.Home.ReadBallBelief(2);
        var second = Transfer(app, world, mode == "failure" ? "arthur-light-loss" : "alice-to-floor",
            mode == "failure", trace, rendering, capture: mode != "unobserved");
        if (!second.Intent.Before.Equals(first.After)) throw new InvalidOperationException("The second body started from another pose.");
        if (mode == "failure")
        {
            if (second.Success || Math.Abs(second.After.X - second.Intent.Before.X) < .15f || second.After.Y > first.After.Y - .04f ||
                !world.Home.ReadBallBelief(2).Uncertain)
                throw new InvalidOperationException("The failed lift lacked a persistent unexpected consequence.");
            Capture(app, "phase-h5-arthur-light-loss-settled");
        }
        else
        {
            if (!second.Success || !second.Seen || second.Intent.Actor != 3 || Math.Abs(second.After.X - prior.X) < .20f ||
                !world.Home.ReadBallBelief(2).Equals(prior))
                throw new InvalidOperationException("The unsampled transfer did not leave Arthur's old sighting intact.");
            var a = world.Find("son").State.Library;
            var b = world.Find("daughter").State.Library;
            if (a.GetOrNull(first.MemoryId)?.Source != "firsthand-ball-transfer" || a.GetOrNull(second.MemoryId) != null ||
                b.GetOrNull(second.MemoryId)?.Source != "firsthand-ball-transfer" || b.GetOrNull(first.MemoryId) != null)
                throw new InvalidOperationException("Learner memory was shared.");
            Click("Ball / switch learner");
            CheckBelief(world, requireCorrect: true);
        }
        AssertPassive(app, world);
        byte[] after = world.CaptureCheckpoint();
        Call(app, "SaveAll");
        if (!after.SequenceEqual(File.ReadAllBytes(WorldPath))) throw new InvalidOperationException("Unity save payload differs.");
        WorldSimulation.PublishCheckpoint(Archive(mode), after, candidate => File.Exists(candidate) &&
            File.ReadAllBytes(candidate).SequenceEqual(after));
        Debug.Log($"H5_SAVE mode={mode} tick={world.TickCount} initial_bytes={before.Length} bytes={after.Length} sha={Digest(after)}");
    }

    static void VerifyRestart(DreamMachineApp app, WorldSimulation world, string mode, TextWriter trace)
    {
        bool failure = mode == "restart-failure";
        byte[] saved = File.ReadAllBytes(Archive(failure ? "failure" : "run"));
        if (!world.CaptureCheckpoint().SequenceEqual(saved) || world.Find("son").Spec.BirthSeed != 303 ||
            world.Find("daughter").Spec.BirthSeed != 404 || world.Find("son").State.Library.GetOrNull(BaselineMemory) == null)
            throw new InvalidOperationException("Fresh Unity process did not restore identities, history and world bytes.");
        AssertPassive(app, world);
        var pose = world.Home.ReadBallPose();
        if (!pose.Equals(world.Home.BallTransfer(1).After) ||
            Vector3.Distance(Get<Transform[]>(app, "_livingItems")[HouseholdLife.BallItem].position, new Vector3(pose.X, pose.Y, pose.Z)) > .0001f)
            throw new InvalidOperationException("Rendered ball did not resume at its recorded native pose.");
        Debug.Log(FormattableString.Invariant($"H5_RESTORE mode={mode} tick={world.TickCount} id={HouseholdLife.BallId} xyz={pose.X:F5}/{pose.Y:F5}/{pose.Z:F5} sha={Digest(saved)}"));
        if (failure) return;
        var prior = world.Home.ReadBallBelief(2);
        Click("Inspect sighting");
        var again = world.Home.ReadBallBelief(2);
        if (again.Uncertain || again.Sequence <= prior.Sequence || Math.Abs(again.X - pose.X) > .002f)
            throw new InvalidOperationException("The restored observation did not guide a subsequent inspection.");
        if (!Transfer(app, world, "arthur-after-restart", false, trace, capture: true).Success)
            throw new InvalidOperationException("Arthur did not retrieve and transfer the same object after restarting.");
    }

    static void CheckBelief(WorldSimulation world, bool requireCorrect)
    {
        var prior = world.Home.ReadBallBelief(2);
        Click("Inspect sighting");
        var miss = world.Home.ReadBallBelief(2);
        Click("Search nearby");
        var found = world.Home.ReadBallBelief(2);
        Debug.Log(FormattableString.Invariant($"H5_OBSERVATION prior={prior.X:F3}/{prior.Z:F3} at={prior.LastSeen} missed={miss.Uncertain} found={found.X:F3}/{found.Z:F3} at={found.LastSeen} uncertain={found.Uncertain}"));
        if (requireCorrect && (!miss.Uncertain || miss.LastSeen != prior.LastSeen || found.Uncertain ||
            Math.Abs(found.X - world.Home.ReadBallPose().X) > .002f))
            throw new InvalidOperationException("The prior sighting did not produce a miss followed by grounded retrieval.");
    }

    static void AssertPassive(DreamMachineApp app, WorldSimulation world)
    {
        byte[] before = world.CaptureCheckpoint();
        Click("Earlier attempt");
        Click("Next frame");
        if (Get<Array>(app, "_practiceReplay") == null) throw new InvalidOperationException("Recorded trajectory was unavailable.");
        Click("Live view");
        if (!before.SequenceEqual(world.CaptureCheckpoint())) throw new InvalidOperationException("Observer changed household state.");
    }

    static string Digest(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static BallTransferRecord Transfer(DreamMachineApp app, WorldSimulation world, string label, bool light, TextWriter trace,
        bool rendering = true, bool capture = false, bool feedback = false, bool hearing = false)
    {
        int start = world.TickCount;
        Click(hearing ? "Hear transfer" : feedback ? "Grip feedback" : light ? "Light grip" : "Transfer ball");
        var hand = Get<NativeHandLab>(app, "_practiceHand");
        if (!world.Home.BallTransferRunning || hand == null || !hand.FreeObject) throw new InvalidOperationException("Live ball binding missing: " + label);
        if (world.Home.BallIntent.Value.Actor != Get<int>(app, "_ballActor")) throw new InvalidOperationException("Mismatched physical actor.");
        hand.Profile = true;
        var camera = Camera.main;
        if (!rendering) { Click("Physical development"); camera.enabled = false; }
        bool placement = false;
        long cpu = 0;
        GripPhase previous = hand.Phase;
        for (int i = 0; i < 850 && world.Home.BallTransferRunning; i++)
        {
            long before = Stopwatch.GetTimestamp();
            Step(app);
            cpu += Stopwatch.GetTimestamp() - before;
            var p = hand.PalmPosition;
            var ball = hand.ObjectPosition + Get<Vector3>(app, "_ballOrigin");
            var q = hand.ObjectRotation;
            trace.WriteLine(FormattableString.Invariant($"{label},{hand.Tick},{hand.Phase},{p.x:F6},{p.y:F6},{p.z:F6},{ball.x:F6},{ball.y:F6},{ball.z:F6},{q.x:F5},{q.y:F5},{q.z:F5},{q.w:F5},{hand.ObjectVelocity.magnitude:F6},{hand.ObjectAngularVelocity.magnitude:F6},{hand.ReadPad(0).NormalForce:F5},{hand.ReadPad(1).NormalForce:F5},{hand.SupportForce:F5},{hand.Clearance:F6},{hand.PeakPenetration:F6},{hand.Work:F6},{hand.DigitEffort:F6},{hand.ControlledPlacement},{hand.HeldTicks},{Quaternion.Angle(Quaternion.identity, hand.WristRotation):F4},{hand.EffectiveGripCap:F3},{hand.GripCorrections}"));
            if (capture && hand.Phase == GripPhase.Release && previous != GripPhase.Release && hand.ControlledPlacement)
                Capture(app, "phase-h5-" + label + "-release");
            if (hand.Phase != previous)
            {
                Debug.Log(FormattableString.Invariant($"H5_PHASE {label} {hand.Tick} {previous}->{hand.Phase} clearance={hand.Clearance:F3} support={hand.SupportForce:F3} ball={ball.ToString("F3")} pads={hand.ReadPad(0).NormalForce:F2}/{hand.ReadPad(1).NormalForce:F2}"));
                previous = hand.Phase;
            }
            if (hand.Tick != world.TickCount - start) throw new InvalidOperationException("Native and world tick diverged.");
            placement |= hand.ControlledPlacement;
        }
        if (world.Home.BallTransferRunning || !hand.HouseholdSettled) throw new InvalidOperationException("Did not settle: " + label);
        var record = world.Home.BallTransfer(world.Home.BallTransferCount - 1);
        if (!rendering) { camera.enabled = true; Click("Physical development"); }
        Debug.Log(FormattableString.Invariant($"H5_ATTEMPT {label} before={record.Intent.Before.X:F5}/{record.Intent.Before.Y:F5}/{record.Intent.Before.Z:F5} after={record.After.X:F5}/{record.After.Y:F5}/{record.After.Z:F5} goal={record.Intent.TargetX:F5}/{record.Intent.TargetTop:F5}/{record.Intent.TargetZ:F5} result={record.Outcome} controlled_place={placement} ticks={hand.Tick} tick_ms={cpu * 1000d / Stopwatch.Frequency / hand.Tick:F3}"));
        double scale = 1000d / Stopwatch.Frequency / hand.Tick;
        long bytes = new FileInfo(Path.Combine(Application.persistentDataPath, "motor-trajectories", record.Tape + ".h5")).Length;
        Debug.Log(FormattableString.Invariant($"H5_TIMING {label} physics_ms={hand.PhysicsCpuTicks * scale:F3} sensors_ms={hand.SensorCpuTicks * scale:F3} drive_ms={hand.CommandCpuTicks * scale:F3} tape_bytes={bytes}"));
        if (hearing)
            Debug.Log(FormattableString.Invariant($"H13_CONTACT_COST {label} qualifying_us={hand.ImpactCpuTicks * 1000000d / Stopwatch.Frequency:F2}"));
        return record;
    }

    static void Capture(DreamMachineApp app, string name)
    {
        Call(app, "RefreshPractice");
        Call(app, "OrbitCamera");
        var camera = Camera.main;
        var target = new RenderTexture(1280, 720, 24);
        var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
            .Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
        try
        {
            camera.targetTexture = target;
            foreach (var canvas in canvases)
            { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = .44f; }
            Canvas.ForceUpdateCanvases();
            camera.Render();
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < 8; ++i) camera.Render();
            Debug.Log(FormattableString.Invariant($"H5_RENDER {name} camera_cpu_submit_ms={(Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency / 8:F3}"));
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(Path.Combine(Application.persistentDataPath, name + ".png"), pixels.EncodeToPNG());
        }
        finally
        {
            foreach (var canvas in canvases) { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null; }
            camera.targetTexture = null; RenderTexture.active = previous;
            Object.DestroyImmediate(target); Object.DestroyImmediate(pixels);
        }
    }

    static void Step(DreamMachineApp app)
    {
        var clock = Get<TimeGovernor>(app, "_governor");
        clock.RequestSingleStep();
        if (!clock.TakeSingleStep()) throw new InvalidOperationException("Missing single step.");
        Call(app, "AdvanceHouseholdTick");
        Call(app, "StepActors", WorldSimulation.Dt);
    }
}
