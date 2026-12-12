using System.Collections.Generic;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        readonly HashSet<HouseholdPropContact> _workshopBodies = new HashSet<HouseholdPropContact>();
        readonly Dictionary<Rigidbody, HouseholdBodyState> _pausedWorkshop = new Dictionary<Rigidbody, HouseholdBodyState>();

        void BuildInvestigationWorkshop(Transform room)
        {
            var workshop = new GameObject("Investigation materials").transform;
            workshop.SetParent(room, false);
            workshop.localPosition = new Vector3(1.32f, 0f, .94f);
            var cup = NewPiece("Open wooden cup", 0f);
            Box(cup, .116f, .095f, "#527F87");
            FinishPiece(cup, .11f);
            var pebble = NewPiece("Rounded stone", .22f);
            SolidPiece(pebble, PrimitiveType.Sphere, "Stone surface", Vector3.up * .037f,
                new Vector3(.12f, .071f, .091f), "#737663");
            FinishPiece(pebble, .25f);
            var scoop = NewPiece("Wooden scoop", .44f);
            SolidPiece(scoop, PrimitiveType.Sphere, "Scoop bowl", new Vector3(0f, .021f, .048f),
                new Vector3(.081f, .037f, .075f), "#CDA55F");
            SolidPiece(scoop, PrimitiveType.Cube, "Handle", new Vector3(0f, .022f, -.041f),
                new Vector3(.031f, .026f, .12f), "#CDA55F");
            FinishPiece(scoop, .08f);

            Transform NewPiece(string pieceName, float offset)
            {
                var piece = new GameObject(pieceName).transform;
                piece.SetParent(workshop, false);
                piece.localPosition = new Vector3(offset, .016f, 0f);
                return piece;
            }

            void FinishPiece(Transform piece, float mass)
            {
                foreach (var collider in piece.GetComponentsInChildren<Collider>())
                    collider.gameObject.layer = HouseholdPropLayer;
                var body = piece.gameObject.AddComponent<Rigidbody>();
                body.mass = mass;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                _workshopBodies.Add(piece.gameObject.AddComponent<HouseholdPropContact>());
            }
        }

        void SetWorkshopPaused(bool paused)
        {
            if (paused)
            {
                foreach (var prop in _workshopBodies)
                {
                    if (prop == null) continue;
                    var body = prop.GetComponent<Rigidbody>();
                    var state = BodyState(body, false);
                    _pausedWorkshop[body] = state;
                    ApplyBodyState(body, state, true);
                }
                return;
            }
            foreach (var pair in _pausedWorkshop)
                if (pair.Key != null) ApplyBodyState(pair.Key, pair.Value, false);
            _pausedWorkshop.Clear();
        }

        bool ConsiderWorkshopReach(int seat, EmbodimentDriver driver, InfantState infant,
            CameraWorldModel.ImageTrack track, HouseholdPropContact prop)
        {
            var actor = _livingActors[seat];
            var eyes = actor.State.Ocular;
            if (eyes == null || track.Confidence < .55f || eyes.FixationConfidence < .55f ||
                Mathf.Abs(track.X - eyes.AttentionX) > .17f || Mathf.Abs(track.Y - eyes.AttentionY) > .17f)
                return false;
            var cue = new SensoryFeatureCue(((track.Rgb >> 16) & 255) / 255f,
                ((track.Rgb >> 8) & 255) / 255f, (track.Rgb & 255) / 255f,
                Mathf.Clamp01(Mathf.Max(track.Width, track.Height)), 0f, salience: track.Confidence);
            var percept = new ObjectPercept(ObjectSenses.Visual, cue, 0f, 0f, 0f);
            var attention = actor.State.ObjectAttention;
            if (attention.LastTick < track.Tick)
                _sim.ObserveObjectAttention(seat, track.Id, percept, Mathf.Min(track.Confidence, eyes.FixationConfidence));
            if (attention.Focus != track.Id || attention.Samples < 3) return true;
            if (!BeginManipulation(seat, driver, infant, ManipulationIntent.Explore,
                workshop: prop.GetComponent<Rigidbody>())) return false;
            var attempt = _squireAttempts[seat - FamilySeats.Son];
            attempt.WorkshopTrack = track.Id;
            attempt.WorkshopPercept = percept;
            attempt.WorkshopPrediction = _sim.ForecastObjectEffect(seat, ObjectTrial.LiftClearance, percept);
            ReflectiveInquiry.RecordDecision(actor.State.Library, "object:LiftClearance:Visual",
                attempt.WorkshopPrediction, _sim.TickCount, "self-initiated native workshop reach");
            return true;
        }

        void SampleWorkshopReach(int seat, SquireAttempt attempt, bool grip, bool supported, float rise)
        {
            if (attempt.WorkshopObserved) return;
            var actor = _livingActors[seat];
            var head = actor.Body.RigPivot("head");
            if (head == null || Vector3.Dot(head.forward, (attempt.Body.position - head.position).normalized) < .70f ||
                !SeesProp(actor.Body, head.position, attempt.Body)) return;
            _sim.MaintainObjectAttention(seat, attempt.WorkshopTrack);
            if (!grip || supported || rise < .065f) return;
            attempt.WorkshopObserved = _sim.ObserveObjectEffect(seat, attempt.WorkshopTrack, ObjectTrial.LiftClearance,
                attempt.WorkshopPercept, true, .75f, attempt.WorkshopPrediction);
        }

        void RecordWorkshopReach(AgentPersistentState learner, SquireAttempt attempt)
        {
            bool touched = attempt.Palm.ContactCount > attempt.ContactAtStart || attempt.Plan.Grasped;
            learner.Library.AppendExperience($"workshop:reach:{_sim.TickCount}", "Workshop reach",
                $"Native reach outcome {attempt.Plan.Outcome}; contact {touched}; observed clearance {attempt.WorkshopObserved}",
                touched ? .70f : .45f, _sim.TickCount, "self-initiated-engineered-motor");
        }
    }
}
