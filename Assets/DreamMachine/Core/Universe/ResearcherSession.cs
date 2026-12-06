using System;
using System.Collections.Generic;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Util;

namespace DreamMachine.Universe
{
    public enum ResearcherMode : byte
    {
        Observer = 0,
        Director = 1,
        Actor = 2,
        Permutation = 3,
        WorldBuilder = 4
    }

    /// <summary>
    /// Authoritative interaction boundary enforcing Observer, Director, Actor,
    /// Permutation, and World Builder permissions on top of <see cref="FunctionalUniverseEngine"/>.
    /// </summary>
    public sealed class ResearcherSession
    {
        public ResearcherMode Mode { get; set; }
        public FunctionalUniverseEngine Engine { get; }
        public IReadOnlyDictionary<string, AgentPersistentState> Cast => _cast;

        readonly Dictionary<string, AgentPersistentState> _cast;

        public ResearcherSession(
            ResearcherMode mode,
            FunctionalUniverseEngine engine,
            Dictionary<string, AgentPersistentState> cast)
        {
            Mode = mode;
            Engine = engine ?? throw new ArgumentNullException(nameof(engine));
            _cast = cast ?? new Dictionary<string, AgentPersistentState>(StringComparer.Ordinal);
        }

        // Observer read-only snapshots (never mutate world or learner cognition).
        public UniverseWorldState InspectWorld() =>
            UniverseWorldState.FromData(MiniJson.AsObject(MiniJson.Parse(MiniJson.Stringify(Engine.State.ToData()))));

        public ThreeLibraryObservatorySnapshot InspectSquire(string agentId)
        {
            if (!_cast.TryGetValue(agentId, out AgentPersistentState state))
                throw new KeyNotFoundException("Unknown agent id: " + agentId);
            return LibraryObservatory.Inspect(state, (int)Math.Min(int.MaxValue, Engine.State.Clock.TickIndex));
        }

        public UniverseEventRecord IntroduceCircumstance(
            string locationId,
            string targetObjectId,
            string kind,
            string summary)
        {
            if (Mode != ResearcherMode.Director && Mode != ResearcherMode.WorldBuilder)
                throw new InvalidOperationException("IntroduceCircumstance requires Director or WorldBuilder mode (current: " + Mode + ").");

            return Engine.State.AppendEvent(
                locationId,
                "director",
                targetObjectId,
                kind,
                WorldEventProvenance.DirectorIntervention,
                summary);
        }

        public ActionExecutionResult ActAsEmbodiment(ActionExecutionRequest request)
        {
            if (Mode != ResearcherMode.Actor)
                throw new InvalidOperationException("ActAsEmbodiment requires Actor mode (current: " + Mode + ").");
            if (request == null || string.IsNullOrWhiteSpace(request.ActorId))
                throw new ArgumentException("Actor request requires ActorId.", nameof(request));

            ActionExecutionResult result = Engine.ExecuteAction(request);
            Engine.State.AppendEvent(
                Engine.GetActorLocation(request.ActorId),
                request.ActorId,
                request.TargetObjectId,
                "actor:" + request.Verb,
                WorldEventProvenance.ActorIntervention,
                result.Consequences.Count > 0 ? result.Consequences[0].Summary : result.Status.ToString());
            return result;
        }

        public ResearcherSession ForkBranch(string newBranchId, ResearcherMode branchMode = ResearcherMode.Observer)
        {
            if (Mode != ResearcherMode.Permutation && Mode != ResearcherMode.Director)
                throw new InvalidOperationException("ForkBranch requires Permutation or Director mode (current: " + Mode + ").");

            UniverseWorldState forkedWorld = InspectWorld();
            forkedWorld.Clock = Engine.State.Clock.Fork(newBranchId);
            forkedWorld.AppendEvent("", "researcher", newBranchId, "branch-fork",
                WorldEventProvenance.DirectorIntervention, "Forked counterfactual branch from " + Engine.State.Clock.BranchId + ".");

            var clonedCast = new Dictionary<string, AgentPersistentState>(_cast.Count, StringComparer.Ordinal);
            foreach (var pair in _cast)
            {
                AgentPersistentState clonedAgent = AgentPersistentState.FromJson(pair.Value.ToJson(), beginNewSession: false);
                clonedCast[pair.Key] = clonedAgent;
            }

            var forkedEngine = new FunctionalUniverseEngine(forkedWorld);
            foreach (var pair in Engine.ActorLocations)
                forkedEngine.SetActorLocation(pair.Key, pair.Value);

            return new ResearcherSession(branchMode, forkedEngine, clonedCast);
        }

        public void AddLocation(UniverseLocation location)
        {
            if (Mode != ResearcherMode.WorldBuilder)
                throw new InvalidOperationException("AddLocation requires WorldBuilder mode (current: " + Mode + ").");
            if (location == null || string.IsNullOrWhiteSpace(location.Id))
                throw new ArgumentException("Location with non-empty Id is required.", nameof(location));
            Engine.State.Locations.Add(UniverseLocation.FromData(location.ToData()));
            Engine.State.AppendEvent(location.Id, "world-builder", location.Id, "location-added",
                WorldEventProvenance.DirectorIntervention, "Added location " + location.Name);
        }

        public void AddFunctionalObject(FunctionalObject obj)
        {
            if (Mode != ResearcherMode.WorldBuilder)
                throw new InvalidOperationException("AddFunctionalObject requires WorldBuilder mode (current: " + Mode + ").");
            if (obj == null || string.IsNullOrWhiteSpace(obj.Id))
                throw new ArgumentException("FunctionalObject with non-empty Id is required.", nameof(obj));
            Engine.State.Objects.Add(FunctionalObject.FromData(obj.ToData()));
            Engine.State.AppendEvent(obj.LocationId, "world-builder", obj.Id, "object-added",
                WorldEventProvenance.DirectorIntervention, "Added object " + obj.Name);
        }
    }
}
