using System;
using System.Collections.Generic;
using System.Linq;
using DreamMachine.Audio;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests.EditMode
{
    public sealed class S613CompositionalAndCanvasAcceptanceTests
    {
        [Test]
        public void MultimodalDreamBuilder_ConstructsCoherentAndFragmentedSequences_WithHonestRendererBoundary()
        {
            var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            var agent = AgentPersistentState.CreateNew(pop.Find("son"));
            agent.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            agent.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 4);

            SharedMentalCanvas canvas = agent.EnsureMentalCanvas();
            ExperienceBuffer buffer = agent.EnsureExperienceQueue();
            canvas.ObserveReality("piano", "Grand Piano", "instrument", 2.0f, 0.8f, 1.5f, 0.85f, 0.15f, 0.6f, 100);
            canvas.ProjectInternalExperience(
                CanvasSourceKind.MusicalImagination, "piano_phrase", "Bach Prelude Phrase",
                "Hearing resonant chords beside warm keys", 2.0f, 0.8f, 1.5f,
                0.8f, 0.25f, 0.5f, 150, "mus:bach", "musical-rehearsal",
                audioCue: "piano-resonance", musicalCue: "bach_wtc1_c", tactileCue: "wood-key-weight", proprioceptiveCue: "finger-arch");

            buffer.Enqueue(100, ExperienceItemKind.DreamTask, CanvasSourceKind.MusicalImagination, "Rehearse piano hand posture", "mus:bach", 0.9f, 0.7f, 0.8f, 0.4f, 0.2f, 0f, "piano", "music");
            buffer.Enqueue(150, ExperienceItemKind.UnresolvedQuestion, CanvasSourceKind.ObservedReality, "Why did pedal squeak?", "q:pedal", 0.7f, 0.6f, 0.5f, 0.85f, 0.1f, 0.4f, "piano");

            float[] vec = canvas.EncodeToCallosumVector(16);
            for (int i = 0; i < 4; i++)
                agent.Callosum.StepBidirectional(agent.HybridWetware, 200L + i * 50L, vec, 0.05, "dream:prep");
            for (int f = 0; f < 8; f++)
                agent.Callosum.AdvanceDelivery(400L + f * 50L);

            var cfg = new DreamRenderQualityConfig { Width = 640, Height = 360, DurationSeconds = 3.0f, Fps = 12, QualityPreset = "high" };
            MultimodalDreamSequence coherent = MultimodalDreamBuilder.ConstructDreamSequence(agent, day: 1, simMs: 850L, allowFragmentation: false, renderConfig: cfg);
            Assert.IsFalse(coherent.IsFragmented);
            Assert.GreaterOrEqual(coherent.Frames.Count, 3);
            Assert.IsTrue(coherent.Frames.All(f => !string.IsNullOrEmpty(f.AudioCue) && !string.IsNullOrEmpty(f.ProprioceptiveRehearsal)));
            Assert.AreEqual(1, agent.EnsureDreams().Episodes.Count);

            string manifest = coherent.BuildLtxComfyUiJobManifestJson("Arthur dream");
            Assert.IsTrue(manifest.Contains("\"width\":640") && manifest.Contains("\"fps\":12"));
            Assert.IsTrue(coherent.RenderedVisualFidelityNote.Contains("PNG tests do not imply video generation"));

            MultimodalDreamSequence fragmented = MultimodalDreamBuilder.ConstructDreamSequence(agent, day: 1, simMs: 900L, allowFragmentation: true, renderConfig: cfg, recordIntoArchive: false);
            Assert.IsTrue(fragmented.IsFragmented);
            Assert.Less(fragmented.CognitiveFidelityScore, coherent.CognitiveFidelityScore);
        }

        [Test]
        public void DevelopmentalArtifact_TransfersValidatedMechanisms_AndRejectsMemoryOnlyOrIncompatibleSpecs()
        {
            var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            AgentPersistentState veteran = AgentPersistentState.CreateNew(pop.Find("son"));
            veteran.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            veteran.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 4);

            // Train operational competencies cleanly on veteran.
            float[] expertGenome = new float[veteran.Walker.Genome.Length];
            for (int i = 0; i < expertGenome.Length; i++) expertGenome[i] = 0.25f + i * 0.05f;
            veteran.Walker.LoadGenome(expertGenome.Select(x => (object)x).ToList(), bestDistance: 1.85f);

            var synth = new VoiceSynth(22050);
            var voice = new VoiceParams
            {
                TonguePosition = 0.50f, TongueDiameter = 0.50f, LipOpening = 0.65f,
                Jaw = 0.50f, PitchHz = 140f, Tenseness = 0.6f, Glottal = 1f, Loudness = 0.75f,
                TractLength = 0.17f, BodySize = 1f
            };
            AcousticSignature sig = AcousticSignature.ExtractFromPinkTrombone(synth, voice, new float[640], 640);
            veteran.EnsureVocalDevelopment().PracticeTargetAcoustic("word:hello", sig, 1.0f, iterations: 2, sampleCount: 640);
            veteran.EnsureLinguisticAtlas().ObserveWordOrUnit("word:hello", "hello", LinguisticUnitKind.Word, "greeting", "social", "warm", true, 0.5f, ExperienceOrigin.Lived, 100);

            var registry = new DevelopmentalArtifactRegistry();
            List<DevelopmentalCompetenceArtifact> extracted = registry.ExtractFromValidatedIndividual(veteran, "vet1", "1.0.0", minWalkDistance: 0.25f);
            Assert.AreEqual(4, extracted.Count);
            Assert.IsTrue(extracted.All(a => a.Status == ArtifactValidationStatus.ValidatedFunctional));

            // Add negative controls: MemoryOnly artifact and incompatible neural dimension artifact.
            var memoryOnlyWalk = new DevelopmentalCompetenceArtifact
            {
                ArtifactId = "invalid:memory_walk",
                Domain = ArtifactDomain.BipedalWalkingPolicy,
                Status = ArtifactValidationStatus.MemoryOnly,
                SourceAgentId = "ghost",
                WalkGenome = new float[10],
                WalkBestDistance = 5.0f
            };
            registry.Register(memoryOnlyWalk);

            var incompatibleBridge = new DevelopmentalCompetenceArtifact
            {
                ArtifactId = "invalid:256neuron_bridge",
                Domain = ArtifactDomain.NeuralAndBridgeState,
                Status = ArtifactValidationStatus.ValidatedFunctional,
                ExpectedWetwareNeurons = 256,
                CallosumJson = "{}"
            };
            registry.Register(incompatibleBridge);

            // Apply to recipient individual with matching 128-cell architecture.
            AgentPersistentState recipient = AgentPersistentState.CreateNew(pop.Find("daughter"));
            recipient.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            recipient.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 4);

            Assert.IsTrue(registry.Artifacts["vet1:walk"].TryApplyToIndividual(recipient, 10, out _));
            Assert.AreEqual(1.85f, recipient.Walker.BestDistance, 1e-4f);
            Assert.IsTrue(registry.Artifacts["vet1:vocal"].TryApplyToIndividual(recipient, 10, out _));
            Assert.Greater(recipient.EnsureVocalDevelopment().Repertoire.Count, 0);

            Assert.IsFalse(memoryOnlyWalk.TryApplyToIndividual(recipient, 10, out string memReason));
            Assert.IsTrue(memReason.Contains("MemoryOnly"));
            Assert.IsFalse(incompatibleBridge.TryApplyToIndividual(recipient, 10, out string neuralReason));
            Assert.IsTrue(neuralReason.Contains("neuron count mismatch"));
        }

        [Test]
        public void LifeHistoryComposer_AndMatureCommissioning_PreserveProvenance_EnableUnscriptedDecisionInfluence_AndKeepNewbornControl()
        {
            var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            AgentPersistentState trainedMentor = AgentPersistentState.CreateNew(pop.Find("son"));
            float[] skilledGait = Enumerable.Range(0, trainedMentor.Walker.Genome.Length).Select(i => 0.18f + i * 0.03f).ToArray();
            trainedMentor.Walker.LoadGenome(skilledGait.Select(x => (object)x).ToList(), bestDistance: 1.42f);
            trainedMentor.EnsureLinguisticAtlas().ObserveWordOrUnit("term:oscilloscope", "oscilloscope", LinguisticUnitKind.Word, "lab", "measurement", "tool", true, 0.4f, ExperienceOrigin.Lived, 50);

            var registry = new DevelopmentalArtifactRegistry();
            registry.ExtractFromValidatedIndividual(trainedMentor, "eng", "1.0.0", minWalkDistance: 0.25f);

            var foundation = new DevelopmentalFoundation(
                characterId: "arthur_prior",
                ageYears: 18.0,
                episodes: new[]
                {
                    new FoundationEpisode("ep_walk", 1.2, FoundationSource.Lived, "run_1", "Practiced steady steps across the home hallway", "walk_stable", Array.Empty<string>()),
                    new FoundationEpisode("ep_amp", 14.0, FoundationSource.Lived, "run_1", "Diagnosed an audio ground hum in the home workshop", "fixed_amplifier_hum", new[] { "ep_walk" }),
                    new FoundationEpisode("ep_stage", 17.5, FoundationSource.Observed, "run_1", "Managed acoustic routing before public recital", "balanced_output", new[] { "ep_amp" })
                },
                competencies: new[]
                {
                    new FoundationCompetency("cmp_walk", FoundationDomain.Motor, "v1", "ep_walk"),
                    new FoundationCompetency("cmp_audio", FoundationDomain.PracticalJudgment, "v1", "ep_stage")
                });

            var spec = new SceneDirectorSpec
            {
                WorldId = "festival_mature_s613",
                Domain = "audio_engineering",
                Locations = { new UniverseLocation { Id = "main_stage", Name = "University Stage" } },
                Cast =
                {
                    new CastMemberSpec { Id = "mature_arthur", DisplayName = "Arthur", ArrivalAgeYears = 18.0, StartingLocationId = "main_stage", EnableHybridWetware = true },
                    new CastMemberSpec { Id = "newborn_ctrl", DisplayName = "Newborn", ArrivalAgeYears = 0.0, StartingLocationId = "main_stage", EnableHybridWetware = false }
                }
            };

            FunctionalUniverseEngine engine = SceneWorldBuilder.BuildWorld(spec, out Dictionary<string, AgentPersistentState> cast);
            AgentPersistentState mature = cast["mature_arthur"];
            AgentPersistentState newborn = cast["newborn_ctrl"];

            // Record one genuine prior lived item on mature individual to prove composer NEVER overwrites/falsifies lived records.
            mature.Library.AppendExperience("lived:arrival_check", "Stepped onto main stage platform", "lived", 0.9f, 1, "unit-test", ExperienceOrigin.Lived, "stage");

            var historySpec = new HistoryRecontextualizationSpec
            {
                TargetAgentId = "mature_arthur",
                TargetDisplayName = "Arthur",
                TargetAgeYears = 18.0,
                SourceLocationToken = "home",
                TargetLocationToken = "university-stage",
                Mentors = { "Dr. Vance" },
                Relationships = { "Alice" },
                EducationTopics = { "Acoustics", "Signal Routing" },
                CultureTags = { "symphonic-ensemble" },
                KeyIdeals = { "Verify measurements before acting" },
                Interests = { "amplifiers", "acoustics" }
            };

            ComposedHistoryReport report = SceneWorldBuilder.CommissionMatureIndividual(
                spec, engine, cast, "mature_arthur", foundation, registry, historySpec);

            Assert.IsTrue(report.ChronologyVerified);
            Assert.IsTrue(report.PreArrivalCompetenciesVerified);
            Assert.AreEqual(1, report.PreExistingLivedRecords);
            Assert.AreEqual(1, report.PostComposeLivedRecords, "Lived records must never be overwritten or forged.");
            Assert.AreEqual(1.42f, mature.Walker.BestDistance, 1e-4f);
            Assert.Greater(mature.EnsureMentalCanvas().QueryBySourceKind(CanvasSourceKind.ComposedHistory).Count, 0);
            Assert.AreEqual(0, mature.EnsureMentalCanvas().QueryBySourceKind(CanvasSourceKind.ObservedReality).Count, "Composed history must remain distinguishable from ObservedReality.");
            Assert.IsTrue(mature.Library.All().Any(r => r.Origin == ExperienceOrigin.Reconstructed && r.Statement.Contains("university-stage")));

            // Verify unscripted navigation/decision receives genuine influence from composed history vs fresh newborn control.
            var matureCtx = new PreDecisionContext
            {
                Goal = "Diagnose amplifier hum",
                Tick = 5,
                Curiosity = 0.7f,
                Uncertainty = 0.4f
            };
            matureCtx.RetrievedLibraryThreeIds.Add("comp:arthur_prior:ep_amp");
            matureCtx.Affordances.Add(new AffordanceCue(1, 0, "amp-hum", 0.5f, 1, 1, 0, true, false, 0.70f, 0.78f, 1f));

            NavigationDecisionTrace matureNav = PersonalPossibilityNavigator.Navigate(
                mature.EnsureNavigation().BirthSeed, matureCtx, NavigationMode.SemanticAssociative, searchBudget: 6);
            NavigationDecisionTrace newbornNav = PersonalPossibilityNavigator.Navigate(
                newborn.EnsureNavigation().BirthSeed,
                new PreDecisionContext { Goal = "Diagnose amplifier hum", Tick = 5, Curiosity = 0.4f, Uncertainty = 0.6f },
                NavigationMode.SemanticAssociative, searchBudget: 6);

            Assert.IsNotNull(matureNav);
            Assert.IsNotNull(newbornNav);
            Assert.AreNotEqual(matureNav.Coordinate.ContextHash, newbornNav.Coordinate.ContextHash,
                "Composed mature history and competencies must genuinely alter pre-decision context coordinates vs newborn baseline.");
            Assert.AreEqual(0, newborn.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived));
            Assert.Less(newborn.Walker.BestDistance, mature.Walker.BestDistance);
            TestContext.Out.WriteLine($"Mature18y WalkerBest={mature.Walker.BestDistance:F2} ProvCount={report.Provenances.Count} | NewbornControl WalkerBest={newborn.Walker.BestDistance:F2} Lived={newborn.Library.Count}");
        }
    }
}
