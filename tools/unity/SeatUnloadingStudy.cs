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
internal static class SeatUnloadingStudy
{
    const string Key = "Dreamer.H11.Unloading";
    const int BaselineStart = 46, Onset = 66, Ramp = 12, EndPulse = 114, ReturnStart = 146, End = 166;
    const float GuardResolution = .001f;

    readonly struct Fit
    {
        public readonly string Name;
        public readonly int Seed;
        public readonly float Age, Height, Stagger, Offset, Pitch, Depth;

        public Fit(string name, int seed = 303, float age = 3f, float height = 0f, float stagger = 0f,
            float offset = 0f, float pitch = 0f, float depth = .23f)
        {
            Name = name; Seed = seed; Age = age; Height = height; Stagger = stagger;
            Offset = offset; Pitch = pitch; Depth = depth;
        }
    }

    static readonly Fit Diagnostic = new Fit("h10-stagger-reproduction", stagger: .012f);
    static readonly Fit[] Development =
    {
        new Fit("dev-arthur", height: .003f, stagger: .012f),
        new Fit("dev-alice", 404, 3.3f, -.006f, -.012f, .005f, 1.5f, .218f)
    };
    static readonly Fit[] Held =
    {
        new Fit("arthur-low", age: 3.10f, height: -.010f, stagger: -.019f, offset: -.004f, pitch: 1f),
        new Fit("arthur-high", age: 3.20f, height: .011f, stagger: .016f, pitch: -2.5f),
        new Fit("arthur-short-seat", age: 3.45f, height: .002f, offset: -.008f, pitch: 2f, depth: .200f),
        new Fit("arthur-deep-seat", age: 2.85f, height: .006f, stagger: -.018f, depth: .268f),
        new Fit("alice-low", 404, 3.05f, -.008f, .021f, .003f, -2f, .219f),
        new Fit("alice-high", 404, 3.70f, .010f, -.009f, .006f, 1.5f, .244f),
        new Fit("alice-short-seat", 404, 3.40f, -.003f, -.024f, -.006f, .5f, .205f),
        new Fit("alice-deep-seat", 404, 2.70f, -.001f, .014f, .007f, -1f, .256f)
    };
    static readonly Fit[] AxisFits =
    {
        new Fit("arthur-raised", age: 3.23f, height: .007f, stagger: .015f, pitch: -1.5f, depth: .228f),
        new Fit("arthur-offset", age: 3.56f, height: -.005f, stagger: -.020f, offset: .007f, depth: .211f),
        new Fit("alice-low", 404, 3.13f, -.009f, .018f, .004f, 1f, .245f),
        new Fit("alice-high", 404, 3.48f, .008f, -.014f, -.005f, -1.5f, .225f)
    };

    static SeatUnloadingStudy()
    { if (SessionState.GetString(Key, "") != "") EditorApplication.playModeStateChanged += Changed; }

