using System;
using System.Collections.Generic;
using System.Globalization;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Physiology;
using DreamMachine.Wetware;

namespace DreamMachine.Universe
{
    /// <summary>
    /// General operational execution engine over any <see cref="UniverseWorldState"/>.
    /// Computes component signal propagation, prerequisite validation, real fault consequences,
    /// and observable sensory feedback without leaking internal simulator fault codes to learners.
    /// </summary>
    public sealed class FunctionalUniverseEngine : IUniverseEnvironment
    {
        public UniverseWorldState State { get; }
        public readonly Dictionary<string, string> ActorLocations = new Dictionary<string, string>(StringComparer.Ordinal);
        int _actionSeq;

        public FunctionalUniverseEngine(UniverseWorldState state)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
        }

        public void SetActorLocation(string actorId, string locationId)
        {
            if (string.IsNullOrWhiteSpace(actorId)) return;
            ActorLocations[actorId] = locationId ?? "";
        }

        public string GetActorLocation(string actorId)
        {
            if (string.IsNullOrEmpty(actorId)) return "";
            if (ActorLocations.TryGetValue(actorId, out string loc) && !string.IsNullOrEmpty(loc)) return loc;
            return State.Locations.Count > 0 ? State.Locations[0].Id : "";
        }

        public void AdvanceFixedStep(double dtSeconds)
        {
            int ticks = State.Clock.Advance(dtSeconds);
            if (ticks <= 0) return;
            long deltaMs = (long)Math.Round(ticks * State.Clock.FixedStepSeconds * 1000.0);
            for (int i = 0; i < State.TimeDomains.Count; i++)
                State.TimeDomains[i].AdvanceLocal(deltaMs);
        }

        public IReadOnlyList<UniverseAffordance> ListPerceivedAffordances(string actorId, string locationId)
        {
            string loc = string.IsNullOrEmpty(locationId) ? GetActorLocation(actorId) : locationId;
            var list = new List<UniverseAffordance>();
            for (int i = 0; i < State.Objects.Count; i++)
            {
                FunctionalObject obj = State.Objects[i];
                if (!string.IsNullOrEmpty(loc) && !string.Equals(obj.LocationId, loc, StringComparison.Ordinal))
                    continue;

                list.Add(new UniverseAffordance
                {
                    AffordanceId = obj.Id + "::inspect",
                    TargetObjectId = obj.Id,
                    TargetComponentId = "",
                    Verb = "inspect",
                    Description = "Inspect surface state of " + obj.Name,
                    EstimatedCost = 0.08f
                });

                if (obj.Components.Count > 0)
                {
                    list.Add(new UniverseAffordance
                    {
                        AffordanceId = obj.Id + "::operate",
                        TargetObjectId = obj.Id,
                        TargetComponentId = "",
                        Verb = "operate",
                        Description = "Operate / test-run " + obj.Name,
                        EstimatedCost = 0.12f
                    });

                    for (int c = 0; c < obj.Components.Count; c++)
                    {
                        ComponentState comp = obj.Components[c];
                        list.Add(new UniverseAffordance
                        {
                            AffordanceId = obj.Id + ":" + comp.ComponentId + ":probe",
                            TargetObjectId = obj.Id,
                            TargetComponentId = comp.ComponentId,
                            Verb = "probe",
                            Description = "Probe signal & continuity at " + comp.ComponentId,
                            EstimatedCost = 0.15f
                        });
                        list.Add(new UniverseAffordance
                        {
                            AffordanceId = obj.Id + ":" + comp.ComponentId + ":reseat",
                            TargetObjectId = obj.Id,
                            TargetComponentId = comp.ComponentId,
                            Verb = "reseat",
                            Description = "Reseat / tighten connectors at " + comp.ComponentId,
                            EstimatedCost = 0.25f
                        });
                        list.Add(new UniverseAffordance
                        {
                            AffordanceId = obj.Id + ":" + comp.ComponentId + ":replace-part",
                            TargetObjectId = obj.Id,
                            TargetComponentId = comp.ComponentId,
                            Verb = "replace-part",
                            Description = "Replace damaged part inside " + comp.ComponentId,
                            EstimatedCost = 0.40f,
                            RequiredTools = { "spare-part-kit" }
                        });
                    }
                }
            }
            return list;
        }

