using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DreamMachine.Affect;
using DreamMachine.Audio;
using DreamMachine.Physiology;
using DreamMachine.Body;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Util;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using DreamMachine.World;

namespace DreamMachine.Development
{
    public sealed class GrowthSample
    {
        public int Day;
        public string AgentId;
        public int Generation;
        public float MotorDistance;
        public float RomCoverage;
        public float BeliefAccuracy;
        public float GaitSimilarity;
        public float Curiosity;
        public float Frustration;
        public float Satisfaction;
        public float Fear;
        public float Fatigue;
        public float Valence;
        public float Arousal;
        public float SleepPressure;
        public string Phase;
    }

    /// <summary>
    /// Messages a later multi-machine run could send.
    /// This build only uses the in-process channel. No sockets.
    /// </summary>
    public interface IPeerChannel
    {
        void PublishPose(string agentId, PoseTrace trace);
        PoseTrace Latest(string agentId);
    }

    public sealed class InProcessPeerChannel : IPeerChannel
    {
        readonly Dictionary<string, PoseTrace> _latest = new Dictionary<string, PoseTrace>();

        public void PublishPose(string agentId, PoseTrace trace)
        {
            _latest[agentId] = trace;
        }

        public PoseTrace Latest(string agentId)
        {
            PoseTrace trace;
            return _latest.TryGetValue(agentId, out trace) ? trace : null;
        }
    }

    /// <summary>
    /// The whole persistent baby: one model, saved and loaded, never swapped.
    /// </summary>
    public sealed class AgentPersistentState
    {
        public string AgentId;
        public string DisplayName;
        public int BirthSeed;
        public HumanoidAnatomy Anatomy => new HumanoidAnatomy(BirthSeed);
        public int Generation;
        public int Day;
        public LibraryThree Library = new LibraryThree();
        public MuscleMemoryLibrary Muscles = new MuscleMemoryLibrary();
        public EmotionState Emotions = new EmotionState();
        public PhysiologyState Physiology = new PhysiologyState(1);
        public InfantState Infant = new InfantState();
        public GroundedLexicon Lexicon = new GroundedLexicon();
        public ExpressiveDevelopment Expression = new ExpressiveDevelopment();
        public SpontaneousIntention Intention = new SpontaneousIntention();
        public CreativeSketch Sketch = new CreativeSketch();
        public MotionInquiry MotionStudy = new MotionInquiry();
        public TeachingFollowUp Education = new TeachingFollowUp();
        public SkinMoisture Moisture = new SkinMoisture();
        public GroundedObjectAttention ObjectAttention = new GroundedObjectAttention();
        public SomaticField Somatic;
        public bool SomaticFeedbackEnabled = true;
        public LearnerCompetenceTracker Competence = new LearnerCompetenceTracker();
        public AdaptiveDevelopmentState Development = new AdaptiveDevelopmentState();
        public ComfortAttachmentMemory Attachment = new ComfortAttachmentMemory();
        public AssistedLocomotionState AssistedLocomotion = new AssistedLocomotionState();
        public LocomotorExperimentTracker LocomotorExperiment = new LocomotorExperimentTracker();
        public WalkLearner Walker;
        public CameraWorldModel CameraModel;
        public OcularState Ocular;
        public Concentration Concentration;
        public CulturalStudy Culture;
        public WakingViewExperiment WakingViewTrial;
        public ReachSelfModel ReachModel;
        public HumanExpressionLibrary HumanExpression;
        public LibraryAblationMask LibraryMasks;
        public PossibilityNavigationState Navigation;
        public MindCloud MindCloud;
        public ReciprocalWetwareBridge HybridWetware;
        public ArtificialCorpusCallosum Callosum;
        public SharedMentalCanvas MentalCanvas;
        public ExperienceBuffer ExperienceQueue;
        public ProgressiveDreamSession ActiveDreamSession;
        public DreamArchive Dreams;
        public VisualKeyframeMemory VisualKeyframes;
        public VocalDevelopmentState VocalDevelopment;
        public PersonalLinguisticAtlas LinguisticAtlas;
        public List<VisualObservation> Observations = new List<VisualObservation>();
        public int BeliefsCorrect;
        public int BeliefsTried;
        public string Sex = "";

        public AgentPersistentState()
        {
        }

