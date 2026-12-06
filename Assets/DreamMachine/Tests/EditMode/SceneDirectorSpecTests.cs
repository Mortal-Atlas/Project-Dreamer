using System;
using System.Collections.Generic;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Universe;
using DreamMachine.Util;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class SceneDirectorSpecTests
    {
        sealed class MaliciousInvalidTransport : ITextToSpecTransport
        {
            public bool IsAvailable => true;
            public bool TryTranslateToJsonSpec(string naturalLanguagePrompt, out string specJson)
            {
                // Deliberately emits an invalid schema missing locations & cast to prove validation gate rejects it.
                specJson = "{\"schemaVersion\":1,\"worldId\":\"\",\"locations\":[],\"cast\":[]}";
                return true;
            }
        }

        [Test]
        public void RuleBasedTranslatorProducesValidInspectableSpecAndRejectsUnvalidatedTransportOutput()
        {
            var translator = new NaturalLanguageSceneTranslator { ModelTransport = new MaliciousInvalidTransport() };
            SceneDirectorSpec spec = translator.Translate(
                "At age 18 Arthur and Alice arrive at a university music festival evening stage with a faulty amplifier and repair kit.");

            Assert.AreEqual("rule-based-nl-draft", spec.TranslatorProvenance);
            Assert.IsTrue(spec.Validate(out List<string> errors), string.Join("; ", errors));
            Assert.AreEqual(2, spec.Cast.Count);
            Assert.IsNotNull(spec.FunctionalObjects.Find(o => o.Id == "stage-amplifier"));
            Assert.IsNotNull(spec.FunctionalObjects.Find(o => o.Id == "spare-part-kit"));

            // Serialization round-trip preserves full SceneDirectorSpec.
            string json = MiniJson.Stringify(spec.ToData());
            SceneDirectorSpec restored = SceneDirectorSpec.FromData(MiniJson.AsObject(MiniJson.Parse(json)));
            Assert.IsTrue(restored.Validate(out _));
            Assert.AreEqual(spec.WorldId, restored.WorldId);
            Assert.AreEqual(spec.Cast.Count, restored.Cast.Count);
        }

        [Test]
        public void SceneWorldBuilderConstructsWorldPreservesBackgroundOriginAndEvaluatesArrivalWithoutScriptingOutcomes()
        {
            var translator = new NaturalLanguageSceneTranslator();
            SceneDirectorSpec spec = translator.Translate(
                "At age 18 Arthur and Alice arrive at a university festival stage with an audio amplifier fault and repair tool kit.");
            spec.Cast[0].BackgroundOrigin = HistoryOrigin.ReconstructedHistory;
            spec.Cast[0].BackgroundNotes = "Practiced troubleshooting audio wiring during club workshops.";
            spec.Cast[0].AttributedTopics.Add("signal-continuity");
            spec.Cast[1].BackgroundOrigin = HistoryOrigin.ExternalTestimony;
            spec.Cast[1].BackgroundNotes = "Played acoustic violin in campus ensembles.";

            FunctionalUniverseEngine engine = SceneWorldBuilder.BuildWorld(spec, out Dictionary<string, AgentPersistentState> cast);
            ArrivalCheckResult arrival = SceneWorldBuilder.EvaluateArrival(spec, engine, cast);
            Assert.IsTrue(arrival.Passed, string.Join("; ", arrival.UnmetReasons));

            AgentPersistentState arthur = cast["son"];
            AgentPersistentState alice = cast["daughter"];
            BeliefRecord arthurBg = arthur.Library.GetOrNull("bg:" + spec.WorldId + ":son");
            BeliefRecord aliceBg = alice.Library.GetOrNull("bg:" + spec.WorldId + ":daughter");

            Assert.IsNotNull(arthurBg);
            Assert.AreEqual(ExperienceOrigin.Reconstructed, arthurBg.Origin, "Reconstructed background must never be tagged Lived.");
            Assert.AreEqual(ExperienceOrigin.ExternalCommunicated, aliceBg.Origin);
            Assert.IsTrue(arthur.HumanExpression.Entries.Any(e => !e.LearnerVerified && e.Topic == spec.Domain));

            // Allow independent Squire cognition to act without scripted outcomes.
            ActionExecutionResult res = UniverseCognitiveRunner.StepSquireDecision(arthur, engine, "diagnose-stage-audio", spec.Domain);
            Assert.AreNotEqual(ActionOutcomeStatus.Inconclusive, res.Status);
        }
    }
}
