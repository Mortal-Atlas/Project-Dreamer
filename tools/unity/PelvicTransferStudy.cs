using System;
using System.Diagnostics;
using System.IO;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.UnityBridge;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

[InitializeOnLoad]
internal static class PelvicTransferStudy
{
    const string Key = "Dreamer.H10.Cohort";
    enum Policy { H9, Anchored, Passive, Reactive, Anticipatory }
    enum Shift { None, Neutral, Forward, Backward, Left, Right }

    readonly struct Trial
    {
        public readonly string Name;
        public readonly int Seed;
        public readonly Vector3 Goal, Impulse;
        public readonly float Seat, Stagger, Offset, Tone, Mass, Load, Age;
        public readonly bool High;
        public readonly Shift Probe;

        public Trial(string name, int seed = 303, float x = -.266f, float level = .05f, float z = .006f,
            float seat = 0f, float stagger = 0f, float offset = 0f, float tone = 1f, float mass = .082f,
            float load = 0f, float impulse = 0f, float age = 3f, bool high = true, Shift probe = Shift.None)
        {
            Name = name; Seed = seed; Goal = new Vector3(x, level, z); Seat = seat; Stagger = stagger;
            Offset = offset; Tone = tone; Mass = mass; Load = load; Impulse = new Vector3(-.4f * impulse, 0f, impulse);
            Age = age; High = high; Probe = probe;
        }
    }

    static readonly Trial[] Development =
    {
        new Trial("dev-reference", x: -.263f),
        new Trial("dev-disturbance", load: .26f, impulse: .55f),
        new Trial("dev-alice", 404, z: -.012f),
        new Trial("dev-forward", probe: Shift.Forward),
        new Trial("dev-left", probe: Shift.Left),
        new Trial("dev-back", probe: Shift.Backward)
    };
    static readonly Trial[] Held =
    {
        new Trial("home-neutral"),
        new Trial("near", x: -.239f),
        new Trial("higher-shelf", level: .078f),
        new Trial("far-cross-body", x: -.301f, z: .028f),
        new Trial("lateral-elbow", high: false),
        new Trial("heavy", mass: .117f),
        new Trial("pelvic-impulse", impulse: .72f, load: .30f),
        new Trial("seat-raised", seat: .016f),
        new Trial("stagger", stagger: .032f, offset: -.018f),
        new Trial("looser-tone", tone: .73f),
        new Trial("alice-offset", 404, x: -.258f, z: -.010f, offset: .016f, seat: -.012f, age: 3.3f),
        new Trial("shift-neutral", probe: Shift.Neutral, stagger: .012f),
        new Trial("shift-forward", probe: Shift.Forward, stagger: .012f),
        new Trial("shift-backward", probe: Shift.Backward, stagger: .012f),
        new Trial("shift-left", probe: Shift.Left, stagger: .012f),
        new Trial("shift-right", probe: Shift.Right, stagger: .012f)
    };

    static PelvicTransferStudy()
    { if (SessionState.GetString(Key, "") != "") EditorApplication.playModeStateChanged += Changed; }

    public static void Develop() => Start("development");
    public static void HeldOut() => Start("heldout");

    static void Start(string cohort)
    {
        if (Application.productName != "Dreamer Audit Isolated Smoke") throw new InvalidOperationException("Guarded scratch only.");
        VisualPlacementStudy.VerifySources(cohort);
        SessionState.SetString(Key, cohort);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }

