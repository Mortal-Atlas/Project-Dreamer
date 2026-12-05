using System;
using System.Numerics;
using DreamMachine.Body;
using DreamMachine.Libraries;
using DreamMachine.World;

namespace DreamMachine.Sim
{
    public enum ImpactMemory : byte { Retained, Masked, Unified, Integrated, Reflective }
    public enum ImpactConfirmation : byte { Unavailable, Miss, Seen }

    public readonly struct ImpactInvestigation
    {
        public readonly AuditoryCue Cue;
        public readonly ImpactLookSite Site;
        public readonly ImpactConfirmation Outcome;
        public readonly bool Assigned;
        public readonly float Expectation, TargetX, TargetZ;
        public readonly string RetrievedId, OutcomeId;
        public readonly int Tick;

        internal ImpactInvestigation(AuditoryCue cue, SoundLookCandidate look, ImpactConfirmation outcome, bool assigned,
            string retrievedId, string outcomeId, int tick)
        {
            Cue = cue; Site = look.Site; Outcome = outcome; Assigned = assigned; Expectation = look.Confidence;
            TargetX = look.Target.X; TargetZ = look.Target.Y; RetrievedId = retrievedId; OutcomeId = outcomeId; Tick = tick;
        }
    }

    public sealed partial class HouseholdLife
    {
        const int InvestigationLimit = 64, CueLifetime = 120;
        const string ImpactLookSource = "firsthand-h13-confirmation";
        const float DegToRad = MathF.PI / 180f;
        HeardImpact?[] _transferHearing;
        bool _listeningForImpact;

        readonly struct HeardImpact
        {
            public readonly AuditoryCue Cue;
            public readonly float WorldBearing;
            public HeardImpact(AuditoryCue cue, float yaw) { Cue = cue; WorldBearing = ImpactHearing.Wrap(yaw + cue.Bearing); }
        }

        public void OfferLiveImpact(SurfaceImpact impact)
        {
            if (!_listeningForImpact || !BallTransferRunning || impact.Tick != _world.TickCount) return;
            for (int actor = 2; actor < PersonCount; actor++)
            {
                var heard = Hear(_people[actor], impact, ImpactExposure.Natural);
                if (!heard.HasValue) continue;
                _transferHearing ??= new HeardImpact?[PersonCount - 2];
                var previous = _transferHearing[actor - 2];
                if (!previous.HasValue || heard.Value.Cue.Level > previous.Value.Cue.Level)
                    _transferHearing[actor - 2] = heard;
            }
        }

        public ImpactInvestigation? ResolveLiveImpact(int actor)
        {
            if (_transferHearing == null || BallTransferRunning || actor < 2 || actor >= PersonCount) return null;
            var sample = _transferHearing[actor - 2];
            _transferHearing[actor - 2] = null;
            return sample.HasValue ? InvestigateImpact(actor, sample.Value, ImpactMemory.Retained, ImpactExposure.Natural, false) : null;
        }

        // Use the same measured source and checkpoint under different receiver conditions.
        public ImpactInvestigation? ReviewImpact(int actor, SurfaceImpact impact, ImpactExposure exposure, ImpactMemory memory)
        {
            if (actor < 2 || actor >= PersonCount || !BallManaged || BallTransferRunning ||
                impact.Tick < 0 || impact.Tick > _world.TickCount || impact.Tick < _world.TickCount - CueLifetime ||
                exposure < ImpactExposure.Natural || exposure > ImpactExposure.OpaqueScreen ||
                memory < ImpactMemory.Retained || memory > ImpactMemory.Unified) return null;
            var heard = Hear(_people[actor], impact, exposure);
            if (!heard.HasValue) return null;
            return InvestigateImpact(actor, heard.Value, memory, exposure, true);
        }

        static HeardImpact? Hear(Person person, SurfaceImpact impact, ImpactExposure exposure)
        {
            if (exposure == ImpactExposure.Silent || person.Activity == HomeActivity.Sleep) return null;
            float height = new HumanoidAnatomy(person.Spec.BirthSeed).AtAge(WorldSimulation.AnatomyAge(person.Child.Body.AgeDays)).Height;
            var receiver = new Vector3(person.X, .90f * height, person.Z);
            float dx = impact.Point.X - person.X, dz = impact.Point.Z - person.Z;
            bool behindHouse = YardClearance.HouseMotionFraction(person.X, person.Z, dx, dz, 0f) < .99f;
            float transmission = exposure == ImpactExposure.AcousticBarrier ? .015f : behindHouse ? .12f : 1f;
            var cue = ImpactHearing.Hear(impact, receiver, person.Yaw, person.Spec.BirthSeed, transmission);
            return cue.HasValue ? new HeardImpact(cue.Value, person.Yaw) : null;
        }

