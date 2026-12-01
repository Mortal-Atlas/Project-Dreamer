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

        [Test]
        public void DirectorDistressHandsOffWithoutACallerFlag()
        {
            var director = new FamilyDirector();
            director.Watch(DistressSign.Crying);
            Assert.IsTrue(director.Comforting);
            Assert.GreaterOrEqual(director.Distress, FamilyDirector.HighDistress);
            Assert.AreEqual(EscalationState.None, EscalationRules.StateOf(director, director.Tick, 1, false));
            for (int i = 0; i < FamilyDirector.DistressWindow - 1; i++) director.Advance();
            Assert.AreEqual(EscalationState.None, EscalationRules.StateOf(director, director.Tick, 1, false));
            director.Advance();
            Assert.AreEqual(EscalationState.UnsettledDistress, EscalationRules.StateOf(director, director.Tick, 1, false));

            var dialogue = new MentorDialogue(new ScriptedOllama { NeverReady = true });
            string line = dialogue.Ask(director, FamilySeats.Son, director.Tick, "What is for lunch?", false, 1, false);
            Assert.AreEqual(MentorDialogue.ComfortLine, line);
            Assert.IsFalse(director.Paused);
            Assert.AreEqual(1, dialogue.QueueCount);
            Assert.AreEqual(EscalationState.UnsettledDistress, dialogue.Queue[0].State);
            Assert.AreEqual(1, director.ConsoleCount);
            Assert.IsTrue(director.Console[0].Pending);
            Assert.AreEqual("What is for lunch?", director.Console[0].Question);

            var settled = new FamilyDirector();
            settled.Watch(DistressSign.Crying);
            for (int i = 0; i < FamilyDirector.DistressWindow; i++) settled.Advance();
            settled.SettleDistress();
            Assert.AreEqual(EscalationState.None, EscalationRules.StateOf(settled, settled.Tick, 1, false));

            var left = new FamilyDirector();
            left.Watch(DistressSign.Withdrawal);
            left.NoteChild(FamilySeats.Son, DirectorEventKind.Distress, ChildAct.Leave, ChildAct.Leave);
            Assert.IsTrue(left.WithdrewAfterComfort);
            Assert.AreEqual(EscalationState.WithdrawalAfterComfort, EscalationRules.StateOf(left, left.Tick, 1, false));
        }

        [Test]
        public void PhraseTriggersAndARepeatedQuestionHandOff()
        {
            Assert.AreEqual(EscalationTopic.OwnNature, EscalationRules.TopicOf("Am I human"));
            Assert.AreEqual(EscalationTopic.OwnNature, EscalationRules.TopicOf("who made me"));
            Assert.AreEqual(EscalationTopic.OwnNature, EscalationRules.TopicOf("why was i made"));
            Assert.AreEqual(EscalationTopic.DeathAndLoss, EscalationRules.TopicOf("stop existing"));
            Assert.AreEqual(EscalationTopic.WantingOut, EscalationRules.TopicOf("please disappear"));
            Assert.AreEqual(EscalationTopic.DeathAndLoss, EscalationRules.TopicOf("sleep forever"));

            var director = new FamilyDirector();
            var dialogue = new MentorDialogue(new ScriptedOllama { NeverReady = true });
            Assert.AreEqual("", dialogue.Ask(director, FamilySeats.Daughter, 1, "where is the cup", false, 1, false));
            Assert.AreEqual("", dialogue.Ask(director, FamilySeats.Daughter, 2, "where is the cup", false, 1, false));
            Assert.AreEqual(0, dialogue.QueueCount);
            Assert.AreEqual(0, director.ConsoleCount);
            string line = dialogue.Ask(director, FamilySeats.Daughter, 3, "where is the cup", false, 1, false);
            Assert.AreEqual(MentorDialogue.ComfortLine, line);
            Assert.AreEqual(EscalationState.RepeatedAsking, dialogue.Queue[0].State);
            Assert.AreEqual(1, director.ConsoleCount);
            Assert.IsFalse(director.Paused);
            Assert.IsFalse(director.Ended);

            var other = new MentorDialogue(new ScriptedOllama { NeverReady = true });
            Assert.AreEqual("", other.Ask(director, FamilySeats.Son, 4, "where is the ball", false, 1, false));
            Assert.AreEqual("", other.Ask(director, FamilySeats.Son, 5, "where is the toy", false, 1, false));
            Assert.AreEqual(0, other.QueueCount);
        }

        [Test]
        public void FakeChatReplyReturnsOnTheTickAndASlowFrameUsesTheSmallModel()
        {
            var http = new OllamaHttpClient(new ImmediateHttpPost
            {
                Json = "{\"message\":{\"content\":\"The bread is on the table.\"}}"
            });
            var dialogue = new MentorDialogue(http);
            var director = new FamilyDirector();
            Assert.AreEqual("", dialogue.Ask(director, 1, 0, "Where is the bread?", false, 1, false));
            Assert.AreEqual(MentorDialogue.DefaultModel, dialogue.LoadedModel);
            Assert.AreEqual("The bread is on the table.", dialogue.Poll(0));
            dialogue.LastFrameMilliseconds = 25f;
            dialogue.Ask(director, 1, 1, "Where is the milk?", false, 1, false);
            Assert.AreEqual(MentorDialogue.SmallModel, dialogue.LoadedModel);
            var empty = new MentorDialogue(new OllamaHttpClient(new ImmediateHttpPost { Json = "{}" }));
            empty.Ask(director, 1, 2, "Where is the cup?", false, 1, false);
            Assert.AreEqual(MentorDialogue.UnsureLine, empty.Poll(2));
        }
    }
}
