using System;
using System.Collections.Generic;
using System.Diagnostics;
using DreamMachine.Affect;
using DreamMachine.Audio;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Elements;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Physiology;
using DreamMachine.Social;
using DreamMachine.Util;
using DreamMachine.Wetware;
using DreamMachine.World;

namespace DreamMachine.Sim
{
    public enum QualityPreset
    {
        Phone = 0,
        Laptop = 1,
        Beefy = 2
    }

    public enum LifeStage
    {
        Newborn = 0,
        Toddler = 1,
        Child = 2,
        Teen = 3,
        Adult = 4
    }

    public struct MentorPhysicalSnapshot
    {
        public bool Valid;
        public float PosX, PosY, PosZ, YawDeg;
        public int BedPhase;
        public float SleepReclineWeight, SeatedWeight;
        public bool Seated, Sleeping;
        public int SeatItem;
    }

    public sealed class SimProfile
    {
        public float PhysiologyMs;
        public float ElementsMs;
        public float LearningMs;
        public float OtherMs;
        public int Ticks;
        public float TicksPerSecond;
        public float AchievedScale;
    }

    /// <summary>
    /// One fixed-step tick of the whole household.
    /// Fast-forward calls this same method. It never coarsens the step.
    /// </summary>
    public sealed partial class WorldSimulation
    {
        public const float Dt = 0.05f;
        public const float DayLength = 52f;
        public const float AwakeLength = 36f;
        public const float HalfExtent = 8f;
        const int LearnEvery = 24;
        const int PerceiveEvery = 16;

        public int TickCount;
        public float SimSeconds;
        public int GridSize;
        public QualityPreset Preset;
        public ElementGrid Elements;
        public PopulationConfig Population;
        public readonly List<SimChild> Children = new List<SimChild>();
        public readonly List<PhysiologySample> PhysiologyLog = new List<PhysiologySample>();
        public HouseholdLife Home { get; private set; }
        public HouseholdSkeleton Skeleton { get; private set; }
        public readonly HouseholdConversation Conversation = new HouseholdConversation();
        public readonly OlfactoryField Scents = new OlfactoryField();
        int _nativeCaregiverScentSeats;
        public readonly CaregiverNeeds Care = new CaregiverNeeds();
        public readonly InfantState[] Infants = { new InfantState(), new InfantState() };
        public readonly LearningProfile[] LearnerProfiles = new LearningProfile[2];
        public long CoordinateMilliseconds => (long)TickCount * 50L;
        public readonly ParallelCognitiveExecutor ParallelExecutor =
            new ParallelCognitiveExecutor();
        public readonly AdaptiveSimulationScheduler Scheduler =
            new AdaptiveSimulationScheduler();
        public readonly DayNightPacingController DayNightPacing =
            new DayNightPacingController();
        public readonly Dictionary<string, DreamMachine.Vision.MultimodalDreamSequence> LastDreamSequences =
            new Dictionary<string, DreamMachine.Vision.MultimodalDreamSequence>(StringComparer.Ordinal);
        public readonly DreamMachine.Universe.CulturalArchive CultureArchive = new DreamMachine.Universe.CulturalArchive();
        public readonly DreamMachine.Development.LegacyArchive LegacyArchive = new DreamMachine.Development.LegacyArchive();
        public readonly DreamMachine.Development.CanonEventManager CanonEvents = new DreamMachine.Development.CanonEventManager();
        public readonly DreamMachine.Audio.MusicalEnvironment MusicEnvironment = new DreamMachine.Audio.MusicalEnvironment();
        public readonly Dictionary<string, DreamMachine.Audio.MusicalPerceptionState> MusicPerception =
            new Dictionary<string, DreamMachine.Audio.MusicalPerceptionState>(StringComparer.Ordinal);
        readonly HashSet<string> _individuallySleeping = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, (float Cultural, float Social, long ExpiresMs)> _liveMusicMod =
            new Dictionary<string, (float, float, long)>(StringComparer.Ordinal);
        float[] _acousticScratch;
        public readonly MentorTeachingMemory[] TeachingMemory =
        {
            new MentorTeachingMemory(), new MentorTeachingMemory(),
            new MentorTeachingMemory(), new MentorTeachingMemory()
        };
        public readonly ActiveLessonSession[] ActiveLessons =
        {
            new ActiveLessonSession(), new ActiveLessonSession()
        };
        public readonly MentorPhysicalSnapshot[] MentorSnapshots = new MentorPhysicalSnapshot[2];
        readonly float[] _parentA = new float[10];
        readonly float[] _parentB = new float[10];
        readonly float[] _wetIn = new float[4];
        int _lastLoggedDay = -1;

        public bool EnableHouseholdLife()
        {
            if (!Population.IsHousehold || Population.People.Count != 4 || Population.Find("father") == null ||
                Population.Find("mother") == null || Find("son") == null || Find("daughter") == null) return false;
            if (Home == null) Home = new HouseholdLife(this);
            return true;
        }

        public float ActiveAwakeLength => DayNightPacing.Enabled ? DayNightPacing.Config.SafeDaySeconds : AwakeLength;
        public float ActiveDayLength => DayNightPacing.Enabled ? DayNightPacing.Config.SafeDaySeconds + DayNightPacing.Config.BaseNightSeconds() : DayLength;

        public void ConfigureDayNightPacing(DayNightPacingConfig config, bool enableCustomCycle = true)
            => DayNightPacing.Configure(config, enableCustomCycle);

        public bool IsNight
        {
            get { return DayNightPacing.Enabled ? DayNightPacing.IsNight : (SimSeconds % DayLength) >= AwakeLength; }
        }

        public int DayIndex
        {
            get { return DayNightPacing.Enabled ? DayNightPacing.DayIndex : (int)(SimSeconds / DayLength); }
        }

        public float MinAgeDays()
        {
            float age = 999f;
            for (int i = 0; i < Children.Count; i++)
            {
                if (Children[i].Body.AgeDays < age) age = Children[i].Body.AgeDays;
            }
            return Children.Count == 0 ? 0f : age;
        }

        public static float AgeOf(LifeStage stage)
        {
            if (stage == LifeStage.Toddler) return 0.2f;
            if (stage == LifeStage.Child) return 1f;
            if (stage == LifeStage.Teen) return 3f;
            if (stage == LifeStage.Adult) return HumanoidAnatomy.AdultAgeDays;
            return 0f;
        }

        public static float AnatomyAge(float chronologicalDays) =>
            HumanoidAnatomy.SleepAge(chronologicalDays, AwakeLength / DayLength);

        public static int GridFor(QualityPreset preset)
        {
            if (preset == QualityPreset.Beefy) return 24;
            if (preset == QualityPreset.Laptop) return 16;
            return 12;
        }

        public static WorldSimulation Create(PopulationConfig population, QualityPreset preset, int worldSeed)
            => Create(population, preset, worldSeed, null);

        public static WorldSimulation Create(PopulationConfig population, QualityPreset preset, int worldSeed,
            Func<PersonSpec, AgentPersistentState> restore)
        {
            var world = new WorldSimulation();
            world.Population = population;
            world.Preset = preset;
            world.GridSize = GridFor(preset);
            world.Elements = ElementGrid.CreateNursery(world.GridSize, world.GridSize, worldSeed);
            List<PersonSpec> babies = population.Babies();
            for (int i = 0; i < babies.Count; i++)
            {
                PersonSpec spec = babies[i];
                var child = new SimChild();
                child.Spec = spec;
                AgentPersistentState saved = restore?.Invoke(spec);
                if (saved != null && (saved.AgentId != spec.Id || saved.BirthSeed != spec.BirthSeed))
                    throw new System.IO.InvalidDataException("Save identity or birth seed does not match " + spec.Id + ".");
                BindChildState(child, saved ?? AgentPersistentState.CreateNew(spec));
                child.X = spec.Id == "daughter" ? 0.7f : -0.7f;
                child.Z = 0.4f;
                world.Children.Add(child);
            }
            for (int i = 0; i < world.Infants.Length; i++)
            {
                world.Infants[i] = i < world.Children.Count ? world.Children[i].State.Infant : new InfantState();
                int seed = i < world.Children.Count ? world.Children[i].Spec.BirthSeed : (101 + i);
                world.LearnerProfiles[i] = LearningProfile.FromBirthSeed(seed);
            }
            world.Skeleton = HouseholdSkeleton.For(world);
            world.Scents.SetEmitter(0, ScentSignature.CaregiverA, -1.2f, 1.4f, 0.75f, 3.2f);
            world.Scents.SetEmitter(1, ScentSignature.CaregiverB, 0.8f, 1.5f, 0.78f, 3.2f);
            world.Scents.SetEmitter(2, ScentSignature.Bedding, 0f, 1.44f, 0.65f, 2.4f);
            world.Scents.SetEmitter(3, ScentSignature.WarmFood, 0.55f, 3.05f, 0.60f, 2.5f);
            world.Scents.SetEmitter(4, ScentSignature.Soap, -1.6f, 0.6f, 0.50f, 2.0f);
            return world;
        }

        static void BindChildState(SimChild child, AgentPersistentState state)
        {
            child.State = state;
            child.Body = state.Physiology;
            child.Mind = new AgentMind(child.Spec.BirthSeed, MindCondition.Full) { Library = state.Library };
            child.Wetware = new HebbianWetware(4, 3, child.Spec.BirthSeed);
            state.Walker.RecordRolloutRom = false;
            if (state.Infant == null)
            {
                state.Infant = new InfantState();
                state.Infant.Reset();
            }
        }

        public SimChild ResetChild(string id)
        {
            SimChild child = Find(id);
            if (child == null) return null;
            if (PhysicalPractice?.Active == true && PhysicalPractice.Individual == id)
                throw new InvalidOperationException("Return the learner to Living before resetting.");
            if (Home?.BallIntent is BallTransferIntent intent && Home.PersonId(intent.Actor) == id)
                throw new InvalidOperationException("Finish the live ball transfer before resetting.");
            var practiceMemory = PhysicalPractice?.Individual == id ? child.State.Library : null;
            var ballMemory = Home?.BallManaged == true ? child.State.Library : null;
            BindChildState(child, AgentPersistentState.CreateNew(child.Spec));
            if (practiceMemory != null)
                foreach (var attempt in PhysicalPractice.Records)
                {
                    var record = practiceMemory.GetOrNull(attempt.MemoryId);
                    child.State.Library.RecordExperience(record.Id, record.Statement, record.Appendices[0].Evidence, attempt.End);
                }
            if (ballMemory != null)
                foreach (var record in ballMemory.All())
                    if (record.Source == "firsthand-ball-transfer" || record.Source == "firsthand-ball-observation")
                        child.State.Library.RecordExperience(record.Id, record.Statement, record.Appendices[0].Evidence,
                            record.Appendices[0].Timestamp, record.Source);
            child.SawParentPour = false;
            int idx = id == "son" ? 0 : id == "daughter" ? 1 : -1;
            if (idx >= 0) Infants[idx] = child.State.Infant;
            child.State.Infant.Reset();
            Home?.ReplaceLearner(child);
            return child;
        }