    static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode) { SessionState.EraseString(Key); EditorApplication.Exit(0); }
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        try { Run(SessionState.GetString(Key, "")); EditorApplication.ExitPlaymode(); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    static void Run(string cohort)
    {
        string prefix = Path.Combine(Application.persistentDataPath, "phase-h10-" + cohort);
        string manifest = Environment.GetEnvironmentVariable("DREAMER_H8_SOURCE_MANIFEST");
        if (!string.IsNullOrEmpty(manifest)) File.Copy(manifest, prefix + "-source.txt", true);
        using var summary = File.CreateText(prefix + "-summary.csv");
        using var trace = File.CreateText(prefix + "-trace.csv");
        summary.WriteLine("cohort,case,policy,task,seed,goal_m,seat_height_m,stagger_m,start_offset_m,tone,ball_kg,load_n,load_ticks,impulse_ns,impulse_applied,reach,grasp,lift,support,release,complete,settled,outcome,ticks,pelvis_mm,pelvis_deg,torso_deg,head_mm,com_mm,com_estimate_rmse_mm,seat_n,left_n,right_n,left_foot_fraction,peak_slip_ms,seat_s,left_s,right_s,seat_loss_ticks,mean_guard_n,peak_guard_n,mean_guard_nm,command_latency_ticks,baseline_foot_fraction,pulse_foot_fraction,return_foot_fraction,baseline_left_fraction,pulse_left_fraction,return_left_fraction,baseline_seat_n,pulse_seat_n,return_seat_n,release_mm,settlement_mm,goal_error_mm,arm_work_j,posture_work_j,leg_work_j,leg_effort_nms,collision_s,collision_ns,penetration_mm,ball_rmse_mm,proprio_rmse_mm,lower_us,posture_us,contacts_us,depth_us,fusion_us,physics_us");
        trace.WriteLine("case,policy,tick,phase_prev,phase,probe_demand,applied_impulse,load_n,pelvis_m,pelvis_q,pelvis_ms,torso_q,head_m,eye_m,com_m,estimated_com_m,seat_n,left_n,right_n,seat_tangent_n,left_tangent_n,right_tangent_n,seat_point_m,left_point_m,right_point_m,seat_slip_ms,left_slip_ms,right_slip_ms,guard_n,guard_nm,target_foot_fraction,leg_work_j,leg_effort_nms,foot_left_m,foot_right_m,actual_wrist_m,estimated_wrist_m,actual_ball_m,visual_ball_m,visual_tick,visual_conf,release_ticks,collision_s,collision_ns,penetration_mm");
        var cases = cohort == "heldout" ? Held : Development;
        for (int i = 0; i < cases.Length; i++)
            for (int p = 0; p < 5; p++) Measure(cohort, cases[i], (Policy)((p+i)%5), summary, trace);
        Debug.Log($"H10_COMPLETE {cohort} {cases.Length * 5}");
    }

    static void Measure(string cohort, Trial t, Policy policy, TextWriter summary, TextWriter trace)
    {
        bool probe = t.Probe != Shift.None;
        var seatedMode = policy == Policy.Passive ? SeatedSupportMode.Passive :
            policy == Policy.Anticipatory ? SeatedSupportMode.Anticipatory : SeatedSupportMode.Reactive;
        PelvisBenchSetup? legs = policy == Policy.H9 ? null : new PelvisBenchSetup((PelvicSupportMode)(policy - 1), t.Seat, t.Stagger, t.Offset, t.Tone);
        using var lab = new NativeHandLab(t.Seed, t.Mass, HouseholdLife.BallRadius, HouseholdLife.BallFriction, 3.2f,
            placement: true, household: new HouseholdHandSetup(new Vector3(-.56f, 0f, 1.88f),
                new Vector3(0f, .125f, 0f), Quaternion.identity, t.Goal, t.Goal, 0f),
            articulated: new ArmBenchSetup(t.High, developmentDays: t.Age), coordinated: true,
            visual: new VisualBenchSetup(VisualFeedback.Fused),
            seated: new SeatedBenchSetup(seatedMode, pelvic: legs));
        lab.Profile = true;
        var start = lab.ReadPelvis();
        var headStart = lab.ReadPosture().Head;
        bool reach = false, grasp = false, lift = false, applied = false, released = false;
        int loadTicks = 0, releaseCount = 0, lost = 0, latency = -1, impulseTick = -1;
        Vector3 origin = default, preTorque = default;
        float shift = 0, tilt = 0, torso = 0, head = 0, com = 0, window = 0, drift = 0, slip = 0, guard = 0;
        LoadWindow baseline = default, pulse = default, returned = default, active = default;
        Errors ball = default, arm = default, centerError = default;
        while (!lab.Terminal && lab.Tick < (probe ? 105 : 700))
        {
            var phase = lab.Phase;
            float load = phase == GripPhase.Hold && lab.HeldTicks >= 4 && loadTicks < 5 ? t.Load : 0f;
            if (load > 0f) loadTicks++;
            var demand = probe ? (lab.Tick >= 30 && lab.Tick < 67 ? Direction(t.Probe) : Vector3.zero) : (Vector3?)null;
            var impulse = !probe && policy >= Policy.Passive && lab.Tick == 22 ? t.Impulse : Vector3.zero;
            if (impulse != Vector3.zero) { impulseTick = lab.Tick; applied = true; preTorque = lab.ReadPosture().Command; }
            var stillWrist = lab.Pelvic ? new Vector3(.186f, .29046f, -.349f) : new Vector3(.106f, .16446f, -.408f);
            if (lab.Pelvic) lab.StepWithPelvicDemand(Vector3.down * load, impulse, demand, probe ? stillWrist : null);
            else if (probe) lab.StepReachProbe(stillWrist, 0f);
            else lab.Step(Vector3.down * load, Vector3.zero);
            var p = lab.ReadPelvis();
            var post = lab.ReadPosture();
            var v = lab.VisualReading;
            reach |= lab.Phase == GripPhase.Close;
            grasp |= lab.OpposingContact;
            lift |= lab.HeldTicks >= 12;
            if (lab.Phase == GripPhase.Release && !released) { released = true; origin = lab.ObjectPosition; }
            if (released)
            {
                float distance = Horizontal(lab.ObjectPosition - origin);
                drift = Mathf.Max(drift, distance);
                if (phase == GripPhase.Release || lab.Phase == GripPhase.Release) window = Mathf.Max(window, distance);
                releaseCount = Math.Max(releaseCount, lab.ReleaseQualificationTicks);
            }
            if (lab.Pelvic)
            {
                shift = Mathf.Max(shift, Vector3.Distance(p.Position, start.Position));
                tilt = Mathf.Max(tilt, Quaternion.Angle(p.Rotation, start.Rotation));
                com = Mathf.Max(com, Vector3.Distance(p.Center, start.Center));
                slip = Mathf.Max(slip, Mathf.Max(p.Left.Slip, p.Right.Slip));
                guard = Mathf.Max(guard, p.SafetyForce.magnitude);
                if (lab.Tick > 18 && !p.Seat.Loaded) lost++;
                if (lab.Tick >= 19) { active.Add(p); centerError.Add(Vector3.Distance(p.Center, p.EstimatedCenter)); }
                if (lab.Tick >= 20 && lab.Tick <= 29) baseline.Add(p);
                if (lab.Tick >= 51 && lab.Tick <= 66) pulse.Add(p);
                if (lab.Tick >= 89 && lab.Tick <= 104) returned.Add(p);
                if (impulseTick >= 0 && latency < 0 && (post.Command - preTorque).magnitude >= .15f) latency = lab.Tick - impulseTick;
            }
            torso = Mathf.Max(torso, Quaternion.Angle(Quaternion.identity, post.TorsoRotation));
            head = Mathf.Max(head, Vector3.Distance(headStart, post.Head));
            if (!probe && phase != GripPhase.Settle)
            {
                arm.Add(Vector3.Distance(v.ProprioceptiveWrist, lab.PalmPosition));
                if (v.Ball.Confidence > 0f && v.Ball.VisibleRays > 0) ball.Add(Vector3.Distance(U(v.Ball.Position), lab.ObjectPosition));
            }
            var l = lab.Pelvic ? lab.ReadLegPart(2).Position : default;
            var r = lab.Pelvic ? lab.ReadLegPart(5).Position : default;
            trace.WriteLine(FormattableString.Invariant($"{t.Name},{policy},{lab.Tick},{phase},{lab.Phase},{V(demand.GetValueOrDefault())},{V(impulse)},{load:F3},{V(p.Position)},{Q(p.Rotation)},{V(p.Velocity)},{Q(post.TorsoRotation)},{V(post.Head)},{V(post.Eye)},{V(p.Center)},{V(p.EstimatedCenter)},{p.Seat.Normal:F4},{p.Left.Normal:F4},{p.Right.Normal:F4},{p.Seat.Tangent:F4},{p.Left.Tangent:F4},{p.Right.Tangent:F4},{V(p.Seat.Point)},{V(p.Left.Point)},{V(p.Right.Point)},{p.Seat.Slip:F5},{p.Left.Slip:F5},{p.Right.Slip:F5},{V(p.SafetyForce)},{V(p.SafetyTorque)},{p.TargetFeet:F4},{p.Work:F4},{p.Effort:F4},{V(l)},{V(r)},{V(lab.PalmPosition)},{V(v.ProprioceptiveWrist)},{V(lab.ObjectPosition)},{V(U(v.Ball.Position))},{v.Ball.ObservationTick},{v.Ball.Confidence:F4},{lab.ReleaseQualificationTicks},{p.CollisionSeconds:F3},{p.CollisionImpulse:F4},{1000f*p.Penetration:F3}"));
        }
        var final = lab.ReadPelvis();
        var a = lab.ReadArm();
        double us = 1000000d / Stopwatch.Frequency / lab.Tick;
        string row = FormattableString.Invariant($"{cohort},{t.Name},{policy},{t.Probe},{t.Seed},{V(t.Goal)},{t.Seat:F3},{t.Stagger:F3},{t.Offset:F3},{t.Tone:F2},{t.Mass:F3},{t.Load:F3},{loadTicks},{t.Impulse.magnitude:F3},{applied},{reach},{grasp},{lift},{lab.ControlledPlacement},{releaseCount>=5&&lab.ControlledPlacement},{lab.Phase==GripPhase.Complete},{lab.HouseholdSettled},{(probe ? "posture-probe" : lab.Outcome)},{lab.Tick},{1000f*shift:F3},{tilt:F3},{torso:F3},{1000f*head:F3},{1000f*com:F3},{centerError.Rms:F3},{active.SeatN:F3},{active.LeftN:F3},{active.RightN:F3},{active.LeftShare:F4},{slip:F4},{final.Seat.Duration:F3},{final.Left.Duration:F3},{final.Right.Duration:F3},{lost},{final.SafetyImpulse/(lab.Tick*WorldSimulation.Dt):F3},{guard:F3},{final.GuardAngularImpulse/(lab.Tick*WorldSimulation.Dt):F3},{latency},{baseline.FeetShare:F4},{pulse.FeetShare:F4},{returned.FeetShare:F4},{baseline.LeftShare:F4},{pulse.LeftShare:F4},{returned.LeftShare:F4},{baseline.SeatN:F3},{pulse.SeatN:F3},{returned.SeatN:F3},{1000f*window:F3},{1000f*drift:F3},{1000f*Horizontal(lab.ObjectPosition-t.Goal):F3},{a.UpperWork+a.ElbowWork+a.WristWork:F3},{lab.ReadPosture().Work:F3},{final.Work:F3},{final.Effort:F3},{final.CollisionSeconds+a.TorsoSeconds:F3},{final.CollisionImpulse+a.TorsoImpulse:F4},{1000f*Mathf.Max(final.Penetration,a.TorsoDepth):F3},{ball.Rms:F3},{arm.Rms:F3},{lab.LowerCpuTicks*us:F3},{lab.PostureCpuTicks*us:F3},{lab.SensorCpuTicks*us:F3},{lab.VisualCpuTicks*us:F3},{lab.FusionCpuTicks*us:F3},{lab.PhysicsCpuTicks*us:F3}");
        summary.WriteLine(row);
        Debug.Log("H10_TRIAL " + row);
    }

    struct LoadWindow
    {
        float _seat, _left, _right;
        int _count;
        public float SeatN => _count == 0 ? -1f : _seat / _count;
        public float LeftN => _count == 0 ? -1f : _left / _count;
        public float RightN => _count == 0 ? -1f : _right / _count;
        public float FeetShare => _seat + _left + _right < .01f ? -1f : (_left + _right) / (_seat + _left + _right);
        public float LeftShare => _left + _right < .01f ? -1f : _left / (_left + _right);
        public void Add(PelvisReading p) { _seat += p.Seat.Normal; _left += p.Left.Normal; _right += p.Right.Normal; _count++; }
    }
    struct Errors
    {
        double _sum;
        int _n;
        public double Rms => _n == 0 ? -1d : Math.Sqrt(_sum / _n) * 1000d;
        public void Add(float m) { _sum += m * m; _n++; }
    }
    static Vector3 Direction(Shift p) => p switch
    {
        Shift.Forward => Vector3.forward, Shift.Backward => Vector3.back,
        Shift.Left => Vector3.left, Shift.Right => Vector3.right, _ => Vector3.zero
    };
    static float Horizontal(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    static Vector3 U(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);
    static string V(Vector3 v) => FormattableString.Invariant($"{v.x:F5};{v.y:F5};{v.z:F5}");
    static string Q(Quaternion q) => FormattableString.Invariant($"{q.x:F5};{q.y:F5};{q.z:F5};{q.w:F5}");
}
