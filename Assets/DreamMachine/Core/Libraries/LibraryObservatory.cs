using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using DreamMachine.Development;
using DreamMachine.Mind;

namespace DreamMachine.Libraries
{
    [Flags]
    public enum LibraryAblationMask : byte
    {
        None = 0,
        MaskLibraryOne = 1,
        MaskLibraryTwo = 2,
        MaskLibraryThree = 4
    }

    public sealed class LibraryOneEntrySnapshot
    {
        public string Id;
        public string Topic;
        public MediaClaim ClaimKind;
        public string Attribution;
        public ExpressionProvenance Provenance;
        public float PriorProbability;
        public string Statement;
        public bool LearnerVerified;
    }

    public sealed class LibraryOneRetrievalSnapshot
    {
        public int Tick;
        public string Query;
        public string Topic;
        public string BackendUsed;
        public string AdapterStatus;
        public IReadOnlyList<string> RetrievedIds;
        public IReadOnlyList<string> Attributions;
    }

    public sealed class LibraryOneObservatoryView
    {
        public string AdapterStatus;
        public IReadOnlyList<LibraryOneEntrySnapshot> KnowledgeItems;
        public IReadOnlyList<LibraryOneRetrievalSnapshot> RetrievalHistory;
    }

    public sealed class RejectedCandidateSnapshot
    {
        public int DecisionSequence;
        public int Tick;
        public string CanonicalAddress;
        public string Statement;
        public string RejectionReason;
    }

    public sealed class LibraryTwoCandidateSnapshot
    {
        public string CanonicalAddress;
        public string Statement;
        public string PlanSteps;
        public string Provenance;
        public float RelevanceScore;
        public bool Rejected;
        public string RejectionReason;
    }

    public sealed class LibraryTwoDecisionSnapshot
    {
        public int Sequence;
        public int Tick;
        public int ExecutedActionId;
        public string CoordinateIndex;
        public int ContextHash;
        public string NavigationMode;
        public DecisionLifecycleStatus LifecycleStatus;
        public string LifecycleReason;
        public string SelectedAddress;
        public IReadOnlyList<LibraryTwoCandidateSnapshot> Candidates;
    }

    public sealed class LibraryTwoObservatoryView
    {
        public string BirthSeedFingerprint;
        public string NavigationMode;
        public IReadOnlyDictionary<string, float> PersonalAtlasWeights;
        public IReadOnlyList<LibraryTwoDecisionSnapshot> Decisions;
        public IReadOnlyList<RejectedCandidateSnapshot> RejectedAlternatives;
    }

    public sealed class LibraryThreeAppendixSnapshot
    {
        public int Timestamp;
        public string OldStatement;
        public string NewStatement;
        public float OldConfidence;
        public float NewConfidence;
        public string Evidence;
        public string Reason;
    }

    public sealed class LibraryThreeBookSnapshot
    {
        public string Id;
        public string Kind;
        public ExperienceOrigin Origin;
        public string ContextTag;
        public string ContradictionNote;
        public string Source;
        public string Statement;
        public float Confidence;
        public float SeenCount;
        public IReadOnlyList<LibraryThreeAppendixSnapshot> Revisions;
    }

    public sealed class PredictionOutcomeSnapshot
    {
        public int ActionId;
        public int Tick;
        public string Statement;
        public float PredictedProbability;
        public bool Resolved;
        public bool ActualOutcome;
        public float BrierError;
    }

    public sealed class LibraryThreeObservatoryView
    {
        public int TotalBooks;
        public int TotalRevisions;
        public IReadOnlyList<LibraryThreeBookSnapshot> Books;
        public IReadOnlyList<PredictionOutcomeSnapshot> PredictionsAndOutcomes;
    }

    public sealed class ThreeLibraryObservatorySnapshot
    {
        public string AgentId;
        public int InspectedAtTick;
        public LibraryAblationMask ActiveAblationMasks;
        public string ActiveWorkingQuestion;
        public LibraryOneObservatoryView LibraryOne;
        public LibraryTwoObservatoryView LibraryTwo;
        public LibraryThreeObservatoryView LibraryThree;
    }