        ImpactInvestigation? InvestigateImpact(int actor, HeardImpact heard, ImpactMemory memory, ImpactExposure exposure, bool assigned)
        {
            int tick = _world.TickCount;
            var person = _people[actor];
            if (heard.Cue.Tick < tick - CueLifetime || person.Activity == HomeActivity.Sleep ||
                person.Activity == HomeActivity.Eat || person.Activity == HomeActivity.Drink || person.Activity == HomeActivity.FindToy)
                return null;

            var library = person.Child.State.Library;
            BeliefRecord prior = null;
            string tone = heard.Cue.Bright ? "bright" : "dull";
            int next = 1;
            for (; next <= InvestigationLimit; next++)
            {
                var known = library.GetOrNull("aural:h13:outcome:" + next);
                if (known == null) break;
                if (memory != ImpactMemory.Masked && known.Source == ImpactLookSource &&
                    (known.Statement == tone + ":Seen" || known.Statement == tone + ":Miss")) prior = known;
            }
            if (next > InvestigationLimit) return null;

            float association = StatisticalLibraryOne.BallGivenImpact(prior == null ? (bool?)null : prior.Statement == tone + ":Seen");
            var listener = new Vector2(person.X, person.Z);
            float angle = heard.WorldBearing * DegToRad;
            var ray = memory != ImpactMemory.Unified ? LibraryTwo.SoundDirection(listener, heard.WorldBearing, association) :
                new SoundLookCandidate(ImpactLookSite.Direction, listener + new Vector2(MathF.Sin(angle), MathF.Cos(angle)),
                    association * .50f, .46f);
            var floor = SoundSite(person, BallBenchX, ImpactLookSite.Floor, heard, association);
            var shelf = SoundSite(person, BallBenchX + BallShelfOffset, ImpactLookSite.Shelf, heard, association);
            var knownSite = floor.Score >= shelf.Score ? floor : shelf;
            var selected = knownSite.Score > ray.Score ? knownSite : ray;

            const string id = "aural:h13:";
            string observation = id + "heard:" + next, prediction = id + "prediction:" + next, outcome = id + "outcome:" + next;
            string retrieved = prior?.Id ?? "";
            if (assigned) _world.RecordBallIntervention(person.Spec.Id, tick, "Review measured impact with " + exposure + "/" + memory);
            library.RecordExperience(observation, "Heard an impact", FormattableString.Invariant(
                $"Head-local bearing {heard.Cue.Bearing:F1} deg; uncertainty {heard.Cue.Uncertainty:F1}; level {heard.Cue.Level:F5}; duration {heard.Cue.Duration:F3}s; {tone}."),
                heard.Cue.Tick, "firsthand-h13-auditory");
            library.RecordPrediction(prediction, $"Ball is one possible explanation, look toward {selected.Site}",
                FormattableString.Invariant($"{(assigned ? "Assigned" : "Stimulus-triggered")}. Heard {observation}. Retrieved {retrieved}. Direction {ray.Confidence:F3}; floor {floor.Confidence:F3}; shelf {shelf.Confidence:F3}. Selected {selected.Confidence:F3}."),
                tick, "h13-preaction-prediction");

            Face(person, selected.Target.X, selected.Target.Y);
            person.Child.Yaw = person.Yaw;
            var verified = exposure == ImpactExposure.OpaqueScreen ||
                Distance2(person.X, person.Z, selected.Target.X, selected.Target.Y) > BallLookCenterRange * BallLookCenterRange ||
                YardClearance.HouseMotionFraction(person.X, person.Z, selected.Target.X - person.X, selected.Target.Y - person.Z, 0f) < .99f
                ? ImpactConfirmation.Unavailable
                : RecordBallLook(actor, selected.Target.X, selected.Target.Y, BallLookRadius) ? ImpactConfirmation.Seen : ImpactConfirmation.Miss;
            string visual = verified == ImpactConfirmation.Unavailable ? "Visual path unavailable." :
                BallSightingId(ReadBallBelief(actor).Sequence);
            library.RecordExperience(outcome, tone + ":" + verified, $"Prediction {prediction}. Visual {visual}.", tick, ImpactLookSource);
            return new ImpactInvestigation(heard.Cue, selected, verified, assigned, retrieved, outcome, tick);
        }

        SoundLookCandidate SoundSite(Person listener, float x, ImpactLookSite site, HeardImpact heard, float association)
        {
            float bearing = MathF.Atan2(x - listener.X, BallBenchZ - listener.Z) / DegToRad;
            float error = MathF.Abs(ImpactHearing.Wrap(bearing - heard.WorldBearing));
            float match = Math.Clamp(1f - error / (2.6f * heard.Cue.Uncertainty + 6f), 0f, 1f);
            float score = (.35f + .50f * association) * match;
            return new SoundLookCandidate(site, new Vector2(x, BallBenchZ), association * match, score);
        }
    }
}