        public ActionExecutionResult ExecuteAction(ActionExecutionRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            _actionSeq++;
            int actionId = request.ActionId > 0 ? request.ActionId : _actionSeq;
            string actorId = request.ActorId ?? "";
            string loc = string.IsNullOrEmpty(request.LocationId) ? GetActorLocation(actorId) : request.LocationId;

            if (string.Equals(request.Verb, "move-to", StringComparison.OrdinalIgnoreCase))
                return ExecuteMove(actionId, actorId, request.TargetObjectId);

            FunctionalObject target = State.FindObject(request.TargetObjectId);
            if (target == null)
            {
                return Failed(actionId, ActionOutcomeStatus.FailedPrerequisite, "target-object-not-found", "Target object does not exist.");
            }
            if (!string.IsNullOrEmpty(loc) && !string.Equals(target.LocationId, loc, StringComparison.Ordinal))
            {
                return Failed(actionId, ActionOutcomeStatus.FailedPrerequisite, "target-out-of-location", "Actor is not at the target location.");
            }

            string verb = (request.Verb ?? "inspect").ToLowerInvariant();
            if (verb == "inspect") return ExecuteInspect(actionId, actorId, target, loc);
            if (verb == "probe") return ExecuteProbe(actionId, actorId, target, request.TargetComponentId, request.ToolObjectId, loc);
            if (verb == "reseat") return ExecuteReseat(actionId, actorId, target, request.TargetComponentId, loc);
            if (verb == "replace-part") return ExecuteReplacePart(actionId, actorId, target, request.TargetComponentId, request.ToolObjectId, loc);
            if (verb == "operate") return ExecuteOperate(actionId, actorId, target, loc);

            return Failed(actionId, ActionOutcomeStatus.FailedPrerequisite, "unsupported-verb:" + verb, "Unsupported verb.");
        }

        ActionExecutionResult ExecuteMove(int actionId, string actorId, string destLocationId)
        {
            UniverseLocation dest = State.FindLocation(destLocationId);
            if (dest == null)
                return Failed(actionId, ActionOutcomeStatus.FailedPrerequisite, "unknown-location", "Location does not exist.");
            string fromLoc = GetActorLocation(actorId);
            UniverseLocation current = State.FindLocation(fromLoc);
            if (current != null && current.ConnectedLocationIds.Count > 0 &&
                !current.ConnectedLocationIds.Contains(destLocationId) &&
                !string.Equals(fromLoc, destLocationId, StringComparison.Ordinal))
            {
                return Failed(actionId, ActionOutcomeStatus.FailedPrerequisite, "location-not-connected", "No direct path to destination.");
            }
            SetActorLocation(actorId, destLocationId);
            var res = new ActionExecutionResult
            {
                ActionId = actionId,
                Status = ActionOutcomeStatus.Succeeded,
                StateChanged = !string.Equals(fromLoc, destLocationId, StringComparison.Ordinal),
                Provenance = "universe-engine:move-to"
            };
            res.Consequences.Add(new ObservableConsequence
            {
                Channel = "spatial",
                Summary = "Arrived at " + dest.Name + " (" + dest.Ambient.Weather + ", " + dest.Ambient.TemperatureC.ToString("0.0", CultureInfo.InvariantCulture) + "C).",
                Salience = 0.85f
            });
            State.AppendEvent(destLocationId, actorId, destLocationId, "move-to", WorldEventProvenance.NaturalExecution, res.Consequences[0].Summary);
            return res;
        }

        ActionExecutionResult ExecuteInspect(int actionId, string actorId, FunctionalObject target, string loc)
        {
            RefreshDeviceObservableIndicators(target);
            Dictionary<string, string> surface = target.ObservableSummary();
            var consequence = new ObservableConsequence
            {
                Channel = "visual",
                Summary = "Inspected " + target.Name + " (" + surface.Count + " surface signals).",
                Salience = 0.65f
            };
            foreach (var pair in surface) consequence.ObservedSignals[pair.Key] = pair.Value;

            var res = new ActionExecutionResult
            {
                ActionId = actionId,
                Status = ActionOutcomeStatus.Succeeded,
                StateChanged = false,
                Provenance = "universe-engine:inspect"
            };
            res.Consequences.Add(consequence);
            State.AppendEvent(loc, actorId, target.Id, "inspect", WorldEventProvenance.NaturalExecution, consequence.Summary);
            return res;
        }

