using System;
using System.IO;
using DreamMachine.Body;
using DreamMachine.Sim;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        const int BallFrameLimit = 1600;
        bool _ballTab;
        int _ballActor = HouseholdLife.SearchActor;
        Vector3 _ballOrigin;
        Transform _ballShelf, _ballTargetMarker;
        GameObject _sphereActions, _ballActions, _seatedActions, _pelvisActions;
        bool _showPelvisOptions;
        SurfaceImpact? _lastBallImpact;
        ImpactInvestigation? _arthurImpactLook, _aliceImpactLook;
        long _auditoryCpuTicks;

        void OpenBallTab()
        {
            if (_sim.PhysicalPractice?.AttemptRunning == true || _sim.Home.BallTransferRunning) return;
            if (_ballTab)
            {
                _ballActor = _ballActor == 2 ? 3 : 2;
                RefreshPractice();
                return;
            }
            SetBallTab(true);
        }

        void SetBallTab(bool ball)
        {
            if (_ballTab != ball && (_sim.PhysicalPractice?.AttemptRunning == true || _sim.Home.BallTransferRunning)) return;
            if (_ballTab != ball)
            {
                ClearPracticeNative();
                _ballTab = ball;
                _practiceStatus = null;
            }
            if (_sphereActions != null) _sphereActions.SetActive(!ball);
            if (_ballActions != null) _ballActions.SetActive(ball);
            if (_seatedActions != null) _seatedActions.SetActive(ball && !_showPelvisOptions);
            if (_pelvisActions != null) _pelvisActions.SetActive(ball && _showPelvisOptions);
            if (_practiceText != null) _practiceText.rectTransform.anchorMin = new Vector2(.055f, ball ? .49f : .40f);
            RefreshPractice();
        }

        void ShowPelvisOptions(bool show)
        {
            _showPelvisOptions = show;
            SetBallTab(true);
        }

        void BeginBallTransfer(HouseholdGripPolicy policy, bool hearing = false)
        {
            var home = _sim.Home;
            if (_remote != null && _remote.Active) return;
            if (home.BallTransferRunning)
            {
                if (_practiceHand?.HouseholdSettled == true) FinalizeBallTransfer();
                return;
            }
            if (!home.StartBallTransfer(_ballActor, policy, hearing))
            {
                _practiceStatus = "Requires a settled ball in reach and a learner free to enter the bench. Leave the sphere station first.";
                RefreshPractice();
                return;
            }
            var intent = home.BallIntent.Value;
            _practiceHand?.Dispose();
            _practiceReplay = null;
            _practicePlaying = false;
            _practiceRecordIndex = -1;
            _practiceFrames.Clear();
            _lastBallImpact = null;
            _arthurImpactLook = _aliceImpactLook = null;
            _auditoryCpuTicks = 0;
            _ballOrigin = new Vector3(intent.X, 0f, intent.Z);
            var before = intent.Before;
            var setup = new HouseholdHandSetup(_ballOrigin, BallPosition(before) - _ballOrigin, BallRotation(before),
                new Vector3(intent.TargetX, intent.TargetTop, intent.TargetZ) - _ballOrigin,
                new Vector3(home.BallBenchX + HouseholdLife.BallShelfOffset, HouseholdLife.BallShelfTop, home.BallBenchZ) - _ballOrigin,
                intent.TargetTop == 0f ? HouseholdLife.BallShelfTop : 0f);
            int seed = _sim.Find(home.PersonId(intent.Actor)).Spec.BirthSeed;
            var seated = HouseholdBallControl.SeatedMode(policy);
            var pelvic = HouseholdBallControl.PelvicMode(policy);
            bool visual = HouseholdBallControl.UsesDepth(policy);
            bool coordinated = visual || policy == HouseholdGripPolicy.CoordinatedPlacement;
            bool articulated = coordinated || policy == HouseholdGripPolicy.Articulated;
            _practiceHand = new NativeHandLab(seed, HouseholdLife.BallMass, HouseholdLife.BallRadius, HouseholdLife.BallFriction,
                policy == HouseholdGripPolicy.Fixed || articulated
                    ? GripAcquisition.ReferenceCap : GripAcquisition.InitialCap, placement: true,
                exploration: policy == HouseholdGripPolicy.Feedback ? GraspExploration.ForceOnly : GraspExploration.Off, household: setup,
                articulated: articulated ? new ArmBenchSetup(true) : null, coordinated: coordinated,
                visual: visual ? new VisualBenchSetup(VisualFeedback.Fused) : null,
                seated: seated.HasValue ? new SeatedBenchSetup(seated.Value,
                    pelvic: pelvic.HasValue ? new PelvisBenchSetup(pelvic.Value) : null) : null);
            _practiceHand.MeasureImpacts = hearing;
            _practiceFrames.Add(new PracticeFrame(_practiceHand));
            _practiceStatus = "Researcher-assigned transfer. Use the Simulation controls to run or step.";
            DrawLiving(WorldSimulation.Dt);
            RefreshPractice();
        }

        void AdvanceBallTransfer()
        {
            if (_practiceHand == null) throw new InvalidOperationException("The ball has no live native body.");
            if (_practiceHand.HouseholdSettled) { FinalizeBallTransfer(); return; }
            _sim.Tick();
            _practiceHand.Step();
            if (_practiceHand.MeasuredImpact is SurfaceImpact local)
            {
                var point = local.Point + new System.Numerics.Vector3(_ballOrigin.x, _ballOrigin.y, _ballOrigin.z);
                var impact = new SurfaceImpact(_sim.TickCount, local.Substep, point, local.Normal, local.Impulse, local.ApproachSpeed, local.Surface);
                if (!_lastBallImpact.HasValue || impact.Strength > _lastBallImpact.Value.Strength) _lastBallImpact = impact;
                long start = _practiceHand.Profile ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                _sim.Home.OfferLiveImpact(impact);
                if (_practiceHand.Profile) _auditoryCpuTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
            }
            if (_practiceFrames.Count < BallFrameLimit - 1 || _practiceHand.Terminal)
                _practiceFrames.Add(new PracticeFrame(_practiceHand));
            if (_practiceHand.HouseholdSettled) FinalizeBallTransfer();
        }

        void FinalizeBallTransfer()
        {
            _governor.Paused = true;
            try
            {
                var hand = _practiceHand;
                string tape = SavePracticeTape(ball: true);
                var p = hand.ObjectPosition + _ballOrigin;
                var q = hand.ObjectRotation.normalized;
                var actual = new HouseholdBallPose(p.x, p.y, p.z, q.x, q.y, q.z, q.w);
                _sim.Home.CompleteBallTransfer(actual, hand.Phase == GripPhase.Complete,
                    hand.GripCorrections + hand.ReadArm().Corrections, hand.Outcome, tape, hand.PlacementObservation,
                    hand.VisualCoordination ? hand.FinalBallVisualSample : null);
                _practiceStatus = hand.Outcome;
                if (hand.MeasureImpacts)
                {
                    long start = hand.Profile ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    _arthurImpactLook = _sim.Home.ResolveLiveImpact(2);
                    _aliceImpactLook = _sim.Home.ResolveLiveImpact(3);
                    if (hand.Profile) _auditoryCpuTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
                    if ((_ballActor == 2 ? _arthurImpactLook : _aliceImpactLook) is ImpactInvestigation heard)
                        _practiceStatus = $"{hand.Outcome}\nHeard impact · looked toward {heard.Site} · {heard.Outcome}";
                    else if (_lastBallImpact.HasValue)
                        _practiceStatus = $"{hand.Outcome}\nImpact measured · no investigation from this learner.";
                }
                hand.Dispose();
                _practiceHand = null;
                var last = _practiceFrames[^1];
                _practiceFrames.Clear();
                _practiceFrames.Add(last);
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
            {
                _practiceStatus = "The live result is settled. Select Transfer ball to retry archiving.";
                Debug.LogError(error, this);
            }
            RefreshPractice();
        }

        void LookForBall(bool searchArea)
        {
            bool seen = _sim.Home.InspectBall(_ballActor, searchArea);
            _practiceStatus = seen ? "Ball seen. Sighting recorded." : "No sighting from this inspection.";
            RefreshPractice();
        }

        void ChooseBallLook()
        {
            var result = _sim.Home.ChooseBallLook(_ballActor);
            _practiceStatus = result is BallLookResult look
                ? $"Chose {look.Site.ToString().ToLowerInvariant()} · predicted {look.SelectedChance:P0} · {(look.Seen ? "Ball seen" : "missed")}"
                : "A settled Ball and two reachable viewing sites are required.";
            RefreshPractice();
        }

        void ReadBallReplay(int delta)
        {
            var home = _sim.Home;
            if (home.BallTransferRunning || home.BallTransferCount == 0) return;
            int index = _practiceRecordIndex < 0 ? home.BallTransferCount - 1 :
                Mathf.Clamp(_practiceRecordIndex + delta, 0, home.BallTransferCount - 1);
            try
            {
                var record = home.BallTransfer(index);
                _practiceReplay = ReadPracticeTape(record.Tape, ball: true);
                _practiceRecordIndex = index;
                SeekPracticeFrame(0);
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
            {
                _practiceStatus = "The recorded ball trajectory is unavailable.";
                RefreshPractice();
            }
        }

        void DrawBall()
        {
            var home = _sim.Home;
            if (_ballShelf == null) return;
            _ballShelf.gameObject.SetActive(home.BallManaged);
            if (!home.BallManaged)
            {
                _livingItems[HouseholdLife.BallItem].rotation = Quaternion.identity;
                return;
            }
            _ballShelf.position = new Vector3(home.BallBenchX + HouseholdLife.BallShelfOffset, HouseholdLife.BallShelfTop * .5f, home.BallBenchZ);
            var ball = home.ReadBallPose();
            if (home.BallTransferRunning && _practiceHand != null)
                _livingItems[HouseholdLife.BallItem].SetPositionAndRotation(_ballOrigin + _practiceHand.ObjectPosition,
                    _practiceHand.ObjectRotation);
            else
                _livingItems[HouseholdLife.BallItem].SetPositionAndRotation(BallPosition(ball), BallRotation(ball));
        }

        static Vector3 BallPosition(HouseholdBallPose p) => new Vector3(p.X, p.Y, p.Z);
        static Quaternion BallRotation(HouseholdBallPose p) => new Quaternion(p.Qx, p.Qy, p.Qz, p.Qw);

        void RefreshBall()
        {
            var home = _sim.Home;
            var belief = home.ReadBallBelief(_ballActor);
            var settled = home.ReadBallPose();
            var ball = home.BallIntent;
            int index = _practiceReplay != null ? _practiceRecordIndex : -1;
            if (!ball.HasValue && _practiceReplay == null)
                for (int n = home.BallTransferCount - 1; n >= 0; n--)
                    if (home.BallTransfer(n).Intent.Actor == _ballActor) { index = n; break; }
            BallTransferRecord? record = index >= 0 ? home.BallTransfer(index) : null;
            string name = LivingName(_sim.Population.Find(home.PersonId(_ballActor)));
            string beliefText = belief.LastSeen < 0 ? "no sighting" :
                $"{belief.X:F2}, {belief.Z:F2} at tick {belief.LastSeen}{(belief.Uncertain ? " | uncertain" : "")}";
            string actual = $"Research · settled Ball  {settled.X:F3}, {settled.Y:F3}, {settled.Z:F3}";
            if (ball.HasValue && _practiceHand != null)
            {
                var current = _ballOrigin + _practiceHand.ObjectPosition;
                actual = $"Research · actual Ball  {current.x:F3}, {current.y:F3}, {current.z:F3}";
            }
            _practiceText.text = $"Household ball  |  {name}\n{actual}\nLast sighting  {beliefText}\n";
            if (_practiceReplay != null)
            {
                string author = LivingName(_sim.Population.Find(home.PersonId(record.Value.Intent.Actor)));
                _practiceText.text += $"Recorded preview  |  {author}  |  frame {_practiceFrameIndex}\n";
            }
            var intention = ball ?? record?.Intent;
            if (intention.HasValue)
            {
                string policy = intention.Value.Policy switch
                {
                    HouseholdGripPolicy.CoordinatedPlacement => "Coordinated placement",
                    HouseholdGripPolicy.VisualCoordination => "H8 visual coordination",
                    HouseholdGripPolicy.H9Rigid => "H9 rigid torso",
                    HouseholdGripPolicy.H9Passive => "H9 compliant torso",
                    HouseholdGripPolicy.H9Reactive => "H9 reactive support",
                    HouseholdGripPolicy.H9Anticipatory => "H9 anticipatory support",
                    HouseholdGripPolicy.H10Anchored => "H10 anchored pelvis",
                    HouseholdGripPolicy.H10Passive => "H10 passive pelvis",
                    HouseholdGripPolicy.H10Reactive => "H10 reactive pelvis",
                    HouseholdGripPolicy.H10Anticipatory => "H10 anticipatory pelvis",
                    _ => intention.Value.Policy.ToString()
                };
                _practiceText.text += $"Assigned destination  {intention.Value.TargetX:F2}, {intention.Value.TargetZ:F2}  |  {policy}\n";
            }
            var pose = _practiceReplay != null ? _practiceReplay[_practiceFrameIndex] : _practiceFrames.Count > 0 ? _practiceFrames[^1] : null;
            if (pose != null)
                _practiceText.text += $"{pose.Phase} at tick {pose.Tick}  |  pads {pose.LeftForce:F2} / {pose.RightForce:F2} N\n" +
                    $"Support {pose.Support:F2} N  |  cap {pose.Cap:F2} N  |  corrections {pose.Corrections}\n";
            if (pose?.Arm != null && !pose.Vision.HasValue)
                _practiceText.text += $"Elbow {pose.Arm.Joints.y:F0}°  |  wrist error {Vector3.Distance(pose.Arm.Target, pose.Positions[1]) * 1000f:F0} mm\n" +
                    $"Torso contact {pose.Arm.ContactSeconds:F2} s  |  depth {pose.Arm.Penetration * 1000f:F1} mm\n";
            if (pose?.Pelvis != null && pose.Posture.HasValue)
                _practiceText.text += FormatPelvis(pose.Pelvis.Support, pose.Posture.Value, pose.Vision.Value);
            else if (pose?.Posture is PostureReading posture && pose.Vision.HasValue)
                _practiceText.text += FormatPosture(posture, pose.Vision.Value);
            else if (pose?.Vision is VisualPlacementReading visual)
                _practiceText.text += FormatVisual(visual, pose);
            else if (pose?.Placement != null)
            {
                var placement = pose.Placement;
                string movement = placement.Tracked ? $"Ball estimate {placement.EstimatedSpeed:F2} m/s" : "Ball occluded";
                string observation = placement.Observation switch
                {
                    PlacementObservation.Occluded => "Occluded",
                    PlacementObservation.Moving => "Moving",
                    PlacementObservation.StillAtDestination => "Still at destination",
                    PlacementObservation.Displaced => "Displaced",
                    PlacementObservation.BelowDestination => "Below destination",
                    _ => "Awaiting release sample"
                };
                _practiceText.text += $"Palm {placement.PalmSpeed:F2} m/s, {placement.PalmSpin:F2} rad/s  |  {movement}\n" +
                    $"Steady support {placement.StableTicks}/5  |  drift {placement.Drift * 1000f:F0} mm  |  {observation}\n";
            }
            if (record.HasValue) _practiceText.text += $"{record.Value.Outcome}  |  {record.Value.MemoryId}\n";
            if (record?.Outcome != _practiceStatus || !record.HasValue)
                _practiceText.text += _practiceStatus ?? "Choose a learner, transfer the ball or inspect a sighting.";
        }

        static string FormatVisual(VisualPlacementReading v, PracticeFrame pose)
        {
            string Expected(float seconds) => seconds < 0f ? "unknown" : $"{seconds:F2} s";
            string plane = v.Surface.Confidence > 0f ? $"surface {v.Surface.Position.Y:F2} m" : "surface uncertain";
            var wrist = v.ProprioceptiveWrist;
            return $"Depth view (bench m)  |  {v.Occlusion}  |  {plane}  |  contact {Expected(v.ExpectedContactSeconds)}\n" +
                $"{EstimateText("Hand", v.Hand)}\n{EstimateText("Ball", v.Ball)}\n" +
                $"Joint-sensed wrist  {wrist.x:F2}, {wrist.y:F2}, {wrist.z:F2}  |  elbow {pose.Arm.Joints.y:F0}°\n" +
                $"Ball velocity {v.Ball.Velocity.Length():F2} m/s\n" +
                $"Prediction error {v.Ball.PredictionError * 1000f:F0} mm  |  correction tick {v.CorrectionTick}\n" +
                $"Correction {v.Correction.magnitude * 1000f:F0} mm  |  drift {pose.Placement.Drift * 1000f:F0} mm\n";
        }

        static string FormatPosture(PostureReading post, VisualPlacementReading visual)
        {
            string support = post.Mode == SeatedSupportMode.Rigid ? "fixed anchor" : $"{post.SupportForce.magnitude:F0} N pelvis anchor";
            return $"Torso {Quaternion.Angle(Quaternion.identity, post.TorsoRotation):F1}°  |  head {Quaternion.Angle(Quaternion.identity, post.HeadRotation):F1}°  |  {support}\n" +
                $"Seat {post.SeatForce:F1} N  |  active torque {post.Command.magnitude:F2} N·m\n" +
                $"Shoulder (bench m)  {post.Shoulder.x:F2}, {post.Shoulder.y:F2}, {post.Shoulder.z:F2}\n" +
                $"{EstimateText("Hand", visual.Hand)}\n{EstimateText("Ball", visual.Ball)}\n";
        }

        static string FormatPelvis(PelvisReading p, PostureReading post, VisualPlacementReading visual)
        {
            string support = p.Mode == PelvicSupportMode.Anchored ? "fixed anchor" : $"limit {p.SafetyForce.magnitude:F1} N";
            return $"Seat {p.Seat.Normal:F1} N  |  left {p.Left.Normal:F1} N  |  right {p.Right.Normal:F1} N\n" +
                $"Torso {Quaternion.Angle(Quaternion.identity, post.TorsoRotation):F1}°  |  head {Quaternion.Angle(Quaternion.identity, post.HeadRotation):F1}°  |  {support}\n" +
                $"Mass center (bench m)  {p.Center.x:F2}, {p.Center.y:F2}, {p.Center.z:F2}\n" +
                $"Leg work {p.Work:F2} J  |  lumbar torque {post.Command.magnitude:F2} N·m\n" +
                $"{EstimateText("Ball", visual.Ball)}\n";
        }

        static string EstimateText(string label, VisualPoseEstimate estimate)
        {
            if (estimate.Source == VisualEstimateSource.Unavailable) return $"{label} uncertain  |  last tick {estimate.ObservationTick}";
            string source = estimate.Source == VisualEstimateSource.Predicted ? "Predicted" : "Depth";
            var point = estimate.Position;
            return $"{label} {source}  {point.X:F2}, {point.Y:F2}, {point.Z:F2}  |  tick {estimate.ObservationTick}, age {estimate.Age}  |  {estimate.Confidence:F2}";
        }
    }
}
