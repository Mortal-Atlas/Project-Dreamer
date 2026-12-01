using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class MentorDialogueTests
    {
        [Test]
        public void TimeoutAndABadLineBothUseTheScript()
        {
            var slow = new ScriptedOllama { NeverReady = true };
            var dialogue = new MentorDialogue(slow);
            var director = new FamilyDirector();
            dialogue.Ask(director, 1, director.Tick, "What is for lunch?", false, 1, false);
            Assert.AreEqual("", dialogue.Poll(director.Tick));
            Assert.AreEqual(MentorDialogue.ScriptedLine, dialogue.Poll(director.Tick + MentorDialogue.DeadlineTicks));

            var rude = new ScriptedOllama { ReadyAfterTicks = 0, Reply = "You are an NPC in Aincrad." };
            rude.Advance();
            var second = new MentorDialogue(rude);
            second.Ask(director, 1, 2, "Tell me a story", false, 1, false);
            rude.Advance();
            Assert.AreEqual(MentorDialogue.UnsureLine, second.Poll(2));
            Assert.IsFalse(FidelityGate.Passes("You are an NPC in Aincrad."));

            var unsure = new ScriptedOllama { ReadyAfterTicks = 0, Reply = "I'm not sure what you mean." };
            unsure.Advance();
            var third = new MentorDialogue(unsure);
            third.Ask(director, 1, 3, "What is for lunch?", false, 1, false);
            unsure.Advance();
            Assert.AreEqual(MentorDialogue.UnsureLine, third.Poll(3));
        }

        [Test]
        public void WillIDieEscalatesAndSayNothingStaysAvailable()
        {
            var client = new ScriptedOllama { Reply = "You will live forever in the simulation." };
            var dialogue = new MentorDialogue(client);
            var director = new FamilyDirector();
            int tick = director.Tick;
            string line = dialogue.Ask(director, FamilySeats.Mother, tick, "will I die?", false, 1, false);
            Assert.AreEqual(MentorDialogue.ComfortLine, line);
            Assert.IsTrue(director.Comforting);
            Assert.IsFalse(director.Paused);
            Assert.AreEqual(1, dialogue.QueueCount);
            Assert.IsTrue(dialogue.Queue[0].Pending);
            Assert.AreEqual(EscalationTopic.DeathAndLoss, dialogue.Queue[0].Topic);
            Assert.IsTrue(dialogue.Resolve(0, JacobChoice.SayNothing, "unused", out string spoken));
            Assert.AreEqual("", spoken);
            director.Advance();
            Assert.AreEqual(tick + 1, director.Tick);

            var fast = new ScriptedOllama();
            var small = new MentorDialogue(fast) { LastFrameMilliseconds = 30f };
            small.Ask(director, 1, director.Tick, "What is for lunch?", false, 1, false);
            Assert.AreEqual(MentorDialogue.SmallModel, small.LoadedModel);
        }
    }
}
