using System;
using DreamMachine.Body;
using DreamMachine.Libraries;

namespace DreamMachine.Sim
{
    public sealed partial class HouseholdLife
    {
        const string LookSource = "firsthand-h14-visual";
        const string LookPrefix = "active:h14:";
        int _activeLookActor = -1;
        int _activeLookIndex;
        bool _activeLookPlanned, _activeLookBright;
        ImpactMemory _activeLookMemory;
        public bool ActiveLookRunning => _activeLookActor >= 0;
        internal bool HasActiveLook(int actor) => _activeLookActor == actor;

        public bool BeginActiveLook(int actor)
        {
            if (actor < 2 || actor >= PersonCount || ActiveLookRunning || BallTransferRunning ||
                _world.PhysicalPractice?.Active == true) return false;
            var library = _people[actor].Child.State.Library;
            int n = 1;
            while (n <= 64 && library.GetOrNull(LookPrefix + "result:" + n) != null) n++;
            if (n > 64) return false;
            _activeLookIndex = n;
            _activeLookActor = actor;
            _activeLookPlanned = false;
            _world.RecordImpactSetup(PersonId(actor));
            return true;
        }

        public ActiveGaze PlanActiveLook(AuditoryCue cue, float headYaw, bool active, ImpactMemory memory)
        {
            if (!ActiveLookRunning || _activeLookPlanned || cue.Tick != _world.TickCount ||
                !float.IsFinite(headYaw))
                throw new InvalidOperationException("An active look needs a current firsthand cue and an unplanned station.");
            var library = _people[_activeLookActor].Child.State.Library;
            string tone = cue.Bright ? "bright" : "dull";
            bool? confirmation = null;
            string prior = "";
            if (memory != ImpactMemory.Masked && memory != ImpactMemory.Integrated)
            {
                for (int i = _activeLookIndex - 1; i > 0; i--)
                {
                    var old = library.GetOrNull(LookPrefix + "result:" + i);
                    if (old?.Source != LookSource || (old.Statement != tone + ":seen" && old.Statement != tone + ":miss")) continue;
                    confirmation = old.Statement == tone + ":seen";
                    prior = old.Id;
                    break;
                }
            }
            float probability = StatisticalLibraryOne.BallGivenImpact(confirmation);
            if (memory == ImpactMemory.Integrated)
            {
                var retrieved = ExperienceInquiry.Retrieve(library, "impact-" + tone, "look",
                    StatisticalLibraryOne.BallGivenImpact(null), allowFirsthand: true, allowDemonstration: false);
                probability = retrieved.Probability;
                prior = retrieved.FirsthandId;
            }
            _activeLookMemory = memory;
            float width = memory == ImpactMemory.Unified
                ? Math.Clamp(cue.Uncertainty * (probability >= .7f ? 1.25f : 2f), 5f, 22f)
                : LibraryTwo.ImpactSearchWidth(cue.Uncertainty, probability);
            var plan = new ActiveGaze(cue, headYaw, width, active);
            var observation = LookPrefix + "heard:" + _activeLookIndex;
            library.RecordExperience(observation, "Heard an impact", FormattableString.Invariant(
                $"Bearing {cue.Bearing:F2}°; uncertainty {cue.Uncertainty:F2}°; level {cue.Level:F5}; ring {cue.Duration:F3}s."),
                _world.TickCount, "firsthand-h14-auditory");
            library.RecordPrediction(LookPrefix + "plan:" + _activeLookIndex, "A source may be visible along the heard bearing",
                FormattableString.Invariant($"Stimulus-triggered; observed {observation}; prior {prior}; forecast {probability:F2}; yaw {plan.BearingTarget:F2}°; alternatives ±{width:F2}°; active {active}."),
                _world.TickCount, "h14-preaction-prediction");
            _activeLookBright = cue.Bright;
            _activeLookPlanned = true;
            return plan;
        }

        public void CompleteActiveLook(ImpactConfirmation outcome, string evidence)
        {
            if (!ActiveLookRunning) return;
            var library = _people[_activeLookActor].Child.State.Library;
            string state = outcome == ImpactConfirmation.Seen ? "seen" : outcome == ImpactConfirmation.Miss ? "miss" : "unavailable";
            string tone = _activeLookPlanned ? (_activeLookBright ? "bright" : "dull") : "no-cue";
            string source = _activeLookPlanned ? LookSource : "h14-no-investigation";
            library.RecordExperience(LookPrefix + "result:" + _activeLookIndex, tone + ":" + state,
                (_activeLookPlanned ? $"Prediction {LookPrefix}plan:{_activeLookIndex}. " : "") + evidence,
                _world.TickCount, source);
            if (_activeLookPlanned && _activeLookMemory == ImpactMemory.Integrated && outcome != ImpactConfirmation.Unavailable)
                ExperienceInquiry.Remember(library, "impact-" + tone, "look", outcome == ImpactConfirmation.Seen,
                    _world.TickCount, ExperienceInquiry.Firsthand, $"Linked actual visual outcome {LookPrefix}result:{_activeLookIndex}.");
            _activeLookActor = -1;
            _activeLookPlanned = false;
        }
    }

    public sealed partial class WorldSimulation
    {
        internal void RecordImpactSetup(string subject) => _interventions.Add(
            new ResearchIntervention(TickCount, subject, "supported-impact", "Household", "Arrange a supported impact",
                "Seated physical station reserved", "Research setup supplies a drop; the learner estimates where to look."));
    }
}