        ActionExecutionResult ExecuteProbe(int actionId, string actorId, FunctionalObject target, string componentId, string toolObjectId, string loc)
        {
            ComponentState comp = ResolveComponent(target, componentId);
            if (comp == null)
                return Failed(actionId, ActionOutcomeStatus.FailedPrerequisite, "component-not-found", "Target component not present.");

            bool hasMeter = HasToolAvailable(actorId, loc, toolObjectId, "meter", "diagnostic");
            bool healthy = EvaluateUpstreamHealth(target, comp.ComponentId, out string bottleneck);
            float signalStrength = healthy ? 1.0f : (comp.Operational ? 0.05f : 0.0f);
            float readingPrecision = hasMeter ? 1.0f : 0.6f;

            comp.ObservableIndicators["probed"] = healthy ? "signal-normal" : "signal-absent";
            if (hasMeter)
                comp.ObservableIndicators["measuredSignal"] = (signalStrength * readingPrecision).ToString("0.00", CultureInfo.InvariantCulture);

            string desc = healthy
                ? "Probe on " + comp.ComponentId + " measured healthy signal propagation."
                : "Probe on " + comp.ComponentId + " detected signal drop upstream/at " + (bottleneck == comp.ComponentId ? comp.ComponentId : "upstream link") + ".";

            var cons = new ObservableConsequence
            {
                Channel = hasMeter ? "instrument" : "sensory",
                Summary = desc,
                Salience = healthy ? 0.60f : 0.92f
            };
            cons.ObservedSignals["component"] = comp.ComponentId;
            cons.ObservedSignals["signalNormal"] = healthy ? "true" : "false";
            cons.ObservedSignals["meterUsed"] = hasMeter ? "true" : "false";

            var res = new ActionExecutionResult
            {
                ActionId = actionId,
                Status = ActionOutcomeStatus.Succeeded,
                StateChanged = true,
                Provenance = "universe-engine:probe"
            };
            res.Consequences.Add(cons);
            State.AppendEvent(loc, actorId, target.Id + ":" + comp.ComponentId, "probe", WorldEventProvenance.NaturalExecution, desc);
            return res;
        }

        ActionExecutionResult ExecuteReseat(int actionId, string actorId, FunctionalObject target, string componentId, string loc)
        {
            ComponentState comp = ResolveComponent(target, componentId);
            if (comp == null)
                return Failed(actionId, ActionOutcomeStatus.FailedPrerequisite, "component-not-found", "Target component not present.");

            bool fixedLink = false;
            for (int i = 0; i < target.Links.Count; i++)
            {
                ComponentLink link = target.Links[i];
                if (!link.Conducting &&
                    (string.Equals(link.FromComponentId, comp.ComponentId, StringComparison.Ordinal) ||
                     string.Equals(link.ToComponentId, comp.ComponentId, StringComparison.Ordinal)))
                {
                    link.Conducting = true;
                    fixedLink = true;
                }
            }

            bool fixedLooseFault = false;
            if (!comp.Operational && IsLooseConnectionFault(comp.InternalFaultCode))
            {
                comp.Operational = true;
                comp.InternalFaultCode = "";
                fixedLooseFault = true;
            }

            RefreshDeviceObservableIndicators(target);
            bool anyChange = fixedLink || fixedLooseFault;
            bool nowHealthy = EvaluateDeviceOperational(target);
            string summary = anyChange
                ? "Reseated " + comp.ComponentId + "; device output is now " + (nowHealthy ? "healthy." : "still impaired elsewhere.")
                : "Reseated " + comp.ComponentId + "; connection already seated (" + (nowHealthy ? "healthy" : "fault remains") + ").";

            var cons = new ObservableConsequence
            {
                Channel = "tactile-auditory",
                Summary = summary,
                Salience = anyChange ? 0.90f : 0.45f
            };
            cons.ObservedSignals["component"] = comp.ComponentId;
            cons.ObservedSignals["reseatChangedState"] = anyChange ? "true" : "false";
            cons.ObservedSignals["deviceHealthy"] = nowHealthy ? "true" : "false";

            var res = new ActionExecutionResult
            {
                ActionId = actionId,
                Status = ActionOutcomeStatus.Succeeded,
                StateChanged = anyChange,
                Provenance = "universe-engine:reseat"
            };
            res.Consequences.Add(cons);
            State.AppendEvent(loc, actorId, target.Id + ":" + comp.ComponentId, "reseat", WorldEventProvenance.NaturalExecution, summary);
            return res;
        }

