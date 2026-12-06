using System;
using System.Collections.Generic;
using System.Globalization;
using DreamMachine.Util;

namespace DreamMachine.Mind
{
    public enum WorkingGoalStatus : byte
    {
        Active = 0,
        Deferred = 1,
        Refused = 2,
        Abandoned = 3,
        Completed = 4
    }

    public sealed class SensoryObservationEntry
    {
        public int Tick;
        public string Channel;
        public string Target;
        public string ObservedState;
        public float Distance;
        public float Salience;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "tick", Tick },
            { "channel", Channel ?? "" },
            { "target", Target ?? "" },
            { "state", ObservedState ?? "" },
            { "distance", Distance },
            { "salience", Salience }
        };

        public static SensoryObservationEntry FromData(Dictionary<string, object> d) => new SensoryObservationEntry
        {
            Tick = d.TryGetValue("tick", out object t) ? MiniJson.AsInt(t) : 0,
            Channel = d.TryGetValue("channel", out object c) ? MiniJson.AsString(c) : "",
            Target = d.TryGetValue("target", out object tg) ? MiniJson.AsString(tg) : "",
            ObservedState = d.TryGetValue("state", out object s) ? MiniJson.AsString(s) : "",
            Distance = d.TryGetValue("distance", out object ds) ? MiniJson.AsFloat(ds) : 0f,
            Salience = d.TryGetValue("salience", out object sa) ? MiniJson.AsFloat(sa) : 0f
        };
    }

    public sealed class WorkingQuestion
    {
        public string Id;
        public int Tick;
        public string Text;
        public string Target;
        public string Trigger;
        public float Uncertainty;
        public bool Resolved;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "id", Id ?? "" },
            { "tick", Tick },
            { "text", Text ?? "" },
            { "target", Target ?? "" },
            { "trigger", Trigger ?? "" },
            { "uncertainty", Uncertainty },
            { "resolved", Resolved }
        };

        public static WorkingQuestion FromData(Dictionary<string, object> d) => new WorkingQuestion
        {
            Id = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
            Tick = d.TryGetValue("tick", out object t) ? MiniJson.AsInt(t) : 0,
            Text = d.TryGetValue("text", out object tx) ? MiniJson.AsString(tx) : "",
            Target = d.TryGetValue("target", out object tg) ? MiniJson.AsString(tg) : "",
            Trigger = d.TryGetValue("trigger", out object tr) ? MiniJson.AsString(tr) : "",
            Uncertainty = d.TryGetValue("uncertainty", out object u) ? MiniJson.AsFloat(u) : 0f,
            Resolved = d.TryGetValue("resolved", out object r) && Convert.ToBoolean(r, CultureInfo.InvariantCulture)
        };
    }

    public sealed class WorkingGoal
    {
        public string Id;
        public int Tick;
        public int TargetItem;
        public int ActivityCode;
        public float Priority;
        public WorkingGoalStatus Status;
        public string Reason;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "id", Id ?? "" },
            { "tick", Tick },
            { "targetItem", TargetItem },
            { "activityCode", ActivityCode },
            { "priority", Priority },
            { "status", (int)Status },
            { "reason", Reason ?? "" }
        };

        public static WorkingGoal FromData(Dictionary<string, object> d) => new WorkingGoal
        {
            Id = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
            Tick = d.TryGetValue("tick", out object t) ? MiniJson.AsInt(t) : 0,
            TargetItem = d.TryGetValue("targetItem", out object ti) ? MiniJson.AsInt(ti) : -1,
            ActivityCode = d.TryGetValue("activityCode", out object ac) ? MiniJson.AsInt(ac) : 0,
            Priority = d.TryGetValue("priority", out object p) ? MiniJson.AsFloat(p) : 0f,
            Status = d.TryGetValue("status", out object st) ? (WorkingGoalStatus)MiniJson.AsInt(st) : WorkingGoalStatus.Active,
            Reason = d.TryGetValue("reason", out object r) ? MiniJson.AsString(r) : ""
        };
    }

    public sealed class RetrievedCue
    {
        public string SourceLibrary;
        public string RecordId;
        public string Attribution;
        public string Summary;
        public float Relevance;
        public int Tick;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "sourceLibrary", SourceLibrary ?? "" },
            { "recordId", RecordId ?? "" },
            { "attribution", Attribution ?? "" },
            { "summary", Summary ?? "" },
            { "relevance", Relevance },
            { "tick", Tick }
        };

        public static RetrievedCue FromData(Dictionary<string, object> d) => new RetrievedCue
        {
            SourceLibrary = d.TryGetValue("sourceLibrary", out object sl) ? MiniJson.AsString(sl) : "",
            RecordId = d.TryGetValue("recordId", out object rid) ? MiniJson.AsString(rid) : "",
            Attribution = d.TryGetValue("attribution", out object att) ? MiniJson.AsString(att) : "",
            Summary = d.TryGetValue("summary", out object sm) ? MiniJson.AsString(sm) : "",
            Relevance = d.TryGetValue("relevance", out object rel) ? MiniJson.AsFloat(rel) : 0f,
            Tick = d.TryGetValue("tick", out object t) ? MiniJson.AsInt(t) : 0
        };
    }

    public sealed class WorkingHypothesis
    {
        public string Statement;
        public string CanonicalAddress;
        public float Confidence;
        public int Tick;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "statement", Statement ?? "" },
            { "address", CanonicalAddress ?? "" },
            { "confidence", Confidence },
            { "tick", Tick }
        };

        public static WorkingHypothesis FromData(Dictionary<string, object> d) => new WorkingHypothesis
        {
            Statement = d.TryGetValue("statement", out object st) ? MiniJson.AsString(st) : "",
            CanonicalAddress = d.TryGetValue("address", out object a) ? MiniJson.AsString(a) : "",
            Confidence = d.TryGetValue("confidence", out object c) ? MiniJson.AsFloat(c) : 0f,
            Tick = d.TryGetValue("tick", out object t) ? MiniJson.AsInt(t) : 0
        };
    }

    public sealed class PreActionPrediction
    {
        public int ActionId;
        public int Tick;
        public string Statement;
        public float PredictedProbability;
        public bool Resolved;
        public bool ActualOutcome;
        public float BrierError;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "actionId", ActionId },
            { "tick", Tick },
            { "statement", Statement ?? "" },
            { "probability", PredictedProbability },
            { "resolved", Resolved },
            { "actual", ActualOutcome },
            { "brierError", BrierError }
        };

        public static PreActionPrediction FromData(Dictionary<string, object> d) => new PreActionPrediction
        {
            ActionId = d.TryGetValue("actionId", out object aid) ? MiniJson.AsInt(aid) : -1,
            Tick = d.TryGetValue("tick", out object t) ? MiniJson.AsInt(t) : 0,
            Statement = d.TryGetValue("statement", out object st) ? MiniJson.AsString(st) : "",
            PredictedProbability = d.TryGetValue("probability", out object pr) ? MiniJson.AsFloat(pr) : 0.5f,
            Resolved = d.TryGetValue("resolved", out object rs) && Convert.ToBoolean(rs, CultureInfo.InvariantCulture),
            ActualOutcome = d.TryGetValue("actual", out object ac) && Convert.ToBoolean(ac, CultureInfo.InvariantCulture),
            BrierError = d.TryGetValue("brierError", out object be) ? MiniJson.AsFloat(be) : 0f
        };
    }

    /// <summary>
    /// Bounded persistent per-Squire working cognition buffer ("mind cloud").
    /// Strictly a working cognitive mechanism — NOT a fourth library.
    /// </summary>
    public sealed class MindCloud
    {
        public const int MaxObservations = 8;
        public const int MaxQuestions = 4;
        public const int MaxGoals = 4;
        public const int MaxRetrievedItems = 6;
        public const int MaxHypotheses = 4;
        public const int MaxPredictions = 8;

        public readonly List<SensoryObservationEntry> Observations = new List<SensoryObservationEntry>(MaxObservations);
        public readonly List<WorkingQuestion> Questions = new List<WorkingQuestion>(MaxQuestions);
        public readonly List<WorkingGoal> Goals = new List<WorkingGoal>(MaxGoals);
        public readonly List<RetrievedCue> RetrievedItems = new List<RetrievedCue>(MaxRetrievedItems);
        public readonly List<WorkingHypothesis> WorkingHypotheses = new List<WorkingHypothesis>(MaxHypotheses);
        public readonly List<PreActionPrediction> Predictions = new List<PreActionPrediction>(MaxPredictions);

        public float Energy = 0.8f;
        public float Hunger = 0.2f;
        public float Thirst = 0.15f;
        public float Fatigue;
        public float Curiosity = 0.45f;
        public float Frustration;
        public float Valence;
        public float Arousal;
        public string AttentionTarget = "";
        public string ConcentrationMode = "None";
        public int ActiveActionId = -1;
        public string ActiveQuestionId = "";
        public int ReconsiderationCount;
        public int RefusalCount;
        public int AbandonmentCount;

        public void UpdatePhysiologyAndAffect(
            float energy,
            float hunger,
            float thirst,
            float fatigue,
            float curiosity,
            float frustration,
            float valence,
            float arousal)
        {
            Energy = Clamp01(energy);
            Hunger = Clamp01(hunger);
            Thirst = Clamp01(thirst);
            Fatigue = Clamp01(fatigue);
            Curiosity = Clamp01(curiosity);
            Frustration = Clamp01(frustration);
            Valence = Math.Clamp(valence, -1f, 1f);
            Arousal = Clamp01(arousal);
        }

        public void AddObservation(int tick, string channel, string target, string observedState, float distance, float salience)
        {
            string t = target ?? "";
            string ch = channel ?? "sensory";
            for (int i = Observations.Count - 1; i >= 0; i--)
            {
                if (Observations[i].Tick == tick &&
                    string.Equals(Observations[i].Channel, ch, StringComparison.Ordinal) &&
                    string.Equals(Observations[i].Target, t, StringComparison.Ordinal))
                {
                    Observations[i].ObservedState = observedState ?? "";
                    Observations[i].Distance = distance;
                    Observations[i].Salience = salience;
                    return;
                }
            }
            AddBounded(Observations, MaxObservations, new SensoryObservationEntry
            {
                Tick = tick,
                Channel = ch,
                Target = t,
                ObservedState = observedState ?? "",
                Distance = distance,
                Salience = salience
            });
        }

        public WorkingQuestion GenerateQuestion(int tick, string target, float uncertainty, string trigger)
        {
            string normTarget = target ?? "environment";
            for (int i = Questions.Count - 1; i >= 0; i--)
            {
                if (!Questions[i].Resolved && string.Equals(Questions[i].Target, normTarget, StringComparison.Ordinal))
                {
                    Questions[i].Uncertainty = Clamp01(uncertainty);
                    Questions[i].Trigger = trigger ?? "";
                    ActiveQuestionId = Questions[i].Id;
                    return Questions[i];
                }
            }

            var q = new WorkingQuestion
            {
                Id = "q:" + tick.ToString(CultureInfo.InvariantCulture) + ":" + normTarget,
                Tick = tick,
                Target = normTarget,
                Trigger = trigger ?? "uncertainty",
                Uncertainty = Clamp01(uncertainty),
                Text = "What happens with " + normTarget + " under " + (trigger ?? "current state") + "?"
            };
            AddBounded(Questions, MaxQuestions, q);
            ActiveQuestionId = q.Id;
            return q;
        }

        public void ResolveQuestionForTarget(string target)
        {
            if (string.IsNullOrEmpty(target)) return;
            for (int i = Questions.Count - 1; i >= 0; i--)
            {
                if (string.Equals(Questions[i].Target, target, StringComparison.Ordinal))
                {
                    Questions[i].Resolved = true;
                    if (string.Equals(ActiveQuestionId, Questions[i].Id, StringComparison.Ordinal))
                        ActiveQuestionId = "";
                }
            }
        }

        public WorkingGoal SetGoal(int tick, string id, int targetItem, int activityCode, float priority, string reason)
        {
            for (int i = 0; i < Goals.Count; i++)
            {
                if (Goals[i].Status == WorkingGoalStatus.Active)
                    Goals[i].Status = WorkingGoalStatus.Deferred;
            }
            var goal = new WorkingGoal
            {
                Id = id ?? ("goal:" + tick.ToString(CultureInfo.InvariantCulture)),
                Tick = tick,
                TargetItem = targetItem,
                ActivityCode = activityCode,
                Priority = priority,
                Status = WorkingGoalStatus.Active,
                Reason = reason ?? ""
            };
            AddBounded(Goals, MaxGoals, goal);
            return goal;
        }

        public void CompleteActiveGoal(string reason = "completed")
        {
            for (int i = Goals.Count - 1; i >= 0; i--)
            {
                if (Goals[i].Status == WorkingGoalStatus.Active)
                {
                    Goals[i].Status = WorkingGoalStatus.Completed;
                    if (!string.IsNullOrEmpty(reason)) Goals[i].Reason = reason;
                    return;
                }
            }
        }

        public void AbandonActiveGoal(int tick, string reason)
        {
            for (int i = Goals.Count - 1; i >= 0; i--)
            {
                if (Goals[i].Status == WorkingGoalStatus.Active)
                {
                    Goals[i].Status = WorkingGoalStatus.Abandoned;
                    Goals[i].Reason = reason ?? "abandoned";
                    AbandonmentCount++;
                    return;
                }
            }
            AbandonmentCount++;
            AddBounded(Goals, MaxGoals, new WorkingGoal
            {
                Id = "abandon:" + tick.ToString(CultureInfo.InvariantCulture),
                Tick = tick,
                TargetItem = -1,
                ActivityCode = 0,
                Priority = 0f,
                Status = WorkingGoalStatus.Abandoned,
                Reason = reason ?? "abandoned"
            });
        }

        public WorkingGoal ReconsiderGoal(int tick, int newTargetItem, int newActivityCode, float newPriority, string reason)
        {
            for (int i = Goals.Count - 1; i >= 0; i--)
            {
                if (Goals[i].Status == WorkingGoalStatus.Active)
                {
                    Goals[i].Status = WorkingGoalStatus.Deferred;
                    Goals[i].Reason = reason ?? "reconsidered";
                    break;
                }
            }
            ReconsiderationCount++;
            return SetGoal(tick, "reconsider:" + tick.ToString(CultureInfo.InvariantCulture) + ":" + newTargetItem,
                newTargetItem, newActivityCode, newPriority, reason ?? "reconsidered");
        }

        public bool EvaluateRefusal(int tick, int itemIndex, int recentFailuresForItem, float energy, float frustration, out string refusalReason)
        {
            refusalReason = "";
            if (recentFailuresForItem >= 3 && frustration >= 0.55f)
            {
                refusalReason = "repeated-failure-high-frustration";
            }
            else if (energy < 0.24f && recentFailuresForItem >= 2)
            {
                refusalReason = "low-energy-repeated-failure";
            }
            else
            {
                return false;
            }

            RefusalCount++;
            AddBounded(Goals, MaxGoals, new WorkingGoal
            {
                Id = "refuse:" + tick.ToString(CultureInfo.InvariantCulture) + ":" + itemIndex,
                Tick = tick,
                TargetItem = itemIndex,
                ActivityCode = 0,
                Priority = 0f,
                Status = WorkingGoalStatus.Refused,
                Reason = refusalReason
            });
            return true;
        }

        public void AddRetrievedCue(string sourceLibrary, string recordId, string attribution, string summary, float relevance, int tick)
        {
            string lib = sourceLibrary ?? "LibraryIII";
            string rid = recordId ?? "";
            for (int i = RetrievedItems.Count - 1; i >= 0; i--)
            {
                if (string.Equals(RetrievedItems[i].SourceLibrary, lib, StringComparison.Ordinal) &&
                    string.Equals(RetrievedItems[i].RecordId, rid, StringComparison.Ordinal))
                {
                    RetrievedItems[i].Attribution = attribution ?? "";
                    RetrievedItems[i].Summary = summary ?? "";
                    RetrievedItems[i].Relevance = relevance;
                    RetrievedItems[i].Tick = tick;
                    return;
                }
            }
            AddBounded(RetrievedItems, MaxRetrievedItems, new RetrievedCue
            {
                SourceLibrary = lib,
                RecordId = rid,
                Attribution = attribution ?? "",
                Summary = summary ?? "",
                Relevance = relevance,
                Tick = tick
            });
        }

        public void SetHypothesis(string statement, string canonicalAddress, float confidence, int tick)
        {
            string stmt = statement ?? "";
            for (int i = WorkingHypotheses.Count - 1; i >= 0; i--)
            {
                if (string.Equals(WorkingHypotheses[i].Statement, stmt, StringComparison.Ordinal))
                {
                    WorkingHypotheses[i].CanonicalAddress = canonicalAddress ?? "";
                    WorkingHypotheses[i].Confidence = Clamp01(confidence);
                    WorkingHypotheses[i].Tick = tick;
                    return;
                }
            }
            AddBounded(WorkingHypotheses, MaxHypotheses, new WorkingHypothesis
            {
                Statement = stmt,
                CanonicalAddress = canonicalAddress ?? "",
                Confidence = Clamp01(confidence),
                Tick = tick
            });
        }

        public PreActionPrediction RecordPreActionPrediction(int actionId, int tick, string statement, float probability)
        {
            float p = Math.Clamp(probability, 0.01f, 0.99f);
            var pred = new PreActionPrediction
            {
                ActionId = actionId,
                Tick = tick,
                Statement = statement ?? "",
                PredictedProbability = p,
                Resolved = false,
                ActualOutcome = false,
                BrierError = 0f
            };
            AddBounded(Predictions, MaxPredictions, pred);
            ActiveActionId = actionId;
            return pred;
        }

        public PreActionPrediction ResolvePrediction(int actionId, bool actualSuccess)
        {
            if (ActiveActionId == actionId) ActiveActionId = -1;
            for (int i = Predictions.Count - 1; i >= 0; i--)
            {
                if (Predictions[i].ActionId == actionId && !Predictions[i].Resolved)
                {
                    float y = actualSuccess ? 1f : 0f;
                    float diff = y - Predictions[i].PredictedProbability;
                    Predictions[i].Resolved = true;
                    Predictions[i].ActualOutcome = actualSuccess;
                    Predictions[i].BrierError = diff * diff;
                    return Predictions[i];
                }
            }
            return null;
        }

        public PreActionPrediction GetPrediction(int actionId)
        {
            for (int i = Predictions.Count - 1; i >= 0; i--)
                if (Predictions[i].ActionId == actionId) return Predictions[i];
            return null;
        }

        public Dictionary<string, object> ToData()
        {
            var obs = new List<object>(Observations.Count);
            for (int i = 0; i < Observations.Count; i++) obs.Add(Observations[i].ToData());
            var qs = new List<object>(Questions.Count);
            for (int i = 0; i < Questions.Count; i++) qs.Add(Questions[i].ToData());
            var gs = new List<object>(Goals.Count);
            for (int i = 0; i < Goals.Count; i++) gs.Add(Goals[i].ToData());
            var ret = new List<object>(RetrievedItems.Count);
            for (int i = 0; i < RetrievedItems.Count; i++) ret.Add(RetrievedItems[i].ToData());
            var hyps = new List<object>(WorkingHypotheses.Count);
            for (int i = 0; i < WorkingHypotheses.Count; i++) hyps.Add(WorkingHypotheses[i].ToData());
            var preds = new List<object>(Predictions.Count);
            for (int i = 0; i < Predictions.Count; i++) preds.Add(Predictions[i].ToData());

            return new Dictionary<string, object>
            {
                { "schemaVersion", 1 },
                { "energy", Energy },
                { "hunger", Hunger },
                { "thirst", Thirst },
                { "fatigue", Fatigue },
                { "curiosity", Curiosity },
                { "frustration", Frustration },
                { "valence", Valence },
                { "arousal", Arousal },
                { "attentionTarget", AttentionTarget ?? "" },
                { "concentrationMode", ConcentrationMode ?? "None" },
                { "activeActionId", ActiveActionId },
                { "activeQuestionId", ActiveQuestionId ?? "" },
                { "reconsiderations", ReconsiderationCount },
                { "refusals", RefusalCount },
                { "abandonments", AbandonmentCount },
                { "observations", obs },
                { "questions", qs },
                { "goals", gs },
                { "retrieved", ret },
                { "hypotheses", hyps },
                { "predictions", preds }
            };
        }

        public static MindCloud FromData(Dictionary<string, object> data)
        {
            var cloud = new MindCloud();
            if (data == null) return cloud;

            cloud.Energy = data.TryGetValue("energy", out object en) ? MiniJson.AsFloat(en) : 0.8f;
            cloud.Hunger = data.TryGetValue("hunger", out object hu) ? MiniJson.AsFloat(hu) : 0.2f;
            cloud.Thirst = data.TryGetValue("thirst", out object th) ? MiniJson.AsFloat(th) : 0.15f;
            cloud.Fatigue = data.TryGetValue("fatigue", out object fa) ? MiniJson.AsFloat(fa) : 0f;
            cloud.Curiosity = data.TryGetValue("curiosity", out object cu) ? MiniJson.AsFloat(cu) : 0.45f;
            cloud.Frustration = data.TryGetValue("frustration", out object fr) ? MiniJson.AsFloat(fr) : 0f;
            cloud.Valence = data.TryGetValue("valence", out object va) ? MiniJson.AsFloat(va) : 0f;
            cloud.Arousal = data.TryGetValue("arousal", out object ar) ? MiniJson.AsFloat(ar) : 0f;
            cloud.AttentionTarget = data.TryGetValue("attentionTarget", out object at) ? MiniJson.AsString(at) : "";
            cloud.ConcentrationMode = data.TryGetValue("concentrationMode", out object cm) ? MiniJson.AsString(cm) : "None";
            cloud.ActiveActionId = data.TryGetValue("activeActionId", out object aai) ? MiniJson.AsInt(aai) : -1;
            cloud.ActiveQuestionId = data.TryGetValue("activeQuestionId", out object aqi) ? MiniJson.AsString(aqi) : "";
            cloud.ReconsiderationCount = data.TryGetValue("reconsiderations", out object rc) ? MiniJson.AsInt(rc) : 0;
            cloud.RefusalCount = data.TryGetValue("refusals", out object rf) ? MiniJson.AsInt(rf) : 0;
            cloud.AbandonmentCount = data.TryGetValue("abandonments", out object ab) ? MiniJson.AsInt(ab) : 0;

            LoadBounded(data, "observations", cloud.Observations, MaxObservations, SensoryObservationEntry.FromData);
            LoadBounded(data, "questions", cloud.Questions, MaxQuestions, WorkingQuestion.FromData);
            LoadBounded(data, "goals", cloud.Goals, MaxGoals, WorkingGoal.FromData);
            LoadBounded(data, "retrieved", cloud.RetrievedItems, MaxRetrievedItems, RetrievedCue.FromData);
            LoadBounded(data, "hypotheses", cloud.WorkingHypotheses, MaxHypotheses, WorkingHypothesis.FromData);
            LoadBounded(data, "predictions", cloud.Predictions, MaxPredictions, PreActionPrediction.FromData);
            return cloud;
        }

        static void LoadBounded<T>(Dictionary<string, object> data, string key, List<T> target, int maxCount, Func<Dictionary<string, object>, T> parser)
        {
            if (!data.TryGetValue(key, out object raw) || raw == null) return;
            var rows = MiniJson.AsArray(raw);
            int start = rows.Count > maxCount ? rows.Count - maxCount : 0;
            for (int i = start; i < rows.Count; i++)
                target.Add(parser(MiniJson.AsObject(rows[i])));
        }

        static void AddBounded<T>(List<T> list, int cap, T entry)
        {
            if (list.Count >= cap) list.RemoveAt(0);
            list.Add(entry);
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
