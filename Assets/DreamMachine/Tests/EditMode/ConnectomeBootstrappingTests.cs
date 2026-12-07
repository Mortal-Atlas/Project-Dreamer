using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class ConnectomeBootstrappingTests
    {
        [Test]
        public void FlyWireImport_VerifiesProvenanceSha256_MapsNeurotransmitters_AndBuildsDegreeMatchedControl()
        {
            const string neuronsTsv =
                "root_id\tsuper_class\tcell_type\tneuropil\tnt_type\n" +
                "720575940600000101\tsensory\tolfactory_pn\tAL\tACH\n" +
                "720575940600000102\tintrinsic\tKC_g\tMB_CA\tACH\n" +
                "720575940600000103\tintrinsic\tKC_ab\tMB_CA\tACH\n" +
                "720575940600000104\toutput\tMBON_01\tMB_ML\tGABA\n" +
                "720575940600000105\tmodulatory\tPAM_01\tMB_DAN\tDA\n" +
                "720575940600000106\tcentral\tEPG_01\tCX_EB\tACH\n" +
                "720575940600000107\tcentral\tDelta7_01\tCX_PB\tGLUT\n" +
                "720575940600000108\tdescending\tPFL_steering\tCX_FB\tACH\n";

            const string edgesTsv =
                "pre_root_id\tpost_root_id\tsyn_count\tnt_type\n" +
                "720575940600000101\t720575940600000102\t12\tACH\n" +
                "720575940600000101\t720575940600000103\t8\tACH\n" +
                "720575940600000102\t720575940600000104\t16\tACH\n" +
                "720575940600000103\t720575940600000104\t10\tACH\n" +
                "720575940600000104\t720575940600000105\t7\tGABA\n" +
                "720575940600000105\t720575940600000102\t5\tDA\n" +
                "720575940600000106\t720575940600000107\t14\tACH\n" +
                "720575940600000107\t720575940600000108\t9\tGLUT\n" +
                "720575940600000106\t720575940600000108\t11\tACH\n" +
                "720575940600000108\t720575940600000106\t6\tACH\n";

            string expectedSha = FlyWireConnectomeImporter.ComputeTableBundleSha256Hex(edgesTsv, neuronsTsv);
            Assert.Throws<InvalidDataException>(() => FlyWireConnectomeImporter.ImportFromTables(
                edgesTsv, neuronsTsv, "FlyWire Subset", "flywire-fafb-v783", "CC BY 4.0", expectedSha256: "0000deadbeef"));

            ConnectomeGraph imported = FlyWireConnectomeImporter.ImportFromTables(
                edgesTsv, neuronsTsv, "FlyWire Subset", "flywire-fafb-v783", "FlyWire CC BY 4.0", expectedSha);

            Assert.AreEqual(ConnectomeProvenanceKind.RealFlyWireExport, imported.Manifest.ProvenanceKind);
            Assert.AreEqual("flywire-fafb-v783", imported.Manifest.DatasetVersion);
            Assert.AreEqual(expectedSha, imported.Manifest.Sha256);
            Assert.AreEqual(8, imported.Neurons.Count);
            Assert.AreEqual(10, imported.Edges.Count);
            Assert.Greater(imported.Manifest.UnknownParameters.Count, 0);
            Assert.Greater(imported.Manifest.KnownAssumptions.Count, 0);

            Assert.AreEqual((sbyte)1, imported.Neurons[0].Sign);   // ACH
            Assert.AreEqual((sbyte)-1, imported.Neurons[3].Sign);  // GABA
            Assert.AreEqual((sbyte)0, imported.Neurons[4].Sign);   // DA modulatory
            Assert.AreEqual((sbyte)-1, imported.Neurons[6].Sign);  // GLUT in insect CNS

            // Canonical fixture must explicitly declare CanonicalMotifFixture provenance (never raw v783 export).
            ConnectomeGraph fixture = FlyWireConnectomeImporter.BuildMushroomBodyCentralComplexFixture(783);
            Assert.AreEqual(ConnectomeProvenanceKind.CanonicalMotifFixture, fixture.Manifest.ProvenanceKind);
            Assert.AreEqual(96, fixture.Neurons.Count);

            ConnectomeGraph randomized = FlyWireConnectomeImporter.CreateDegreeMatchedRandomizedControl(fixture, seed: 919);
            Assert.AreEqual(ConnectomeProvenanceKind.DegreeMatchedRandomControl, randomized.Manifest.ProvenanceKind);
            Assert.AreEqual(fixture.Neurons.Count, randomized.Neurons.Count);
            Assert.AreEqual(fixture.Edges.Count, randomized.Edges.Count);

            fixture.ComputeInOutDegrees(out int[] bioIn, out int[] bioOut);
            randomized.ComputeInOutDegrees(out int[] rndIn, out int[] rndOut);
            CollectionAssert.AreEqual(bioIn, rndIn, "Exact in-degree sequence must be preserved.");
            CollectionAssert.AreEqual(bioOut, rndOut, "Exact out-degree sequence must be preserved.");

            var bioSet = new HashSet<long>(fixture.Edges.Select(e => ((long)e.PreIndex << 32) | (uint)e.PostIndex));
            var rndSet = new HashSet<long>(randomized.Edges.Select(e => ((long)e.PreIndex << 32) | (uint)e.PostIndex));
            Assert.IsFalse(bioSet.SetEquals(rndSet), "Double-edge swap control must rewire edge topology.");
        }

        [Test]
        public void ConnectomeAdaptation_MapsToHumanoidInterfaces_AndStripsSpeciesSpecificLabels()
        {
            ConnectomeGraph raw = FlyWireConnectomeImporter.BuildMushroomBodyCentralComplexFixture(783);
            Assert.IsFalse(raw.IsSpeciesAdapted);
            Assert.IsTrue(raw.Neurons.Any(n => n.CellClass.Contains("olfactory", StringComparison.OrdinalIgnoreCase)));
            Assert.IsTrue(raw.Neurons.Any(n => n.CellClass.Contains("proboscis", StringComparison.OrdinalIgnoreCase)));

            ConnectomeGraph adapted = ConnectomeAdapter.AdaptForHumanoidSquire(raw);

            Assert.IsTrue(adapted.IsSpeciesAdapted);
            Assert.IsFalse(raw.IsSpeciesAdapted, "Original biological reference must stay unmodified.");
            Assert.Greater(adapted.StrippedSpeciesSpecificLabels.Count, 0);

            foreach (ConnectomeNeuron n in adapted.Neurons)
            {
                Assert.IsFalse(n.CellClass.Contains("olfactory", StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(n.CellClass.Contains("proboscis", StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(n.CellClass.Contains("wing", StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(n.Region.Contains("olfactory", StringComparison.OrdinalIgnoreCase));
            }

            // All 4 Squire input & 4 readout channels must be represented across the adapted scaffold.
            for (int c = 0; c < 4; c++)
            {
                Assert.IsTrue(adapted.Neurons.Any(n => n.HumanoidInputChannel == c), "Missing adapted input channel " + c);
                Assert.IsTrue(adapted.Neurons.Any(n => n.HumanoidOutputChannel == c), "Missing adapted output channel " + c);
            }
        }

        [Test]
        public void ConnectomeDevelopmentalPlasticity_DivergesByExperience_AndRoundTrips64BitCheckpoint()
        {
            ConnectomeGraph adapted = ConnectomeAdapter.AdaptForHumanoidSquire(
                FlyWireConnectomeImporter.BuildMushroomBodyCentralComplexFixture(783));

            var squireA = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 41 });
            var squireB = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 41 });

            ReciprocalWetwareBridge bridgeA = squireA.EnableConnectomeWetware(
                adapted, WetwareBridgeMode.ReciprocalPlastic, WetwareBackendKind.ConnectomeAdaptedPlastic, enableDevelopmentalPlasticity: true);
            ReciprocalWetwareBridge bridgeB = squireB.EnableConnectomeWetware(
                adapted, WetwareBridgeMode.ReciprocalPlastic, WetwareBackendKind.ConnectomeAdaptedPlastic, enableDevelopmentalPlasticity: true);

            // Divergent experiences: Squire A gets strong positive outcomes with rich sensory input;
            // Squire B experiences low sensory stimulation and repeated prediction errors.
            for (int cycle = 0; cycle < 18; cycle++)
            {
                for (int t = 0; t < 12; t++)
                {
                    bridgeA.Advance(0.05f, 0.90f, 0.10f, 0.05f, 0.92f, 0.85f, 0.78f, 0.15f, 0.05f);
                    bridgeB.Advance(0.05f, 0.25f, 0.65f, 0.60f, 0.18f, 0.20f, 0.22f, 0.75f, 0.55f);
                }

                bridgeA.ApplyExperiencedOutcome(cycle + 1, "exp:a:" + cycle, success: true, predictedChance: 0.30f);
                bridgeB.ApplyExperiencedOutcome(cycle + 1, "exp:b:" + cycle, success: false, predictedChance: 0.75f);
            }

            var backendA = (ConnectomeSubstrateBackend)bridgeA.Backend;
            var backendB = (ConnectomeSubstrateBackend)bridgeB.Backend;

            Assert.Greater(backendA.PrunedEdgeCount + backendA.SproutedEdgeCount, 0);
            Assert.Greater(backendB.PrunedEdgeCount + backendB.SproutedEdgeCount, 0);
            Assert.Greater(backendA.StructuralDivergenceFrom(backendB), 0.001f);
            CollectionAssert.AreNotEqual(bridgeA.CopyPopulationRates(), bridgeB.CopyPopulationRates());

            // Full AgentPersistentState JSON checkpoint round-trip preserves connectome topology, pruning/sprouting & 64-bit clock.
            string savedJson = squireA.ToJson();
            AgentPersistentState restoredA = AgentPersistentState.FromJson(savedJson, beginNewSession: false);
            Assert.IsNotNull(restoredA.HybridWetware);
            Assert.AreEqual(WetwareBackendKind.ConnectomeAdaptedPlastic, restoredA.HybridWetware.BackendKind);

            var restoredBackendA = (ConnectomeSubstrateBackend)restoredA.HybridWetware.Backend;
            Assert.AreEqual(backendA.ElapsedMilliseconds, restoredBackendA.ElapsedMilliseconds);
            Assert.AreEqual(backendA.PrunedEdgeCount, restoredBackendA.PrunedEdgeCount);
            Assert.AreEqual(backendA.SproutedEdgeCount, restoredBackendA.SproutedEdgeCount);
            Assert.AreEqual(backendA.Connections, restoredBackendA.Connections);
            Assert.AreEqual(0f, backendA.StructuralDivergenceFrom(restoredBackendA), 1e-6f);

            // Deterministic continuation after restore.
            for (int t = 0; t < 15; t++)
            {
                bridgeA.Advance(0.05f, 0.80f, 0.15f, 0.15f, 0.75f, 0.65f, 0.60f, 0.25f, 0.10f);
                restoredA.HybridWetware.Advance(0.05f, 0.80f, 0.15f, 0.15f, 0.75f, 0.65f, 0.60f, 0.25f, 0.10f);
            }

            Assert.AreEqual(bridgeA.TotalSpikes, restoredA.HybridWetware.TotalSpikes);
            CollectionAssert.AreEqual(bridgeA.CopyPopulationRates(), restoredA.HybridWetware.CopyPopulationRates());
        }

        [Test]
        public void SixConditionComparison_RunsHonestControlledBenchmarkAcrossHouseholdAndFunctionalUniverse()
        {
            ConnectomeGraph unmodified = FlyWireConnectomeImporter.BuildMushroomBodyCentralComplexFixture(783);
            ConnectomeGraph degreeRandom = FlyWireConnectomeImporter.CreateDegreeMatchedRandomizedControl(unmodified, seed: 551);
            ConnectomeGraph adapted = ConnectomeAdapter.AdaptForHumanoidSquire(unmodified);

            var conditions = new[]
            {
                "SiliconOnly",
                "SyntheticLattice",
                "UnmodifiedConnectome",
                "DegreeMatchedRandomConnectome",
                "AdaptedFixedConnectome",
                "AdaptedPlasticConnectome"
            };

            foreach (string condition in conditions)
            {
                // 1. Live HouseholdSimulation benchmark
                var sw = Stopwatch.StartNew();
                var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
                Assert.IsTrue(world.EnableHouseholdLife());
                SimChild son = world.Find("son");
                ReciprocalWetwareBridge hhBridge = AttachCondition(son.State, condition, unmodified, degreeRandom, adapted);

                world.RunTicks(1200);
                sw.Stop();

                var hhPreds = son.State.MindCloud.Predictions.Where(p => p.Resolved).ToList();
                float hhBrier = hhPreds.Count == 0 ? 0f : hhPreds.Average(p => p.BrierError);
                int hhCompleted = son.State.Navigation.RecentTraces.Count(t => t.LifecycleStatus == DecisionLifecycleStatus.Completed);

                // 2. FunctionalUniverseEngine scenario benchmark
                var uniWorld = BuildStageRepairWorld();
                var uniEngine = new FunctionalUniverseEngine(uniWorld);
                uniEngine.SetActorLocation("son", "stage");
                var uniSquire = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 41 });
                ReciprocalWetwareBridge uniBridge = AttachCondition(uniSquire, condition, unmodified, degreeRandom, adapted);

                for (int step = 0; step < 8; step++)
                {
                    uniEngine.AdvanceFixedStep(0.05);
                    UniverseCognitiveRunner.StepSquireDecision(uniSquire, uniEngine, "repair-stage-audio", "festival", searchBudget: 6);
                }

                int pruned = 0, sprouted = 0;
                if (hhBridge.Backend is ConnectomeSubstrateBackend cb)
                {
                    pruned = cb.PrunedEdgeCount;
                    sprouted = cb.SproutedEdgeCount;
                }

                Assert.Greater(son.State.Navigation.DecisionSequence, 0);
                Assert.Greater(uniSquire.Navigation.DecisionSequence, 0);
                Assert.IsFalse(float.IsNaN(hhBrier));
                Assert.IsTrue(uniSquire.Library.All().Any(r => r.Id.StartsWith("env:", StringComparison.Ordinal)));

                if (condition == "SiliconOnly")
                    Assert.AreEqual(0L, hhBridge.TotalSpikes);
                else
                    Assert.Greater(hhBridge.TotalSpikes, 0L);

                if (condition == "AdaptedPlasticConnectome")
                    Assert.Greater(hhBridge.TotalPlasticityUpdates, 0);

                TestContext.WriteLine(
                    $"[{condition}] hhDecisions={son.State.Navigation.DecisionSequence} hhCompleted={hhCompleted} " +
                    $"hhBrier={hhBrier:F4} hhL3={son.State.Library.Count} hhSpikes={hhBridge.TotalSpikes} " +
                    $"pruned={pruned} sprouted={sprouted} wallMs={sw.Elapsed.TotalMilliseconds:F1} | " +
                    $"uniDecisions={uniSquire.Navigation.DecisionSequence} uniL3={uniSquire.Library.Count}");
            }
        }

        static ReciprocalWetwareBridge AttachCondition(
            AgentPersistentState state,
            string condition,
            ConnectomeGraph unmodified,
            ConnectomeGraph degreeRandom,
            ConnectomeGraph adapted)
        {
            switch (condition)
            {
                case "SiliconOnly":
                    return state.EnableHybridWetware(WetwareBridgeMode.SiliconOnly, 128);
                case "SyntheticLattice":
                    return state.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
                case "UnmodifiedConnectome":
                    return state.EnableConnectomeWetware(unmodified, WetwareBridgeMode.FrozenWetware, WetwareBackendKind.ConnectomeUnmodified, enableDevelopmentalPlasticity: false);
                case "DegreeMatchedRandomConnectome":
                    return state.EnableConnectomeWetware(degreeRandom, WetwareBridgeMode.FrozenWetware, WetwareBackendKind.ConnectomeDegreeMatchedRandom, enableDevelopmentalPlasticity: false);
                case "AdaptedFixedConnectome":
                    return state.EnableConnectomeWetware(adapted, WetwareBridgeMode.FrozenWetware, WetwareBackendKind.ConnectomeAdaptedFixed, enableDevelopmentalPlasticity: false);
                case "AdaptedPlasticConnectome":
                    return state.EnableConnectomeWetware(adapted, WetwareBridgeMode.ReciprocalPlastic, WetwareBackendKind.ConnectomeAdaptedPlastic, enableDevelopmentalPlasticity: true);
                default:
                    throw new ArgumentOutOfRangeException(nameof(condition));
            }
        }

        static UniverseWorldState BuildStageRepairWorld()
        {
            var state = new UniverseWorldState { WorldId = "connectome-stage-repair" };
            state.Locations.Add(new UniverseLocation { Id = "stage", Name = "Stage", Domain = "festival" });

            var amp = new FunctionalObject
            {
                Id = "stage-amp",
                Name = "Stage PA Amplifier",
                Category = "audio-equipment",
                LocationId = "stage"
            };
            amp.ObservableAttributes["faultSymptom"] = "intermittent-hum-no-main-output";
            amp.Components.Add(new ComponentState { ComponentId = "psu", Kind = "power-supply", Operational = true });
            amp.Components.Add(new ComponentState { ComponentId = "preamp", Kind = "preamp", Operational = false, InternalFaultCode = "loose-input-jack" });
            amp.Components.Add(new ComponentState { ComponentId = "power-stage", Kind = "amplifier-stage", Operational = false, InternalFaultCode = "blown-coupling-capacitor" });
            amp.Links.Add(new ComponentLink { FromComponentId = "psu", ToComponentId = "preamp", SignalKind = "power", Conducting = true });
            amp.Links.Add(new ComponentLink { FromComponentId = "preamp", ToComponentId = "power-stage", SignalKind = "audio", Conducting = false });
            state.Objects.Add(amp);

            state.Objects.Add(new FunctionalObject
            {
                Id = "spare-part-kit",
                Name = "Spare Capacitor & Meter Kit",
                Category = "spare-part-meter-tool",
                LocationId = "stage"
            });
            return state;
        }
    }
}