        ActionExecutionResult ExecuteReplacePart(int actionId, string actorId, FunctionalObject target, string componentId, string toolObjectId, string loc)
        {
            if (!HasToolAvailable(actorId, loc, toolObjectId, "spare-part", "tool"))
            {
                State.AppendEvent(loc, actorId, target.Id, "replace-part-blocked", WorldEventProvenance.NaturalExecution,
                    "Attempted part replacement without spare part or repair tool.");
                return Failed(actionId, ActionOutcomeStatus.FailedPrerequisite, "missing-spare-part-or-tool",
                    "No spare part or repair kit is available in this location or possession.");
            }

            ComponentState comp = ResolveComponent(target, componentId);
            if (comp == null)
                return Failed(actionId, ActionOutcomeStatus.FailedPrerequisite, "component-not-found", "Target component not present.");

            bool replacedFault = !comp.Operational || !string.IsNullOrEmpty(comp.InternalFaultCode);
            comp.Operational = true;
            comp.InternalFaultCode = "";
            comp.ObservableIndicators["replaced"] = "fresh-component";
            RefreshDeviceObservableIndicators(target);

            bool nowHealthy = EvaluateDeviceOperational(target);
            string summary = "Replaced part in " + comp.ComponentId + "; operational check = " + (nowHealthy ? "normal." : "partial.");
            var cons = new ObservableConsequence
            {
                Channel = "manipulation-sensory",
                Summary = summary,
                Salience = 0.95f
            };
            cons.ObservedSignals["component"] = comp.ComponentId;
            cons.ObservedSignals["replacedFault"] = replacedFault ? "true" : "false";
            cons.ObservedSignals["deviceHealthy"] = nowHealthy ? "true" : "false";

            var res = new ActionExecutionResult
            {
                ActionId = actionId,
                Status = ActionOutcomeStatus.Succeeded,
                StateChanged = replacedFault,
                Provenance = "universe-engine:replace-part"
            };
            res.Consequences.Add(cons);
            State.AppendEvent(loc, actorId, target.Id + ":" + comp.ComponentId, "replace-part", WorldEventProvenance.NaturalExecution, summary);
            return res;
        }

        ActionExecutionResult ExecuteOperate(int actionId, string actorId, FunctionalObject target, string loc)
        {
            RefreshDeviceObservableIndicators(target);
            bool healthy = EvaluateDeviceOperational(target);
            string audioSymptom = healthy
                ? "clear-output"
                : (target.ObservableAttributes.TryGetValue("faultSymptom", out string sym) ? sym : "no-output-or-distortion");

            var cons = new ObservableConsequence
            {
                Channel = "auditory-visual",
                Summary = healthy ? target.Name + " operated normally." : target.Name + " failed during operation (" + audioSymptom + ").",
                Salience = 0.95f
            };
            cons.ObservedSignals["operational"] = healthy ? "true" : "false";
            cons.ObservedSignals["symptom"] = audioSymptom;

            var res = new ActionExecutionResult
            {
                ActionId = actionId,
                Status = healthy ? ActionOutcomeStatus.Succeeded : ActionOutcomeStatus.FailedExecution,
                StateChanged = healthy,
                FailureReason = healthy ? "" : audioSymptom,
                Provenance = "universe-engine:operate"
            };
            res.Consequences.Add(cons);
            State.AppendEvent(loc, actorId, target.Id, "operate", WorldEventProvenance.NaturalExecution, cons.Summary);
            return res;
        }

        public bool EvaluateDeviceOperational(FunctionalObject obj)
        {
            if (obj == null || obj.Components.Count == 0) return true;
            for (int i = 0; i < obj.Components.Count; i++)
                if (!obj.Components[i].Operational) return false;
            for (int i = 0; i < obj.Links.Count; i++)
                if (!obj.Links[i].Conducting) return false;
            return true;
        }

