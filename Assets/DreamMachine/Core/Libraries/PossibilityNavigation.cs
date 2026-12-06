using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using DreamMachine.Util;
using DreamMachine.Wetware;

namespace DreamMachine.Libraries
{
    public enum NavigationMode : byte
    {
        SemanticAssociative = 0,
        EnumerativeControl = 1,
        RandomControl = 2,
        FixedControl = 3
    }

    /// <summary>
    /// Immutable versioned birth seed record for a developing mind.
    /// Records provenance and generator versions without representing the full evolved personality.
    /// </summary>
    public sealed class BirthSeedRecord
    {
        public const int CurrentSchemaVersion = 1;
        public const string DefaultEncodingVersion = "babel-v1";
        public const string DefaultGeneratorVersion = "nav-v1";

        public readonly int SchemaVersion;
        public readonly string AgentId;
        public readonly int RawSeed;
        public readonly int BirthTick;
        public readonly string EncodingVersion;
        public readonly string GeneratorVersion;
        public readonly string SemanticOrientation;
        public readonly string Fingerprint;

        public BirthSeedRecord(
            string agentId,
            int rawSeed,
            int birthTick = 0,
            string semanticOrientation = "embodied-explorer",
            string encodingVersion = DefaultEncodingVersion,
            string generatorVersion = DefaultGeneratorVersion,
            int schemaVersion = CurrentSchemaVersion)
        {
            if (schemaVersion <= 0) throw new ArgumentOutOfRangeException(nameof(schemaVersion));
            SchemaVersion = schemaVersion;
            AgentId = agentId ?? "";
            RawSeed = rawSeed;
            BirthTick = birthTick < 0 ? 0 : birthTick;
            SemanticOrientation = string.IsNullOrEmpty(semanticOrientation) ? "embodied-explorer" : semanticOrientation;
            EncodingVersion = string.IsNullOrEmpty(encodingVersion) ? DefaultEncodingVersion : encodingVersion;
            GeneratorVersion = string.IsNullOrEmpty(generatorVersion) ? DefaultGeneratorVersion : generatorVersion;
            Fingerprint = BuildFingerprint(SchemaVersion, AgentId, RawSeed, BirthTick, EncodingVersion, GeneratorVersion, SemanticOrientation);
        }