        public static AgentPersistentState CreateNew(PersonSpec person)
        {
            var state = new AgentPersistentState
            {
                AgentId = person.Id,
                DisplayName = person.DisplayName,
                BirthSeed = person.BirthSeed,
                Generation = 0,
                Day = 0,
                Sex = person.Sex.ToString(),
                Emotions = new EmotionState(person.BirthSeed),
                Physiology = new PhysiologyState(person.BirthSeed),
                Walker = new WalkLearner(person.BirthSeed)
            };
            state.Infant.Reset();
            state.Lexicon = new GroundedLexicon();
            state.Competence = new LearnerCompetenceTracker();
            state.Development = new AdaptiveDevelopmentState();
            state.Development.InitializeFromSeed(person.BirthSeed);
            state.Attachment = new ComfortAttachmentMemory();
            state.AssistedLocomotion = new AssistedLocomotionState();
            state.LocomotorExperiment = new LocomotorExperimentTracker();
            state.Walker = new WalkLearner(person.BirthSeed);
            state.Walker.Memory = state.Muscles;
            state.Walker.Babble(new SeededRandom(person.BirthSeed ^ 0xBABB), 6);
            state.HumanExpression = new HumanExpressionLibrary();
            state.Navigation = new PossibilityNavigationState(new BirthSeedRecord(person.Id, person.BirthSeed, 0));
            state.MindCloud = new MindCloud();
            return state;
        }

        public HumanExpressionLibrary EnsureHumanExpression()
        {
            if (HumanExpression == null) HumanExpression = new HumanExpressionLibrary();
            return HumanExpression;
        }

        public PossibilityNavigationState EnsureNavigation(int birthTick = 0)
        {
            if (Navigation == null)
                Navigation = new PossibilityNavigationState(new BirthSeedRecord(AgentId ?? "", BirthSeed, birthTick));
            return Navigation;
        }

        public MindCloud EnsureMindCloud()
        {
            if (MindCloud == null) MindCloud = new MindCloud();
            return MindCloud;
        }

        public ArtificialCorpusCallosum EnableCallosum(
            CallosumControlMode mode = CallosumControlMode.BandwidthConstrained,
            int latencyMs = 40,
            int bandwidthFloatsPerStep = 4,
            CallosumRepresentationProfile profile = CallosumRepresentationProfile.Baseline16D)
        {
            if (Callosum == null || Callosum.Profile != profile)
                Callosum = new ArtificialCorpusCallosum(BirthSeed, mode, latencyMs, bandwidthFloatsPerStep, profile);
            else
            {
                Callosum.Mode = mode;
                Callosum.LatencyMs = Math.Max(0, latencyMs);
                Callosum.BandwidthFloatsPerStep = Math.Clamp(bandwidthFloatsPerStep, 1, Callosum.Dim);
            }
            return Callosum;
        }

        public SharedMentalCanvas EnsureMentalCanvas()
        {
            if (MentalCanvas == null) MentalCanvas = new SharedMentalCanvas();
            return MentalCanvas;
        }

        public ExperienceBuffer EnsureExperienceQueue()
        {
            if (ExperienceQueue == null) ExperienceQueue = new ExperienceBuffer();
            return ExperienceQueue;
        }

        public DreamArchive EnsureDreams()
        {
            if (Dreams == null) Dreams = new DreamArchive();
            return Dreams;
        }

        public VisualKeyframeMemory EnsureVisualKeyframes()
        {
            if (VisualKeyframes == null) VisualKeyframes = new VisualKeyframeMemory();
            return VisualKeyframes;
        }

        public VocalDevelopmentState EnsureVocalDevelopment()
        {
            if (VocalDevelopment == null) VocalDevelopment = new VocalDevelopmentState(BirthSeed);
            return VocalDevelopment;
        }

        public PersonalLinguisticAtlas EnsureLinguisticAtlas()
        {
            if (LinguisticAtlas == null) LinguisticAtlas = new PersonalLinguisticAtlas(AgentId ?? "", BirthSeed);
            return LinguisticAtlas;
        }

        public ReciprocalWetwareBridge EnableHybridWetware(
            WetwareBridgeMode mode,
            int neuronCount = ReciprocalWetwareBridge.DefaultNeuronCount)
        {
            HybridWetware = new ReciprocalWetwareBridge(AgentId ?? "", BirthSeed, mode, neuronCount);
            return HybridWetware;
        }

        public ReciprocalWetwareBridge EnableConnectomeWetware(
            ConnectomeGraph graph,
            WetwareBridgeMode mode,
            WetwareBackendKind backendKind,
            bool enableDevelopmentalPlasticity = false)
        {
            bool plasticSubstrate = mode == WetwareBridgeMode.ReciprocalPlastic;
            int substrateSeed = BirthSeed ^ 0x434E544D;
            var backend = new ConnectomeSubstrateBackend(
                graph,
                substrateSeed,
                plastic: plasticSubstrate,
                developmentalPlasticity: plasticSubstrate && enableDevelopmentalPlasticity);
            HybridWetware = new ReciprocalWetwareBridge(AgentId ?? "", BirthSeed, mode, backend, backendKind);
            return HybridWetware;
        }

