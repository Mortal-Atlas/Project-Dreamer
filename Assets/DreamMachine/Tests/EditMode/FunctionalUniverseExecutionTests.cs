using System;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class FunctionalUniverseExecutionTests
    {
        static UniverseWorldState BuildFaultedAudioDeviceWorld(bool includeSpareParts)
        {
            var state = new UniverseWorldState { WorldId = "functional-test" };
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

            if (includeSpareParts)
            {
                state.Objects.Add(new FunctionalObject
                {
                    Id = "spare-part-kit",
                    Name = "Spare Capacitor & Meter Kit",
                    Category = "spare-part-meter-tool",
                    LocationId = "stage"
                });
            }
            return state;
        }

        [Test]
        public void DeviceFaultDiagnosisAndRepairRequireOperationalExecutionAndPrerequisites()
        {
            // Without spare parts: replace-part fails prerequisite, while loose connection reseat works on preamp.
            var worldNoParts = BuildFaultedAudioDeviceWorld(includeSpareParts: false);
            var engineNoParts = new FunctionalUniverseEngine(worldNoParts);
            engineNoParts.SetActorLocation("son", "stage");

            ActionExecutionResult initialOperate = engineNoParts.ExecuteAction(new ActionExecutionRequest
            {
                ActorId = "son", TargetObjectId = "stage-amp", Verb = "operate"
            });
            Assert.AreEqual(ActionOutcomeStatus.FailedExecution, initialOperate.Status);
            Assert.AreEqual("intermittent-hum-no-main-output", initialOperate.FailureReason);

            ActionExecutionResult probePower = engineNoParts.ExecuteAction(new ActionExecutionRequest
            {
                ActorId = "son", TargetObjectId = "stage-amp", TargetComponentId = "power-stage", Verb = "probe"
            });
            Assert.AreEqual(ActionOutcomeStatus.Succeeded, probePower.Status);
            Assert.AreEqual("false", probePower.Consequences[0].ObservedSignals["signalNormal"]);

            ActionExecutionResult blockedReplace = engineNoParts.ExecuteAction(new ActionExecutionRequest
            {
                ActorId = "son", TargetObjectId = "stage-amp", TargetComponentId = "power-stage", Verb = "replace-part"
            });
            Assert.AreEqual(ActionOutcomeStatus.FailedPrerequisite, blockedReplace.Status);
            Assert.AreEqual("missing-spare-part-or-tool", blockedReplace.FailureReason);

            // With spare part kit present: reseating preamp + replacing damaged power-stage capacitor restores normal operation.
            var worldWithParts = BuildFaultedAudioDeviceWorld(includeSpareParts: true);
            var engine = new FunctionalUniverseEngine(worldWithParts);
            engine.SetActorLocation("son", "stage");

            ActionExecutionResult reseat = engine.ExecuteAction(new ActionExecutionRequest
            {
                ActorId = "son", TargetObjectId = "stage-amp", TargetComponentId = "preamp", Verb = "reseat"
            });
            Assert.AreEqual(ActionOutcomeStatus.Succeeded, reseat.Status);
            Assert.IsTrue(reseat.StateChanged);

            ActionExecutionResult replace = engine.ExecuteAction(new ActionExecutionRequest
            {
                ActorId = "son", TargetObjectId = "stage-amp", TargetComponentId = "power-stage", Verb = "replace-part"
            });
            Assert.AreEqual(ActionOutcomeStatus.Succeeded, replace.Status);
            Assert.IsTrue(replace.StateChanged);

            ActionExecutionResult finalOperate = engine.ExecuteAction(new ActionExecutionRequest
            {
                ActorId = "son", TargetObjectId = "stage-amp", Verb = "operate"
            });
            Assert.AreEqual(ActionOutcomeStatus.Succeeded, finalOperate.Status);
            Assert.AreEqual("healthy", worldWithParts.FindObject("stage-amp").ObservableAttributes["status"]);
            Assert.GreaterOrEqual(worldWithParts.EventLedger.Count, 3);
        }

        [Test]
        public void CognitiveRunnerExecutesActionsRecordsPredictionsAndRevisesLibraryThreeWithoutLeakage()
        {
            var world = BuildFaultedAudioDeviceWorld(includeSpareParts: true);
            var engine = new FunctionalUniverseEngine(world);
            engine.SetActorLocation("son", "stage");

            var spec = new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 41 };
            var arthur = AgentPersistentState.CreateNew(spec);
            arthur.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);

            for (int step = 0; step < 6; step++)
            {
                engine.AdvanceFixedStep(0.05);
                ActionExecutionResult result = UniverseCognitiveRunner.StepSquireDecision(arthur, engine, "repair-stage-audio", "festival", searchBudget: 6);
                Assert.AreNotEqual(ActionOutcomeStatus.Inconclusive, result.Status);
            }

            Assert.GreaterOrEqual(arthur.Navigation.DecisionSequence, 6);
            Assert.Greater(arthur.MindCloud.Predictions.Count(p => p.Resolved), 0);
            Assert.Greater(arthur.HybridWetware.TotalPlasticityUpdates, 0);
            Assert.IsTrue(arthur.Library.All().Any(r => r.Id.StartsWith("env:", StringComparison.Ordinal) &&
                !r.Statement.Contains("blown-coupling-capacitor", StringComparison.OrdinalIgnoreCase)));
            Assert.Greater(arthur.Navigation.PersonalAtlasWeights.Count, 0);
        }
    }
}
