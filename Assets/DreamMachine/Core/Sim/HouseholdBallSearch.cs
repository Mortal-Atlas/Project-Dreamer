using System;
using DreamMachine.Libraries;
using DreamMachine.World;

namespace DreamMachine.Sim
{
    public enum BallLookSite { Floor, Shelf }
    public enum BallLookPolicy { Retained, Masked, Unified }

    public readonly struct BallLookResult
    {
        public readonly BallLookSite Site;
        public readonly float FloorChance, ShelfChance;
        public readonly int Tick;
        public readonly bool Seen;
        public readonly string RetrievedId, PredictionId, OutcomeId;

        public float SelectedChance => Site == BallLookSite.Shelf ? ShelfChance : FloorChance;

        internal BallLookResult(BallLookSite site, float floorChance, float shelfChance, int tick, bool seen,
            string retrievedId, string predictionId, string outcomeId)
        {
            Site = site; FloorChance = floorChance; ShelfChance = shelfChance; Tick = tick; Seen = seen;
            RetrievedId = retrievedId; PredictionId = predictionId; OutcomeId = outcomeId;
        }
    }

    public sealed partial class HouseholdLife
    {
        const int BallLookLimit = 128;
        const float BallLookRadius = .115f;
        const float BallLookCenterRange = BallSightRange - BallLookRadius;
        const string BallLookObservation = "firsthand-h12-visual";
        static string BallLookOutcomeId(int n) => "space:h12:look:" + n;

        /// <summary>One learner-selected inspection within a researcher-assigned search.</summary>
        public BallLookResult? ChooseBallLook(int actor, BallLookPolicy policy = BallLookPolicy.Retained)
        {
            if (actor < 2 || actor >= PersonCount || !BallManaged || BallTransferRunning ||
                _world.PhysicalPractice?.Active == true || policy < BallLookPolicy.Retained || policy > BallLookPolicy.Unified)
                return null;

            var person = _people[actor];
            float shelf = BallBenchX + BallShelfOffset;
            bool CanInspect(float x) =>
                Distance2(person.X, person.Z, x, BallBenchZ) <= BallLookCenterRange * BallLookCenterRange &&
                YardClearance.HouseMotionFraction(person.X, person.Z, x - person.X, BallBenchZ - person.Z, 0f) >= .99f;
            if (!CanInspect(BallBenchX) || !CanInspect(shelf)) return null;

            var library = person.Child.State.Library;
            int sequence = 1;
            BeliefRecord prior = null;
            for (; sequence <= BallLookLimit; sequence++)
            {
                var existing = library.GetOrNull(BallLookOutcomeId(sequence));
                if (existing == null) break;
                prior = existing;
            }
            if (sequence > BallLookLimit) return null;

            var (evidence, priorShelf, priorSeen) = policy != BallLookPolicy.Masked &&
                prior?.Source == BallLookObservation ? (prior.Id, prior.Statement.StartsWith("Shelf:", StringComparison.Ordinal),
                    prior.Statement.EndsWith(":seen", StringComparison.Ordinal)) : ("", false, false);
            var location = evidence.Length == 0 ? (.50f, .50f) : StatisticalLibraryOne.BallLocationPrior(priorShelf, priorSeen);
            var (floorChance, shelfChance) = location;
            bool inspectShelf;
            float x;
            if (policy == BallLookPolicy.Unified)
            {
                inspectShelf = shelfChance > floorChance;
                x = inspectShelf ? shelf : BallBenchX;
            }
            else
            {
                var (floorOption, shelfOption) = LibraryTwo.BallLookCandidates(BallBenchX, shelf, location);
                var selected = shelfOption.SightingChance > floorOption.SightingChance ? shelfOption : floorOption;
                inspectShelf = selected.Shelf;
                x = selected.X;
            }
            var site = inspectShelf ? BallLookSite.Shelf : BallLookSite.Floor;
            int tick = _world.TickCount;
            string prediction = "space:h12:prediction:" + sequence;
            string outcome = BallLookOutcomeId(sequence);
            library.RecordBallPrediction(prediction, $"Predict Ball sighting at {site}",
                FormattableString.Invariant($"Assigned search. Two reachable windows at ({BallBenchX:F3},{BallBenchZ:F3}) and ({shelf:F3},{BallBenchZ:F3}). No current Ball sighting. Prior {evidence}. InspectFloor p={floorChance:F2}; InspectShelf p={shelfChance:F2}; selected {site}; {policy}."),
                tick);

            _world.RecordBallIntervention(PersonId(actor), tick, "Assign two-choice Ball investigation");
            Face(person, x, BallBenchZ);
            bool seen = RecordBallLook(actor, x, BallBenchZ, BallLookRadius);
            float selectedChance = site == BallLookSite.Shelf ? shelfChance : floorChance;
            library.RecordExperience(outcome, $"{site}:{(seen ? "seen" : "miss")}",
                FormattableString.Invariant($"Prediction {prediction}. Sighting {BallSightingId(ReadBallBelief(actor).Sequence)}. Prediction error {(seen ? 1f : 0f) - selectedChance:F2}."),
                tick, BallLookObservation);
            return new BallLookResult(site, floorChance, shelfChance, tick, seen, evidence, prediction, outcome);
        }
    }
}