        /// <summary>
        /// Records a genuine demonstrated functional milestone strictly from physical PhysX outcomes into
        /// Library III (append-only) and advances FamilyWalker / ProceduralMotor stage only when earned.
        /// </summary>
        public bool RecordFunctionalMilestone(string learnerId, string milestoneName, string evidence)
        {
            SimChild child = Find(learnerId);
            InfantState infant = GetInfantState(learnerId);
            if (child == null || infant == null || string.IsNullOrEmpty(milestoneName)) return false;

            child.State.Library.AppendExperience("milestone:" + milestoneName,
                $"{child.Spec.DisplayName} demonstrated {milestoneName} physically",
                evidence ?? "", 0.88f, TickCount, "firsthand-functional-milestone");
            child.State.Library.NoteIdea("hyp:next:" + milestoneName,
                $"Achieved {milestoneName}; build next balance & locomotion coordination through play",
                0.72f, TickCount, "library-II-developmental");
            child.State.BeliefsTried++;
            child.State.BeliefsCorrect++;
            child.State.Emotions.Excite(0.08f, -0.10f, 0.28f, -0.12f, 0f);

            int seat = learnerId == "son" ? FamilySeats.Son : learnerId == "daughter" ? FamilySeats.Daughter : -1;
            if (seat >= 0 && Skeleton != null)
            {
                MotorStage earned = infant.Milestones.HighestDemonstratedStage();
                Skeleton.Walkers[seat].AdvanceStageFromFunctionalMilestone(earned, child.Body.AgeDays);
                if (earned > Skeleton.Motors[seat].Stage)
                    Skeleton.Motors[seat].Practice(earned, 0.02f);
            }
            return true;
        }

        /// <summary>Records an active sensory observation (surroundings, caregiver, toy, self-limb) in Library III and Observations.</summary>
        public void RecordSensoryObservation(string learnerId, string targetId, string category, string appearance, bool recordInLibrary)
        {
            SimChild child = Find(learnerId);
            InfantState infant = GetInfantState(learnerId);
            if (child == null || infant == null) return;
            infant.Milestones.SensoryObservations++;
            child.State.Observations.Add(new DreamMachine.Vision.VisualObservation
            {
                ObjectId = targetId,
                Category = category,
                Appearance = appearance,
                Day = DayIndex,
                Trial = TickCount
            });
            while (child.State.Observations.Count > 64) child.State.Observations.RemoveAt(0);
            if (recordInLibrary)
            {
                child.State.Library.AppendExperience("sense:" + targetId,
                    $"{(infant.BeingHeld ? "While held, " : "")}noticed {targetId} ({appearance})",
                    $"tick={TickCount}, held={infant.BeingHeld}, posture={infant.PostureMode}",
                    0.65f, TickCount, "firsthand-sensory");
            }
        }

        /// <summary>Restores awake energy, clears fatigue, and renews curiosity across all learners upon waking.</summary>
        public void OnMorningWake()
        {
            for (int i = 0; i < Children.Count; i++)
            {
                SimChild child = Children[i];
                InfantState infant = GetInfantState(child.Spec.Id);
                infant?.OnMorningWake(child.Body, child.State.Emotions);
                child.State.Library.NoteIdea("wake:day" + (DayIndex + 1),
                    $"Woke energized on Day {DayIndex + 1}; ready to explore and practice from {infant?.PostureMode}",
                    infant != null ? infant.PersistentCuriosity : 0.6f, TickCount, "library-II-morning-curiosity");
            }
        }

        public InfantState GetInfantState(string learnerId)
        {
            if (learnerId == "son") return Infants[0];
            if (learnerId == "daughter") return Infants[1];
            return Find(learnerId)?.State?.Infant;
        }

        public InfantState GetInfantStateBySeat(int seat)
        {
            int idx = seat - FamilySeats.Son;
            return (uint)idx < (uint)Infants.Length ? Infants[idx] : null;
        }

        /// <summary>
        /// Records a firsthand lived caregiving experience in append-only Library III and Library II expectations.
        /// Caregiver familiarity and trust are earned strictly from lived relief, never hardcoded at birth.
        /// </summary>
        public float RecordCaregivingExperience(string learnerId, int caregiverSeat, string caregiverName,
            InfantNeedKind need, string careAction, float discomfortBefore, float discomfortAfter,
            bool heardVoice, bool heldWithHeadSupport, System.Numerics.Vector2? nativeLearnerPosition = null)
        {
            SimChild child = Find(learnerId);
            InfantState infant = GetInfantState(learnerId);
            if (child == null || infant == null) return 0f;
            if (string.IsNullOrEmpty(caregiverName))
                caregiverName = caregiverSeat == FamilySeats.Father ? "Merlin" : "Marie";

            float relief = infant.CompleteCareEpisode(caregiverSeat, discomfortBefore, discomfortAfter, heardVoice, heldWithHeadSupport);
            ScentSignature cgScent = caregiverSeat == FamilySeats.Father ? ScentSignature.CaregiverA : ScentSignature.CaregiverB;
            float scentX = nativeLearnerPosition?.X ?? child.X;
            float scentZ = nativeLearnerPosition?.Y ?? child.Z;
            float sampled = Scents.Sample(scentX, scentZ, cgScent, Skeleton != null ? Skeleton.Occlusion : null,
                child.State.Attachment.HabituationOf(cgScent));
            if (relief > 0.02f && sampled >= OlfactoryField.DetectionThreshold)
                child.State.Attachment.RecordScentComfortAssociation(cgScent, sampled, relief, child.Body.Oxytocin);
            string cgKey = caregiverName.ToLowerInvariant();
            float fam = (uint)caregiverSeat < 2u ? infant.CaregiverFamiliarity[caregiverSeat] : 0f;
            float trust = (uint)caregiverSeat < 2u ? infant.CaregiverTrust[caregiverSeat] : 0f;
            string needName = need == InfantNeedKind.None ? "comfort" : need.ToString().ToLowerInvariant();

            // Library II: expectation linking distress/vocalizing -> caregiver response.
            child.State.Library.NoteIdea("hyp:care:response",
                $"When expressing {needName}, {caregiverName} responds with {careAction} (assoc {infant.CryToCareAssociation:0.00})",
                Math.Min(0.95f, 0.25f + infant.CryToCareAssociation * 0.65f), TickCount, "library-II-interpersonal");

            // Library III: strictly append-only firsthand interpersonal records (caregiver voice/touch/warmth, relief, trust).
            string evidence = $"tick={TickCount}, caregiver={caregiverName}, need={needName}, action={careAction}, "
                + $"discomfort={discomfortBefore:0.00}->{discomfortAfter:0.00}, relief={relief:0.00}, voice={heardVoice}, headSupport={heldWithHeadSupport}";
            child.State.Library.AppendExperience("care:caregiver:" + cgKey,
                $"{caregiverName} provided {careAction} with warmth, touch{(heardVoice ? ", and voice" : "")} (headSupport={heldWithHeadSupport})",
                evidence, Math.Min(1f, 0.35f + fam * 0.65f), TickCount, "firsthand-caregiving");
            child.State.Library.AppendExperience("care:relief:" + needName,
                $"Vocal/physical {needName} signal led to {careAction} and relief ({discomfortBefore:0.00} -> {discomfortAfter:0.00})",
                evidence, Math.Min(1f, 0.30f + relief * 1.2f), TickCount, "firsthand-caregiving");
            child.State.Library.AppendExperience("care:trust:" + cgKey,
                $"Earned familiarity {fam:0.00} and trust {trust:0.00} with {caregiverName} after {infant.CaregiverResponseCount[caregiverSeat]} care responses",
                evidence, Math.Min(1f, 0.25f + trust * 0.75f), TickCount, "firsthand-caregiving");

            child.State.BeliefsTried++;
            if (relief > 0.05f && heldWithHeadSupport) child.State.BeliefsCorrect++;

            if (relief > 0.04f)
                child.State.Emotions.Excite(0.03f, -0.15f, 0.24f, -0.18f, -0.05f);

            child.State.Observations.Add(new DreamMachine.Vision.VisualObservation
            {
                ObjectId = caregiverName,
                Category = "caregiving:" + careAction,
                Appearance = relief > 0.08f ? "comforted" : "attended",
                Day = DayIndex,
                Trial = TickCount
            });
            while (child.State.Observations.Count > 64) child.State.Observations.RemoveAt(0);

            int seat = learnerId == "son" ? FamilySeats.Son : learnerId == "daughter" ? FamilySeats.Daughter : -1;
            if (seat >= 0 && Skeleton != null)
            {
                Skeleton.Memory.Minds[seat].Record(seat, 10 + caregiverSeat, TickCount, Math.Min(1f, 0.3f + relief), (byte)(relief > 0.08f ? 1 : 0), DayIndex);
                Skeleton.Memory.Minds[seat].Habits.Learn(20 + (int)need, relief > 0.08f ? 1 : 0, 0.25f + relief * 0.4f);
            }

            infant.CurrentIntention.ActualResult = $"{caregiverName} {careAction} (discomfort {discomfortBefore:0.00} -> {discomfortAfter:0.00})";
            return relief;
        }

        public SimChild Find(string id)
        {
            for (int i = 0; i < Children.Count; i++)
            {
                if (Children[i].Spec.Id == id) return Children[i];
            }
            return null;
        }

        /// <summary>
        /// Feeds a real measured physical outcome from Unity PhysX back into the learner's Three Libraries,
        /// procedural motor skill, emotions, and walker progression. Never copies parent weights or controllers.
        /// </summary>
        public float ReadGripAdaptation(string learnerId, HouseholdBody objectId) =>
            Find(learnerId)?.State.Library.GetOrNull($"grip-pressure:{objectId}")?.Confidence ?? 0f;

        public void ObserveVisitorSpeech(in SpeechUtterance utterance, int visitorId, int learnerSeat,
            float speakerX, float speakerZ, float listenerX, float listenerZ)
        {
            if (Skeleton == null || visitorId <= 0 || learnerSeat < FamilySeats.Son || learnerSeat >= FamilySeats.Count ||
                utterance.SpeakerSeat != FamilySeats.Count || utterance.Phonemes == null || utterance.Phonemes.Length == 0)
                return;
            var visit = Skeleton.Visit;
            if (visit.VisitorNameId != visitorId || !visit.ParentGreeted || utterance.Tick < visit.ArriveTick ||
                SimSeconds < utterance.StartSimSeconds || SimSeconds >= utterance.StartSimSeconds + utterance.DurationSec)
                return;
            SimChild learner = Find(FamilySeats.Keys[learnerSeat]);
            if (learner == null) return;

            string experience = $"visitor:{visitorId}:visit:{visit.ArriveTick}";
            if (learner.State.Library.GetOrNull(experience) != null) return;
            const float hearingThreshold = .12f;
            float level = Conversation.DeliverToLearnerEars(utterance, Skeleton.Ears[learnerSeat],
                Skeleton.Occlusion, speakerX, speakerZ, listenerX, listenerZ, hearingThreshold);
            if (level < hearingThreshold) return;

            string person = $"visitor:{visitorId}:heard";
            var previous = learner.State.Library.GetOrNull(person);
            int? previousTick = previous == null ? null : previous.Appendices[previous.Appendices.Count - 1].Timestamp;
            string evidence = FormattableString.Invariant(
                $"heardLevel={level:F3}, utterance={utterance.SequenceId}, episode={experience}, previousHeardAt={previousTick}");
            learner.State.Library.AppendExperience(experience, "Heard the neighbor during a visit",
                evidence, level, TickCount, "native-visitor-episode");
            learner.State.Library.AppendExperience(person, "Heard the neighbor",
                evidence, level, TickCount, "native-visitor-speech");
        }