        bool EvaluateUpstreamHealth(FunctionalObject obj, string componentId, out string failedComponentId)
        {
            failedComponentId = "";
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var stack = new Stack<string>();
            stack.Push(componentId);

            while (stack.Count > 0)
            {
                string curr = stack.Pop();
                if (!visited.Add(curr)) continue;
                ComponentState state = obj.FindComponent(curr);
                if (state != null && !state.Operational)
                {
                    failedComponentId = curr;
                    return false;
                }
                for (int i = 0; i < obj.Links.Count; i++)
                {
                    ComponentLink link = obj.Links[i];
                    if (string.Equals(link.ToComponentId, curr, StringComparison.Ordinal))
                    {
                        if (!link.Conducting)
                        {
                            failedComponentId = link.FromComponentId + "->" + link.ToComponentId;
                            return false;
                        }
                        stack.Push(link.FromComponentId);
                    }
                }
            }
            return true;
        }

        void RefreshDeviceObservableIndicators(FunctionalObject obj)
        {
            bool overall = EvaluateDeviceOperational(obj);
            obj.ObservableAttributes["status"] = overall ? "healthy" : "degraded";
            for (int i = 0; i < obj.Components.Count; i++)
            {
                ComponentState c = obj.Components[i];
                bool pathOk = EvaluateUpstreamHealth(obj, c.ComponentId, out _);
                c.ObservableIndicators["pathHealthy"] = pathOk ? "true" : "false";
            }
        }