        public float BeliefAccuracy
        {
            get { return BeliefsTried == 0 ? 0f : (float)BeliefsCorrect / BeliefsTried; }
        }

        public string ToJson()
        {
            return MiniJson.Stringify(ToData());
        }

        public Dictionary<string, object> ToData(bool includeAllObservations = false)
        {
            var observations = new List<object>();
            int start = !includeAllObservations && Observations.Count > 48 ? Observations.Count - 48 : 0;
            for (int i = start; i < Observations.Count; i++)
            {
                VisualObservation o = Observations[i];
                observations.Add(new Dictionary<string, object>
                {
                    { "objectId", o.ObjectId ?? "" },
                    { "category", o.Category ?? "" },
                    { "color", o.Color ?? "" },
                    { "shape", o.Shape ?? "" },
                    { "day", o.Day },
                    { "trial", o.Trial },
                    { "boundX", o.BoundX },
                    { "boundY", o.BoundY },
                    { "boundW", o.BoundW },
                    { "boundH", o.BoundH },
                    { "worldX", o.WorldX },
                    { "worldY", o.WorldY },
                    { "worldZ", o.WorldZ },
                    { "appearance", o.Appearance ?? "" },
                    { "pixelCount", o.PixelCount }
                });
                var row = (Dictionary<string, object>)observations[observations.Count - 1];
                if (!string.IsNullOrEmpty(o.Source)) row["source"] = o.Source;
                if (o.CameraHeadingDeg.HasValue) row["cameraHeadingDeg"] = o.CameraHeadingDeg.Value;
            }
            var snapshot = new Dictionary<string, object>
            {
                { "agentId", AgentId ?? "" },
                { "displayName", DisplayName ?? "" },
                { "birthSeed", BirthSeed },
                { "anatomyVersion", HumanoidAnatomy.GeneratorVersion },
                { "generation", Generation },
                { "day", Day },
                { "sex", Sex ?? "" },
                { "beliefsCorrect", BeliefsCorrect },
                { "beliefsTried", BeliefsTried },
                { "bestDistance", Walker == null ? 0f : Walker.BestDistance },
                { "genome", Walker == null ? new List<object>() : Walker.GenomeData() },
                { "emotions", Emotions.ToData() },
                { "ageDays", Physiology == null ? 0f : Physiology.AgeDays },
                { "heartRate", Physiology == null ? 0f : Physiology.HeartRate },
                { "energy", Physiology == null ? 0f : Physiology.Energy },
                { "library", Library.ToData() },
                { "muscles", Muscles.ToData() },
                { "observations", observations },
                { "infant", Infant != null ? Infant.ToData() : null },
                { "lexicon", Lexicon != null ? Lexicon.ToData() : null },
                { "competence", Competence != null ? Competence.ToData() : null },
                { "development", Development != null ? Development.ToData() : null },
                { "attachment", Attachment != null ? Attachment.ToData() : null },
                { "assistedLocomotion", AssistedLocomotion != null ? AssistedLocomotion.ToData() : null },
                { "locomotorExperiment", LocomotorExperiment != null ? LocomotorExperiment.ToData() : null }
            };
            if (CameraModel != null) snapshot["cameraModel"] = CameraModel.ToData();
            if (Ocular != null) snapshot["ocular"] = Ocular.ToData();
            if (Concentration != null) snapshot["concentration"] = Concentration.ToData();
            if (Culture != null) snapshot["culture"] = Culture.ToData();
            if (WakingViewTrial?.Active == true) snapshot["wakingViewTrial"] = WakingViewTrial.ToData();
            if (ReachModel != null) snapshot["reachModel"] = ReachModel.ToData();
            if (HumanExpression != null) snapshot["humanExpression"] = HumanExpression.ToData();
            if (LibraryMasks != LibraryAblationMask.None) snapshot["libraryMasks"] = (int)LibraryMasks;
            if (Navigation != null) snapshot["navigation"] = Navigation.ToData();
            if (MindCloud != null) snapshot["mindCloud"] = MindCloud.ToData();
            if (HybridWetware != null) snapshot["hybridWetware"] = HybridWetware.ToData();
            if (Callosum != null) snapshot["callosum"] = Callosum.ToData();
            if (Expression.HasEvidence) snapshot["expression"] = Expression.ToData();
            if (Intention.HasEvidence) snapshot["intention"] = Intention.ToData();
            if (Sketch.HasEvidence || Sketch.NativeMarks.Count > 0) snapshot["sketch"] = Sketch.ToData();
            if (MotionStudy.LastObservation >= 0) snapshot["motionInquiry"] = MotionStudy.ToData();
            if (Education.Exposures > 0) snapshot["education"] = Education.ToData();
            if (Moisture.ActivePatches > 0) snapshot["skinMoisture"] = Moisture.ToData();
            if (ObjectAttention.LastTick >= 0) snapshot["objectAttention"] = ObjectAttention.ToData();
            if (Somatic != null) snapshot["somatic"] = Somatic.ToData();
            if (!SomaticFeedbackEnabled) snapshot["somaticFeedback"] = false;
            if (MentalCanvas != null) snapshot["mentalCanvas"] = MentalCanvas.ToData();
            if (ExperienceQueue != null) snapshot["experienceQueue"] = ExperienceQueue.ToData();
            if (ActiveDreamSession != null) snapshot["activeDreamSession"] = ActiveDreamSession.ToData();
            if (Dreams != null && Dreams.Episodes.Count > 0) snapshot["dreams"] = Dreams.ToData();
            if (VisualKeyframes != null && VisualKeyframes.Keyframes.Count > 0) snapshot["visualKeyframes"] = VisualKeyframes.ToData();
            if (VocalDevelopment != null) snapshot["vocalDevelopment"] = VocalDevelopment.ToData();
            if (LinguisticAtlas != null) snapshot["linguisticAtlas"] = LinguisticAtlas.ToData();
            return snapshot;
        }