        /// <summary>
        /// Emits a spoken utterance, routes acoustic phonemes through <see cref="GridOcclusion"/> to listeners,
        /// and updates grounded lexicon associations strictly from perceptual feature cues under joint attention.
        /// </summary>
        public SpeechUtterance SpeakHouseholdUtterance(int speakerSeat, int listenerSeat, UtteranceKind kind,
            SpeechProsody prosody, string text, SensoryFeatureCue? attendedCue = null,
            SensoryFeatureCue[] distractors = null, float speakerX = 0f, float speakerZ = 0f,
            float listenerX = 0f, float listenerZ = 0f, bool hasJointAttention = true, float loudness = 0.62f) =>
            SpeakHouseholdUtterance(speakerSeat, listenerSeat, kind, prosody, text, attendedCue, distractors,
                speakerX, speakerZ, listenerX, listenerZ, hasJointAttention, loudness, out _);

        public uint[] DeliverReferentPrompt(int speakerSeat, int listenerSeat, string wording,
            float speakerX, float speakerZ, float listenerX, float listenerZ)
        {
            if (speakerSeat < FamilySeats.Father || speakerSeat > FamilySeats.Mother ||
                listenerSeat < FamilySeats.Son || listenerSeat >= FamilySeats.Count || Skeleton == null)
                return Array.Empty<uint>();
            var utterance = SpeakHouseholdUtterance(speakerSeat, listenerSeat, UtteranceKind.MentorToLearner,
                SpeechProsody.Calm, wording, null, null, speakerX, speakerZ, listenerX, listenerZ,
                false, .62f, out float hearing);
            return hearing >= .25f ? PhonemeWordCodec.SegmentAcousticWords(utterance.Phonemes) : Array.Empty<uint>();
        }

        SpeechUtterance SpeakHouseholdUtterance(int speakerSeat, int listenerSeat, UtteranceKind kind,
            SpeechProsody prosody, string text, SensoryFeatureCue? attendedCue, SensoryFeatureCue[] distractors,
            float speakerX, float speakerZ, float listenerX, float listenerZ, bool hasJointAttention,
            float loudness, out float addressedLearnerHearing)
        {
            addressedLearnerHearing = 0f;
            SpeechUtterance utt = Conversation.Emit(TickCount, SimSeconds, speakerSeat, listenerSeat, kind, prosody, text, loudness);
            if (Skeleton != null) Skeleton.LastLine = utt.Text;

            int firstLearner = listenerSeat >= FamilySeats.Son ? listenerSeat : FamilySeats.Son;
            int lastLearner = listenerSeat >= FamilySeats.Son ? listenerSeat : FamilySeats.Daughter;
            for (int seat = firstLearner; seat <= lastLearner; seat++)
            {
                if (seat < FamilySeats.Son || seat >= FamilySeats.Count) continue;
                float lx = listenerSeat == seat ? listenerX : (seat == FamilySeats.Son ? -0.44f : 0.44f);
                float lz = listenerSeat == seat ? listenerZ : 1.42f;
                float heardLevel = Skeleton != null
                    ? Conversation.DeliverToLearnerEars(utt, Skeleton.Ears[seat], Skeleton.Occlusion, speakerX, speakerZ, lx, lz)
                    : utt.Loudness;
                if (seat == listenerSeat) addressedLearnerHearing = heardLevel;

                if (attendedCue.HasValue && hasJointAttention && seat == listenerSeat)
                {
                    int childIdx = seat - FamilySeats.Son;
                    SimChild child = (uint)childIdx < (uint)Children.Count ? Children[childIdx] : Find(seat == FamilySeats.Son ? "son" : "daughter");
                    if (child != null)
                    {
                        var cue = attendedCue.Value;
                        foreach (var form in PhonemeWordCodec.SegmentAcousticForms(utt.Phonemes))
                        {
                            if (child.State.Lexicon.ObserveGroundedUtterance(TickCount, form.Signature, heardLevel, cue, true, distractors))
                                child.State.Expression.Practice(form.Signature, form.Tokens);
                        }
                    }
                }
            }
            return utt;
        }

        /// <summary>
        /// Evaluates an autonomous learner attempt from sensory-grounded progress and stability cost,
        /// adapting the learner's own bounded motor strategy without external milestone grants.
        /// </summary>
        public float RecordAutonomousLearnerOutcome(string learnerId, HouseholdBody objectId,
            ManipulationOutcome outcome, float perceivedProgress, float stabilityCost, float effortCost,
            bool isNovelObject)
        {
            SimChild child = Find(learnerId);
            if (child == null) return 0f;
            bool slipped = outcome == ManipulationOutcome.Slipped;
            bool succeeded = outcome is ManipulationOutcome.Lifted or ManipulationOutcome.Carried or
                ManipulationOutcome.Dropped or ManipulationOutcome.Thrown or
                ManipulationOutcome.Stacked or ManipulationOutcome.Opened;
            float score = child.State.Competence.EvaluateAndAdapt(TickCount, isNovelObject,
                perceivedProgress, stabilityCost, effortCost, slipped, succeeded,
                out _, out float predErr);
            child.State.Library.AppendExperience($"learn:attempt:{objectId}",
                $"Independent attempt on {objectId}: {outcome} (score={score:0.00})",
                FormattableString.Invariant($"tick={TickCount}, novel={isNovelObject}, prog={perceivedProgress:0.00}, stab={stabilityCost:0.00}, err={predErr:0.00}"),
                score, TickCount, "autonomous-self-evaluation");
            child.State.Library.NoteIdea($"learn:strategy:{objectId}",
                FormattableString.Invariant($"Policy offset grip={child.State.Competence.GripPressureOffset:+0.00;-0.00;0.00}, speed={child.State.Competence.ApproachSpeedScale:0.00}"),
                child.State.Competence.RollingCompetence, TickCount, "library-II-policy-adaptation");
            return score;
        }

        public void ApplyLearnerAccommodations(string learnerId, AccommodationFlags flags)
        {
            SimChild child = Find(learnerId);
            if (child == null) return;
            child.State.Development.ActiveAccommodations = flags;
            child.State.Library.AppendExperience("accomm:" + learnerId,
                $"Applied individualized accommodations: {flags}",
                $"tick={TickCount}, flags={(int)flags}",
                0.75f, TickCount, "adaptive-support");
        }

        public void RecordRoutineTransition(string learnerId, RoutineKind routine, bool advanceNotice)
        {
            SimChild child = Find(learnerId);
            if (child == null) return;
            child.State.Development.HandleRoutineTransition(routine, advanceNotice);
            child.State.Library.AppendExperience("routine:" + routine,
                $"Routine transition to {routine} (notice={advanceNotice})",
                FormattableString.Invariant($"tick={TickCount}, sensory={child.State.Development.SensoryLoad:0.00}, wellBeing={child.State.Development.WellBeing:0.00}"),
                child.State.Development.WellBeing, TickCount, "adaptive-routine");
        }

        void StepDevelopmentAndPlay(bool night)
        {
            if ((TickCount & 15) != 0 || Children.Count == 0) return;
            float ambientNoise = Conversation.TryGetActive(SimSeconds, out SpeechUtterance active)
                ? active.Loudness * 0.85f
                : 0.14f;
            bool recentComm = Conversation.TotalUtterances > 0 &&
                (SimSeconds - Conversation.LastUtterance.StartSimSeconds) <= 4.0f;

            for (int i = 0; i < Children.Count; i++)
            {
                SimChild child = Children[i];
                if (IsChildSleeping(child, night)) continue;
                InfantState infant = GetInfantState(child.Spec.Id);
                float cur = infant != null ? infant.PersistentCuriosity : child.State.Emotions.Curiosity;
                float en = child.Body.Energy;
                float sx = infant != null && infant.HasSavedPhysicalPose ? infant.LastPhysicalPosX : child.X;
                float sz = infant != null && infant.HasSavedPhysicalPose ? infant.LastPhysicalPosZ : child.Z;

                bool peerNear = false;
                bool sharing = false;
                bool sharedGoal = false;
                bool reciprocal = false;

                if (Children.Count > 1)
                {
                    SimChild peer = Children[i == 0 ? 1 : 0];
                    InfantState pInf = GetInfantState(peer.Spec.Id);
                    float px = pInf != null && pInf.HasSavedPhysicalPose ? pInf.LastPhysicalPosX : peer.X;
                    float pz = pInf != null && pInf.HasSavedPhysicalPose ? pInf.LastPhysicalPosZ : peer.Z;
                    float dx = sx - px;
                    float dz = sz - pz;
                    float distSq = dx * dx + dz * dz;
                    float trans = Skeleton != null && Skeleton.Occlusion != null
                        ? Skeleton.Occlusion.Transmission(new System.Numerics.Vector3(sx, 0.3f, sz),
                            new System.Numerics.Vector3(px, 0.3f, pz))
                        : 1f;
                    peerNear = distSq <= 1.85f * 1.85f && trans >= 0.50f;
                    if (peerNear && Home != null)
                    {
                        var selfAct = Home.ReadPerson(FamilySeats.Son + i);
                        var peerAct = Home.ReadPerson(FamilySeats.Son + (i == 0 ? 1 : 0));
                        sharing = selfAct.Activity == peerAct.Activity;
                        sharedGoal = sharing && selfAct.Activity == HomeActivity.Stack;
                        reciprocal = sharing && selfAct.Phase == HomePhase.Act && peerAct.Phase == HomePhase.Act;
                    }
                }

                child.State.Attachment.DecayHabituation(Dt * 16f);
                child.State.Development.StepRegulationAndPlay(TickCount, Dt * 16f, ambientNoise, 0.25f,
                    peerNear, sharing, sharedGoal, en, cur, null, false,
                    reciprocal, recentComm, PlayObservationProvenance.Autonomous);
            }
        }

        public void SyncCaregiverScentPosition(int caregiverSeat, float x, float z)
        {
            if (caregiverSeat != FamilySeats.Father && caregiverSeat != FamilySeats.Mother) return;
            _nativeCaregiverScentSeats |= 1 << caregiverSeat;
            SetCaregiverScentPosition(caregiverSeat, x, z);
        }

        void SetCaregiverScentPosition(int caregiverSeat, float x, float z)
        {
            if (caregiverSeat == FamilySeats.Father)
                Scents.SetEmitter(0, ScentSignature.CaregiverA, x, z, 0.75f, 3.2f);
            else if (caregiverSeat == FamilySeats.Mother)
                Scents.SetEmitter(1, ScentSignature.CaregiverB, x, z, 0.78f, 3.2f);
        }

        public void RecordAssistedLocomotionStep(string learnerId, float dt, bool loadedFoot, bool balanced,
            bool completedFootstep, LocomotorEvidenceSource source, float handSupportN, float rootLiftAbstractionN)
        {
            if (source != LocomotorEvidenceSource.ControlledNativePhysics ||
                !(handSupportN > 0.01f) || !(rootLiftAbstractionN >= 0f && rootLiftAbstractionN <= 0.01f))
                return;
            Find(learnerId)?.State.AssistedLocomotion.RecordAssistedStep(dt, loadedFoot, balanced, completedFootstep);
        }

