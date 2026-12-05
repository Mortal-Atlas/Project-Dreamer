using DreamMachine.Libraries;
using DreamMachine.Social;
using DreamMachine.World;

namespace DreamMachine.Sim
{
    public sealed partial class HouseholdLife
    {
        EducationalShelf _educationalShelf;
        public EducationalShelf LibraryShelf => _educationalShelf ??= new EducationalShelf();

        bool TryCulture(int index, int tick)
        {
            var person = _people[index];
            var child = person.Child;
            string context = person.LastActual >= 0 ? Topic(_memory[person.LastActual].Activity) : "";
            var study = child.State.Culture;
            if (!study.SelectOrRead(LibraryShelf, child.State.Library, tick, _world.DayIndex, child.Body.Energy,
                    child.State.Emotions.Curiosity, person.Spec.BirthSeed, context, out var read))
                return false;

            if (read != null && read.Topic == context && (context == "containers" || context == "patterns") &&
                !_world.Conversation.TryGetActive(_world.SimSeconds, out _))
            {
                int parentSeat = index - FamilySeats.Son;
                var parent = _people[parentSeat];
                if (Distance2(parent.X, parent.Z, person.X, person.Z) < 2.25f &&
                    YardClearance.HouseMotionFraction(person.X, person.Z, parent.X - person.X, parent.Z - person.Z, 0) > .99f)
                {
                    var question = _world.SpeakHouseholdUtterance(index, parentSeat, UtteranceKind.LearnerVocalization,
                        SpeechProsody.Conversational, context == "containers" ? "Can we check the containers?" : "Can we look at the pattern?",
                        speakerX: person.X, speakerZ: person.Z, listenerX: parent.X, listenerZ: parent.Z,
                        hasJointAttention: false);
                    child.State.Library.AppendExperience($"shelf:question:{tick}", question.Text,
                        $"exposure={study.LatestExposure}; utterance={question.SequenceId}; template={context}",
                        .45f, tick, "media-linked-question-emitted");
                }
            }
            Rest(person, tick + (read == null ? 12 : 18), HomeReason.Curiosity);
            return true;
        }

        static string Topic(HomeActivity activity) => activity switch
        {
            HomeActivity.Open or HomeActivity.Close or HomeActivity.FindToy => "containers",
            HomeActivity.Sort or HomeActivity.Stack => "patterns",
            _ => ""
        };
    }
}