    public static void Develop() => Start("development");
    public static void HeldOut() => Start("heldout");
    public static void AxisDevelop() => Start("axis-development");
    public static void AxisHeldOut() => Start("axis-heldout");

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
        bool axisStudy = cohort.StartsWith("axis-", StringComparison.Ordinal);
        string prefix = Path.Combine(Application.persistentDataPath, axisStudy ? "phase-h13-" + cohort : "phase-h11-unloading-" + cohort);
        File.Copy(Environment.GetEnvironmentVariable("DREAMER_H8_SOURCE_MANIFEST"), prefix + "-source.txt", true);
        using var summary = File.CreateText(prefix + "-summary.csv");
        using var trace = File.CreateText(prefix + "-trace.csv");
        summary.WriteLine("cohort,fit,seed,age,seat_height_m,stagger_m,initial_offset_m,initial_pitch_deg,seat_depth_m,policy,channels,direction,ticks,baseline_seat_n,pulse_seat_n,return_seat_n,baseline_feet_share,pulse_feet_share,return_feet_share,baseline_total_n,pulse_total_n,return_total_n,longest_unloaded_ticks,foot_gap_ticks,seat_loss_ticks,peak_foot_slip_ms,peak_foot_drift_m,peak_pelvis_m,peak_pelvis_deg,peak_torso_deg,peak_pelvis_speed_ms,guard_ns,guard_nms,other_contact_ns,peak_depth_m,arm_ball_contact,return_speed_ms,unloading_gate,planted_gate,guard_gate,stability_gate,return_gate,confirmed,physics_us,tick_us,max_ball_pad_n,ball_other_contact_ticks,max_ball_drift_m" +
            (axisStudy ? ",sagittal_axes" : ""));
        trace.WriteLine("fit,policy,channels,direction,tick,request_z,seat_n,left_n,right_n,seat_point_z,left_point_z,right_point_z,left_slip_ms,right_slip_ms,guard_ns,guard_nms,target_feet,com_z,estimated_com_z,pelvis_z,pelvis_y,pelvis_vz,pelvis_pitch_deg,torso_pitch_deg,lumbar_torque_x,left_foot_z,right_foot_z,guard_force_n,other_contact_ns" +
            (axisStudy ? ",sagittal_axes,left_hip_deg,left_knee_deg,left_ankle_deg,right_hip_deg,right_knee_deg,right_ankle_deg" : ""));
        if (axisStudy)
        {
            var cohortFits = cohort == "axis-heldout" ? AxisFits : Development;
            for (int i = 0; i < cohortFits.Length; i++)
                for (int axis = 0; axis < 4; axis++)
                {
                    var enabled = (SagittalLegDemand)((axis + i) % 4);
                    int direction = (i + axis) % 2 == 0 ? 1 : -1;
                    Measure(cohort, cohortFits[i], PelvicSupportMode.Anticipatory, SeatedDemandChannels.Both,
                        direction, false, summary, trace, enabled);
                    Measure(cohort, cohortFits[i], PelvicSupportMode.Anticipatory, SeatedDemandChannels.Both,
                        -direction, false, summary, trace, enabled);
                }
            Debug.Log("H13_LEG_AXES_COMPLETE " + cohort);
            return;
        }
        var fits = cohort == "heldout" ? Held : Development;
        for (int i = 0; i < fits.Length; i++)
        {
            for (int p = 0; p < 3; p++)
            {
                var policy = (PelvicSupportMode)(1 + (p + i) % 3);
                int first = (i + p) % 2;
                Measure(cohort, fits[i], policy, SeatedDemandChannels.Both, first, false, summary, trace);
                Measure(cohort, fits[i], policy, SeatedDemandChannels.Both, 1 - first, false, summary, trace);
            }
        }
        if (cohort == "development")
        {
            for (int p = 2; p <= 3; p++)
                for (int mask = 0; mask < 4; mask++)
                    for (int direction = -1; direction <= 1; direction++)
                        Measure(cohort, Diagnostic, (PelvicSupportMode)p, (SeatedDemandChannels)mask, direction, true, summary, trace);
        }
        Debug.Log("H11_UNLOADING_COMPLETE " + cohort);
    }

    static void Measure(string cohort, Fit fit, PelvicSupportMode policy, SeatedDemandChannels channels, int direction,
        bool diagnostic, TextWriter summary, TextWriter trace, SagittalLegDemand? axes = null)
    {
        var pelvis = new PelvisBenchSetup(policy, fit.Height, fit.Stagger, fit.Offset,
            seatDepth: fit.Depth, channels: channels, sagittal: axes ?? SagittalLegDemand.Both);
        var seated = new SeatedBenchSetup((SeatedSupportMode)policy, initialPitch: fit.Pitch, pelvic: pelvis);
        var goal = new Vector3(-.266f, .05f, .006f);
        // Keep the historical object position only for the backward-transfer reproduction.
        var objectStart = diagnostic ? new Vector3(0f, .125f, 0f) : new Vector3(.72f, .125f, .55f);
        using var lab = new NativeHandLab(fit.Seed, .082f, HouseholdLife.BallRadius, HouseholdLife.BallFriction, 3.2f,
            placement: true, household: new HouseholdHandSetup(new Vector3(-.56f, 0f, 1.88f),
                objectStart, Quaternion.identity, goal, goal, 0f),
            articulated: new ArmBenchSetup(true, developmentDays: fit.Age), coordinated: true,
            visual: new VisualBenchSetup(VisualFeedback.Fused), seated: seated);
        lab.Profile = true;
        var wrist = new Vector3(.186f, .29046f, -.349f);
        var score = new UnloadingScore();
        float peakPad = 0f, ballDrift = 0f;
        int otherBallTicks = 0;
        int duration = diagnostic ? 105 : End;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < duration; i++)
        {
            float envelope = diagnostic ? (i >= 30 && i < 67 ? 1f : 0f) : RampDemand(i);
            float request = direction * envelope;
            lab.StepWithPelvicDemand(Vector3.zero, Vector3.zero, Vector3.forward * request, wrist);
            var reading = lab.ReadPelvis();
            var posture = lab.ReadPosture();
            var left = lab.ReadLegPart(2).Position;
            var right = lab.ReadLegPart(5).Position;
            float pad = Mathf.Max(lab.ReadPad(0).NormalForce, lab.ReadPad(1).NormalForce);
            peakPad = Mathf.Max(peakPad, pad);
            ballDrift = Mathf.Max(ballDrift, Horizontal(lab.ObjectPosition - objectStart));
            if (lab.OtherContacts != 0) otherBallTicks++;
            bool ballContact = lab.OtherContacts != 0 || pad > .02f;
            score.Observe(lab.Tick, diagnostic, reading, posture, left, right, ballContact);
            string sampleRow = FormattableString.Invariant(
                $"{fit.Name},{policy},{channels},{direction},{lab.Tick},{request:F4},{reading.Seat.Normal:F5},{reading.Left.Normal:F5},{reading.Right.Normal:F5},{reading.Seat.Point.z:F5},{reading.Left.Point.z:F5},{reading.Right.Point.z:F5},{reading.Left.Slip:F6},{reading.Right.Slip:F6},{reading.SafetyImpulse:F6},{reading.GuardAngularImpulse:F6},{reading.TargetFeet:F5},{reading.Center.z:F5},{reading.EstimatedCenter.z:F5},{reading.Position.z:F5},{reading.Position.y:F5},{reading.Velocity.z:F5},{SignedPitch(reading.Rotation):F4},{SignedPitch(posture.TorsoRotation):F4},{posture.Command.x:F5},{left.z:F5},{right.z:F5},{reading.SafetyForce.magnitude:F4},{reading.CollisionImpulse:F6}");
            if (axes.HasValue) sampleRow += "," + axes + "," + LegAngles(lab, reading.Rotation, false) + "," + LegAngles(lab, reading.Rotation, true);
            trace.WriteLine(sampleRow);
        }
        double us = 1000000d / Stopwatch.Frequency / lab.Tick;
        var final = lab.ReadPelvis();
        var arm = lab.ReadArm();
        float interference = final.CollisionImpulse + arm.TorsoImpulse;
        float penetration = Mathf.Max(final.Penetration, arm.TorsoDepth);
        bool stable = score.StabilityGate(interference, penetration);
        bool passed = direction > 0 && !diagnostic && stable && score.LoadGate && score.PlantedGate &&
            score.GuardGate(final) && score.ReturnGate;
        string row = FormattableString.Invariant(
            $"{cohort},{fit.Name},{fit.Seed},{fit.Age:F3},{fit.Height:F3},{fit.Stagger:F3},{fit.Offset:F3},{fit.Pitch:F2},{fit.Depth:F3},{policy},{channels},{direction},{lab.Tick},{score.Baseline.Seat:F5},{score.Pulse.Seat:F5},{score.Return.Seat:F5},{score.Baseline.FeetShare:F5},{score.Pulse.FeetShare:F5},{score.Return.FeetShare:F5},{score.Baseline.Total:F5},{score.Pulse.Total:F5},{score.Return.Total:F5},{score.Longest},{score.FootGapTicks},{score.SeatLossTicks},{score.Slip:F6},{score.FootDrift:F6},{score.PelvisTravel:F6},{score.PelvisAngle:F4},{score.TorsoAngle:F4},{score.PelvisSpeed:F6},{final.SafetyImpulse:F6},{final.GuardAngularImpulse:F6},{interference:F6},{penetration:F6},{score.BallContact},{score.ReturnSpeed:F6},{score.LoadGate},{score.PlantedGate},{score.GuardGate(final)},{stable},{score.ReturnGate},{passed},{lab.PhysicsCpuTicks * us:F2},{(Stopwatch.GetTimestamp() - start) * us:F2},{peakPad:F6},{otherBallTicks},{ballDrift:F6}");
        summary.WriteLine(axes.HasValue ? row + "," + axes : row);
        Debug.Log("H11_UNLOADING " + row);
    }

    static string LegAngles(NativeHandLab lab, Quaternion pelvis, bool right)
    {
        Quaternion Rotation(BodySegment segment)
        {
            var q = lab.ReadAnatomicalFrame(segment).Value.Rotation;
            return new Quaternion(q.X, q.Y, q.Z, q.W);
        }
        var thigh = Rotation(right ? BodySegment.RightThigh : BodySegment.LeftThigh);
        var shin = Rotation(right ? BodySegment.RightShin : BodySegment.LeftShin);
        var foot = Rotation(right ? BodySegment.RightFoot : BodySegment.LeftFoot);
        return FormattableString.Invariant(
            $"{SignedPitch(Quaternion.Inverse(pelvis) * thigh):F4},{SignedPitch(Quaternion.Inverse(thigh) * shin):F4},{SignedPitch(Quaternion.Inverse(shin) * foot):F4}");
    }

    static float RampDemand(int elapsed)
    {
        if (elapsed < Onset || elapsed >= EndPulse + Ramp) return 0f;
        return .80f * Mathf.Min(1f, Mathf.Min((elapsed - Onset + 1f) / Ramp, (EndPulse + Ramp - elapsed) / (float)Ramp));
    }

    static float SignedPitch(Quaternion rotation) => Mathf.DeltaAngle(0f, rotation.eulerAngles.x);
    static float Horizontal(Vector3 v) => new Vector2(v.x, v.z).magnitude;

    struct SupportWindow
    {
        float _seat, _floor;
        int _samples;
        public float Seat => _seat / _samples;
        public float Total => (_seat + _floor) / _samples;
        public float FeetShare => _seat + _floor > 0f ? _floor / (_seat + _floor) : 0f;
        public void Add(PelvisReading p) { _seat += p.Seat.Normal; _floor += p.Left.Normal + p.Right.Normal; _samples++; }
    }

    struct UnloadingScore
    {
        public SupportWindow Baseline, Pulse, Return;
        public float Slip, FootDrift, PelvisTravel, PelvisAngle, TorsoAngle, PelvisSpeed, ReturnSpeed;
        public int Longest, FootGapTicks, SeatLossTicks;
        public bool BallContact;

        Vector3 _left, _right, _pelvis;
        float _leftContact, _rightContact;
        int _run;

        public bool LoadGate => Baseline.Seat >= 20f && Longest >= 15 && Pulse.FeetShare >= Baseline.FeetShare + .08f;
        public bool PlantedGate => FootGapTicks == 0 && Slip <= .035f && FootDrift <= .012f;
        public bool GuardGate(PelvisReading final) => final.SafetyImpulse <= GuardResolution && final.GuardAngularImpulse <= GuardResolution;
        public bool StabilityGate(float impulse, float penetration) => SeatLossTicks == 0 && PelvisTravel <= .060f &&
            PelvisAngle <= 18f && TorsoAngle <= 18f && PelvisSpeed <= .16f && penetration <= .002f &&
            impulse <= .25f && !BallContact;
        public bool ReturnGate => Mathf.Abs(Return.Seat - Baseline.Seat) <= Mathf.Max(5f, .10f * Baseline.Seat) &&
            Mathf.Abs(Return.FeetShare - Baseline.FeetShare) <= .05f && ReturnSpeed <= .025f;

        public void Observe(int tick, bool diagnostic, PelvisReading p, PostureReading torso, Vector3 left, Vector3 right,
            bool ballContact)
        {
            BallContact |= ballContact;
            if (diagnostic)
            {
                if (tick >= 20 && tick <= 29) Baseline.Add(p);
                if (tick >= 51 && tick <= 66) Pulse.Add(p);
                if (tick >= 89 && tick <= 104) Return.Add(p);
                return;
            }
            if (tick > BaselineStart && tick <= Onset) Baseline.Add(p);
            if (tick == Onset)
            {
                _left = left; _right = right; _pelvis = p.Position;
                _leftContact = p.Left.Duration; _rightContact = p.Right.Duration;
            }
            if (tick <= Onset) return;
            if (p.Left.Normal < 5f || p.Right.Normal < 5f || p.Left.Duration - _leftContact < .044f ||
                p.Right.Duration - _rightContact < .044f) FootGapTicks++;
            _leftContact = p.Left.Duration; _rightContact = p.Right.Duration;
            if (p.Seat.Normal < 5f) SeatLossTicks++;
            Slip = Mathf.Max(Slip, Mathf.Max(p.Left.Slip, p.Right.Slip));
            FootDrift = Mathf.Max(FootDrift, Mathf.Max(Horizontal(left - _left), Horizontal(right - _right)));
            PelvisTravel = Mathf.Max(PelvisTravel, Vector3.Distance(p.Position, _pelvis));
            PelvisAngle = Mathf.Max(PelvisAngle, Quaternion.Angle(Quaternion.identity, p.Rotation));
            TorsoAngle = Mathf.Max(TorsoAngle, Quaternion.Angle(Quaternion.identity, torso.TorsoRotation));
            PelvisSpeed = Mathf.Max(PelvisSpeed, p.Velocity.magnitude);
            if (tick > Onset + Ramp && tick <= EndPulse)
            {
                Pulse.Add(p);
                _run = p.Seat.Normal >= 5f && p.Seat.Normal <= .85f * Baseline.Seat ? _run + 1 : 0;
                Longest = Math.Max(Longest, _run);
            }
            if (tick > ReturnStart)
            {
                Return.Add(p);
                ReturnSpeed = Mathf.Max(ReturnSpeed, p.Velocity.magnitude);
            }
        }
    }
}