        public void RecordHouseholdManipulation(string learnerId, HouseholdBody objectId,
            HouseholdManipulation result, int contacts)
        {
            var child = Find(learnerId);
            if (child == null || result == null || !result.Completed) return;
            var library = child.State.Library;
            string provenance = result.Initiation switch
            {
                ManipulationInitiation.SelfInitiated => "independent-learner-manipulation",
                ManipulationInitiation.MentorPrompted => "mentor-prompted-attempt",
                ManipulationInitiation.PeerPrompted => "peer-prompted-attempt",
                _ => "controlled-motor-execution"
            };
            library.AppendExperience($"grasp:{objectId}", $"{result.Intent}: {result.Outcome}",
                FormattableString.Invariant($"initiation={result.Initiation}, touches={contacts}, grasp={result.Grasped}, lift={result.LiftMetres:F3}m, carried={result.CarryMetres:F3}m, release={result.ReleaseSpeed:F3}m/s, impact={result.HadImpact}"),
                result.Grasped && result.LiftMetres >= HouseholdManipulation.LiftClearanceMetres ? .68f : .28f, TickCount, provenance);
            if (result.Outcome == ManipulationOutcome.Slipped)
            {
                float pressure = Math.Min(.24f, ReadGripAdaptation(learnerId, objectId) + .05f);
                library.AppendExperience($"grip-pressure:{objectId}", "This grasp slipped under load",
                    "Measured palm-to-object slip", pressure, TickCount, provenance);
            }
            else if (result.Outcome is ManipulationOutcome.Lifted or ManipulationOutcome.Carried or
                     ManipulationOutcome.Dropped or ManipulationOutcome.Thrown or
                     ManipulationOutcome.Stacked or ManipulationOutcome.Opened)
            {
                InfantState infant = GetInfantState(learnerId);
                if (infant != null)
                {
                    infant.MotorPrecision = Math.Min(1f, infant.MotorPrecision + .015f);
                    if (result.Initiation == ManipulationInitiation.SelfInitiated)
                    {
                        infant.Milestones.ReachGraspProgress = Math.Min(1f, infant.Milestones.ReachGraspProgress + .15f);
                        if (!infant.Milestones.ReachGrasp && infant.Milestones.ReachGraspProgress >= .85f)
                        {
                            infant.Milestones.ReachGrasp = true;
                            infant.Milestones.ReachGraspDay = DayIndex + 1;
                        }
                    }
                }
            }
        }

        public bool RecordPhysicalLearningOutcome(string learnerId, string skillKey, string targetLabel,
            float meanJointErrorRad, float targetDistanceM, bool stable, bool observedMentor, bool succeeded,
            float[] observedExternalPose = null)
        {
            SimChild child = Find(learnerId);
            if (child == null) return false;
            int seat = learnerId == "son" ? FamilySeats.Son : learnerId == "daughter" ? FamilySeats.Daughter : -1;
            if (!float.IsFinite(meanJointErrorRad) || meanJointErrorRad < 0f) meanJointErrorRad = 0f;
            if (meanJointErrorRad > 3.14f) meanJointErrorRad = 3.14f;
            if (!float.IsFinite(targetDistanceM) || targetDistanceM < 0f) targetDistanceM = 0f;

            // Library II: record the learner's pre-action motor/affordance hypothesis.
            string hypId = "hyp:" + skillKey;
            child.State.Library.NoteIdea(hypId,
                $"Attempt {skillKey} toward {targetLabel} (observed={observedMentor})",
                observedMentor ? 0.45f : 0.25f, TickCount, "library-II-hypothesis");

            // Perception of external mentor joint radians only (never parent weights/controllers).
            if (seat >= 0 && Skeleton != null && observedExternalPose != null)
                Skeleton.Motors[seat].Perceive(observedExternalPose);

            // Physical adaptation driven strictly by measured physical outcome.
            bool improved = false;
            if (seat >= 0 && Skeleton != null)
            {
                var walker = Skeleton.Walkers[seat];
                var motor = Skeleton.Motors[seat];
                float age = child.Body.AgeDays;
                improved = walker.RecordMeasuredPractice(age, meanJointErrorRad, stable, succeeded);
                MotorStage next = motor.Stage + 1;
                if (stable && next <= MotorStage.Walk)
                    motor.Practice(next, meanJointErrorRad);
                Skeleton.Memory.Minds[seat].Record(seat, 1 + (Math.Abs(skillKey.GetHashCode()) & 7),
                    TickCount, succeeded ? 0.65f : 0.25f, (byte)(succeeded ? 1 : 0), DayIndex);
                Skeleton.Memory.Minds[seat].Habits.Learn((int)walker.Stage + 1, succeeded ? 1 : 0, succeeded ? 0.25f : 0.05f);
            }

            // Library III: strictly append-only belief & firsthand sensory outcome.
            float accuracy = 1f - Math.Min(1f, meanJointErrorRad / 1.2f);
            string summary = succeeded
                ? $"stable physical {skillKey} on {targetLabel} (err {meanJointErrorRad:0.00} rad, dist {targetDistanceM:0.00} m)"
                : $"exploratory {skillKey} on {targetLabel} (err {meanJointErrorRad:0.00} rad, stable={stable})";
            string evidence = $"tick={TickCount}, err={meanJointErrorRad:0.000}rad, dist={targetDistanceM:0.00}m, stable={stable}, observed={observedMentor}, improved={improved}";
            child.State.Library.Observe("affordance:" + skillKey, harmful: !succeeded && !stable, TickCount, evidence, "unity-physx-feedback");
            child.State.Library.AppendExperience("skill:" + skillKey, summary, evidence, accuracy, TickCount, "unity-physx-feedback");
            child.State.BeliefsTried++;
            if (succeeded) child.State.BeliefsCorrect++;

            // Emotions & muscle memory reflect actual physical feedback.
            if (succeeded || improved)
                child.State.Emotions.Excite(0.02f, 0f, 0.14f, -0.05f, 0.02f);
            else
                child.State.Emotions.Excite(0.06f, 0.04f, 0f, stable ? 0f : 0.05f, 0.02f);
            child.State.Observations.Add(new DreamMachine.Vision.VisualObservation
            {
                ObjectId = targetLabel,
                Category = skillKey,
                Appearance = succeeded ? "improved" : "attempt",
                Day = DayIndex,
                Trial = TickCount
            });
            while (child.State.Observations.Count > 64) child.State.Observations.RemoveAt(0);
            return improved;
        }

        /// <summary>
        /// Runs overnight sleep consolidation: replays firsthand lived outcomes into Library II dream hypotheses,
        /// tightens learner exploration noise for next-day retention, and appends a Library III consolidation record.
        /// </summary>
        public void ConsolidateNightLearning()
        {
            for (int i = 0; i < Children.Count; i++)
            {
                ConsolidateChildNight(Children[i]);
            }
        }

        public void SetIndividualSleeping(string agentId, bool sleeping)
        {
            if (string.IsNullOrEmpty(agentId)) return;
            if (sleeping) _individuallySleeping.Add(agentId);
            else _individuallySleeping.Remove(agentId);
        }

        public bool IsIndividualSleeping(string agentId)
            => !string.IsNullOrEmpty(agentId) && _individuallySleeping.Contains(agentId);

        bool IsChildSleeping(SimChild child, bool globalNight)
            => globalNight || (child?.Spec != null && _individuallySleeping.Contains(child.Spec.Id));

        public bool ConsolidateIndividualNight(string agentId)
        {
            SimChild child = Find(agentId);
            if (child == null) return false;
            ConsolidateChildNight(child);
            return true;
        }