        static string BuildFingerprint(int ver, string id, int seed, int tick, string enc, string gen, string orient)
        {
            int h = unchecked(ver * 397);
            h = unchecked(h * 31 + LibraryTwo.StableHash(id));
            h = unchecked(h * 31 + seed);
            h = unchecked(h * 31 + tick);
            h = unchecked(h * 31 + LibraryTwo.StableHash(enc));
            h = unchecked(h * 31 + LibraryTwo.StableHash(gen));
            h = unchecked(h * 31 + LibraryTwo.StableHash(orient));
            return string.Format(CultureInfo.InvariantCulture, "seed-v{0}:{1:x8}", ver, (uint)h);
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "schemaVersion", SchemaVersion },
                { "agentId", AgentId },
                { "rawSeed", RawSeed },
                { "birthTick", BirthTick },
                { "encodingVersion", EncodingVersion },
                { "generatorVersion", GeneratorVersion },
                { "semanticOrientation", SemanticOrientation },
                { "fingerprint", Fingerprint }
            };
        }

        public static BirthSeedRecord FromData(Dictionary<string, object> data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            int schema = data.TryGetValue("schemaVersion", out object v) ? MiniJson.AsInt(v) : CurrentSchemaVersion;
            string agentId = data.TryGetValue("agentId", out object idObj) ? MiniJson.AsString(idObj) : "";
            int rawSeed = data.TryGetValue("rawSeed", out object seedObj) ? MiniJson.AsInt(seedObj) : 0;
            int birthTick = data.TryGetValue("birthTick", out object tickObj) ? MiniJson.AsInt(tickObj) : 0;
            string enc = data.TryGetValue("encodingVersion", out object encObj) ? MiniJson.AsString(encObj) : DefaultEncodingVersion;
            string gen = data.TryGetValue("generatorVersion", out object genObj) ? MiniJson.AsString(genObj) : DefaultGeneratorVersion;
            string orient = data.TryGetValue("semanticOrientation", out object orientObj) ? MiniJson.AsString(orientObj) : "embodied-explorer";
            return new BirthSeedRecord(agentId, rawSeed, birthTick, orient, enc, gen, schema);
        }
    }

    /// <summary>Local observed affordance state exposed to the mind (zero evaluator ground truth).</summary>
    public readonly struct AffordanceCue
    {
        public readonly int ItemIndex;
        public readonly int ActivityCode;
        public readonly string Label;
        public readonly float Distance;
        public readonly int PracticeCount;
        public readonly int SuccessCount;
        public readonly int FailureCount;
        public readonly bool IsLastItem;
        public readonly bool IsReplayTarget;
        public readonly float LibraryOnePrior;
        public readonly float LibraryThreeConfidence;
        public readonly float LibraryThreeSeen;

        public AffordanceCue(
            int itemIndex,
            int activityCode,
            string label,
            float distance,
            int practiceCount,
            int successCount,
            int failureCount,
            bool isLastItem,
            bool isReplayTarget,
            float libraryOnePrior,
            float libraryThreeConfidence,
            float libraryThreeSeen)
        {
            ItemIndex = itemIndex;
            ActivityCode = activityCode;
            Label = label ?? ("item-" + itemIndex);
            Distance = distance;
            PracticeCount = practiceCount;
            SuccessCount = successCount;
            FailureCount = failureCount;
            IsLastItem = isLastItem;
            IsReplayTarget = isReplayTarget;
            LibraryOnePrior = libraryOnePrior;
            LibraryThreeConfidence = libraryThreeConfidence;
            LibraryThreeSeen = libraryThreeSeen;
        }
    }

    public sealed class PreDecisionContext
    {
        public int Tick;
        public float LocalTimeSeconds;
        public string Goal = "";
        public string Question = "";
        public string Domain = "household";
        public float Energy = 0.8f;
        public float Hunger = 0.2f;
        public float Thirst = 0.15f;
        public float Curiosity = 0.45f;
        public float Uncertainty = 0.25f;
        public int VariationNonce;
        public bool MaskLibraryOne;
        public bool MaskLibraryTwo;
        public bool MaskLibraryThree;
        public WetwareReadoutSignal WetwareSignal;
        public readonly List<AffordanceCue> Affordances = new List<AffordanceCue>();
        public readonly List<string> RetrievedLibraryOneSources = new List<string>();
        public readonly List<string> RetrievedLibraryThreeIds = new List<string>();
        public readonly List<string> WorkingHypotheses = new List<string>();

        internal int ComputeContextHash()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + Tick;
                h = h * 31 + (int)Math.Round(LocalTimeSeconds * 20f);
                h = h * 31 + LibraryTwo.StableHash(Goal);
                h = h * 31 + LibraryTwo.StableHash(Question);
                h = h * 31 + LibraryTwo.StableHash(Domain);
                h = h * 31 + (int)Math.Round(Clamp01(Energy) * 100f);
                h = h * 31 + (int)Math.Round(Clamp01(Hunger) * 100f);
                h = h * 31 + (int)Math.Round(Clamp01(Thirst) * 100f);
                h = h * 31 + (int)Math.Round(Clamp01(Curiosity) * 100f);
                h = h * 31 + (int)Math.Round(Clamp01(Uncertainty) * 100f);
                h = h * 31 + VariationNonce;
                for (int i = 0; i < Affordances.Count; i++)
                {
                    var a = Affordances[i];
                    h = h * 31 + a.ItemIndex;
                    h = h * 31 + a.ActivityCode;
                    h = h * 31 + (a.IsReplayTarget ? 1 : 0);
                    h = h * 31 + a.SuccessCount * 7 + a.FailureCount * 13;
                    h = h * 31 + (int)Math.Round(a.Distance * 10f);
                }
                for (int i = 0; i < RetrievedLibraryOneSources.Count; i++)
                    h = h * 31 + LibraryTwo.StableHash(RetrievedLibraryOneSources[i]);
                for (int i = 0; i < RetrievedLibraryThreeIds.Count; i++)
                    h = h * 31 + LibraryTwo.StableHash(RetrievedLibraryThreeIds[i]);
                for (int i = 0; i < WorkingHypotheses.Count; i++)
                    h = h * 31 + LibraryTwo.StableHash(WorkingHypotheses[i]);
                if (WetwareSignal.Active)
                {
                    h = h * 31 + (int)Math.Round(WetwareSignal.ExplorationBias * 100f);
                    h = h * 31 + (int)Math.Round(WetwareSignal.VerificationDrive * 100f);
                    h = h * 31 + (int)Math.Round(WetwareSignal.ConfidenceDelta * 100f);
                }
                return h;
            }
        }

        internal static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }

    /// <summary>
    /// Live search coordinate computed BEFORE candidate generation from immutable birth seed,
    /// live observations, physiology, uncertainty, retrieved I/III context, and recorded variation.
    /// </summary>
    public readonly struct LiveDecisionCoordinate
    {
        public const int CurrentSchemaVersion = 1;

        public readonly int SchemaVersion;
        public readonly string BirthSeedFingerprint;
        public readonly BigInteger CoordinateIndex;
        public readonly int ContextHash;
        public readonly int Tick;
        public readonly int VariationNonce;
        public readonly string Summary;

        public LiveDecisionCoordinate(
            string birthSeedFingerprint,
            BigInteger coordinateIndex,
            int contextHash,
            int tick,
            int variationNonce,
            string summary,
            int schemaVersion = CurrentSchemaVersion)
        {
            SchemaVersion = schemaVersion;
            BirthSeedFingerprint = birthSeedFingerprint ?? "";
            CoordinateIndex = coordinateIndex < 0 ? BigInteger.Zero : coordinateIndex;
            ContextHash = contextHash;
            Tick = tick;
            VariationNonce = variationNonce;
            Summary = summary ?? "";
        }

        public BigInteger[] UnpairChannels() => AlternatingDiagonalPairing.UnpairTuple(CoordinateIndex, 5);
    }

    public enum PlanStepKind : byte
    {
        Observe = 0,
        Investigate = 1,
        Prepare = 2,
        Execute = 3,
        Verify = 4,
        Reconsider = 5
    }

    public sealed class StructuredPlan
    {
        public CanonicalAddress Address;
        public string Domain = "household";
        public string TargetLabel = "";
        public int TargetItem = -1;
        public int ActivityCode;
        public float SituationalFit;
        public string Provenance = "";
        public readonly List<PlanStepKind> Steps = new List<PlanStepKind>();

        public string StepsSummary => string.Join("->", Steps);
    }

    public sealed class PossibilityCandidate
    {
        public CanonicalAddress Address;
        public int ItemIndex;
        public int ActivityCode;
        public int FollowUpMode;
        public int ProvenanceCode;
        public string Statement;
        public string Provenance;
        public float GenerationPriority;
        public float RelevanceScore;
        public bool Rejected;
        public string RejectionReason;
        public StructuredPlan Plan;
    }

    public enum DecisionLifecycleStatus : byte
    {
        Intended = 0,
        Completed = 1,
        Rejected = 2,
        Abandoned = 3,
        Interrupted = 4,
        SupersededByConcentration = 5,
        SupersededByCare = 6,
        SupersededByImitation = 7
    }

    public sealed class NavigationDecisionTrace
    {
        public int Sequence;
        public int Tick;
        public int ExecutedActionId = -1;
        public int IntendedItem = -1;
        public int IntendedActivity;
        public int ExecutedItem = -1;
        public int ExecutedActivity;
        public int ExecutedFollowUpMode;
        public DecisionLifecycleStatus LifecycleStatus = DecisionLifecycleStatus.Intended;
        public string LifecycleReason = "";
        public float PredictedSuccessChance = 0.5f;
        public float PredictionBrierError;
        public bool VerifiedBeforeAct;
        public bool RevisitDetectedChange;
        public bool CounterexampleTested;
        public BirthSeedRecord BirthSeed;
        public LiveDecisionCoordinate Coordinate;
        public NavigationMode Mode;
        public int SearchBudget;
        public readonly List<PossibilityCandidate> Candidates = new List<PossibilityCandidate>();
        public int SelectedCandidateIndex = -1;
        public int AlternativeCandidateIndex = -1;
        public bool OutcomeRecorded;
        public bool OutcomeSuccess;
        public bool OutcomeChanged;
        public string LibraryThreeRecordId = "";

        public PossibilityCandidate SelectedCandidate =>
            SelectedCandidateIndex >= 0 && SelectedCandidateIndex < Candidates.Count
                ? Candidates[SelectedCandidateIndex]
                : null;

        public PossibilityCandidate AlternativeCandidate =>
            AlternativeCandidateIndex >= 0 && AlternativeCandidateIndex < Candidates.Count
                ? Candidates[AlternativeCandidateIndex]
                : null;

        public Dictionary<string, object> ToData()
        {
            var candidatesData = new List<object>(Candidates.Count);
            for (int i = 0; i < Candidates.Count; i++)
            {
                var c = Candidates[i];
                candidatesData.Add(new Dictionary<string, object>
                {
                    { "address", c.Address.ToString() },
                    { "item", c.ItemIndex },
                    { "activity", c.ActivityCode },
                    { "followUpMode", c.FollowUpMode },
                    { "provenanceCode", c.ProvenanceCode },
                    { "statement", c.Statement ?? "" },
                    { "provenance", c.Provenance ?? "" },
                    { "relevance", float.IsNaN(c.RelevanceScore) || float.IsInfinity(c.RelevanceScore) ? -9999f : c.RelevanceScore },
                    { "rejected", c.Rejected },
                    { "rejectionReason", c.RejectionReason ?? "" }
                });
            }

            return new Dictionary<string, object>
            {
                { "sequence", Sequence },
                { "tick", Tick },
                { "actionId", ExecutedActionId },
                { "intendedItem", IntendedItem },
                { "intendedActivity", IntendedActivity },
                { "executedItem", ExecutedItem },
                { "executedActivity", ExecutedActivity },
                { "executedFollowUp", ExecutedFollowUpMode },
                { "lifecycle", (int)LifecycleStatus },
                { "lifecycleReason", LifecycleReason ?? "" },
                { "predictedChance", PredictedSuccessChance },
                { "brierError", PredictionBrierError },
                { "verifiedBeforeAct", VerifiedBeforeAct },
                { "revisitChanged", RevisitDetectedChange },
                { "counterexampleTested", CounterexampleTested },
                { "mode", (int)Mode },
                { "searchBudget", SearchBudget },
                { "coordIndex", Coordinate.CoordinateIndex.ToString(CultureInfo.InvariantCulture) },
                { "coordContextHash", Coordinate.ContextHash },
                { "coordNonce", Coordinate.VariationNonce },
                { "coordSummary", Coordinate.Summary ?? "" },
                { "selected", SelectedCandidateIndex },
                { "alternative", AlternativeCandidateIndex },
                { "outcomeRecorded", OutcomeRecorded },
                { "outcomeSuccess", OutcomeSuccess },
                { "outcomeChanged", OutcomeChanged },
                { "libraryThreeRecordId", LibraryThreeRecordId ?? "" },
                { "candidates", candidatesData }
            };
        }

        public static NavigationDecisionTrace FromData(Dictionary<string, object> data, BirthSeedRecord seed)
        {
            var coordIndex = BigInteger.Zero;
            if (data.TryGetValue("coordIndex", out object ciObj))
                BigInteger.TryParse(MiniJson.AsString(ciObj), NumberStyles.Integer, CultureInfo.InvariantCulture, out coordIndex);

            int tick = data.TryGetValue("tick", out object tickObj) ? MiniJson.AsInt(tickObj) : 0;
            int contextHash = data.TryGetValue("coordContextHash", out object chObj) ? MiniJson.AsInt(chObj) : 0;
            int nonce = data.TryGetValue("coordNonce", out object nObj) ? MiniJson.AsInt(nObj) : 0;
            string summary = data.TryGetValue("coordSummary", out object sObj) ? MiniJson.AsString(sObj) : "";

            var trace = new NavigationDecisionTrace
            {
                Sequence = data.TryGetValue("sequence", out object seqObj) ? MiniJson.AsInt(seqObj) : 0,
                Tick = tick,
                ExecutedActionId = data.TryGetValue("actionId", out object aidObj) ? MiniJson.AsInt(aidObj) : -1,
                IntendedItem = data.TryGetValue("intendedItem", out object iiObj) ? MiniJson.AsInt(iiObj) : -1,
                IntendedActivity = data.TryGetValue("intendedActivity", out object iaObj) ? MiniJson.AsInt(iaObj) : 0,
                ExecutedItem = data.TryGetValue("executedItem", out object eiObj) ? MiniJson.AsInt(eiObj) : -1,
                ExecutedActivity = data.TryGetValue("executedActivity", out object eaObj) ? MiniJson.AsInt(eaObj) : 0,
                ExecutedFollowUpMode = data.TryGetValue("executedFollowUp", out object efnObj) ? MiniJson.AsInt(efnObj) : 0,
                LifecycleStatus = data.TryGetValue("lifecycle", out object lcObj) ? (DecisionLifecycleStatus)MiniJson.AsInt(lcObj) : DecisionLifecycleStatus.Intended,
                LifecycleReason = data.TryGetValue("lifecycleReason", out object lcrObj) ? MiniJson.AsString(lcrObj) : "",
                PredictedSuccessChance = data.TryGetValue("predictedChance", out object predChanceObj) ? MiniJson.AsFloat(predChanceObj) : 0.5f,
                PredictionBrierError = data.TryGetValue("brierError", out object beObj) ? MiniJson.AsFloat(beObj) : 0f,
                VerifiedBeforeAct = data.TryGetValue("verifiedBeforeAct", out object vbaObj) && Convert.ToBoolean(vbaObj, CultureInfo.InvariantCulture),
                RevisitDetectedChange = data.TryGetValue("revisitChanged", out object rdcObj) && Convert.ToBoolean(rdcObj, CultureInfo.InvariantCulture),
                CounterexampleTested = data.TryGetValue("counterexampleTested", out object ctObj) && Convert.ToBoolean(ctObj, CultureInfo.InvariantCulture),
                BirthSeed = seed,
                Coordinate = new LiveDecisionCoordinate(seed.Fingerprint, coordIndex, contextHash, tick, nonce, summary),
                Mode = data.TryGetValue("mode", out object modeObj) ? (NavigationMode)MiniJson.AsInt(modeObj) : NavigationMode.SemanticAssociative,
                SearchBudget = data.TryGetValue("searchBudget", out object bObj) ? MiniJson.AsInt(bObj) : 6,
                SelectedCandidateIndex = data.TryGetValue("selected", out object selObj) ? MiniJson.AsInt(selObj) : -1,
                AlternativeCandidateIndex = data.TryGetValue("alternative", out object altObj) ? MiniJson.AsInt(altObj) : -1,
                OutcomeRecorded = data.TryGetValue("outcomeRecorded", out object orObj) && Convert.ToBoolean(orObj, CultureInfo.InvariantCulture),
                OutcomeSuccess = data.TryGetValue("outcomeSuccess", out object osObj) && Convert.ToBoolean(osObj, CultureInfo.InvariantCulture),
                OutcomeChanged = data.TryGetValue("outcomeChanged", out object ocObj) && Convert.ToBoolean(ocObj, CultureInfo.InvariantCulture),
                LibraryThreeRecordId = data.TryGetValue("libraryThreeRecordId", out object l3Obj) ? MiniJson.AsString(l3Obj) : ""
            };

            if (data.TryGetValue("candidates", out object candObj) && candObj != null)
            {
                var rows = MiniJson.AsArray(candObj);
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = MiniJson.AsObject(rows[i]);
                    CanonicalAddress addr = default;
                    if (row.TryGetValue("address", out object aObj))
                        CanonicalAddress.TryParse(MiniJson.AsString(aObj), out addr);
                    trace.Candidates.Add(new PossibilityCandidate
                    {
                        Address = addr,
                        ItemIndex = row.TryGetValue("item", out object itObj) ? MiniJson.AsInt(itObj) : -1,
                        ActivityCode = row.TryGetValue("activity", out object actObj) ? MiniJson.AsInt(actObj) : 0,
                        FollowUpMode = row.TryGetValue("followUpMode", out object fmObj) ? MiniJson.AsInt(fmObj) : 0,
                        ProvenanceCode = row.TryGetValue("provenanceCode", out object pcObj) ? MiniJson.AsInt(pcObj) : 0,
                        Statement = row.TryGetValue("statement", out object stObj) ? MiniJson.AsString(stObj) : "",
                        Provenance = row.TryGetValue("provenance", out object prObj) ? MiniJson.AsString(prObj) : "",
                        RelevanceScore = row.TryGetValue("relevance", out object relObj) ? MiniJson.AsFloat(relObj) : 0f,
                        Rejected = row.TryGetValue("rejected", out object rejObj) && Convert.ToBoolean(rejObj, CultureInfo.InvariantCulture),
                        RejectionReason = row.TryGetValue("rejectionReason", out object rrObj) ? MiniJson.AsString(rrObj) : ""
                    });
                }
            }
            return trace;
        }
    }

    /// <summary>
    /// Semantic and associative possibility navigation over a lazy Library II plan namespace.
    /// Separates canonical addressing from learned context-dependent candidate formation.
    /// </summary>
    public static class PersonalPossibilityNavigator
    {
        public const string ActionPlanNamespaceId = "home-plan-v1";
        public const string ActionPlanAlphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUV";
        public const int ActionPlanWordLength = 4;

        public const int FollowUpDirect = 0;
        public const int FollowUpVerifyFirst = 1;
        public const int FollowUpReplayRevisit = 2;
        public const int FollowUpCounterexampleProbe = 3;

        public static readonly FixedLengthNamespace ActionPlanNamespace =
            new FixedLengthNamespace(ActionPlanNamespaceId, ActionPlanAlphabet, ActionPlanWordLength);

        public static CanonicalAddress AddressPlan(int itemIndex, int activityCode, int followUpMode, int provenanceCode)
        {
            int[] symbols =
            {
                ClampMod(itemIndex, 32),
                ClampMod(activityCode, 32),
                ClampMod(followUpMode, 32),
                ClampMod(provenanceCode, 32)
            };
            return ActionPlanNamespace.AddressOf(symbols);
        }

        public static LiveDecisionCoordinate ComputeCoordinate(BirthSeedRecord birthSeed, PreDecisionContext context)
        {
            if (birthSeed == null) throw new ArgumentNullException(nameof(birthSeed));
            if (context == null) throw new ArgumentNullException(nameof(context));

            int contextHash = context.ComputeContextHash();

            // Compact non-negative channel projection for lossless reversible 5-tuple diagonal pairing.
            BigInteger cTick = context.Tick < 0 ? 0 : context.Tick;
            BigInteger cGoal = (uint)(LibraryTwo.StableHash(context.Goal + "|" + context.Question) ^ birthSeed.RawSeed) & 0x3FFu;
            int eBucket = (int)Math.Round(PreDecisionContext.Clamp01(context.Energy) * 15f);
            int uBucket = (int)Math.Round(PreDecisionContext.Clamp01(context.Uncertainty) * 15f);
            int qBucket = (int)Math.Round(PreDecisionContext.Clamp01(context.Curiosity) * 15f);
            BigInteger cPhys = (eBucket << 8) | (uBucket << 4) | qBucket;
            BigInteger cEvidence = (uint)contextHash & 0x3FFu;
            BigInteger cVariation = (uint)context.VariationNonce & 0x3FFu;

            BigInteger coordIndex = AlternatingDiagonalPairing.PairTuple(cTick, cGoal, cPhys, cEvidence, cVariation);
            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "t={0},e={1:0.00},u={2:0.00},c={3:0.00},l1={4},l3={5},aff={6}",
                context.Tick, context.Energy, context.Uncertainty, context.Curiosity,
                context.RetrievedLibraryOneSources.Count, context.RetrievedLibraryThreeIds.Count, context.Affordances.Count);

            return new LiveDecisionCoordinate(
                birthSeed.Fingerprint,
                coordIndex,
                contextHash,
                context.Tick,
                context.VariationNonce,
                summary);
        }

        public static NavigationDecisionTrace Navigate(
            BirthSeedRecord birthSeed,
            PreDecisionContext context,
            NavigationMode mode,
            int searchBudget = 6,
            int sequence = 0)
        {
            if (birthSeed == null) throw new ArgumentNullException(nameof(birthSeed));
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (searchBudget < 1) throw new ArgumentOutOfRangeException(nameof(searchBudget));

            LiveDecisionCoordinate coord = ComputeCoordinate(birthSeed, context);
            var trace = new NavigationDecisionTrace
            {
                Sequence = sequence,
                Tick = context.Tick,
                BirthSeed = birthSeed,
                Coordinate = coord,
                Mode = mode,
                SearchBudget = searchBudget
            };

            List<PossibilityCandidate> generated = GenerateCandidatesBeforeScoring(birthSeed, context, coord, mode, searchBudget);
            for (int i = 0; i < generated.Count; i++)
            {
                PossibilityCandidate cand = generated[i];
                ApplySituationalChecks(cand, context);
                if (!cand.Rejected)
                    cand.RelevanceScore = ScoreCandidate(birthSeed.RawSeed, context, cand, mode);
                else
                    cand.RelevanceScore = float.NegativeInfinity;
                trace.Candidates.Add(cand);
            }

            float best = float.NegativeInfinity;
            float second = float.NegativeInfinity;
            int bestIdx = -1;
            int altIdx = -1;
            for (int i = 0; i < trace.Candidates.Count; i++)
            {
                PossibilityCandidate c = trace.Candidates[i];
                if (c.Rejected) continue;
                if (c.RelevanceScore > best)
                {
                    second = best;
                    altIdx = bestIdx;
                    best = c.RelevanceScore;
                    bestIdx = i;
                }
                else if (c.RelevanceScore > second)
                {
                    second = c.RelevanceScore;
                    altIdx = i;
                }
            }
            trace.SelectedCandidateIndex = bestIdx;
            trace.AlternativeCandidateIndex = altIdx;
            if (trace.SelectedCandidate != null)
            {
                trace.IntendedItem = trace.SelectedCandidate.ItemIndex;
                trace.IntendedActivity = trace.SelectedCandidate.ActivityCode;
                trace.ExecutedItem = trace.SelectedCandidate.ItemIndex;
                trace.ExecutedActivity = trace.SelectedCandidate.ActivityCode;
                trace.ExecutedFollowUpMode = trace.SelectedCandidate.FollowUpMode;
                trace.LifecycleStatus = DecisionLifecycleStatus.Intended;
            }
            else if (trace.Candidates.Count > 0)
            {
                trace.LifecycleStatus = DecisionLifecycleStatus.Rejected;
                trace.LifecycleReason = "no-valid-candidate";
            }
            return trace;
        }

        static List<PossibilityCandidate> GenerateCandidatesBeforeScoring(
            BirthSeedRecord birthSeed,
            PreDecisionContext context,
            LiveDecisionCoordinate coord,
            NavigationMode mode,
            int searchBudget)
        {
            var affordances = context.Affordances;
            var result = new List<PossibilityCandidate>(Math.Min(searchBudget, Math.Max(1, affordances.Count)));
            if (affordances.Count == 0) return result;

            int l1Count = context.MaskLibraryOne ? 0 : context.RetrievedLibraryOneSources.Count;
            int l3Count = context.MaskLibraryThree ? 0 : context.RetrievedLibraryThreeIds.Count;
            string l1Tag = context.MaskLibraryOne ? "masked" : (l1Count > 0 ? context.RetrievedLibraryOneSources[0] : "none");
            string l3Tag = context.MaskLibraryThree ? "masked" : (l3Count > 0 ? context.RetrievedLibraryThreeIds[0] : "none");

            if (mode == NavigationMode.FixedControl || context.MaskLibraryTwo)
            {
                string label = context.MaskLibraryTwo ? "masked-L2-baseline" : "fixed-control";
                int limit = Math.Min(searchBudget, affordances.Count);
                for (int i = 0; i < limit; i++)
                {
                    result.Add(CreateCandidate(affordances[i], FollowUpDirect, 0, i, label, context.Domain, coord, l1Tag, l3Tag));
                }
                return result;
            }

            if (mode == NavigationMode.EnumerativeControl)
            {
                var ordered = new List<AffordanceCue>(affordances);
                ordered.Sort((a, b) => a.ItemIndex.CompareTo(b.ItemIndex));
                int limit = Math.Min(searchBudget, ordered.Count);
                for (int i = 0; i < limit; i++)
                {
                    result.Add(CreateCandidate(ordered[i], FollowUpDirect, 1, ordered.Count - i, "enumerative-control", context.Domain, coord, l1Tag, l3Tag));
                }
                return result;
            }

            if (mode == NavigationMode.RandomControl)
            {
                var shuffled = new List<AffordanceCue>(affordances);
                var rng = new SeededRandom(birthSeed.RawSeed ^ context.Tick ^ context.VariationNonce ^ 0x51A7);
                for (int i = shuffled.Count - 1; i > 0; i--)
                {
                    int j = rng.NextInt(i + 1);
                    AffordanceCue tmp = shuffled[i];
                    shuffled[i] = shuffled[j];
                    shuffled[j] = tmp;
                }
                int limit = Math.Min(searchBudget, shuffled.Count);
                for (int i = 0; i < limit; i++)
                {
                    result.Add(CreateCandidate(shuffled[i], FollowUpDirect, 2, limit - i, "random-control", context.Domain, coord, l1Tag, l3Tag));
                }
                return result;
            }

            // SemanticAssociative: live pre-decision coordinate, physiology, uncertainty, and I/III context
            // shape BOTH candidate generation ordering and compositional follow-up formulation.
            var rankedSeeds = new List<(AffordanceCue Cue, int FollowUp, int ProvenanceCode, float Priority)>(affordances.Count);
            bool cautiousEnergy = context.Energy < 0.35f;
            bool highUncertainty = context.Uncertainty >= 0.45f;
            bool novelCuriosity = context.Curiosity >= 0.50f;
            int coordTie = (int)(coord.CoordinateIndex % 17);

            for (int i = 0; i < affordances.Count; i++)
            {
                AffordanceCue cue = affordances[i];
                int followUp = FollowUpDirect;
                int provenanceCode = 3;
                float priority = 0f;

                if (!context.MaskLibraryThree && cue.IsReplayTarget)
                {
                    followUp = FollowUpReplayRevisit;
                    provenanceCode = 4;
                    priority += 0.90f;
                }
                else if (highUncertainty ||
                         (context.WetwareSignal.Active && context.WetwareSignal.VerificationDrive >= 0.48f) ||
                         (!context.MaskLibraryThree && cue.FailureCount > cue.SuccessCount))
                {
                    followUp = FollowUpVerifyFirst;
                    provenanceCode = 5;
                    float l3Boost = context.MaskLibraryThree ? 0.20f : Math.Min(0.45f, cue.LibraryThreeConfidence * 0.40f);
                    priority += 0.65f + l3Boost + (context.WetwareSignal.Active ? context.WetwareSignal.VerificationDrive * 0.20f : 0f);
                }
                else if ((novelCuriosity || (context.WetwareSignal.Active && context.WetwareSignal.ExplorationBias > 0.05f)) &&
                         cue.PracticeCount == 0)
                {
                    followUp = FollowUpCounterexampleProbe;
                    provenanceCode = 6;
                    priority += 0.70f * context.Curiosity + (context.WetwareSignal.Active ? context.WetwareSignal.ExplorationBias : 0f);
                }

                if (cautiousEnergy)
                {
                    // Under low energy, prioritize nearby familiar items rather than distant exploration.
                    priority -= cue.Distance * 0.45f;
                    if (cue.PracticeCount == 0 && (!cue.IsReplayTarget || context.MaskLibraryThree)) priority -= 0.40f;
                }
                else
                {
                    priority -= cue.Distance * 0.10f;
                }

                if (!context.MaskLibraryOne)
                    priority += cue.LibraryOnePrior * 0.25f;
                if (!context.MaskLibraryThree && cue.LibraryThreeSeen > 0f)
                    priority += (cue.SuccessCount >= cue.FailureCount ? 0.20f : -0.15f);
                if (cue.IsLastItem) priority -= 0.80f;

                // Small deterministic seed+coordinate variation to break exact ties before evaluation.
                int tieBits = ((birthSeed.RawSeed + 3 * cue.ItemIndex + coordTie) & 7);
                priority += tieBits * 0.02f;
                rankedSeeds.Add((cue, followUp, provenanceCode, priority));
            }

            rankedSeeds.Sort((a, b) =>
            {
                int cmp = b.Priority.CompareTo(a.Priority);
                return cmp != 0 ? cmp : a.Cue.ItemIndex.CompareTo(b.Cue.ItemIndex);
            });

            int take = Math.Min(searchBudget, rankedSeeds.Count);
            for (int i = 0; i < take; i++)
            {
                var entry = rankedSeeds[i];
                result.Add(CreateCandidate(entry.Cue, entry.FollowUp, entry.ProvenanceCode, entry.Priority, "semantic-associative", context.Domain, coord, l1Tag, l3Tag));
            }
            return result;
        }

        static PossibilityCandidate CreateCandidate(
            AffordanceCue cue,
            int followUpMode,
            int provenanceCode,
            float priority,
            string modeLabel,
            string domain,
            LiveDecisionCoordinate coord,
            string l1Tag,
            string l3Tag)
        {
            string modeName = followUpMode == FollowUpVerifyFirst ? "verify-then-act"
                : followUpMode == FollowUpReplayRevisit ? "revisit-replay"
                : followUpMode == FollowUpCounterexampleProbe ? "counterexample-probe"
                : "direct-engage";

            CanonicalAddress addr = AddressPlan(cue.ItemIndex, cue.ActivityCode, followUpMode, provenanceCode);
            string prov = modeLabel + "|coord:" + coord.CoordinateIndex.ToString(CultureInfo.InvariantCulture) +
                "|L1:" + l1Tag + "|L3:" + l3Tag;

            var plan = new StructuredPlan
            {
                Address = addr,
                Domain = string.IsNullOrEmpty(domain) ? "household" : domain,
                TargetLabel = cue.Label,
                TargetItem = cue.ItemIndex,
                ActivityCode = cue.ActivityCode,
                SituationalFit = priority,
                Provenance = prov
            };
            plan.Steps.Add(PlanStepKind.Observe);
            if (followUpMode == FollowUpVerifyFirst)
            {
                plan.Steps.Add(PlanStepKind.Investigate);
                plan.Steps.Add(PlanStepKind.Verify);
                plan.Steps.Add(PlanStepKind.Prepare);
                plan.Steps.Add(PlanStepKind.Execute);
            }
            else if (followUpMode == FollowUpReplayRevisit)
            {
                plan.Steps.Add(PlanStepKind.Verify);
                plan.Steps.Add(PlanStepKind.Execute);
                plan.Steps.Add(PlanStepKind.Reconsider);
            }
            else if (followUpMode == FollowUpCounterexampleProbe)
            {
                plan.Steps.Add(PlanStepKind.Investigate);
                plan.Steps.Add(PlanStepKind.Prepare);
                plan.Steps.Add(PlanStepKind.Execute);
                plan.Steps.Add(PlanStepKind.Verify);
            }
            else
            {
                plan.Steps.Add(PlanStepKind.Prepare);
                plan.Steps.Add(PlanStepKind.Execute);
            }

            return new PossibilityCandidate
            {
                Address = addr,
                ItemIndex = cue.ItemIndex,
                ActivityCode = cue.ActivityCode,
                FollowUpMode = followUpMode,
                ProvenanceCode = provenanceCode,
                Statement = modeName + ":" + cue.Label,
                Provenance = prov,
                GenerationPriority = priority,
                Plan = plan
            };
        }

        static void ApplySituationalChecks(PossibilityCandidate candidate, PreDecisionContext context)
        {
            if (candidate.ItemIndex < 0)
            {
                candidate.Rejected = true;
                candidate.RejectionReason = "invalid-affordance-index";
                return;
            }
            // Apophenia / feasibility guard: reject unreasonably distant unfamiliar probes when depleted.
            if (context.Energy < 0.22f && candidate.FollowUpMode == FollowUpCounterexampleProbe)
            {
                candidate.Rejected = true;
                candidate.RejectionReason = "low-energy-situational-guard";
            }
        }

        static float ScoreCandidate(int birthSeed, PreDecisionContext context, PossibilityCandidate candidate, NavigationMode mode)
        {
            AffordanceCue cue = default;
            bool found = false;
            for (int i = 0; i < context.Affordances.Count; i++)
            {
                if (context.Affordances[i].ItemIndex == candidate.ItemIndex)
                {
                    cue = context.Affordances[i];
                    found = true;
                    break;
                }
            }
            if (!found) return float.NegativeInfinity;

            if (mode == NavigationMode.FixedControl || mode == NavigationMode.RandomControl)
            {
                // Non-contextual baseline controls rely primarily on generation order / proximity.
                return -cue.Distance * 0.13f + candidate.GenerationPriority * 0.05f;
            }

            int preference = (birthSeed + 3 * cue.ItemIndex) & 7;
            float novelty = cue.PracticeCount == 0 ? 0.30f : 0f;
            float retained = !context.MaskLibraryThree && cue.IsReplayTarget ? 0.16f : 0f;
            float curiosity = context.Curiosity;
            float evidenceInterest = context.MaskLibraryThree
                ? 0f
                : Math.Min(0.24f, 0.05f * cue.SuccessCount) - Math.Min(0.35f, 0.08f * cue.FailureCount);
            float libraryAdjustment = mode == NavigationMode.SemanticAssociative
                ? (context.MaskLibraryOne ? 0f : (cue.LibraryOnePrior - 0.45f) * 0.12f) +
                  (context.MaskLibraryThree || cue.LibraryThreeSeen <= 0f ? 0f : (cue.LibraryThreeConfidence - 0.5f) * 0.15f)
                : 0f;

            float wetwareAdj = mode == NavigationMode.SemanticAssociative && context.WetwareSignal.Active
                ? (cue.PracticeCount == 0 ? context.WetwareSignal.ExplorationBias * 0.45f : -context.WetwareSignal.InhibitionSignal * 0.12f)
                : 0f;

            return preference * 0.07f + curiosity * novelty + retained -
                Math.Min(2f, cue.Distance * 0.13f) -
                (cue.IsLastItem ? 1.4f : 0f) -
                Math.Min(0.55f, cue.PracticeCount * 0.025f) +
                evidenceInterest +
                libraryAdjustment +
                wetwareAdj;
        }

        static int ClampMod(int value, int modulus)
        {
            int r = value % modulus;
            return r < 0 ? r + modulus : r;
        }
    }

    /// <summary>
    /// Checkpoint-persisted cognitive navigation state for one persistent individual.
    /// Keeps immutable birth seed provenance plus a bounded recent log of pre-decision traces.
    /// </summary>
    public sealed class PossibilityNavigationState
    {
        public const int MaxStoredTraces = 16;

        public BirthSeedRecord BirthSeed { get; private set; }
        public NavigationMode Mode = NavigationMode.SemanticAssociative;
        public int DecisionSequence { get; private set; }
        public int NextActionId { get; private set; }
        public int ActiveTraceSequence = -1;
        public int ActiveActionId = -1;
        public int ActiveFollowUpMode;
        public readonly List<NavigationDecisionTrace> RecentTraces = new List<NavigationDecisionTrace>();
        public readonly Dictionary<string, float> PersonalAtlasWeights = new Dictionary<string, float>();

        public PossibilityNavigationState(BirthSeedRecord birthSeed)
        {
            BirthSeed = birthSeed ?? throw new ArgumentNullException(nameof(birthSeed));
        }

        public void UpdateAtlasWeight(string key, float delta)
        {
            if (string.IsNullOrEmpty(key)) return;
            float current = PersonalAtlasWeights.TryGetValue(key, out float w) ? w : 0.5f;
            float next = Math.Clamp(current + delta, 0.05f, 0.99f);
            PersonalAtlasWeights[key] = next;
        }

        public int AllocateActionId()
        {
            NextActionId++;
            return NextActionId;
        }

        public void MarkActiveTraceStatus(DecisionLifecycleStatus status, string reason)
        {
            if (ActiveTraceSequence >= 0)
            {
                NavigationDecisionTrace active = FindTrace(ActiveTraceSequence);
                if (active != null && !active.OutcomeRecorded)
                {
                    active.LifecycleStatus = status;
                    active.LifecycleReason = reason ?? "";
                }
            }
            ActiveTraceSequence = -1;
            ActiveActionId = -1;
            ActiveFollowUpMode = 0;
        }

        public NavigationDecisionTrace RecordDecision(PreDecisionContext context, int searchBudget = 6)
        {
            DecisionSequence++;
            NavigationDecisionTrace trace = PersonalPossibilityNavigator.Navigate(
                BirthSeed, context, Mode, searchBudget, DecisionSequence);
            RecentTraces.Add(trace);
            if (RecentTraces.Count > MaxStoredTraces)
                RecentTraces.RemoveAt(0);
            return trace;
        }

        public NavigationDecisionTrace FindTrace(int sequence)
        {
            for (int i = RecentTraces.Count - 1; i >= 0; i--)
            {
                if (RecentTraces[i].Sequence == sequence) return RecentTraces[i];
            }
            return null;
        }

        public NavigationDecisionTrace LatestTrace =>
            RecentTraces.Count > 0 ? RecentTraces[RecentTraces.Count - 1] : null;

        public Dictionary<string, object> ToData()
        {
            var traces = new List<object>(RecentTraces.Count);
            for (int i = 0; i < RecentTraces.Count; i++)
                traces.Add(RecentTraces[i].ToData());
            var atlas = new Dictionary<string, object>(PersonalAtlasWeights.Count);
            foreach (var pair in PersonalAtlasWeights)
                atlas[pair.Key] = pair.Value;
            return new Dictionary<string, object>
            {
                { "schemaVersion", 1 },
                { "birthSeed", BirthSeed.ToData() },
                { "mode", (int)Mode },
                { "decisionSequence", DecisionSequence },
                { "nextActionId", NextActionId },
                { "activeTraceSequence", ActiveTraceSequence },
                { "activeActionId", ActiveActionId },
                { "activeFollowUpMode", ActiveFollowUpMode },
                { "atlasWeights", atlas },
                { "recentTraces", traces }
            };
        }

        public static PossibilityNavigationState FromData(Dictionary<string, object> data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            var birthSeed = data.TryGetValue("birthSeed", out object bsObj) && bsObj != null
                ? BirthSeedRecord.FromData(MiniJson.AsObject(bsObj))
                : new BirthSeedRecord("", 0);
            var state = new PossibilityNavigationState(birthSeed)
            {
                Mode = data.TryGetValue("mode", out object modeObj)
                    ? (NavigationMode)MiniJson.AsInt(modeObj)
                    : NavigationMode.SemanticAssociative,
                DecisionSequence = data.TryGetValue("decisionSequence", out object seqObj)
                    ? MiniJson.AsInt(seqObj)
                    : 0,
                NextActionId = data.TryGetValue("nextActionId", out object naiObj)
                    ? MiniJson.AsInt(naiObj)
                    : 0,
                ActiveTraceSequence = data.TryGetValue("activeTraceSequence", out object atsObj)
                    ? MiniJson.AsInt(atsObj)
                    : -1,
                ActiveActionId = data.TryGetValue("activeActionId", out object aaiObj)
                    ? MiniJson.AsInt(aaiObj)
                    : -1,
                ActiveFollowUpMode = data.TryGetValue("activeFollowUpMode", out object afmObj)
                    ? MiniJson.AsInt(afmObj)
                    : 0
            };
            if (data.TryGetValue("atlasWeights", out object awObj) && awObj != null)
            {
                var aw = MiniJson.AsObject(awObj);
                foreach (var pair in aw)
                    state.PersonalAtlasWeights[pair.Key] = MiniJson.AsFloat(pair.Value);
            }
            if (data.TryGetValue("recentTraces", out object trObj) && trObj != null)
            {
                var rows = MiniJson.AsArray(trObj);
                for (int i = 0; i < rows.Count; i++)
                    state.RecentTraces.Add(NavigationDecisionTrace.FromData(MiniJson.AsObject(rows[i]), birthSeed));
            }
            return state;
        }
    }
}
