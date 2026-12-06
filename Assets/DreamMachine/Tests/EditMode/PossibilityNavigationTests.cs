using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class PossibilityNavigationTests
    {
        [Test]
        public void FixedLengthNamespacePreservesLeadingZerosAndMapsThreeSymbolLengthTwoAddressFiveToBC()
        {
            var ns = new FixedLengthNamespace("fixed-abc-2", "ABC", 2);
            Assert.AreEqual(new BigInteger(9), ns.SpaceSize);
            Assert.AreEqual("AA", ns.UnrankString(0));
            Assert.AreEqual("AB", ns.UnrankString(1));
            Assert.AreEqual("BA", ns.UnrankString(3));
            Assert.AreEqual("BC", ns.UnrankString(5));
            Assert.AreEqual("CC", ns.UnrankString(8));
            Assert.AreEqual(new BigInteger(5), ns.RankString("BC"));
            Assert.AreEqual(new BigInteger(0), ns.RankString("AA"));

            var addr = ns.AddressOfString("BC");
            Assert.AreEqual("v1:fixed-abc-2#5", addr.ToString());
            Assert.IsTrue(CanonicalAddress.TryParse(addr.ToString(), out var parsed));
            Assert.AreEqual(addr, parsed);
            Assert.AreEqual("BC", ns.UnrankAddress(parsed));

            var seen = new HashSet<string>();
            for (int i = 0; i < 9; i++)
            {
                string word = ns.UnrankString(i);
                Assert.AreEqual(2, word.Length);
                Assert.IsTrue(seen.Add(word));
                Assert.AreEqual(new BigInteger(i), ns.RankString(word));
            }
        }

        [Test]
        public void LargeFixedLengthAndVariableNamespacesOperateLazilyWithoutMaterializingSpace()
        {
            var huge = new FixedLengthNamespace("plan-64", "0123456789ABCDEFGHIJKLMNOPQRSTUV", 64);
            Assert.AreEqual(BigInteger.Pow(32, 64), huge.SpaceSize);

            long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
            BigInteger sampleIndex = BigInteger.Pow(32, 48) + new BigInteger(123456789);
            string word = huge.UnrankString(sampleIndex);
            BigInteger roundTrip = huge.RankString(word);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - beforeAlloc;

            Assert.AreEqual(64, word.Length);
            Assert.AreEqual(sampleIndex, roundTrip);
            Assert.Less(allocated, 64 * 1024, "Lazy single-element rank/unrank must stay bounded in memory.");

            var bounded = new BoundedVariableLengthNamespace("bounded-ab", "AB", 1, 3);
            Assert.AreEqual(new BigInteger(14), bounded.SpaceSize);
            Assert.AreEqual("A", bounded.UnrankString(0));
            Assert.AreEqual("AA", bounded.UnrankString(2));
            Assert.AreEqual("BBB", bounded.UnrankString(13));
            for (int i = 0; i < 14; i++)
                Assert.AreEqual(new BigInteger(i), bounded.RankString(bounded.UnrankString(i)));

            var unbounded = new UnboundedFiniteStringNamespace("unbounded-ab", "AB");
            Assert.AreEqual("", unbounded.UnrankString(0));
            Assert.AreEqual("A", unbounded.UnrankString(1));
            Assert.AreEqual("B", unbounded.UnrankString(2));
            Assert.AreEqual("AA", unbounded.UnrankString(3));
            BigInteger largeIdx = BigInteger.Pow(2, 50) + 77;
            Assert.AreEqual(largeIdx, unbounded.RankString(unbounded.UnrankString(largeIdx)));
        }

        [Test]
        public void NamespacesAndAddressesRejectInvalidInputs()
        {
            Assert.Throws<ArgumentException>(() => new FixedLengthNamespace("bad", "AA", 2));
            Assert.Throws<ArgumentException>(() => new FixedLengthNamespace("bad", "A", 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => new FixedLengthNamespace("bad", "AB", 0));

            var ns = new FixedLengthNamespace("ns", "ABC", 2);
            Assert.Throws<ArgumentOutOfRangeException>(() => ns.UnrankString(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => ns.UnrankString(9));
            Assert.Throws<ArgumentException>(() => ns.RankString("A"));
            Assert.Throws<ArgumentException>(() => ns.RankString("AZ"));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CanonicalAddress("ns", -1));
            Assert.IsFalse(CanonicalAddress.TryParse("bad:format", out _));
            Assert.IsFalse(CanonicalAddress.TryParse("v0:ns#1", out _));
            Assert.IsFalse(CanonicalAddress.TryParse("v1:ns#-3", out _));
        }

        [Test]
        public void AlternatingDiagonalPairingInvertsExactLargeBigIntegersAndStaysDistinctFromDenseRectangle()
        {
            var expectedFirstTen = new (int X, int Y)[]
            {
                (0, 0), (1, 0), (0, 1),
                (0, 2), (1, 1), (2, 0),
                (3, 0), (2, 1), (1, 2), (0, 3)
            };
            for (int idx = 0; idx < expectedFirstTen.Length; idx++)
            {
                Assert.AreEqual(new BigInteger(idx), AlternatingDiagonalPairing.Pair(expectedFirstTen[idx].X, expectedFirstTen[idx].Y));
                var back = AlternatingDiagonalPairing.Unpair(idx);
                Assert.AreEqual(new BigInteger(expectedFirstTen[idx].X), back.X);
                Assert.AreEqual(new BigInteger(expectedFirstTen[idx].Y), back.Y);
            }

            var indices = new HashSet<BigInteger>();
            for (int x = 0; x < 20; x++)
            {
                for (int y = 0; y < 20; y++)
                {
                    BigInteger idx = AlternatingDiagonalPairing.Pair(x, y);
                    Assert.IsTrue(indices.Add(idx));
                    var back = AlternatingDiagonalPairing.Unpair(idx);
                    Assert.AreEqual(new BigInteger(x), back.X);
                    Assert.AreEqual(new BigInteger(y), back.Y);
                }
            }

            // Exceeds IEEE-754 double precision (~15-17 digits) to prove exact integer arithmetic.
            BigInteger largeX = BigInteger.Pow(10, 40) + 12345678901234567L;
            BigInteger largeY = BigInteger.Pow(10, 40) + 98765432109876543L;
            BigInteger pairedLarge = AlternatingDiagonalPairing.Pair(largeX, largeY);
            var unpairedLarge = AlternatingDiagonalPairing.Unpair(pairedLarge);
            Assert.AreEqual(largeX, unpairedLarge.X);
            Assert.AreEqual(largeY, unpairedLarge.Y);

            BigInteger[] tuple = { new BigInteger(17), new BigInteger(42), new BigInteger(9), new BigInteger(1023) };
            BigInteger tupleIndex = AlternatingDiagonalPairing.PairTuple(tuple);
            BigInteger[] unpacked = AlternatingDiagonalPairing.UnpairTuple(tupleIndex, 4);
            Assert.AreEqual(tuple, unpacked);

            // Finite rectangle rank is explicitly distinct from diagonal pairing.
            BigInteger diag = AlternatingDiagonalPairing.Pair(2, 1);
            BigInteger rect = AlternatingDiagonalPairing.DenseRectangleRank(2, 1, 4, 4);
            Assert.AreNotEqual(diag, rect);
            Assert.AreEqual((new BigInteger(2), new BigInteger(1)), AlternatingDiagonalPairing.DenseRectangleUnrank(rect, 4, 4));
            Assert.Throws<ArgumentOutOfRangeException>(() => AlternatingDiagonalPairing.Pair(-1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => AlternatingDiagonalPairing.Unpair(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => AlternatingDiagonalPairing.DenseRectangleRank(4, 0, 4, 4));
        }

        [Test]
        public void ChangingLiveContextAltersPreDecisionCoordinateAndGeneratedCandidatesBeforeSelection()
        {
            var birthSeed = new BirthSeedRecord("son", 41, 0);

            PreDecisionContext BuildContext(float energy, float uncertainty, bool replayOnItem2, int failOnItem0)
            {
                var ctx = new PreDecisionContext
                {
                    Tick = 120,
                    LocalTimeSeconds = 6.0f,
                    Goal = uncertainty > 0.5f ? "verify-uncertain-affordances" : "explore",
                    Question = replayOnItem2 ? "revisit:Wooden blocks" : "which-activity",
                    Energy = energy,
                    Hunger = 0.20f,
                    Thirst = 0.15f,
                    Curiosity = 0.72f,
                    Uncertainty = uncertainty,
                    VariationNonce = 3
                };
                ctx.RetrievedLibraryOneSources.Add("library-I:home:Inspect");
                if (failOnItem0 > 0) ctx.RetrievedLibraryThreeIds.Add("home:nav:item:0");
                ctx.Affordances.Add(new AffordanceCue(0, 1, "Picture cards", 0.9f, 0, 0, failOnItem0, false, false, 0.35f, failOnItem0 > 0 ? 0.15f : 0.5f, failOnItem0));
                ctx.Affordances.Add(new AffordanceCue(1, 2, "Ball", 2.4f, 0, 0, 0, false, false, 0.45f, 0.5f, 0f));
                ctx.Affordances.Add(new AffordanceCue(2, 3, "Wooden blocks", 1.8f, 1, 1, 0, false, replayOnItem2, 0.45f, 0.7f, 1f));
                ctx.Affordances.Add(new AffordanceCue(3, 4, "Lidded box", 4.5f, 0, 0, 0, false, false, 0.36f, 0.5f, 0f));
                ctx.Affordances.Add(new AffordanceCue(12, 10, "Shape board", 3.1f, 0, 0, 0, false, false, 0.30f, 0.5f, 0f));
                return ctx;
            }

            var baselineCtx = BuildContext(energy: 0.85f, uncertainty: 0.20f, replayOnItem2: false, failOnItem0: 0);
            var replayAndLowEnergyCtx = BuildContext(energy: 0.18f, uncertainty: 0.68f, replayOnItem2: true, failOnItem0: 2);

            // Equal budget = 3 (strictly smaller than 5 affordances) so candidate generation itself filters what enters consideration.
            var traceA = PersonalPossibilityNavigator.Navigate(birthSeed, baselineCtx, NavigationMode.SemanticAssociative, searchBudget: 3);
            var traceA2 = PersonalPossibilityNavigator.Navigate(birthSeed, baselineCtx, NavigationMode.SemanticAssociative, searchBudget: 3);
            var traceB = PersonalPossibilityNavigator.Navigate(birthSeed, replayAndLowEnergyCtx, NavigationMode.SemanticAssociative, searchBudget: 3);

            Assert.AreEqual(traceA.Coordinate.CoordinateIndex, traceA2.Coordinate.CoordinateIndex);
            CollectionAssert.AreEqual(
                traceA.Candidates.Select(c => c.Address.ToString()).ToArray(),
                traceA2.Candidates.Select(c => c.Address.ToString()).ToArray());

            Assert.AreNotEqual(traceA.Coordinate.CoordinateIndex, traceB.Coordinate.CoordinateIndex);
            var addressesA = traceA.Candidates.Select(c => c.Address.ToString()).ToArray();
            var addressesB = traceB.Candidates.Select(c => c.Address.ToString()).ToArray();
            CollectionAssert.AreNotEqual(addressesA, addressesB);
            Assert.IsTrue(traceB.Candidates.Any(c => c.FollowUpMode == PersonalPossibilityNavigator.FollowUpReplayRevisit));
            Assert.IsTrue(traceB.Candidates.Any(c => c.FollowUpMode == PersonalPossibilityNavigator.FollowUpVerifyFirst));

            // Equal-budget controls (Enumerative / Random / Fixed) generate bounded candidates without semantic replay/verify formulation.
            foreach (var controlMode in new[] { NavigationMode.EnumerativeControl, NavigationMode.RandomControl, NavigationMode.FixedControl })
            {
                var ctrl = PersonalPossibilityNavigator.Navigate(birthSeed, replayAndLowEnergyCtx, controlMode, searchBudget: 3);
                Assert.AreEqual(3, ctrl.Candidates.Count);
                Assert.IsTrue(ctrl.Candidates.All(c => c.FollowUpMode == PersonalPossibilityNavigator.FollowUpDirect));
            }
        }

        [Test]
        public void OrdinaryHouseholdSquiresNavigateWithLiveCoordinatesAndReviseLibraryThreeAcrossCheckpoint()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
            Assert.IsTrue(world.EnableHouseholdLife());

            var son = world.Find("son");
            var daughter = world.Find("daughter");
            Assert.IsNotNull(son.State.Navigation);
            Assert.IsNotNull(daughter.State.Navigation);
            Assert.AreEqual("son", son.State.Navigation.BirthSeed.AgentId);

            world.RunTicks(600);
            Assert.Greater(son.State.Navigation.DecisionSequence, 0);
            Assert.Greater(daughter.State.Navigation.DecisionSequence, 0);
            Assert.Greater(son.State.Navigation.RecentTraces.Count, 0);

            var traceBefore = son.State.Navigation.RecentTraces[0];
            Assert.Greater(traceBefore.Candidates.Count, 0);
            Assert.IsNotNull(traceBefore.SelectedCandidate);
            Assert.IsTrue(traceBefore.SelectedCandidate.Address.IsValid);
            Assert.AreEqual(son.State.Navigation.BirthSeed.Fingerprint, traceBefore.Coordinate.BirthSeedFingerprint);

            var l3Before = son.State.Library.All()
                .Where(r => r.Id.StartsWith("home:nav:item:", StringComparison.Ordinal))
                .ToList();
            Assert.Greater(l3Before.Count, 0, "Completed Squire decisions must write append-only records to Library III.");
            Assert.IsTrue(l3Before.Any(r => r.Source.StartsWith("lived-navigation:", StringComparison.Ordinal)));

            byte[] checkpoint = world.CaptureCheckpoint();
            var restored = WorldSimulation.RestoreCheckpoint(checkpoint);
            var restoredSon = restored.Find("son");
            Assert.IsNotNull(restoredSon.State.Navigation);
            Assert.AreEqual(son.State.Navigation.DecisionSequence, restoredSon.State.Navigation.DecisionSequence);
            Assert.AreEqual(son.State.Navigation.BirthSeed.Fingerprint, restoredSon.State.Navigation.BirthSeed.Fingerprint);
            Assert.AreEqual(son.State.Library.Count, restoredSon.State.Library.Count);

            restored.RunTicks(1000);
            Assert.Greater(restoredSon.State.Navigation.DecisionSequence, son.State.Navigation.DecisionSequence);
            Assert.Greater(restoredSon.State.Library.AppendixCount, son.State.Library.AppendixCount);
        }
    }
}