        void ConsolidateChildNight(SimChild child)
        {
            {
                int seat = child.Spec.Id == "son" ? FamilySeats.Son : child.Spec.Id == "daughter" ? FamilySeats.Daughter : -1;
                int attempts = 0;
                int successes = 0;
                float lastErr = 0f;
                string stageName = "Lie";
                if (seat >= 0 && Skeleton != null)
                {
                    var walker = Skeleton.Walkers[seat];
                    walker.ApplyOvernightConsolidation();
                    attempts = walker.PhysicalAttempts;
                    successes = walker.PhysicalSuccesses;
                    lastErr = walker.LastAttemptError;
                    stageName = walker.Stage.ToString();
                    Skeleton.Memory.Minds[seat].Sleep(DayIndex);
                }
                DreamMachine.Vision.DreamRecombinator.ReconstructAtNight(
                    child.State.Observations, child.State.Library, DayIndex + 1, TickCount);
                child.State.ReachModel?.Consolidate(child.State.Library, DayIndex + 1, TickCount);
                string dreamId = "dream:consolidated:day" + (DayIndex + 1);
                child.State.Library.NoteIdea(dreamId,
                    $"Consolidated Day {DayIndex + 1} practice ({successes}/{attempts} physical successes, stage {stageName})",
                    attempts > 0 ? 0.65f : 0.20f, TickCount, "library-II-night-consolidation");
                child.State.Library.AppendExperience("sleep:consolidation",
                    $"Day {DayIndex + 1} consolidated: stage {stageName}, latest err {lastErr:0.00} rad",
                    $"day={DayIndex + 1}, attempts={attempts}, successes={successes}, err={lastErr:0.000}rad",
                    attempts > 0 ? Math.Min(1f, 0.4f + 0.1f * successes) : 0.2f,
                    TickCount, "overnight-consolidation");

                // Reinforce earned caregiver associations during overnight dream consolidation (only when lived care occurred).
                InfantState infant = GetInfantState(child.Spec.Id);
                if (infant != null && infant.CareEpisodesReceived > 0)
                {
                    float bestTrust = Math.Max(infant.CaregiverTrust[0], infant.CaregiverTrust[1]);
                    string trustedName = infant.CaregiverTrust[0] >= infant.CaregiverTrust[1] ? "Merlin" : "Marie";
                    child.State.Library.NoteIdea("dream:care:day" + (DayIndex + 1),
                        $"Dream replay reinforced {infant.CareEpisodesReceived} caregiving episodes; primary comfort from {trustedName} (trust {bestTrust:0.00})",
                        Math.Min(0.95f, 0.35f + bestTrust * 0.6f), TickCount, "library-II-night-consolidation");
                    child.State.Library.AppendExperience("care:consolidation",
                        $"Overnight replay consolidated caregiving trust (Merlin={infant.CaregiverTrust[0]:0.00}, Marie={infant.CaregiverTrust[1]:0.00}, cryAssoc={infant.CryToCareAssociation:0.00})",
                        $"day={DayIndex + 1}, episodes={infant.CareEpisodesReceived}, trustM={infant.CaregiverTrust[0]:0.00}, trustMa={infant.CaregiverTrust[1]:0.00}",
                        Math.Min(1f, 0.35f + bestTrust * 0.65f), TickCount, "overnight-consolidation");
                }

                if (HouseholdOutingDirector.HasDayMemory(child.State.Library, DayIndex))
                {
                    var trip = child.State.Library.GetOrNull(HouseholdOutingDirector.MemoryId("return", DayIndex))
                        ?? child.State.Library.GetOrNull(HouseholdOutingDirector.MemoryId("playground", DayIndex))
                        ?? child.State.Library.GetOrNull(HouseholdOutingDirector.MemoryId("store", DayIndex))
                        ?? child.State.Library.GetOrNull(HouseholdOutingDirector.MemoryId("street", DayIndex));
                    if (trip != null && (Skeleton?.Outing == null || Skeleton.Outing.DreamConsolidationEnabled))
                    {
                        bool loop = Skeleton?.Outing != null && Skeleton.Outing.TraceCanvas.Length > 0;
                        string alt = loop ? Skeleton.Outing.TraceLibraryII : "";
                        child.State.Library.NoteIdea("dream:outing:day" + (DayIndex + 1),
                            loop
                                ? "Dream replay of canvas " + trip.Id + ". Reconsidered " + alt + " " + trip.Statement
                                : "Dream replay of the outing. " + trip.Statement,
                            0.45f, TickCount, "library-II-outing-replay");
                        if (loop) Skeleton.Outing.NoteDreamReplay(trip.Id, alt);
                    }
                }

                // Consolidate acquired grounded words into Library II / III without granting unverified post-sleep retention.
                var words = child.State.Lexicon.ConsolidateOvernight(TickCount);
                var acousticHints = new List<string>(words.Count);
                PersonalLinguisticAtlas atlas = child.State.EnsureLinguisticAtlas();
                for (int w = 0; w < words.Count; w++)
                {
                    var word = words[w];
                    string label = "sig_" + word.PhonemeSignature.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    acousticHints.Add(label);
                    child.State.Library.NoteIdea($"hyp:word:{word.PhonemeSignature}",
                        $"Rehearsed acoustic pattern sig={word.PhonemeSignature} co={word.CoOccurrences}",
                        word.EvidenceWeight, TickCount, "library-II-language-replay");
                    child.State.Library.AppendExperience($"lang:grounded:{word.PhonemeSignature}",
                        $"Grounded acoustic-feature cluster sig={word.PhonemeSignature} (co={word.CoOccurrences}, spec={word.Specificity:0.00})",
                        FormattableString.Invariant($"day={DayIndex + 1}, round={word.Prototype.Roundness:0.00}, ev={word.EvidenceWeight:0.00}"),
                        word.EvidenceWeight * word.Specificity, TickCount, "grounded-language-consolidation");

                    atlas.ObserveWordOrUnit(
                        unitId: "word:" + label,
                        label: label,
                        kind: LinguisticUnitKind.Word,
                        contextTag: "sleep-consolidation",
                        meaningKey: label,
                        multimodalCueSummary: FormattableString.Invariant($"sig={word.PhonemeSignature}; round={word.Prototype.Roundness:0.00}"),
                        verifiedGroundedOutcome: false,
                        emotionalValence: child.State.Emotions != null ? child.State.Emotions.Valence : 0f,
                        provenance: ExperienceOrigin.Lived,
                        timestampMs: CoordinateMilliseconds,
                        linkedL3Id: $"lang:grounded:{word.PhonemeSignature}");
                }

                // Automatically record a persistent dream episode in the individual's DreamArchive.
                var dreamPossibilities = new List<string>();
                if (child.State.Navigation != null)
                {
                    var traces = child.State.Navigation.RecentTraces;
                    for (int t = Math.Max(0, traces.Count - 3); t < traces.Count; t++)
                        dreamPossibilities.Add("nav:" + traces[t].Sequence + ":item=" + traces[t].ExecutedItem);
                }
                dreamPossibilities.Add(dreamId);

                float sleepPressure = child.Body != null
                    ? Math.Clamp(child.Body.Melatonin * 0.6f + (1f - child.Body.Energy) * 0.4f, 0f, 1f)
                    : 0.7f;
                if (child.State.MentalCanvas != null || child.State.ExperienceQueue != null || child.State.Callosum != null)
                {
                    if (child.State.ExperienceQueue != null)
                    {
                        child.State.ExperienceQueue.Enqueue(
                            CoordinateMilliseconds,
                            ExperienceItemKind.DreamTask,
                            CanvasSourceKind.Dream,
                            dreamId + ": " + string.Join("; ", dreamPossibilities),
                            dreamId,
                            0.85f, 0.45f, 0.75f, 0.40f, sleepPressure, 0f, "dream", "consolidation");
                    }
                    LastDreamSequences[child.Spec.Id] = DreamMachine.Vision.MultimodalDreamBuilder.ConstructDreamSequence(
                        child.State,
                        day: DayIndex + 1,
                        simMs: CoordinateMilliseconds,
                        allowFragmentation: false,
                        renderConfig: null,
                        recordIntoArchive: true);
                }
                else
                {
                    child.State.EnsureDreams().RecordSleepDreamEpisode(
                        child.State,
                        day: DayIndex + 1,
                        startMs: Math.Max(0L, CoordinateMilliseconds - 50L),
                        endMs: CoordinateMilliseconds,
                        sleepPressureAtOnset: sleepPressure,
                        possibilities: dreamPossibilities,
                        acousticFragments: acousticHints,
                        queueExternalRender: false);
                }
            }
        }

