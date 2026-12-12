using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DreamMachine.Development;
using DreamMachine.Social;

namespace DreamMachine.Sim
{
    public sealed class LifetimeDevelopment
    {
        const int TeachingInterval = 8;
        readonly int[] _pendingWitness = { -1, -1 };
        readonly int[] _revisitWitness = { -1, -1 };
        readonly int[] _lastConsolidatedDay = { -1, -1 };
        int _observedThrough;
        public int EducationWindows { get; private set; }
        public int WitnessedOpportunities { get; private set; }
        public int GroundedLessons { get; private set; }
        public int DelayedChecks { get; private set; }

        internal void Step(WorldSimulation world)
        {
            var home = world.Home;
            if (!home.UsesKinematicReference || world.TickCount % TeachingInterval != 0) return;
            // The fixed-step physiology and cognition enter sleep at the legacy night boundary.
            // Furniture arrival remains a separate household observation in this reference.
            if (world.IsNight && !world.DayNightPacing.Enabled &&
                world.SimSeconds % WorldSimulation.DayLength - WorldSimulation.AwakeLength >= 1.5f)
            {
                for (int seat = FamilySeats.Son; seat < FamilySeats.Count; seat++)
                {
                    int slot = seat - FamilySeats.Son;
                    if (_lastConsolidatedDay[slot] == world.DayIndex) continue;
                    if (world.ConsolidateIndividualNight(home.PersonId(seat))) _lastConsolidatedDay[slot] = world.DayIndex;
                }
            }
            while (_observedThrough < home.ExperienceCount)
            {
                int index = _observedThrough++;
                var entry = home.Experience(index);
                if (entry.Evidence != HomeEvidence.Witnessed || entry.Actor < FamilySeats.Son || entry.Source < 0 ||
                    entry.Source >= index || home.Experience(entry.Source).Actor >= FamilySeats.Son) continue;
                if (!TryConcept(entry.Target, out _, out _)) continue;
                _pendingWitness[entry.Actor - FamilySeats.Son] = index;
                WitnessedOpportunities++;
            }
            if (world.IsNight || world.Conversation.TryGetActive(world.SimSeconds, out _)) return;
            EducationWindows++;
            for (int seat = FamilySeats.Son; seat < FamilySeats.Count; seat++)
            {
                var learner = world.Find(home.PersonId(seat));
                var current = home.ReadPerson(seat);
                if (learner == null || learner.Body.Energy < .35f || current.SleepStage != SleepStage.Awake ||
                    current.Activity is HomeActivity.Eat or HomeActivity.Drink || current.Phase == HomePhase.Act) continue;
                int slot = seat - FamilySeats.Son;
                var followUp = learner.State.Education;
                if (followUp.IsDue(world.DayIndex) && !followUp.PracticeDue && Assess(world, seat, learner, followUp))
                    return;

                int witness = _pendingWitness[slot];
                if (witness >= 0 && world.TickCount - home.Experience(witness).Tick > 100)
                    witness = _pendingWitness[slot] = -1;
                bool revisit = followUp.PracticeDue && _revisitWitness[slot] >= 0;
                if (revisit) witness = _revisitWitness[slot];
                if (witness < 0) continue;
                var evidence = home.Experience(witness);
                if (!TryConcept(evidence.Target, out var word, out var cue)) continue;
                uint form = PhonemeWordCodec.ComputeWordSignature(word);
                var previous = learner.State.Lexicon.FindBySignature(form);
                if (revisit && (word != followUp.Concept || (previous != null && world.TickCount - previous.LastSeenTick < 100)))
                    continue;
                int mentor = home.Experience(evidence.Source).Actor;
                if (!home.TryAttendTeaching(seat, mentor, evidence.Target))
                {
                    int otherMentor = 1 - mentor;
                    if (!revisit || !home.TryAttendTeaching(seat, otherMentor, evidence.Target)) continue;
                    mentor = otherMentor;
                }
                if (!revisit) _pendingWitness[slot] = -1;
                var source = home.ReadPerson(mentor);
                int before = previous?.CoOccurrences ?? 0;
                world.SpeakHouseholdUtterance(mentor, seat, UtteranceKind.MentorToLearner, SpeechProsody.Descriptive,
                    word, cue, speakerX: source.X, speakerZ: source.Z, listenerX: current.X, listenerZ: current.Z);
                if ((learner.State.Lexicon.FindBySignature(form)?.CoOccurrences ?? 0) > before)
                {
                    followUp.ObserveTeaching(word, evidence.Target, world.DayIndex);
                    if (followUp.Concept == word) _revisitWitness[slot] = witness;
                    learner.State.Library.AppendExperience($"lifetime:lesson:{word}", "Attended to a named demonstrated object",
                        $"household witness {witness}, demonstration {evidence.Source}, mentor {mentor}, revisit {revisit}",
                        .65f, world.TickCount, "lifetime-witnessed-lesson");
                    GroundedLessons++;
                }
                return;
            }
        }

