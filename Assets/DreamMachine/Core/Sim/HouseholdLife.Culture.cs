using DreamMachine.Libraries;
using DreamMachine.Social;
using DreamMachine.World;

namespace DreamMachine.Sim
{
    public sealed partial class HouseholdLife
    {
        EducationalShelf _educationalShelf;
        public EducationalShelf LibraryShelf => _educationalShelf ??= new EducationalShelf();
        public bool CanPresentShelfMedia { get; set; }

        internal void StepCulturalReplies(int tick)
        {
            if (tick % 5 != 0 || _world.Conversation.TryGetActive(_world.SimSeconds, out _)) return;
            for (int index = FamilySeats.Son; index <= FamilySeats.Daughter; index++)
            {
                var person = _people[index];
                var study = person.Child?.State.Culture;
                if (study?.WaitingForReply(tick) != true) continue;
                int parentSeat = index - FamilySeats.Son;
                var parent = _people[parentSeat];
                if (parent.Activity == HomeActivity.Sleep || !CanDiscuss(person, parent)) continue;
                if (!study.QuestionWasEmitted)
                {
                    var utterance = _world.SpeakHouseholdUtterance(index, parentSeat, UtteranceKind.LearnerVocalization,
                        SpeechProsody.Conversational, study.QuestionTopic == "containers" ?
                        "Can we check the containers?" : "Can we look at the pattern?",
                        speakerX: person.X, speakerZ: person.Z, listenerX: parent.X, listenerZ: parent.Z,
                        hasJointAttention: false);
                    person.Child.State.Library.AppendExperience($"shelf:question:{tick}", utterance.Text,
                        $"exposure={study.LatestExposure}; utterance={utterance.SequenceId}; template={study.QuestionTopic}",
                        .45f, tick, "media-linked-question-emitted");
                    study.AwaitReply(tick, utterance.SequenceId, study.QuestionTopic);
                    return;
                }
                var question = study.Answered();
                var reply = _world.SpeakHouseholdUtterance(parentSeat, index, UtteranceKind.MentorToLearner,
                    SpeechProsody.Warm, question.Topic == "containers" ?
                    "Where would you look to find out?" : "Which shape would you expect next?",
                    speakerX: parent.X, speakerZ: parent.Z, listenerX: person.X, listenerZ: person.Z,
                    hasJointAttention: false);
                person.Child.State.Library.AppendExperience($"shelf:reply:{tick}", "An adult responded to a shelf question",
                    $"question=shelf:question:{question.Tick}; questionUtterance={question.Sequence}; replyUtterance={reply.SequenceId}; exposure={study.LatestExposure}; scaffold=mentor-template",
                    .45f, tick, "media-linked-mentor-reply-emitted");
                return;
            }
        }

        bool TryCulture(int index, int tick)
        {
            var person = _people[index];
            var child = person.Child;
            string context = person.LastActual >= 0 ? Topic(_memory[person.LastActual].Activity) : "";
            var study = child.State.Culture;
            if (!study.SelectOrRead(LibraryShelf, child.State.Library, tick, _world.DayIndex, child.Body.Energy,
                    child.State.Emotions.Curiosity, person.Spec.BirthSeed, context, out var read, CanPresentShelfMedia))
                return false;

            if (read != null && (read.Topic == "containers" || read.Topic == "patterns") &&
                (read.Topic == context || child.State.Emotions.Curiosity >= .45f))
                study.AwaitReply(tick, 0, read.Topic);
            Rest(person, tick + (read == null ? 12 : 18), HomeReason.Curiosity);
            return true;
        }

        static bool CanDiscuss(Person person, Person parent) =>
            Distance2(parent.X, parent.Z, person.X, person.Z) < 4f &&
            YardClearance.HouseMotionFraction(person.X, person.Z, parent.X - person.X, parent.Z - person.Z, 0) > .99f;

        static string Topic(HomeActivity activity) => activity switch
        {
            HomeActivity.Open or HomeActivity.Close or HomeActivity.FindToy => "containers",
            HomeActivity.Sort or HomeActivity.Stack => "patterns",
            _ => ""
        };
    }
}