        public static AgentPersistentState FromJson(string json, bool beginNewSession)
        {
            var data = MiniJson.AsObject(MiniJson.Parse(json));
            ExperienceCheckpointStorage.Unpack(data);
            if (data.TryGetValue("anatomyVersion", out object anatomyVersion) &&
                MiniJson.AsInt(anatomyVersion) != HumanoidAnatomy.GeneratorVersion)
                throw new System.FormatException("Unsupported humanoid anatomy generator version.");
            var state = new AgentPersistentState
            {
                AgentId = MiniJson.AsString(data["agentId"]),
                DisplayName = MiniJson.AsString(data["displayName"]),
                BirthSeed = MiniJson.AsInt(data["birthSeed"]),
                Generation = MiniJson.AsInt(data["generation"]),
                Day = MiniJson.AsInt(data["day"]),
                Sex = data.ContainsKey("sex") ? MiniJson.AsString(data["sex"]) : "",
                BeliefsCorrect = data.ContainsKey("beliefsCorrect") ? MiniJson.AsInt(data["beliefsCorrect"]) : 0,
                BeliefsTried = data.ContainsKey("beliefsTried") ? MiniJson.AsInt(data["beliefsTried"]) : 0
            };
            state.Emotions = new EmotionState(state.BirthSeed);
            state.Physiology = new PhysiologyState(state.BirthSeed);
            if (data.ContainsKey("emotions")) state.Emotions.LoadData(MiniJson.AsObject(data["emotions"]));
            if (data.ContainsKey("ageDays"))
            {
                float age = MiniJson.AsFloat(data["ageDays"]);
                if (float.IsNaN(age) || float.IsInfinity(age) || age < 0f)
                    throw new System.FormatException("Saved developmental age is out of range.");
                state.Physiology.AgeDays = age;
            }
            if (data.ContainsKey("heartRate")) state.Physiology.HeartRate = MiniJson.AsFloat(data["heartRate"]);
            if (data.ContainsKey("energy")) state.Physiology.Energy = MiniJson.AsFloat(data["energy"]);
            state.Physiology.SetGeneration(state.Generation);
            if (data.ContainsKey("library")) state.Library = LibraryThree.FromData(MiniJson.AsObject(data["library"]));
            if (data.ContainsKey("muscles")) state.Muscles = MuscleMemoryLibrary.FromData(MiniJson.AsArray(data["muscles"]));
            if (data.ContainsKey("infant") && data["infant"] != null) state.Infant.LoadData(MiniJson.AsObject(data["infant"]));
            else state.Infant.Reset();
            if (data.ContainsKey("lexicon") && data["lexicon"] != null) state.Lexicon.LoadData(MiniJson.AsArray(data["lexicon"]));
            if (data.TryGetValue("expression", out object expression) && expression != null)
                state.Expression = ExpressiveDevelopment.FromData(MiniJson.AsObject(expression));
            if (data.TryGetValue("intention", out object intention) && intention != null)
                state.Intention = SpontaneousIntention.FromData(MiniJson.AsObject(intention));
            if (data.TryGetValue("sketch", out object sketch) && sketch != null)
                state.Sketch = CreativeSketch.FromData(MiniJson.AsObject(sketch));
            if (data.TryGetValue("motionInquiry", out object inquiry) && inquiry != null)
                state.MotionStudy = MotionInquiry.FromData(MiniJson.AsObject(inquiry));
            if (data.TryGetValue("education", out object education) && education != null)
                state.Education = TeachingFollowUp.FromData(MiniJson.AsObject(education));
            if (data.TryGetValue("skinMoisture", out object moisture) && moisture != null)
                state.Moisture.Restore(moisture);
            if (data.TryGetValue("objectAttention", out object objectAttention) && objectAttention != null)
                state.ObjectAttention = GroundedObjectAttention.FromData(MiniJson.AsObject(objectAttention));
            if (data.TryGetValue("somatic", out var somatic) && somatic != null)
                state.Somatic = SomaticField.FromData(somatic);
            if (data.TryGetValue("somaticFeedback", out var feedback))
                state.SomaticFeedbackEnabled = MiniJson.AsBool(feedback);
            if (data.ContainsKey("competence") && data["competence"] != null) state.Competence.LoadData(MiniJson.AsObject(data["competence"]));
            state.Development.InitializeFromSeed(state.BirthSeed);
            if (data.ContainsKey("development") && data["development"] != null) state.Development.LoadData(MiniJson.AsObject(data["development"]));
            if (data.ContainsKey("attachment") && data["attachment"] != null) state.Attachment.LoadData(MiniJson.AsObject(data["attachment"]));
            if (data.ContainsKey("assistedLocomotion") && data["assistedLocomotion"] != null) state.AssistedLocomotion.LoadData(MiniJson.AsObject(data["assistedLocomotion"]));
            if (data.ContainsKey("locomotorExperiment") && data["locomotorExperiment"] != null) state.LocomotorExperiment.LoadData(MiniJson.AsObject(data["locomotorExperiment"]));
            state.Walker = new WalkLearner(state.BirthSeed);
            state.Walker.Memory = state.Muscles;
            if (data.ContainsKey("genome"))
            {
                float best = data.ContainsKey("bestDistance") ? MiniJson.AsFloat(data["bestDistance"]) : state.Walker.BestDistance;
                state.Walker.LoadGenome(MiniJson.AsArray(data["genome"]), best);
            }
            if (data.TryGetValue("cameraModel", out var cameraModel))
                state.CameraModel = CameraWorldModel.FromData(MiniJson.AsObject(cameraModel));
            if (data.TryGetValue("ocular", out var ocular))
                state.Ocular = OcularState.FromData(MiniJson.AsObject(ocular));
            if (data.TryGetValue("concentration", out var concentration))
                state.Concentration = Concentration.FromData(MiniJson.AsObject(concentration));
            if (data.TryGetValue("culture", out var culture))
                state.Culture = CulturalStudy.FromData(MiniJson.AsObject(culture));
            if (data.TryGetValue("wakingViewTrial", out var wakingViewTrial))
                state.WakingViewTrial = WakingViewExperiment.FromData(MiniJson.AsObject(wakingViewTrial));
            if (data.TryGetValue("reachModel", out var reachModel))
                state.ReachModel = ReachSelfModel.FromData(MiniJson.AsObject(reachModel));
            if (data.TryGetValue("humanExpression", out var humanExpr) && humanExpr != null)
                state.HumanExpression = HumanExpressionLibrary.FromData(MiniJson.AsObject(humanExpr));
            if (data.TryGetValue("libraryMasks", out var masksObj))
                state.LibraryMasks = (LibraryAblationMask)MiniJson.AsInt(masksObj);
            if (data.TryGetValue("navigation", out var navigation) && navigation != null)
                state.Navigation = PossibilityNavigationState.FromData(MiniJson.AsObject(navigation));
            if (data.TryGetValue("mindCloud", out var mindCloud) && mindCloud != null)
                state.MindCloud = MindCloud.FromData(MiniJson.AsObject(mindCloud));
            if (data.TryGetValue("hybridWetware", out var hybridWetware) && hybridWetware != null)
                state.HybridWetware = ReciprocalWetwareBridge.FromData(MiniJson.AsObject(hybridWetware));
            if (data.TryGetValue("callosum", out var callosumObj) && callosumObj != null)
                state.Callosum = ArtificialCorpusCallosum.FromData(MiniJson.AsObject(callosumObj));
            if (data.TryGetValue("mentalCanvas", out var canvasObj) && canvasObj != null)
                state.MentalCanvas = SharedMentalCanvas.FromData(MiniJson.AsObject(canvasObj));
            if (data.TryGetValue("experienceQueue", out var expObj) && expObj != null)
                state.ExperienceQueue = ExperienceBuffer.FromData(MiniJson.AsObject(expObj));
            if (data.TryGetValue("activeDreamSession", out var activeDreamObj) && activeDreamObj != null)
                state.ActiveDreamSession = ProgressiveDreamSession.FromData(MiniJson.AsObject(activeDreamObj));
            if (data.TryGetValue("dreams", out var dreamsObj) && dreamsObj != null)
                state.Dreams = DreamArchive.FromData(MiniJson.AsObject(dreamsObj));
            if (data.TryGetValue("visualKeyframes", out var vkfObj) && vkfObj != null)
                state.VisualKeyframes = VisualKeyframeMemory.FromData(MiniJson.AsObject(vkfObj));
            if (data.TryGetValue("vocalDevelopment", out var vocalObj) && vocalObj != null)
                state.VocalDevelopment = VocalDevelopmentState.FromData(MiniJson.AsObject(vocalObj));
            if (data.TryGetValue("linguisticAtlas", out var atlasObj) && atlasObj != null)
                state.LinguisticAtlas = PersonalLinguisticAtlas.FromData(MiniJson.AsObject(atlasObj));
            if (data.ContainsKey("observations"))
            {
                List<object> rows = MiniJson.AsArray(data["observations"]);
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = MiniJson.AsObject(rows[i]);
                    state.Observations.Add(new VisualObservation
                    {
                        ObjectId = MiniJson.AsString(row["objectId"]),
                        Category = MiniJson.AsString(row["category"]),
                        Color = MiniJson.AsString(row["color"]),
                        Shape = MiniJson.AsString(row["shape"]),
                        Day = MiniJson.AsInt(row["day"]),
                        Trial = MiniJson.AsInt(row["trial"]),
                        BoundX = MiniJson.AsFloat(row["boundX"]),
                        BoundY = MiniJson.AsFloat(row["boundY"]),
                        BoundW = MiniJson.AsFloat(row["boundW"]),
                        BoundH = MiniJson.AsFloat(row["boundH"]),
                        WorldX = MiniJson.AsFloat(row["worldX"]),
                        WorldY = MiniJson.AsFloat(row["worldY"]),
                        WorldZ = MiniJson.AsFloat(row["worldZ"]),
                        Appearance = MiniJson.AsString(row["appearance"]),
                        PixelCount = MiniJson.AsInt(row["pixelCount"]),
                        Source = row.TryGetValue("source", out var source) ? MiniJson.AsString(source) : null,
                        CameraHeadingDeg = row.TryGetValue("cameraHeadingDeg", out var heading)
                            ? MiniJson.AsFloat(heading) : (float?)null
                    });
                }
            }
            if (beginNewSession)
            {
                state.Generation += 1;
                state.Physiology.SetGeneration(state.Generation);
            }
            return state;
        }
    }

    public static class AgentSaveFile
    {
        public static AgentPersistentState Load(string path)
        {
            try
            {
                return AgentPersistentState.FromJson(File.ReadAllText(path), true);
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (System.Exception error) when (error is System.FormatException ||
                error is System.InvalidCastException || error is System.NullReferenceException ||
                error is System.OverflowException || error is KeyNotFoundException)
            {
                throw new InvalidDataException("Cannot read saved individual at " + path, error);
            }
        }

        public static void Save(string path, AgentPersistentState state)
        {
            byte[] data = Encoding.UTF8.GetBytes(state.ToJson());
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string pending = path + "." + System.Guid.NewGuid().ToString("N") + ".pending";
            try
            {
                using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write))
                {
                    stream.Write(data, 0, data.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(pending, path, null);
                else File.Move(pending, path);
            }
            finally
            {
                File.Delete(pending);
            }
        }
    }

    public sealed class NurseryOptions
    {
        public int WalkIterations = 12;
        public int ObjectEncounters = 3;
        public bool PerformanceMode = true;
    }

    /// <summary>
    /// One persistent nursery. Awake time gathers experience.
    /// Night replays it, amends Library III, and lets Library II dream.
    /// </summary>
    public sealed class NurserySimulator
    {
        public PopulationConfig Population;
        public GroupMind Groups = new GroupMind();
        public IPeerChannel Peers;
        public HiddenRuleWorld World = new HiddenRuleWorld { ShiftAt = 2 };
        public List<ObjectInstance> Objects;
        public Dictionary<string, AgentPersistentState> Babies = new Dictionary<string, AgentPersistentState>();
        public Dictionary<string, AgentMind> Minds = new Dictionary<string, AgentMind>();
        public List<GrowthSample> Growth = new List<GrowthSample>();
        public List<DreamProp> LastDream = new List<DreamProp>();
        public NurseryOptions Options = new NurseryOptions();
        public int Day;

        public static NurserySimulator Create(PopulationConfig population, NurseryOptions options)
        {
            var sim = new NurserySimulator
            {
                Population = population,
                Objects = HiddenRuleWorld.StandardPool(),
                Options = options ?? new NurseryOptions(),
                Peers = new InProcessPeerChannel()
            };
            List<PersonSpec> babies = population.Babies();
            for (int i = 0; i < babies.Count; i++)
            {
                AgentPersistentState state = AgentPersistentState.CreateNew(babies[i]);
                sim.Babies[babies[i].Id] = state;
                var mind = new AgentMind(babies[i].BirthSeed, MindCondition.Full);
                mind.Library = state.Library;
                sim.Minds[babies[i].Id] = mind;
            }
            return sim;
        }

        public void RunDays(int days)
        {
            for (int i = 0; i < days; i++) RunDay();
        }

        public void RunDay()
        {
            Groups.Step(Day, 0, 99);
            PublishMentorPoses();
            List<PersonSpec> babies = Population.Babies();
            for (int i = 0; i < babies.Count; i++)
            {
                Awake(babies[i]);
            }
            for (int i = 0; i < babies.Count; i++)
            {
                Night(babies[i]);
            }
            Day++;
            foreach (var pair in Babies) pair.Value.Day = Day;
        }

        void PublishMentorPoses()
        {
            List<PersonSpec> mentors = Population.Mentors();
            for (int i = 0; i < mentors.Count; i++)
            {
                PersonSpec mentor = mentors[i];
                string clip = ClipFor(Groups.GoalFor(mentor));
                PoseTrace trace = MentorMotion.Record(mentor.Id, clip, 1.2f, 0.1f, mentor.BirthSeed);
                Peers.PublishPose(mentor.Id, trace);
            }
            // Babies also publish their current attempt, so peers can imitate a body, not a file.
            foreach (var pair in Babies)
            {
                var trace = new PoseTrace { SourceId = pair.Key };
                for (int f = 0; f < 8; f++)
                {
                    BodyPose pose = pair.Value.Walker.PoseAt(f * 0.15f);
                    trace.Frames.Add(new PoseFrame
                    {
                        SourceId = pair.Key,
                        Time = f * 0.15f,
                        Angles = pose.ToArray()
                    });
                }
                Peers.PublishPose(pair.Key, trace);
            }
        }

        void Awake(PersonSpec baby)
        {
            AgentPersistentState state = Babies[baby.Id];
            AgentMind mind = Minds[baby.Id];
            EmotionState mood = state.Emotions;
            mood.Excite(0.15f, 0f, 0f, 0f, 0.12f);
            for (int i = 0; i < 8; i++) mood.Tick(0.2f);
            var rng = new SeededRandom(baby.BirthSeed + Day * 131 + 7);
            PoseTrace model = WeightedTrace(baby, rng);
            var mapper = new PoseMapper(baby.BirthSeed);
            if (model != null) model = mapper.MapTrace(model);
            int iterations = Options.PerformanceMode ? System.Math.Max(4, Options.WalkIterations / 2) : Options.WalkIterations;
            float before = state.Walker.BestDistance;
            state.Walker.Practice(iterations, mood.Exploration, rng, model, SocialAttention.RoleModelWeight(baby, Population.Find(DominantModelId(baby))) * 0.35f);
            if (state.Walker.BestDistance > before + 0.05f) mood.Excite(0f, 0f, 0.25f, -0.05f, 0.05f);
            else mood.Excite(0.05f, 0.12f, 0f, 0.08f, 0.05f);
            var worldRng = new SeededRandom(baby.BirthSeed + Day * 17);
            int hits = 0;
            int tries = 0;
            for (int e = 0; e < Options.ObjectEncounters; e++)
            {
                ObjectInstance obj = Objects[worldRng.NextInt(Objects.Count)];
                TrialDecision decision = mind.Encounter(obj, Day * 10 + e, World);
                tries++;
                if (decision.Correct) hits++;
                state.Observations.Add(new VisualObservation
                {
                    ObjectId = obj.Id,
                    Category = obj.CategoryLabel,
                    Color = obj.Color,
                    Shape = obj.Shape,
                    Day = Day,
                    Trial = e,
                    WorldX = obj.WorldX,
                    WorldY = obj.WorldY,
                    WorldZ = obj.WorldZ,
                    Appearance = obj.CategoryLabel,
                    PixelCount = 12,
                    BoundW = 0.2f,
                    BoundH = 0.2f
                });
                if (!decision.Correct) mood.Excite(0.04f, 0.08f, 0f, 0f, 0f);
            }
            state.BeliefsCorrect += hits;
            state.BeliefsTried += tries;
            PoseTrace leaderTrace = Peers.Latest(Population.LeaderOf(baby.Group).Id);
            float similarity = state.Walker.Similarity(leaderTrace);
            Growth.Add(Sample(state, "awake", similarity));
        }

        void Night(PersonSpec baby)
        {
            AgentPersistentState state = Babies[baby.Id];
            var rng = new SeededRandom(baby.BirthSeed + Day * 900 + 3);
            var recombinator = new DreamRecombinator();
            List<DreamProp> dream = recombinator.Remix(state.Observations, new LibraryTwo(), rng);
            LastDream = dream;
            PersonSpec leader = Population.LeaderOf(baby.Group);
            PoseTrace replay = Peers.Latest(leader.Id);
            if (replay != null)
            {
                var mapper = new PoseMapper(baby.BirthSeed);
                state.Walker.BlendToward(mapper.MapTrace(replay), 0.25f * state.Emotions.LearningRate + 0.05f);
            }
            // Dream hypotheses are filed, not substituted for experience.
            if (state.Observations.Count > 0)
            {
                VisualObservation last = state.Observations[state.Observations.Count - 1];
                string idea = "dream:" + last.Color + "+" + last.Shape;
                state.Library.NoteIdea(idea, "harmful", 0.15f, Day, "library-II-dream");
            }
            state.Emotions.Excite(-0.05f, -0.1f, 0.05f, -0.15f, -0.45f);
            for (int i = 0; i < 10; i++) state.Emotions.Tick(0.25f);
            PoseTrace leaderTrace = Peers.Latest(leader.Id);
            Growth.Add(Sample(state, "night", state.Walker.Similarity(leaderTrace)));
        }

        PoseTrace WeightedTrace(PersonSpec baby, SeededRandom rng)
        {
            // Sample a person to imitate with probability proportional to attention.
            // The baby only receives that person's pose trace.
            List<PersonSpec> others = Population.People;
            float total = 0f;
            for (int i = 0; i < others.Count; i++)
            {
                total += SocialAttention.AttentionWeight(baby, others[i]);
            }
            float pick = rng.NextFloat() * total;
            float run = 0f;
            for (int i = 0; i < others.Count; i++)
            {
                run += SocialAttention.AttentionWeight(baby, others[i]);
                if (run >= pick)
                {
                    return Peers.Latest(others[i].Id);
                }
            }
            return Peers.Latest(Population.LeaderOf(baby.Group).Id);
        }

        string DominantModelId(PersonSpec baby)
        {
            PersonSpec model = Population.PrimaryRoleModel(baby);
            return model != null ? model.Id : Population.LeaderOf(baby.Group).Id;
        }

        GrowthSample Sample(AgentPersistentState state, string phase, float similarity)
        {
            EmotionState e = state.Emotions;
            return new GrowthSample
            {
                Day = Day,
                AgentId = state.AgentId,
                Generation = state.Generation,
                MotorDistance = state.Walker.BestDistance,
                RomCoverage = state.Muscles.RomCoverage(),
                BeliefAccuracy = state.BeliefAccuracy,
                GaitSimilarity = similarity,
                Curiosity = e.Curiosity,
                Frustration = e.Frustration,
                Satisfaction = e.Satisfaction,
                Fear = e.FearOfFalling,
                Fatigue = e.Fatigue,
                Valence = e.Valence,
                Arousal = e.Arousal,
                SleepPressure = e.SleepPressure,
                Phase = phase
            };
        }

        public static string ClipFor(GroupGoal goal)
        {
            if (goal == GroupGoal.Rest) return "sit";
            if (goal == GroupGoal.PracticeGesture) return "gesture";
            if (goal == GroupGoal.InspectObjects) return "idle";
            return "walk";
        }

        public void WriteGrowthCsv(string path)
        {
            var header = new List<string>
            {
                "day", "agent_id", "generation", "phase", "motor_distance", "rom_coverage",
                "belief_accuracy", "gait_similarity", "curiosity", "frustration", "satisfaction",
                "fear", "fatigue", "valence", "arousal", "sleep_pressure"
            };
            var rows = new List<IList<string>>();
            for (int i = 0; i < Growth.Count; i++)
            {
                GrowthSample g = Growth[i];
                rows.Add(new List<string>
                {
                    g.Day.ToString(),
                    g.AgentId,
                    g.Generation.ToString(),
                    g.Phase,
                    CsvTable.Format(g.MotorDistance),
                    CsvTable.Format(g.RomCoverage),
                    CsvTable.Format(g.BeliefAccuracy),
                    CsvTable.Format(g.GaitSimilarity),
                    CsvTable.Format(g.Curiosity),
                    CsvTable.Format(g.Frustration),
                    CsvTable.Format(g.Satisfaction),
                    CsvTable.Format(g.Fear),
                    CsvTable.Format(g.Fatigue),
                    CsvTable.Format(g.Valence),
                    CsvTable.Format(g.Arousal),
                    CsvTable.Format(g.SleepPressure)
                });
            }
            CsvTable.Write(path, header, rows);
        }
    }
}