    /// <summary>
    /// Strictly read-only researcher observatory across the three cognitive libraries.
    /// Reading or filtering an individual Squire's views never mutates cognitive or simulation state.
    /// </summary>
    public static class LibraryObservatory
    {
        public static LibraryOneObservatoryView InspectLibraryOne(AgentPersistentState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            HumanExpressionLibrary lib = state.HumanExpression;
            if (lib == null)
            {
                return new LibraryOneObservatoryView
                {
                    AdapterStatus = "uninitialized",
                    KnowledgeItems = Array.Empty<LibraryOneEntrySnapshot>(),
                    RetrievalHistory = Array.Empty<LibraryOneRetrievalSnapshot>()
                };
            }

            var items = new List<LibraryOneEntrySnapshot>(lib.Entries.Count);
            for (int i = 0; i < lib.Entries.Count; i++)
            {
                var e = lib.Entries[i];
                items.Add(new LibraryOneEntrySnapshot
                {
                    Id = e.Id,
                    Topic = e.Topic,
                    ClaimKind = e.ClaimKind,
                    Attribution = e.Attribution,
                    Provenance = e.Provenance,
                    PriorProbability = e.PriorProbability,
                    Statement = e.Statement,
                    LearnerVerified = e.LearnerVerified
                });
            }

            var history = new List<LibraryOneRetrievalSnapshot>(lib.RetrievalHistory.Count);
            for (int i = 0; i < lib.RetrievalHistory.Count; i++)
            {
                var h = lib.RetrievalHistory[i];
                history.Add(new LibraryOneRetrievalSnapshot
                {
                    Tick = h.Tick,
                    Query = h.Query,
                    Topic = h.Topic,
                    BackendUsed = h.BackendUsed,
                    AdapterStatus = h.AdapterStatus,
                    RetrievedIds = new List<string>(h.RetrievedIds).AsReadOnly(),
                    Attributions = new List<string>(h.Attributions).AsReadOnly()
                });
            }

            return new LibraryOneObservatoryView
            {
                AdapterStatus = lib.LastAdapterStatus,
                KnowledgeItems = items.AsReadOnly(),
                RetrievalHistory = history.AsReadOnly()
            };
        }

        public static LibraryTwoObservatoryView InspectLibraryTwo(AgentPersistentState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            PossibilityNavigationState nav = state.Navigation;
            if (nav == null)
            {
                return new LibraryTwoObservatoryView
                {
                    BirthSeedFingerprint = "",
                    NavigationMode = "Uninitialized",
                    PersonalAtlasWeights = new Dictionary<string, float>(),
                    Decisions = Array.Empty<LibraryTwoDecisionSnapshot>(),
                    RejectedAlternatives = Array.Empty<RejectedCandidateSnapshot>()
                };
            }

            var decisions = new List<LibraryTwoDecisionSnapshot>(nav.RecentTraces.Count);
            var rejected = new List<RejectedCandidateSnapshot>();

            for (int i = 0; i < nav.RecentTraces.Count; i++)
            {
                NavigationDecisionTrace t = nav.RecentTraces[i];
                var cands = new List<LibraryTwoCandidateSnapshot>(t.Candidates.Count);
                for (int c = 0; c < t.Candidates.Count; c++)
                {
                    PossibilityCandidate cand = t.Candidates[c];
                    string addr = cand.Address.ToString();
                    cands.Add(new LibraryTwoCandidateSnapshot
                    {
                        CanonicalAddress = addr,
                        Statement = cand.Statement ?? "",
                        PlanSteps = cand.Plan != null ? cand.Plan.StepsSummary : "",
                        Provenance = cand.Provenance ?? "",
                        RelevanceScore = cand.RelevanceScore,
                        Rejected = cand.Rejected,
                        RejectionReason = cand.RejectionReason ?? ""
                    });

                    if (cand.Rejected)
                    {
                        rejected.Add(new RejectedCandidateSnapshot
                        {
                            DecisionSequence = t.Sequence,
                            Tick = t.Tick,
                            CanonicalAddress = addr,
                            Statement = cand.Statement ?? "",
                            RejectionReason = cand.RejectionReason ?? ""
                        });
                    }
                }

                decisions.Add(new LibraryTwoDecisionSnapshot
                {
                    Sequence = t.Sequence,
                    Tick = t.Tick,
                    ExecutedActionId = t.ExecutedActionId,
                    CoordinateIndex = t.Coordinate.CoordinateIndex.ToString(CultureInfo.InvariantCulture),
                    ContextHash = t.Coordinate.ContextHash,
                    NavigationMode = t.Mode.ToString(),
                    LifecycleStatus = t.LifecycleStatus,
                    LifecycleReason = t.LifecycleReason ?? "",
                    SelectedAddress = t.SelectedCandidate != null ? t.SelectedCandidate.Address.ToString() : "",
                    Candidates = cands.AsReadOnly()
                });
            }

            var atlasCopy = new Dictionary<string, float>(nav.PersonalAtlasWeights, StringComparer.Ordinal);
            return new LibraryTwoObservatoryView
            {
                BirthSeedFingerprint = nav.BirthSeed.Fingerprint,
                NavigationMode = nav.Mode.ToString(),
                PersonalAtlasWeights = atlasCopy,
                Decisions = decisions.AsReadOnly(),
                RejectedAlternatives = rejected.AsReadOnly()
            };
        }