        /// <summary>
        /// Automatically scans a dream spool directory for completed external renders, validates
        /// SHA-256 checksums on disk, attaches results safely to the live individual's DreamArchive
        /// without replacing checkpoints, and cleans temporary .tmp staging files.
        /// </summary>
        public void ScanDreamSpoolDirectory(string spoolDirectory, out int attachedCount, out int rejectedCount)
        {
            attachedCount = 0;
            rejectedCount = 0;
            if (string.IsNullOrWhiteSpace(spoolDirectory) || !System.IO.Directory.Exists(spoolDirectory))
                return;

            string[] manifests = System.IO.Directory.GetFiles(spoolDirectory, "*.json", System.IO.SearchOption.AllDirectories);
            for (int i = 0; i < manifests.Length; i++)
            {
                string manifestPath = manifests[i];
                string fileName = System.IO.Path.GetFileName(manifestPath);
                if (!string.Equals(fileName, "completed.json", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(fileName, "manifest.json", StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    var d = MiniJson.AsObject(MiniJson.Parse(System.IO.File.ReadAllText(manifestPath)));
                    string ownerId = d.TryGetValue("ownerAgentId", out object oi) ? MiniJson.AsString(oi) : "";
                    string episodeId = d.TryGetValue("episodeId", out object ei) ? MiniJson.AsString(ei) : "";
                    string inputSha = d.TryGetValue("inputSha256", out object isha) ? MiniJson.AsString(isha) : "";
                    string outputSha = d.TryGetValue("outputSha256", out object osha) ? MiniJson.AsString(osha) : "";
                    string mediaPath = d.TryGetValue("mediaPath", out object mp) ? MiniJson.AsString(mp) : "";
                    string mediaKind = d.TryGetValue("mediaKind", out object mk) ? MiniJson.AsString(mk) : "video";
                    string backendName = d.TryGetValue("backendName", out object bn) ? MiniJson.AsString(bn) : "LTX-Local";
                    string modelVer = d.TryGetValue("modelVersion", out object mv) ? MiniJson.AsString(mv) : "ltx-v1";
                    string seed = d.TryGetValue("seed", out object sd) ? MiniJson.AsString(sd) : "0";

                    string dir = System.IO.Path.GetDirectoryName(manifestPath) ?? spoolDirectory;
                    string resolvedMedia = System.IO.Path.IsPathRooted(mediaPath)
                        ? mediaPath
                        : System.IO.Path.Combine(dir, mediaPath);

                    SimChild targetChild = Find(ownerId);
                    if (targetChild == null || !System.IO.File.Exists(resolvedMedia))
                    {
                        rejectedCount++;
                        continue;
                    }

                    string actualFileSha = DreamMachine.Vision.DreamArchive.ComputeFileSha256Hex(resolvedMedia);
                    if (string.IsNullOrEmpty(outputSha) || !string.Equals(actualFileSha, outputSha, StringComparison.OrdinalIgnoreCase))
                    {
                        rejectedCount++;
                        continue;
                    }

                    long fileBytes = new System.IO.FileInfo(resolvedMedia).Length;
                    var mediaRef = new DreamMachine.Vision.DreamMediaReference
                    {
                        ContentSha256 = actualFileSha,
                        RelativePath = resolvedMedia,
                        MediaKind = mediaKind,
                        ByteSize = fileBytes,
                        BackendName = backendName,
                        ModelVersion = modelVer,
                        GenerationSeed = seed,
                        ConfigSummary = "verified-spool-intake"
                    };

                    if (targetChild.State.EnsureDreams().TryAttachLateRenderResult(ownerId, episodeId, inputSha, mediaRef, out _))
                    {
                        attachedCount++;
                        // Clean temporary staging files while strictly preserving the archived media file & provenance.
                        foreach (string tmp in System.IO.Directory.GetFiles(dir, "*.tmp", System.IO.SearchOption.TopDirectoryOnly))
                            System.IO.File.Delete(tmp);
                    }
                    else
                    {
                        rejectedCount++;
                    }
                }
                catch
                {
                    rejectedCount++;
                }
            }
        }

        public void Tick()
        {
            if (Skeleton != null && Skeleton.RunEnded) return;
            Elements.Step(Dt);
            bool night = IsNight;
            Home?.Step(night);
            if (Home != null)
            {
                for (int seat = FamilySeats.Father; seat <= FamilySeats.Mother; seat++)
                {
                    if ((_nativeCaregiverScentSeats & (1 << seat)) != 0) continue;
                    var act = Home.ReadPerson(seat);
                    SetCaregiverScentPosition(seat, act.X, act.Z);
                }
            }
            FamilyRoutine routine = PopulationConfig.RoutineAt(
                DayNightPacing.Enabled ? DayNightPacing.CycleClockSeconds : SimSeconds,
                ActiveDayLength,
                ActiveAwakeLength);
            string parentClip = ClipFor(routine, night);
            PersonSpec father = Population.Find("father");
            PersonSpec mother = Population.Find("mother");
            int fatherStyle = father != null ? father.BirthSeed : 1;
            int motherStyle = mother != null ? mother.BirthSeed : 2;
            MentorMotion.WriteAngles(parentClip, SimSeconds, fatherStyle, _parentA);
            MentorMotion.WriteAngles(parentClip, SimSeconds, motherStyle, _parentB);
            ParallelExecutor.ExecuteBatch(
                Children,
                c => c.Spec.Id,
                child => ComputeChildWetwareStep(child),
                (child, packet) => CommitChildWetwareStep(child, packet));
            for (int i = 0; i < Children.Count; i++)
            {
                StepChild(Children[i], IsChildSleeping(Children[i], night), routine);
            }
            SimSeconds += Dt;
            TickCount++;
            if (TickCount % 10 == 0) SampleSomaticPhysiology();
            DayNightPacing.Step(Dt, this);
            int day = DayIndex;
            if (day != _lastLoggedDay)
            {
                _lastLoggedDay = day;
                for (int i = 0; i < Children.Count; i++)
                    PhysiologyLog.Add(PhysiologySample.From(Children[i], day, night ? "night" : "awake"));
            }
            Skeleton?.Step(this, night);
            Conversation.StepAutoConversation(this, night);
            Lifetime?.Step(this);
            StepVocalCondition();
            StepExpressionResponses();
            StepDevelopmentAndPlay(night);
            StepLiveLanguageMusicAndCulture(night);
        }

        readonly float[] _vocalFatigue = new float[FamilySeats.Count];
        readonly float[] _vocalSoreness = new float[FamilySeats.Count];

        public VocalIdentity ReadVocalIdentity(int seat)
        {
            if (seat < FamilySeats.Father || seat >= FamilySeats.Count || Skeleton == null || Home == null)
                throw new ArgumentOutOfRangeException(nameof(seat));
            var person = Population.Find(Home.PersonId(seat));
            var rig = Skeleton.Motors[seat].Rig;
            var child = seat >= FamilySeats.Son ? Find(person.Id) : null;
            return new VocalIdentity(person.Sex, person.BirthSeed, rig.DevelopmentDays, VoiceSize.FromRig(rig),
                Skeleton.Voices[seat].Shape, child?.Body.BreathingRate ?? 15f,
                child?.Body.BreathingEfficiency ?? 1f, _vocalFatigue[seat], _vocalSoreness[seat]);
        }

        void StepVocalCondition()
        {
            if (Home == null) return;
            bool speaking = Conversation.TryGetActive(SimSeconds, out SpeechUtterance speech);
            for (int seat = FamilySeats.Father; seat < FamilySeats.Count; seat++)
            {
                var infant = seat >= FamilySeats.Son ? GetInfantStateBySeat(seat) : null;
                float load = speaking && speech.SpeakerSeat == seat ? speech.Loudness : 0f;
                if (infant != null && infant.MotorCommand.IsCrying) load = Math.Max(load, infant.CryIntensity);
                _vocalFatigue[seat] = Math.Clamp(_vocalFatigue[seat] + Dt * (load * .035f - .007f), 0f, 1f);
                _vocalSoreness[seat] = Math.Clamp(_vocalSoreness[seat] +
                    Dt * (Math.Max(0f, _vocalFatigue[seat] - .45f) * load * .02f - .002f), 0f, 1f);
            }
        }

        /// <summary>
        /// Explicitly records voluntary cultural participation from an executed action/intent
        /// (passive listening alone never classifies as active participation).
        /// </summary>
        public void RecordVoluntaryCulturalAction(
            string childId,
            string workId,
            DreamMachine.Universe.CulturalDomain domain = DreamMachine.Universe.CulturalDomain.Music,
            string summary = "Voluntary cultural participation",
            bool shared = false)
        {
            SimChild child = Find(childId);
            if (child == null || string.IsNullOrEmpty(workId)) return;

            string artId = "culture:" + domain.ToString().ToLowerInvariant() + ":" + workId;
            if (!CultureArchive.Artifacts.ContainsKey(artId))
            {
                CultureArchive.PublishExecutedArtifact(
                    artId, domain, workId,
                    summary ?? "Voluntary cultural participation", new[] { child.Spec.Id },
                    executedActionId: Math.Max(1, TickCount), generation: child.State.Generation,
                    year: DayIndex + 1, timestampMs: CoordinateMilliseconds);
            }
            CultureArchive.RecordVoluntaryEngagement(artId, child.Spec.Id, listened: true, participated: true, shared: shared, rejected: false);

            if (domain == DreamMachine.Universe.CulturalDomain.Music)
            {
                if (!MusicPerception.TryGetValue(child.Spec.Id, out DreamMachine.Audio.MusicalPerceptionState mp))
                {
                    mp = new DreamMachine.Audio.MusicalPerceptionState(child.Spec.BirthSeed);
                    MusicPerception[child.Spec.Id] = mp;
                }
                var evt = new DreamMachine.Audio.PerceivedMusicalEvent("voluntary", workId, 60, 0.7f, 100f, 1f, "Voice");
                mp.ObserveMusicalEvent(evt, child.State.EnsureLinguisticAtlas(), child.State.Library, CoordinateMilliseconds, activeParticipation: true);
            }
        }

        System.Numerics.Vector3 ComputeChildEarPosition(SimChild child)
        {
            float earHeight = child.Body != null ? 0.55f + 0.75f * child.Body.Maturity : 0.75f;
            if (Home != null)
            {
                int seat = ChildSlot(child) + 2;
                var act = Home.ReadPerson(seat);
                return new System.Numerics.Vector3(act.X, earHeight, act.Z);
            }
            return new System.Numerics.Vector3(child.X, earHeight, child.Z);
        }

        void StepLiveLanguageMusicAndCulture(bool night)
        {
            if (Children.Count == 0) return;

            bool anyAwake = false;
            for (int i = 0; i < Children.Count; i++)
            {
                if (!IsChildSleeping(Children[i], night))
                {
                    anyAwake = true;
                    break;
                }
            }
            if (!anyAwake) return;

            bool hasNewUtterance = (Home != null || MusicEnvironment.Sources.Count > 0) &&
                Conversation.TotalUtterances > 0 && Conversation.LastUtterance.Tick == TickCount;
            bool stepMusic = MusicEnvironment.Sources.Count > 0 && (TickCount & 15) == 0;
            if (!hasNewUtterance && !stepMusic) return;

            if (hasNewUtterance)
            {
                SpeechUtterance utt = Conversation.LastUtterance;
                var earSynth = new DreamMachine.Audio.VoiceSynth(22050);
                if (_acousticScratch == null) _acousticScratch = new float[640];

                // Acoustic proxy derived strictly from pitch band, loudness, and prosody (no phoneme signature leakage).
                int prosodyBand = (int)utt.Prosody;
                float prosodyTongue = 0.42f + (prosodyBand % 4) * 0.08f;
                float prosodyDiameter = 0.45f + ((prosodyBand / 2) % 3) * 0.08f;
                var heardProxy = new DreamMachine.Audio.VoiceParams
                {
                    TonguePosition = prosodyTongue,
                    TongueDiameter = prosodyDiameter,
                    LipOpening = 0.40f + utt.Loudness * 0.35f,
                    Jaw = 0.45f,
                    Velum = utt.Prosody == SpeechProsody.Warm ? 0.12f : 0.04f,
                    PitchHz = utt.SpeakerSeat == 0 ? 135f : 225f,
                    Tenseness = 0.60f,
                    Glottal = 1f,
                    Loudness = Math.Clamp(utt.Loudness, 0.25f, 1f),
                    TractLength = 0.17f,
                    BodySize = 1f
                };
                DreamMachine.Audio.AcousticSignature sig = DreamMachine.Audio.AcousticSignature.ExtractFromPinkTrombone(
                    earSynth, heardProxy, _acousticScratch, 640);

                int f0Bucket = (int)Math.Round(sig.PitchHz / 25f) * 25;
                int centroidBucket = (int)Math.Round(sig.SpectralBrightness * 10f);
                string acousticKey = FormattableString.Invariant($"utt:f0_{f0Bucket}_c{centroidBucket}");
                for (int i = 0; i < Children.Count; i++)
                {
                    SimChild child = Children[i];
                    if (IsChildSleeping(child, night)) continue;
                    float scale = child.Body != null ? Math.Clamp(0.25f + 0.75f * child.Body.Maturity, 0.25f, 1.0f) : 0.45f;
                    var learned = child.State.EnsureVocalDevelopment().PracticeTargetAcoustic(
                        acousticKey, sig, scale, iterations: 2, sampleCount: 640);
                    var node = child.State.EnsureLinguisticAtlas().ObserveWordOrUnit(
                        unitId: acousticKey,
                        label: acousticKey,
                        kind: LinguisticUnitKind.AcousticSignature,
                        contextTag: "live-conversation",
                        meaningKey: "acoustic-utterance",
                        multimodalCueSummary: FormattableString.Invariant($"f0={sig.PitchHz:F0}Hz; rms={sig.RmsLoudness:F2}"),
                        verifiedGroundedOutcome: false,
                        emotionalValence: child.State.Emotions != null ? child.State.Emotions.Valence : 0f,
                        provenance: ExperienceOrigin.ExternalCommunicated,
                        timestampMs: CoordinateMilliseconds,
                        articulationKey: acousticKey);
                    child.State.EnsureLinguisticAtlas().RecordPronunciationAttempt(
                        node.Id, learned.BestAcousticSimilarity, "live-imitation", CoordinateMilliseconds);
                }
            }

            if (stepMusic)
            {
                DreamMachine.Body.ISoundOcclusion occlusion = Skeleton != null ? Skeleton.Occlusion : null;
                MusicEnvironment.AdvanceNoteIndices();

                for (int i = 0; i < Children.Count; i++)
                {
                    SimChild child = Children[i];
                    if (IsChildSleeping(child, night)) continue;

                    System.Numerics.Vector3 earPos = ComputeChildEarPosition(child);
                    var heardNotes = MusicEnvironment.PerceiveCurrentAtEar(earPos, occlusion);
                    if (heardNotes.Count == 0) continue;

                    if (!MusicPerception.TryGetValue(child.Spec.Id, out DreamMachine.Audio.MusicalPerceptionState mp))
                    {
                        mp = new DreamMachine.Audio.MusicalPerceptionState(child.Spec.BirthSeed);
                        MusicPerception[child.Spec.Id] = mp;
                    }

                    PersonalLinguisticAtlas atlas = child.State.EnsureLinguisticAtlas();
                    for (int n = 0; n < heardNotes.Count; n++)
                    {
                        mp.ObserveMusicalEvent(heardNotes[n], atlas, child.State.Library, CoordinateMilliseconds, activeParticipation: false);
                    }

                    float cul = Math.Clamp(mp.AnticipationAccuracy * 0.5f + 0.3f, 0f, 1f);
                    float soc = hasNewUtterance ? 0.85f : 0.45f;
                    _liveMusicMod[child.Spec.Id] = (cul, soc, CoordinateMilliseconds + 800L);
                }
            }
        }

        public int RunTicks(int count)
        {
            int n = 0;
            while (n < count)
            {
                Tick();
                n++;
            }
            return n;
        }

        public SimProfile RunBudget(int hardCap, double budgetMs, float realDt, float requestedScale, bool catchUp, float catchAge)
        {
            var profile = new SimProfile();
            var clock = Stopwatch.StartNew();
            int n = 0;
            while (n < hardCap && clock.Elapsed.TotalMilliseconds < budgetMs)
            {
                if (catchUp && MinAgeDays() >= catchAge) break;
                Tick();
                n++;
            }
            clock.Stop();
            profile.Ticks = n;
            double seconds = clock.Elapsed.TotalSeconds;
            profile.TicksPerSecond = seconds > 0 ? (float)(n / seconds) : 0f;
            profile.AchievedScale = realDt > 0.000001f ? (float)((n * Dt) / realDt) : 0f;
            if (!catchUp && requestedScale > 0f && profile.AchievedScale > requestedScale)
            {
                profile.AchievedScale = requestedScale;
            }
            return profile;
        }

        /// <summary>
        /// Full ticks until every child reaches the age. Stops at maxTicks so a frame can yield.
        /// The next call continues. There is no coarse step.
        /// </summary>
        public int RunUntilAge(float ageDays, int maxTicks)
        {
            int n = 0;
            while (n < maxTicks && MinAgeDays() < ageDays)
            {
                Tick();
                n++;
            }
            return n;
        }

        public string StateHash()
        {
            unchecked
            {
                int h = unchecked((int)2166136261);
                Mix(ref h, TickCount);
                Mix(ref h, PhysiologyState.Q(SimSeconds));
                float temp, fuel, water, smoke, steam;
                int burning;
                Elements.Sum(out temp, out fuel, out water, out smoke, out steam, out burning);
                Mix(ref h, PhysiologyState.Q(temp));
                Mix(ref h, PhysiologyState.Q(fuel));
                Mix(ref h, PhysiologyState.Q(water));
                Mix(ref h, PhysiologyState.Q(smoke));
                Mix(ref h, PhysiologyState.Q(steam));
                Mix(ref h, burning);
                for (int i = 0; i < Children.Count; i++)
                {
                    SimChild child = Children[i];
                    h = child.Body.Fold(h);
                    Mix(ref h, PhysiologyState.Q(child.X));
                    Mix(ref h, PhysiologyState.Q(child.Z));
                    Mix(ref h, child.State.Library.Count);
                    Mix(ref h, PhysiologyState.Q(child.State.Walker.Genome[0]));
                    Mix(ref h, PhysiologyState.Q(child.State.Walker.BestDistance));
                }
                return h.ToString("x8");
            }
        }

        public void WritePhysiologyCsv(string path)
        {
            var header = new List<string>
            {
                "day", "agent_id", "phase", "age_days", "maturity", "heart_rate", "breathing_rate",
                "energy", "hunger", "cortisol", "oxytocin", "melatonin", "pain", "mean_activation",
                "mean_force", "mean_fatigue", "walk_force_scale", "nerve_delay_ms"
            };
            var rows = new List<IList<string>>();
            for (int i = 0; i < PhysiologyLog.Count; i++)
            {
                PhysiologySample s = PhysiologyLog[i];
                rows.Add(new List<string>
                {
                    s.Day.ToString(), s.AgentId, s.Phase,
                    CsvTable.Format(s.AgeDays), CsvTable.Format(s.Maturity),
                    CsvTable.Format(s.HeartRate), CsvTable.Format(s.BreathingRate),
                    CsvTable.Format(s.Energy), CsvTable.Format(s.Hunger),
                    CsvTable.Format(s.Cortisol), CsvTable.Format(s.Oxytocin), CsvTable.Format(s.Melatonin),
                    CsvTable.Format(s.Pain), CsvTable.Format(s.MeanActivation),
                    CsvTable.Format(s.MeanForce), CsvTable.Format(s.MeanFatigue),
                    CsvTable.Format(s.WalkForceScale), CsvTable.Format(s.NerveDelaySeconds * 1000f)
                });
            }
            CsvTable.Write(path, header, rows);
        }

        int ChildSlot(SimChild child)
        {
            for (int i = 0; i < Children.Count; i++) if (Children[i] == child) return i;
            return 0;
        }

        struct WetwareStepPacket
        {
            public float[] WetIn;
            public float[] Silicon16;
            public float Thirst;
            public float Salience;
            public float Cultural;
            public float LivedConf;
            public float Uncertainty;
            public float Frustration;
        }

        WetwareStepPacket ComputeChildWetwareStep(SimChild child)
        {
            int cx, cy;
            Elements.CellAt(child.X, child.Z, HalfExtent, out cx, out cy);
            int cell = Elements.Index(cx, cy);
            float temp = Elements.Temperature[cell];
            float warmth = Math.Clamp((temp - 18f) / 50f, 0f, 1f);
            float pain = temp > 48f ? (temp - 48f) / 80f : 0f;
            if (Elements.Burning[cell] != 0) pain += 0.65f;
            pain = Math.Clamp(pain, 0f, 1f);
            float smoke = Math.Clamp(Elements.Smoke[cell], 0f, 1f);

            var wetIn = new float[4]
            {
                child.State.Walker.BestDistance,
                child.State.Emotions.Curiosity,
                child.State.Emotions.FearOfFalling,
                smoke
            };

            var cloud = child.State.MindCloud;
            int slot = child.Spec.Id == "son" ? 2 : child.Spec.Id == "daughter" ? 3 : 2;
            float thirst = Home != null ? Home.ReadPerson(slot).Thirst : 0.15f;
            float obsSalience = cloud != null && cloud.Observations.Count > 0
                ? cloud.Observations[cloud.Observations.Count - 1].Salience
                : 0.35f;
            float salience = Math.Clamp(pain * 0.4f + warmth * 0.2f + smoke * 0.2f + obsSalience * 0.4f, 0f, 1f);
            float cultural = cloud != null && cloud.RetrievedItems.Count > 0
                ? cloud.RetrievedItems[cloud.RetrievedItems.Count - 1].Relevance
                : 0.50f;
            if (_liveMusicMod.TryGetValue(child.Spec.Id, out var mod) && CoordinateMilliseconds <= mod.ExpiresMs)
                cultural = Math.Clamp((cultural + mod.Cultural) * 0.5f, 0f, 1f);
            float uncertainty = cloud != null && cloud.Questions.Count > 0
                ? cloud.Questions[cloud.Questions.Count - 1].Uncertainty
                : 0.30f;
            float livedConf = child.State.Library != null && child.State.Library.Count > 0
                ? Math.Clamp(0.4f + child.State.BeliefAccuracy * 0.4f, 0.1f, 0.9f)
                : 0.50f;

            // Advance each child's independent wetware / callosum substrate concurrently with isolated arrays.
            child.State.Walker.WritePose(SimSeconds, child.Pose);
            child.Wetware.Step(Dt, wetIn);

            int callosumDim = child.State.Callosum != null ? child.State.Callosum.Dim : ArtificialCorpusCallosum.DefaultDim;
            float[] silVec;
            if (child.State.MentalCanvas != null)
            {
                if (!IsChildSleeping(child, IsNight))
                {
                    var sensoryPayload = new SensoryCanvasPayload();
                    sensoryPayload.VisualPatch[0] = salience;
                    sensoryPayload.VisualPatch[1] = smoke;
                    sensoryPayload.VisualPatch[2] = warmth;
                    sensoryPayload.SpatialOccupancy[0] = Math.Clamp(child.X * 0.1f, -1f, 1f);
                    sensoryPayload.SpatialOccupancy[2] = Math.Clamp(child.Z * 0.1f, -1f, 1f);
                    sensoryPayload.TactileForces[0] = pain;
                    sensoryPayload.TactileForces[1] = warmth;
                    SensoryCanvasPayload.CopyBounded(child.Pose, sensoryPayload.ProprioceptivePose);
                    sensoryPayload.SemanticSignature[0] = livedConf;
                    sensoryPayload.SemanticSignature[1] = uncertainty;
                    child.State.MentalCanvas.ObserveMultimodalReality(
                        "env:cell", "Immediate Surroundings", "environment",
                        child.X, 0f, child.Z, salience, uncertainty, child.State.Emotions.Valence, CoordinateMilliseconds, sensoryPayload);
                }
                silVec = child.State.MentalCanvas.EncodeToCallosumVector(callosumDim);
                silVec[0] = salience;
                silVec[7] = uncertainty;
                if (callosumDim >= 16)
                {
                    silVec[12] = child.Body.Energy;
                    silVec[13] = child.Body.Hunger;
                    silVec[14] = thirst;
                    silVec[15] = Math.Clamp(child.State.Walker.BestDistance * 0.25f, 0f, 1f);
                }
            }
            else
            {
                silVec = new float[callosumDim];
                silVec[0] = salience;
                silVec[1] = pain;
                silVec[2] = warmth;
                silVec[3] = smoke;
                silVec[4] = livedConf;
                silVec[5] = child.State.Library != null ? Math.Clamp(child.State.Library.Count / 32f, 0f, 1f) : 0f;
                silVec[6] = child.State.BeliefAccuracy;
                silVec[7] = uncertainty;
                silVec[8] = cultural;
                silVec[9] = child.State.Emotions.Valence;
                silVec[10] = child.State.Emotions.Arousal;
                silVec[11] = child.State.Emotions.Frustration;
                silVec[12] = child.Body.Energy;
                silVec[13] = child.Body.Hunger;
                silVec[14] = thirst;
                silVec[15] = Math.Clamp(child.State.Walker.BestDistance * 0.25f, 0f, 1f);
            }

            if (child.State.Callosum != null && child.State.HybridWetware != null)
            {
                string repId = "tick:" + TickCount + ":" + child.Spec.Id;
                child.State.Callosum.StepBidirectional(child.State.HybridWetware, CoordinateMilliseconds, silVec, Dt, repId);
                if (child.State.MentalCanvas != null && child.State.Callosum.LastWetwareCompleteness > 0f)
                {
                    child.State.MentalCanvas.ApplyWetwareCallosumFeedback(
                        child.State.Callosum.ReadActiveWetwareToSiliconCopy(),
                        child.State.Callosum.ActiveW2SRepresentationId,
                        child.State.Callosum.LastWetwareCompleteness,
                        CoordinateMilliseconds);
                }
            }
            else if (child.State.HybridWetware != null)
            {
                child.State.HybridWetware.Advance(
                    Dt,
                    child.Body.Energy,
                    child.Body.Hunger,
                    thirst,
                    salience,
                    cultural,
                    livedConf,
                    uncertainty,
                    child.State.Emotions.Frustration);
            }

            if (child.State.ExperienceQueue != null)
            {
                if (child.State.Callosum != null && child.State.Callosum.InFlightCount > 0 && (TickCount & 7) == 0)
                {
                    child.State.ExperienceQueue.Enqueue(
                        CoordinateMilliseconds,
                        ExperienceItemKind.PartialCallosumTransmission,
                        CanvasSourceKind.ObservedReality,
                        $"In-flight callosum queue depth={child.State.Callosum.InFlightCount}",
                        child.State.Callosum.ActiveW2SRepresentationId,
                        0.45f, 0.35f, 0.40f, uncertainty, child.Body.Hunger, 0f, "callosum");
                }
                child.State.ExperienceQueue.ProcessNextFunctional(child.State, CoordinateMilliseconds, 0.25f, TickCount);
            }

            return new WetwareStepPacket
            {
                WetIn = wetIn,
                Silicon16 = silVec,
                Thirst = thirst,
                Salience = salience,
                Cultural = cultural,
                LivedConf = livedConf,
                Uncertainty = uncertainty,
                Frustration = child.State.Emotions.Frustration
            };
        }

        void CommitChildWetwareStep(SimChild child, WetwareStepPacket packet)
        {
            // Deterministic commit point in sorted AgentId order; state already resides in isolated per-child objects.
        }

        void StepChild(SimChild child, bool night, FamilyRoutine routine)
        {
            int cx, cy;
            Elements.CellAt(child.X, child.Z, HalfExtent, out cx, out cy);
            int cell = Elements.Index(cx, cy);
            float temp = Elements.Temperature[cell];
            float warmth = (temp - 18f) / 50f;
            if (warmth < 0f) warmth = 0f;
            if (warmth > 1f) warmth = 1f;
            float pain = 0f;
            if (temp > 48f) pain = (temp - 48f) / 80f;
            if (Elements.Burning[cell] != 0) pain += 0.65f;
            if (pain > 1f) pain = 1f;
            float smoke = Elements.Smoke[cell];
            if (smoke > 1f) smoke = 1f;
            float[] brain = child.Wetware.Readout();
            bool meal = routine == FamilyRoutine.MorningMeal || routine == FamilyRoutine.EveningMeal;
            bool eat = Home != null ? Home.Ate(child.Spec.Id) : meal && child.Body.Hunger > 0.35f && !night;
            bool caregiverRest = false;
            Care.Apply(ChildSlot(child), child.Body.Hunger, child.Body.Energy, TickCount, ref eat, ref caregiverRest);
            PersonSpec same = Population.PrimaryRoleModel(child.Spec);
            PersonSpec other = Population.OtherParent(child.Spec);
            var input = new PhysInput
            {
                Pain = pain,
                Warmth = warmth,
                Smoke = smoke,
                BondSameParent = SocialAttention.BondParentChild(child.Spec, same),
                BondOtherParent = SocialAttention.BondParentChild(child.Spec, other),
                BondSibling = SocialAttention.BondSibling(),
                CoupleWarmth = SocialAttention.BondCouple(),
                Arousal = child.State.Emotions.Arousal,
                Exertion = child.Body.MeanActivation,
                Night = night || caregiverRest,
                Eating = eat,
                JointAngles = child.Pose,
                Descending = brain
            };
            child.Body.Step(input, Dt, child.State.Emotions);
            child.State.Emotions.Tick(Dt);
            child.Body.AdvanceAge(Dt, DayLength);
            if (pain > 0.4f)
            {
                int burn = Elements.NearestBurning(cx, cy, 3);
                if (burn >= 0) Elements.Pour(burn, 0.35f);
                child.SawParentPour = true;
            }
            if (Home == null && (TickCount % LearnEvery) == 0)
            {
                if (night) Dream(child);
                else Practice(child, same, other);
            }
            if ((TickCount % PerceiveEvery) == 0) Perceive(child, pain, smoke, cell);
            if ((TickCount % 40) == 0) child.Body.WriteRom(child.State.Muscles, DayIndex);
            if (Home == null && !night && routine == FamilyRoutine.Play)
            {
                float speed = child.State.Walker.BestDistance / 4f;
                if (speed < 0f) speed = 0f;
                if (speed > 0.45f) speed = 0.45f;
                speed *= child.Body.WalkForceScale;
                child.Yaw = child.Spec.Id == "daughter" ? 40f : -30f;
                float rad = child.Yaw * 0.0174533f;
                float dx = (float)Math.Sin(rad) * speed * Dt, dz = (float)Math.Cos(rad) * speed * Dt;
                float clear = YardClearance.MotionFraction(child.X, child.Z, dx, dz, 0.12f);
                child.X += dx * clear;
                child.Z += dz * clear;
            }
            if (child.X > 7.5f) child.X = 7.5f;
            if (child.X < -7.5f) child.X = -7.5f;
            if (child.Z > 7.5f) child.Z = 7.5f;
            if (child.Z < -7.5f) child.Z = -7.5f;
        }

        void Practice(SimChild child, PersonSpec same, PersonSpec other)
        {
            float[] primary = same != null && same.Sex == Sex.Female ? _parentB : _parentA;
            float[] secondary = primary == _parentA ? _parentB : _parentA;
            child.State.Walker.NudgeToward(primary, 0.22f * child.State.Emotions.LearningRate + 0.04f);
            child.State.Walker.NudgeToward(secondary, 0.1f);
            SimChild sib = Sibling(child);
            if (sib != null) child.State.Walker.NudgeToward(sib.Pose, 0.06f);
            var rng = new SeededRandom(child.Spec.BirthSeed + TickCount * 17 + 3);
            float explore = child.State.Emotions.Exploration;
            if (child.Body.Energy < 0.25f) explore *= 0.5f;
            child.State.Walker.Practice(1, explore, rng, null, 0f, child.Body.WalkForceScale);
            child.Wetware.ApplyPlasticity(0.2f);
        }

        void Dream(SimChild child)
        {
            float[] primary = child.Spec.Sex == Sex.Female ? _parentB : _parentA;
            child.State.Walker.NudgeToward(primary, 0.08f);
            if (child.State.Observations.Count > 0 && (TickCount % 48) == 0)
            {
                DreamMachine.Vision.VisualObservation last = child.State.Observations[child.State.Observations.Count - 1];
                if (last.Source != DreamMachine.Vision.DreamRecombinator.CameraSource)
                    child.State.Library.NoteIdea("dream:" + last.ObjectId, "safe", 0.12f, DayIndex, "library-II-dream");
            }
        }

        void Perceive(SimChild child, float pain, float smoke, int cell)
        {
            if (Elements.Burning[cell] != 0 || pain > 0.35f)
            {
                child.State.Library.Observe("class:fire", true, TickCount, "heat and pain at the fire", "lived-experience");
                Remember(child, "fire", "class:fire");
            }
            if (Elements.Water[cell] > 0.2f)
            {
                child.State.Library.Observe("class:water", false, TickCount, "water on the ground", "lived-experience");
                if (child.SawParentPour)
                {
                    child.State.Library.NoteIdea("water-puts-out-fire", "safe", 0.4f, TickCount, "lived-experience");
                }
                Remember(child, "water", "class:water");
            }
            if (smoke > 0.15f) Remember(child, "smoke", "class:smoke");
            if (Elements.Steam[cell] > 0.1f) Remember(child, "steam", "class:steam");
            if (Home == null && (TickCount % 48) == 0 && child.Mind != null)
            {
                var pool = HiddenRuleWorld.StandardPool();
                int pick = (TickCount + child.Spec.BirthSeed) % pool.Count;
                var world = new HiddenRuleWorld { ShiftAt = 400 };
                TrialDecision decision = child.Mind.Encounter(pool[pick], TickCount / 48, world);
                child.State.BeliefsTried++;
                if (decision.Correct) child.State.BeliefsCorrect++;
                Remember(child, pool[pick].Id, pool[pick].CategoryLabel);
            }
        }

        static void Remember(SimChild child, string id, string category)
        {
            if (child.State.Observations.Count > 48) child.State.Observations.RemoveAt(0);
            child.State.Observations.Add(new DreamMachine.Vision.VisualObservation
            {
                ObjectId = id,
                Category = category,
                Appearance = category,
                Day = 0
            });
        }

        SimChild Sibling(SimChild child)
        {
            string id = child.Spec.Id == "son" ? "daughter" : child.Spec.Id == "daughter" ? "son" : null;
            return id == null ? null : Find(id);
        }

        static string ClipFor(FamilyRoutine routine, bool night)
        {
            if (night || routine == FamilyRoutine.Bedtime) return "sit";
            if (routine == FamilyRoutine.MorningMeal || routine == FamilyRoutine.EveningMeal) return "sit";
            if (routine == FamilyRoutine.Play) return "walk";
            return "idle";
        }

        static void Mix(ref int h, int v)
        {
            unchecked
            {
                h = (h ^ v) * 16777619;
            }
        }
    }

    public sealed class SimChild
    {
        public PersonSpec Spec;
        public AgentPersistentState State;
        public AgentMind Mind;
        public HebbianWetware Wetware;
        public PhysiologyState Body;
        public float X;
        public float Z;
        public float Yaw;
        public bool SawParentPour;
        public readonly float[] Pose = new float[10];

        public SimChild()
        {
        }
    }

    public sealed class PhysiologySample
    {
        public int Day;
        public string AgentId;
        public string Phase;
        public float AgeDays;
        public float Maturity;
        public float HeartRate;
        public float BreathingRate;
        public float Energy;
        public float Hunger;
        public float Cortisol;
        public float Oxytocin;
        public float Melatonin;
        public float Pain;
        public float MeanActivation;
        public float MeanForce;
        public float MeanFatigue;
        public float WalkForceScale;
        public float NerveDelaySeconds;

        internal void WriteCheckpoint(System.IO.BinaryWriter writer)
        {
            writer.Write(AgeDays);
            writer.Write(Maturity);
            writer.Write(HeartRate);
            writer.Write(BreathingRate);
            writer.Write(Energy);
            writer.Write(Hunger);
            writer.Write(Cortisol);
            writer.Write(Oxytocin);
            writer.Write(Melatonin);
            writer.Write(Pain);
            writer.Write(MeanActivation);
            writer.Write(MeanForce);
            writer.Write(MeanFatigue);
            writer.Write(WalkForceScale);
            writer.Write(NerveDelaySeconds);
        }

        internal void ReadCheckpoint(System.IO.BinaryReader reader)
        {
            AgeDays = reader.ReadSingle();
            Maturity = reader.ReadSingle();
            HeartRate = reader.ReadSingle();
            BreathingRate = reader.ReadSingle();
            Energy = reader.ReadSingle();
            Hunger = reader.ReadSingle();
            Cortisol = reader.ReadSingle();
            Oxytocin = reader.ReadSingle();
            Melatonin = reader.ReadSingle();
            Pain = reader.ReadSingle();
            MeanActivation = reader.ReadSingle();
            MeanForce = reader.ReadSingle();
            MeanFatigue = reader.ReadSingle();
            WalkForceScale = reader.ReadSingle();
            NerveDelaySeconds = reader.ReadSingle();
        }

        public static PhysiologySample From(SimChild child, int day, string phase)
        {
            PhysiologyState body = child.Body;
            return new PhysiologySample
            {
                Day = day,
                AgentId = child.Spec.Id,
                Phase = phase,
                AgeDays = body.AgeDays,
                Maturity = body.Maturity,
                HeartRate = body.HeartRate,
                BreathingRate = body.BreathingRate,
                Energy = body.Energy,
                Hunger = body.Hunger,
                Cortisol = body.Cortisol,
                Oxytocin = body.Oxytocin,
                Melatonin = body.Melatonin,
                Pain = body.Pain,
                MeanActivation = body.MeanActivation,
                MeanForce = body.MeanForce,
                MeanFatigue = body.MeanFatigue,
                WalkForceScale = body.WalkForceScale,
                NerveDelaySeconds = body.NerveDelaySeconds
            };
        }
    }

    public sealed class TimeGovernor
    {
        public float TargetScale = 1f;
        public float Accumulator;
        public float AchievedScale;
        public bool Paused;
        public bool CatchingUp;
        public LifeStage CatchStage;
        bool _singleStepPending;
        float _nativeTime;

        // Publish at most one world step after fresh fixed-engine progress.
        public int PlanNative(float realDt, float worldDt, float elapsedPhysics)
        {
            if (Paused)
            {
                _nativeTime = 0f;
                return 0;
            }
            if (worldDt <= 0f) return 0;
            float cap = 2f * worldDt;
            Accumulator = Math.Min(cap, Accumulator + Math.Max(0f, realDt) * Math.Max(0f, TargetScale));
            _nativeTime = Math.Min(cap, _nativeTime + Math.Max(0f, elapsedPhysics));
            const float tolerance = 0.000001f;
            if (elapsedPhysics <= 0f || _nativeTime + tolerance < worldDt ||
                (!CatchingUp && Accumulator + tolerance < worldDt))
                return 0;
            _nativeTime = Math.Max(0f, _nativeTime - worldDt);
            Accumulator = Math.Max(0f, Accumulator - worldDt);
            return 1;
        }

        public void RequestSingleStep()
        {
            Paused = true;
            _singleStepPending = true;
        }

        public bool TakeSingleStep()
        {
            bool step = _singleStepPending && Paused;
            _singleStepPending = false;
            return step;
        }

        public const int HardCap = 4000;

        public int Plan(float realDt, float fixedDt, int budgetTicks)
        {
            if (Paused)
            {
                AchievedScale = 0f;
                return 0;
            }
            if (CatchingUp) return budgetTicks;
            if (TargetScale <= 0f)
            {
                AchievedScale = 0f;
                return 0;
            }
            Accumulator += realDt * TargetScale;
            float cap = budgetTicks * fixedDt;
            if (Accumulator > cap) Accumulator = cap;
            int ticks = 0;
            if (fixedDt > 0f) ticks = (int)(Accumulator / fixedDt);
            if (ticks > budgetTicks) ticks = budgetTicks;
            if (ticks < 0) ticks = 0;
            Accumulator -= ticks * fixedDt;
            if (Accumulator < 0f) Accumulator = 0f;
            AchievedScale = realDt > 0.000001f ? (ticks * fixedDt) / realDt : 0f;
            return ticks;
        }
    }
}