        bool HasToolAvailable(string actorId, string loc, string requestedToolId, string categoryKeyword1, string categoryKeyword2)
        {
            if (!string.IsNullOrEmpty(requestedToolId))
            {
                FunctionalObject explicitTool = State.FindObject(requestedToolId);
                if (explicitTool != null &&
                    (string.Equals(explicitTool.OwnerEntityId, actorId, StringComparison.Ordinal) ||
                     string.Equals(explicitTool.LocationId, loc, StringComparison.Ordinal)))
                    return true;
            }
            for (int i = 0; i < State.Objects.Count; i++)
            {
                FunctionalObject o = State.Objects[i];
                bool accessible = string.Equals(o.OwnerEntityId, actorId, StringComparison.Ordinal) ||
                                  string.Equals(o.LocationId, loc, StringComparison.Ordinal);
                if (!accessible) continue;
                if (o.Category.IndexOf(categoryKeyword1, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    o.Category.IndexOf(categoryKeyword2, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    o.Id.IndexOf(categoryKeyword1, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    o.Id.IndexOf(categoryKeyword2, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        static ComponentState ResolveComponent(FunctionalObject target, string componentId)
        {
            if (!string.IsNullOrEmpty(componentId)) return target.FindComponent(componentId);
            return target.Components.Count > 0 ? target.Components[0] : null;
        }

        static bool IsLooseConnectionFault(string faultCode) =>
            !string.IsNullOrEmpty(faultCode) &&
            (faultCode.IndexOf("loose", StringComparison.OrdinalIgnoreCase) >= 0 ||
             faultCode.IndexOf("unseated", StringComparison.OrdinalIgnoreCase) >= 0 ||
             faultCode.IndexOf("open-link", StringComparison.OrdinalIgnoreCase) >= 0);

        static ActionExecutionResult Failed(int actionId, ActionOutcomeStatus status, string reason, string summary) =>
            new ActionExecutionResult
            {
                ActionId = actionId,
                Status = status,
                StateChanged = false,
                FailureReason = reason,
                Provenance = "universe-engine:gate",
                Consequences = { new ObservableConsequence { Channel = "sensory", Summary = summary, Salience = 0.7f } }
            };
    }

    /// <summary>
    /// Connects a persistent Squire's ordinary cognitive architecture (S1 navigation, S2 MindCloud
    /// and three libraries, S3 optional wetware) to any <see cref="IUniverseEnvironment"/>.
    /// Never reads simulator-private component fault fields.
    /// </summary>
    public static class UniverseCognitiveRunner
    {
        public static ActionExecutionResult StepSquireDecision(
            AgentPersistentState squire,
            IUniverseEnvironment environment,
            string goal = "investigate-environment",
            string topic = "general",
            int searchBudget = 6)
        {
            if (squire == null) throw new ArgumentNullException(nameof(squire));
            if (environment == null) throw new ArgumentNullException(nameof(environment));

            int tick = (int)Math.Min(int.MaxValue, environment.State.Clock.TickIndex);
            var nav = squire.EnsureNavigation(tick);
            var cloud = squire.EnsureMindCloud();
            var expr = squire.EnsureHumanExpression();

            string locId = environment is FunctionalUniverseEngine eng
                ? eng.GetActorLocation(squire.AgentId)
                : (environment.State.Locations.Count > 0 ? environment.State.Locations[0].Id : "");

            cloud.UpdatePhysiologyAndAffect(
                squire.Physiology.Energy,
                squire.Physiology.Hunger,
                0.15f,
                squire.Physiology.MeanFatigue,
                squire.Emotions.Curiosity,
                squire.Emotions.Frustration,
                squire.Emotions.Valence,
                squire.Emotions.Arousal);

            IReadOnlyList<UniverseAffordance> affordances = environment.ListPerceivedAffordances(squire.AgentId, locId);
            if (affordances.Count == 0)
            {
                return new ActionExecutionResult { Status = ActionOutcomeStatus.Inconclusive, FailureReason = "no-affordances" };
            }

            bool maskL1 = (squire.LibraryMasks & LibraryAblationMask.MaskLibraryOne) != 0;
            bool maskL2 = (squire.LibraryMasks & LibraryAblationMask.MaskLibraryTwo) != 0;
            bool maskL3 = (squire.LibraryMasks & LibraryAblationMask.MaskLibraryThree) != 0;

            float uncertainty = Math.Clamp(0.35f + (squire.Emotions.Frustration * 0.4f), 0.10f, 0.92f);
            cloud.GenerateQuestion(tick, topic, uncertainty, goal);

            List<BeliefRecord> recalled = maskL3
                ? new List<BeliefRecord>()
                : squire.Library.RetrieveByContext(topic + " " + locId, goal, maxResults: 3);

            var ctx = new PreDecisionContext
            {
                Tick = tick,
                LocalTimeSeconds = (float)environment.State.Clock.CoordinateSeconds,
                Goal = goal,
                Question = "how-to:" + goal,
                Domain = topic,
                Energy = squire.Physiology.Energy,
                Hunger = squire.Physiology.Hunger,
                Curiosity = squire.Emotions.Curiosity,
                Uncertainty = uncertainty,
                VariationNonce = nav.DecisionSequence,
                MaskLibraryOne = maskL1,
                MaskLibraryTwo = maskL2,
                MaskLibraryThree = maskL3,
                WetwareSignal = squire.HybridWetware != null ? squire.HybridWetware.ComputeReadout(tick) : default
            };

            for (int r = 0; r < recalled.Count; r++)
            {
                ctx.RetrievedLibraryThreeIds.Add(recalled[r].Id);
                cloud.AddRetrievedCue("LibraryIII", recalled[r].Id, recalled[r].Source, recalled[r].Statement, recalled[r].Confidence, tick);
            }

            for (int i = 0; i < affordances.Count && i < 24; i++)
            {
                UniverseAffordance aff = affordances[i];
                string memKey = "env:" + aff.AffordanceId;
                BeliefRecord mem = !maskL3 ? squire.Library.GetOrNull(memKey) : null;
                float l1Prior = 0.5f;
                if (!maskL1)
                {
                    var hits = expr.Retrieve(tick, aff.Verb, topic, allowLocalModel: false, maxResults: 1);
                    if (hits.Count > 0)
                    {
                        l1Prior = hits[0].PriorProbability;
                        if (!ctx.RetrievedLibraryOneSources.Contains(hits[0].Id))
                        {
                            ctx.RetrievedLibraryOneSources.Add(hits[0].Id);
                            cloud.AddRetrievedCue("LibraryI", hits[0].Id, hits[0].Attribution, hits[0].Statement, hits[0].PriorProbability, tick);
                        }
                    }
                }

                // Surface observations only (zero hidden InternalFaultCode leakage).
                FunctionalObject obj = environment.State.FindObject(aff.TargetObjectId);
                string obsState = obj != null && obj.ObservableAttributes.TryGetValue("status", out string st) ? st : "present";
                cloud.AddObservation(tick, "environment", aff.TargetObjectId, obsState, aff.EstimatedCost * 2f, 0.7f);

                if (squire.MentalCanvas != null)
                {
                    var sensory = new SensoryCanvasPayload();
                    sensory.VisualPatch[0] = obsState == "healthy" ? 0.25f : 0.85f;
                    sensory.VisualPatch[1] = Math.Clamp(aff.EstimatedCost * 0.5f, 0f, 1f);
                    sensory.AuditorySpectrum[0] = (obj != null && obj.ObservableAttributes.TryGetValue("faultSymptom", out string fs) && fs.Contains("hum")) ? 0.78f : 0.15f;
                    sensory.SpatialOccupancy[0] = Math.Clamp((i % 3) * 0.35f, -1f, 1f);
                    sensory.SpatialOccupancy[3] = Math.Clamp(aff.EstimatedCost * 0.4f, 0f, 1f);
                    sensory.SemanticSignature[0] = l1Prior;
                    sensory.SemanticSignature[1] = mem != null ? mem.Confidence : 0.35f;
                    squire.MentalCanvas.ObserveMultimodalReality(
                        aff.TargetObjectId,
                        obj != null ? obj.Name : aff.TargetObjectId,
                        obj != null ? obj.Category : "object",
                        (i % 3) * 1.2f, 0.6f, (i / 3) * 1.1f,
                        0.75f, uncertainty, squire.Emotions.Valence,
                        (long)Math.Round(environment.State.Clock.CoordinateSeconds * 1000.0),
                        sensory,
                        memKey);
                }

                int prevFail = mem != null && mem.Statement.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 ? (int)mem.SeenCount : 0;
                int prevWin = mem != null && mem.Statement.IndexOf("succeeded", StringComparison.OrdinalIgnoreCase) >= 0 ? (int)mem.SeenCount : 0;
                ctx.Affordances.Add(new AffordanceCue(
                    i,
                    MapVerbCode(aff.Verb),
                    aff.AffordanceId,
                    aff.EstimatedCost * 2f,
                    mem != null ? (int)mem.SeenCount : 0,
                    prevWin,
                    prevFail,
                    false,
                    false,
                    l1Prior,
                    mem != null ? mem.Confidence : 0.5f,
                    mem != null ? mem.SeenCount : 0f));
            }

            if (squire.ExperienceQueue != null)
            {
                long simMsPre = (long)Math.Round(environment.State.Clock.CoordinateSeconds * 1000.0);
                squire.ExperienceQueue.ReactivateRelevantMemories(topic, simMsPre, maxItems: 2);
                squire.ExperienceQueue.ProcessNextFunctional(squire, simMsPre, 0.50f, tick);
            }

            NavigationDecisionTrace trace = nav.RecordDecision(ctx, Math.Min(searchBudget, ctx.Affordances.Count));
            if (trace.SelectedCandidate == null)
            {
                trace.LifecycleStatus = DecisionLifecycleStatus.Rejected;
                trace.LifecycleReason = "no-selected-affordance";
                return new ActionExecutionResult { Status = ActionOutcomeStatus.Refused, FailureReason = "no-selected-affordance" };
            }

            UniverseAffordance chosenAff = affordances[trace.SelectedCandidate.ItemIndex];
            int actionId = nav.AllocateActionId();
            trace.ExecutedActionId = actionId;
            float basePred = Math.Clamp(trace.SelectedCandidate.RelevanceScore > 0 ? 0.65f : 0.45f, 0.1f, 0.9f);
            trace.PredictedSuccessChance = ctx.WetwareSignal.Active
                ? Math.Clamp(basePred + ctx.WetwareSignal.ConfidenceDelta, 0.05f, 0.95f)
                : basePred;

            cloud.AttentionTarget = chosenAff.TargetObjectId;
            cloud.SetGoal(tick, "goal:" + actionId, trace.SelectedCandidate.ItemIndex, trace.SelectedCandidate.ActivityCode, trace.SelectedCandidate.RelevanceScore, chosenAff.AffordanceId);
            cloud.SetHypothesis(trace.SelectedCandidate.Statement, trace.SelectedCandidate.Address.ToString(), trace.PredictedSuccessChance, tick);
            cloud.RecordPreActionPrediction(actionId, tick, chosenAff.AffordanceId, trace.PredictedSuccessChance);

            ActionExecutionResult result = environment.ExecuteAction(new ActionExecutionRequest
            {
                ActionId = actionId,
                ActorId = squire.AgentId,
                LocationId = locId,
                TargetObjectId = chosenAff.TargetObjectId,
                TargetComponentId = chosenAff.TargetComponentId,
                Verb = chosenAff.Verb
            });

            bool ok = result.Status == ActionOutcomeStatus.Succeeded;
            PreActionPrediction resolved = cloud.ResolvePrediction(actionId, ok);
            if (resolved != null) trace.PredictionBrierError = resolved.BrierError;

            string recordId = "env:" + chosenAff.AffordanceId;
            float nextConf = ok ? 0.85f : 0.25f;
            string evidence = "actionId=" + actionId + ";status=" + result.Status + ";brier=" + trace.PredictionBrierError.ToString("0.000", CultureInfo.InvariantCulture) +
                              (result.Consequences.Count > 0 ? ";" + result.Consequences[0].Summary : "");
            squire.Library.AppendExperience(
                recordId,
                chosenAff.Verb + " " + chosenAff.TargetObjectId + " -> " + (ok ? "succeeded" : "failed"),
                evidence,
                nextConf,
                tick,
                "lived-universe:" + trace.SelectedCandidate.Address.ToString(),
                ExperienceOrigin.Lived,
                topic + "|" + chosenAff.TargetObjectId + "|" + chosenAff.Verb);

            trace.LifecycleStatus = ok ? DecisionLifecycleStatus.Completed : DecisionLifecycleStatus.Abandoned;
            trace.LifecycleReason = result.FailureReason;
            trace.OutcomeRecorded = true;
            trace.OutcomeSuccess = ok;
            trace.OutcomeChanged = result.StateChanged;
            trace.LibraryThreeRecordId = recordId;

            nav.UpdateAtlasWeight(topic + ":" + chosenAff.AffordanceId, ok ? 0.06f : -0.05f);
            squire.HybridWetware?.ApplyExperiencedOutcome(actionId, recordId, ok, trace.PredictedSuccessChance);

            long simMsPost = (long)Math.Round(environment.State.Clock.CoordinateSeconds * 1000.0);
            float postSal = result.Consequences.Count > 0 ? result.Consequences[0].Salience : 0.5f;
            if (squire.ExperienceQueue != null)
            {
                squire.ExperienceQueue.Enqueue(
                    simMsPost,
                    trace.PredictionBrierError > 0.25f ? ExperienceItemKind.PredictionError : ExperienceItemKind.UnprocessedExperience,
                    CanvasSourceKind.ObservedReality,
                    chosenAff.Verb + " " + chosenAff.TargetObjectId + " -> " + (ok ? "succeeded" : "failed"),
                    recordId,
                    Math.Clamp(postSal + 0.2f, 0.3f, 1f),
                    ok ? 0.35f : 0.75f,
                    0.75f,
                    uncertainty,
                    squire.Physiology.Hunger,
                    trace.PredictionBrierError,
                    topic,
                    chosenAff.TargetObjectId,
                    chosenAff.Verb);
                squire.ExperienceQueue.ProcessNextFunctional(squire, simMsPost, 0.50f, tick);
            }

            if (squire.Callosum != null && squire.HybridWetware != null)
            {
                float[] canvasVec = squire.MentalCanvas != null
                    ? squire.MentalCanvas.EncodeToCallosumVector(squire.Callosum.Dim)
                    : new float[squire.Callosum.Dim];
                squire.Callosum.StepBidirectional(
                    squire.HybridWetware,
                    simMsPost,
                    canvasVec,
                    environment.State.Clock.FixedStepSeconds,
                    "univ:" + tick + ":" + actionId);
                squire.Callosum.TrainStep(canvasVec, 0.06f);
                if (squire.MentalCanvas != null && squire.Callosum.LastWetwareCompleteness > 0f)
                {
                    squire.MentalCanvas.ApplyWetwareCallosumFeedback(
                        squire.Callosum.ReadActiveWetwareToSiliconCopy(),
                        squire.Callosum.ActiveW2SRepresentationId,
                        squire.Callosum.LastWetwareCompleteness,
                        simMsPost);
                }
            }
            else
            {
                squire.HybridWetware?.Advance(
                    (float)environment.State.Clock.FixedStepSeconds,
                    squire.Physiology.Energy,
                    squire.Physiology.Hunger,
                    0.15f,
                    postSal,
                    0.5f,
                    nextConf,
                    uncertainty,
                    squire.Emotions.Frustration);
            }

            return result;
        }

        static int MapVerbCode(string verb)
        {
            if (string.Equals(verb, "inspect", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(verb, "probe", StringComparison.OrdinalIgnoreCase)) return 2;
            if (string.Equals(verb, "reseat", StringComparison.OrdinalIgnoreCase)) return 3;
            if (string.Equals(verb, "replace-part", StringComparison.OrdinalIgnoreCase)) return 4;
            if (string.Equals(verb, "operate", StringComparison.OrdinalIgnoreCase)) return 5;
            return 0;
        }
    }
}