        public static LibraryThreeObservatoryView InspectLibraryThree(AgentPersistentState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            List<BeliefRecord> all = state.Library != null ? state.Library.All() : new List<BeliefRecord>();
            var books = new List<LibraryThreeBookSnapshot>(all.Count);
            int totalRevs = 0;

            for (int i = 0; i < all.Count; i++)
            {
                BeliefRecord b = all[i];
                var revs = new List<LibraryThreeAppendixSnapshot>(b.Appendices.Count);
                for (int a = 0; a < b.Appendices.Count; a++)
                {
                    AppendixEntry e = b.Appendices[a];
                    revs.Add(new LibraryThreeAppendixSnapshot
                    {
                        Timestamp = e.Timestamp,
                        OldStatement = e.OldStatement ?? "",
                        NewStatement = e.NewStatement ?? "",
                        OldConfidence = e.OldConfidence,
                        NewConfidence = e.NewConfidence,
                        Evidence = e.Evidence ?? "",
                        Reason = e.Reason ?? ""
                    });
                }
                totalRevs += revs.Count;
                books.Add(new LibraryThreeBookSnapshot
                {
                    Id = b.Id ?? "",
                    Kind = b.Kind ?? "",
                    Origin = b.Origin,
                    ContextTag = b.ContextTag ?? "",
                    ContradictionNote = b.ContradictionNote ?? "",
                    Source = b.Source ?? "",
                    Statement = b.Statement ?? "",
                    Confidence = b.Confidence,
                    SeenCount = b.SeenCount,
                    Revisions = revs.AsReadOnly()
                });
            }

            var preds = new List<PredictionOutcomeSnapshot>();
            if (state.MindCloud != null)
            {
                for (int i = 0; i < state.MindCloud.Predictions.Count; i++)
                {
                    var p = state.MindCloud.Predictions[i];
                    preds.Add(new PredictionOutcomeSnapshot
                    {
                        ActionId = p.ActionId,
                        Tick = p.Tick,
                        Statement = p.Statement ?? "",
                        PredictedProbability = p.PredictedProbability,
                        Resolved = p.Resolved,
                        ActualOutcome = p.ActualOutcome,
                        BrierError = p.BrierError
                    });
                }
            }

            return new LibraryThreeObservatoryView
            {
                TotalBooks = books.Count,
                TotalRevisions = totalRevs,
                Books = books.AsReadOnly(),
                PredictionsAndOutcomes = preds.AsReadOnly()
            };
        }

        public static ThreeLibraryObservatorySnapshot Inspect(AgentPersistentState state, int tick = 0)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            return new ThreeLibraryObservatorySnapshot
            {
                AgentId = state.AgentId ?? "",
                InspectedAtTick = tick,
                ActiveAblationMasks = state.LibraryMasks,
                ActiveWorkingQuestion = state.MindCloud != null ? state.MindCloud.ActiveQuestionId : "",
                LibraryOne = InspectLibraryOne(state),
                LibraryTwo = InspectLibraryTwo(state),
                LibraryThree = InspectLibraryThree(state)
            };
        }
    }
}