        bool Assess(WorldSimulation world, int seat, SimChild learner, TeachingFollowUp followUp)
        {
            var home = world.Home;
            int mentor = -1;
            var candidates = new List<SensoryFeatureCue>(4);
            int expected = -1, exemplar = -1;
            for (int item = 0; item <= 3; item++)
            {
                if (!TryConcept(item, out var word, out var cue) || !home.CanSeeTeachingItem(seat, item)) continue;
                if (word == followUp.Concept)
                {
                    if (expected >= 0) return false;
                    expected = candidates.Count;
                    exemplar = item;
                }
                candidates.Add(cue);
            }
            if (expected < 0 || candidates.Count < 2) return false;
            for (int teacher = FamilySeats.Father; teacher <= FamilySeats.Mother; teacher++)
            {
                if (!home.TryAttendTeaching(seat, teacher, exemplar)) continue;
                mentor = teacher;
                break;
            }
            if (mentor < 0) return false;
            var speaker = home.ReadPerson(mentor);
            var listener = home.ReadPerson(seat);
            uint[] heard = world.DeliverReferentPrompt(mentor, seat, $"Find the {followUp.Concept}.",
                speaker.X, speaker.Z, listener.X, listener.Z);
            if (heard.Length == 0) return true;
            bool selected = learner.State.Lexicon.TryChooseSpokenReferent(heard, candidates.ToArray(),
                out int chosen, out bool recognized, out float confidence);
            bool correct = selected && expected == chosen;
            if (followUp.ObserveAssessment(world.DayIndex, exemplar, correct))
            {
                learner.State.Library.AppendExperience($"lifetime:assessment:{followUp.Concept}", "Delayed referent assessment",
                    $"mentor {mentor}, candidates {candidates.Count}, recognized {recognized}, correct {correct}",
                    confidence, world.TickCount, "lifetime-delayed-assessment");
                DelayedChecks++;
            }
            return true;
        }

        internal static bool TryConcept(int item, out string word, out SensoryFeatureCue cue)
        {
            // Perceptual approximations of the existing household materials in the headless reference.
            (word, cue) = item switch
            {
                0 => ("card", new SensoryFeatureCue(.89f, .79f, .33f, .18f, .13f)),
                1 => ("ball", new SensoryFeatureCue(.81f, .31f, .18f, .26f, .92f)),
                2 => ("block", new SensoryFeatureCue(.46f, .32f, .20f, .35f, .12f)),
                3 => ("box", new SensoryFeatureCue(.23f, .35f, .78f, .68f, .10f)),
                _ => ("", default)
            };
            return word.Length > 0;
        }

        internal void Write(BinaryWriter writer)
        {
            writer.Write(_observedThrough);
            foreach (int witness in _pendingWitness) writer.Write(witness);
            writer.Write(EducationWindows);
            writer.Write(WitnessedOpportunities);
            writer.Write(GroundedLessons);
            writer.Write(DelayedChecks);
            foreach (int day in _lastConsolidatedDay) writer.Write(day);
            foreach (int witness in _revisitWitness) writer.Write(witness);
        }

        internal static LifetimeDevelopment Read(BinaryReader reader, HouseholdLife home, bool storedSleep, bool storedRevisit)
        {
            var state = new LifetimeDevelopment { _observedThrough = reader.ReadInt32() };
            for (int i = 0; i < state._pendingWitness.Length; i++) state._pendingWitness[i] = reader.ReadInt32();
            state.EducationWindows = reader.ReadInt32();
            state.WitnessedOpportunities = reader.ReadInt32();
            state.GroundedLessons = reader.ReadInt32();
            state.DelayedChecks = reader.ReadInt32();
            if (storedSleep)
                for (int i = 0; i < state._lastConsolidatedDay.Length; i++) state._lastConsolidatedDay[i] = reader.ReadInt32();
            if (storedRevisit)
                for (int i = 0; i < state._revisitWitness.Length; i++) state._revisitWitness[i] = reader.ReadInt32();
            if (home == null || state._observedThrough < 0 || state._observedThrough > home.ExperienceCount ||
                Array.Exists(state._pendingWitness, index => index < -1 || index >= state._observedThrough) ||
                Array.Exists(state._revisitWitness, index => index < -1 || index >= state._observedThrough))
                throw new InvalidDataException("Invalid lifetime evidence cursor.");
            return state;
        }
    }

    public sealed partial class WorldSimulation
    {
        public LifetimeDevelopment Lifetime { get; private set; }

        public LifetimeDevelopment EnableLifetimeDevelopment()
        {
            if (Home == null) throw new InvalidOperationException("The lifetime reference requires a household.");
            return Lifetime ??= new LifetimeDevelopment();
        }

        public int AdvanceLifetime(int targetDay, int maxTicks, double milliseconds = 100d)
        {
            if (Lifetime == null) throw new InvalidOperationException("Enable lifetime development first.");
            if (maxTicks <= 0 || !double.IsFinite(milliseconds) || milliseconds <= 0d)
                throw new ArgumentOutOfRangeException(nameof(maxTicks));
            var timer = Stopwatch.StartNew();
            int start = TickCount;
            while (DayIndex < targetDay && TickCount - start < maxTicks &&
                (TickCount == start || timer.Elapsed.TotalMilliseconds < milliseconds))
            {
                int before = TickCount;
                Tick();
                if (TickCount == before) break;
            }
            return TickCount - start;
        }
    }
}
