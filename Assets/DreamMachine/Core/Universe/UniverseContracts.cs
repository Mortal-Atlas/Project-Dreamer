using System;
using System.Collections.Generic;
using System.Globalization;
using DreamMachine.Util;

namespace DreamMachine.Universe
{
    public enum WorldEventProvenance : byte
    {
        NaturalExecution = 0,
        ScheduledEvent = 1,
        EmergentEvent = 2,
        DirectorIntervention = 3,
        ActorIntervention = 4,
        AcceleratedHistory = 5,
        ReconstructedBackground = 6
    }

    public enum ActionOutcomeStatus : byte
    {
        Succeeded = 0,
        FailedPrerequisite = 1,
        FailedExecution = 2,
        Interrupted = 3,
        Refused = 4,
        Inconclusive = 5
    }

    public sealed class AmbientConditions
    {
        public float TemperatureC = 20f;
        public float Illumination = 0.8f;
        public float AmbientNoiseDb = 35f;
        public string Weather = "clear";

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "temperatureC", TemperatureC },
            { "illumination", Illumination },
            { "noiseDb", AmbientNoiseDb },
            { "weather", Weather ?? "clear" }
        };

        public static AmbientConditions FromData(Dictionary<string, object> d) => new AmbientConditions
        {
            TemperatureC = d.TryGetValue("temperatureC", out object t) ? MiniJson.AsFloat(t) : 20f,
            Illumination = d.TryGetValue("illumination", out object i) ? MiniJson.AsFloat(i) : 0.8f,
            AmbientNoiseDb = d.TryGetValue("noiseDb", out object n) ? MiniJson.AsFloat(n) : 35f,
            Weather = d.TryGetValue("weather", out object w) ? MiniJson.AsString(w) : "clear"
        };
    }

    public sealed class UniverseLocation
    {
        public string Id = "";
        public string Name = "";
        public string Domain = "general";
        public AmbientConditions Ambient = new AmbientConditions();
        public readonly List<string> ConnectedLocationIds = new List<string>();

        public Dictionary<string, object> ToData()
        {
            var links = new List<object>(ConnectedLocationIds.Count);
            for (int i = 0; i < ConnectedLocationIds.Count; i++) links.Add(ConnectedLocationIds[i]);
            return new Dictionary<string, object>
            {
                { "id", Id ?? "" },
                { "name", Name ?? "" },
                { "domain", Domain ?? "general" },
                { "ambient", Ambient.ToData() },
                { "connected", links }
            };
        }

        public static UniverseLocation FromData(Dictionary<string, object> d)
        {
            var loc = new UniverseLocation
            {
                Id = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
                Name = d.TryGetValue("name", out object nm) ? MiniJson.AsString(nm) : "",
                Domain = d.TryGetValue("domain", out object dm) ? MiniJson.AsString(dm) : "general",
                Ambient = d.TryGetValue("ambient", out object amb) && amb != null
                    ? AmbientConditions.FromData(MiniJson.AsObject(amb))
                    : new AmbientConditions()
            };
            if (d.TryGetValue("connected", out object cObj) && cObj != null)
            {
                foreach (object row in MiniJson.AsArray(cObj))
                    loc.ConnectedLocationIds.Add(MiniJson.AsString(row));
            }
            return loc;
        }
    }

    /// <summary>
    /// Internal component of a functional object. Hidden fault codes stay simulator-private;
    /// learners only observe surface <see cref="ObservableIndicators"/> or probe outcomes.
    /// </summary>
    public sealed class ComponentState
    {
        public string ComponentId = "";
        public string Kind = "";
        public bool Operational = true;
        public string InternalFaultCode = "";
        public readonly Dictionary<string, double> InternalProperties = new Dictionary<string, double>(StringComparer.Ordinal);
        public readonly Dictionary<string, string> ObservableIndicators = new Dictionary<string, string>(StringComparer.Ordinal);

        public Dictionary<string, string> ReadObservableIndicators() =>
            new Dictionary<string, string>(ObservableIndicators, StringComparer.Ordinal);

        public Dictionary<string, object> ToData()
        {
            var props = new Dictionary<string, object>(InternalProperties.Count);
            foreach (var pair in InternalProperties) props[pair.Key] = pair.Value;
            var obs = new Dictionary<string, object>(ObservableIndicators.Count);
            foreach (var pair in ObservableIndicators) obs[pair.Key] = pair.Value;
            return new Dictionary<string, object>
            {
                { "id", ComponentId ?? "" },
                { "kind", Kind ?? "" },
                { "operational", Operational },
                { "internalFault", InternalFaultCode ?? "" },
                { "props", props },
                { "indicators", obs }
            };
        }

        public static ComponentState FromData(Dictionary<string, object> d)
        {
            var c = new ComponentState
            {
                ComponentId = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
                Kind = d.TryGetValue("kind", out object kd) ? MiniJson.AsString(kd) : "",
                Operational = !d.TryGetValue("operational", out object op) || Convert.ToBoolean(op, CultureInfo.InvariantCulture),
                InternalFaultCode = d.TryGetValue("internalFault", out object fc) ? MiniJson.AsString(fc) : ""
            };
            if (d.TryGetValue("props", out object pObj) && pObj != null)
            {
                foreach (var pair in MiniJson.AsObject(pObj))
                    c.InternalProperties[pair.Key] = Convert.ToDouble(pair.Value, CultureInfo.InvariantCulture);
            }
            if (d.TryGetValue("indicators", out object oObj) && oObj != null)
            {
                foreach (var pair in MiniJson.AsObject(oObj))
                    c.ObservableIndicators[pair.Key] = MiniJson.AsString(pair.Value);
            }
            return c;
        }
    }

    public sealed class ComponentLink
    {
        public string FromComponentId = "";
        public string ToComponentId = "";
        public string SignalKind = "power";
        public bool Conducting = true;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "from", FromComponentId ?? "" },
            { "to", ToComponentId ?? "" },
            { "signal", SignalKind ?? "power" },
            { "conducting", Conducting }
        };

        public static ComponentLink FromData(Dictionary<string, object> d) => new ComponentLink
        {
            FromComponentId = d.TryGetValue("from", out object f) ? MiniJson.AsString(f) : "",
            ToComponentId = d.TryGetValue("to", out object t) ? MiniJson.AsString(t) : "",
            SignalKind = d.TryGetValue("signal", out object s) ? MiniJson.AsString(s) : "power",
            Conducting = !d.TryGetValue("conducting", out object c) || Convert.ToBoolean(c, CultureInfo.InvariantCulture)
        };
    }

    public sealed class FunctionalObject
    {
        public string Id = "";
        public string Name = "";
        public string Category = "object";
        public string LocationId = "";
        public string OwnerEntityId = "";
        public float X;
        public float Y;
        public float Z;
        public float MassKg = 1f;
        public readonly List<ComponentState> Components = new List<ComponentState>();
        public readonly List<ComponentLink> Links = new List<ComponentLink>();
        public readonly Dictionary<string, string> ObservableAttributes = new Dictionary<string, string>(StringComparer.Ordinal);

        public ComponentState FindComponent(string componentId)
        {
            for (int i = 0; i < Components.Count; i++)
                if (string.Equals(Components[i].ComponentId, componentId, StringComparison.Ordinal))
                    return Components[i];
            return null;
        }

        /// <summary>
        /// Builds a surface observable description for learners without exposing hidden internal faults.
        /// </summary>
        public Dictionary<string, string> ObservableSummary()
        {
            var summary = new Dictionary<string, string>(ObservableAttributes, StringComparer.Ordinal)
            {
                ["name"] = Name ?? "",
                ["category"] = Category ?? "",
                ["location"] = LocationId ?? ""
            };
            for (int i = 0; i < Components.Count; i++)
            {
                ComponentState comp = Components[i];
                foreach (var pair in comp.ObservableIndicators)
                    summary[comp.ComponentId + "." + pair.Key] = pair.Value;
            }
            return summary;
        }

        public Dictionary<string, object> ToData()
        {
            var comps = new List<object>(Components.Count);
            for (int i = 0; i < Components.Count; i++) comps.Add(Components[i].ToData());
            var links = new List<object>(Links.Count);
            for (int i = 0; i < Links.Count; i++) links.Add(Links[i].ToData());
            var obs = new Dictionary<string, object>(ObservableAttributes.Count);
            foreach (var pair in ObservableAttributes) obs[pair.Key] = pair.Value;
            return new Dictionary<string, object>
            {
                { "id", Id ?? "" },
                { "name", Name ?? "" },
                { "category", Category ?? "object" },
                { "locationId", LocationId ?? "" },
                { "ownerId", OwnerEntityId ?? "" },
                { "x", X },
                { "y", Y },
                { "z", Z },
                { "massKg", MassKg },
                { "components", comps },
                { "links", links },
                { "observable", obs }
            };
        }

        public static FunctionalObject FromData(Dictionary<string, object> d)
        {
            var obj = new FunctionalObject
            {
                Id = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
                Name = d.TryGetValue("name", out object nm) ? MiniJson.AsString(nm) : "",
                Category = d.TryGetValue("category", out object ct) ? MiniJson.AsString(ct) : "object",
                LocationId = d.TryGetValue("locationId", out object lc) ? MiniJson.AsString(lc) : "",
                OwnerEntityId = d.TryGetValue("ownerId", out object ow) ? MiniJson.AsString(ow) : "",
                X = d.TryGetValue("x", out object x) ? MiniJson.AsFloat(x) : 0f,
                Y = d.TryGetValue("y", out object y) ? MiniJson.AsFloat(y) : 0f,
                Z = d.TryGetValue("z", out object z) ? MiniJson.AsFloat(z) : 0f,
                MassKg = d.TryGetValue("massKg", out object mk) ? MiniJson.AsFloat(mk) : 1f
            };
            if (d.TryGetValue("components", out object cObj) && cObj != null)
            {
                foreach (object row in MiniJson.AsArray(cObj))
                    obj.Components.Add(ComponentState.FromData(MiniJson.AsObject(row)));
            }
            if (d.TryGetValue("links", out object lObj) && lObj != null)
            {
                foreach (object row in MiniJson.AsArray(lObj))
                    obj.Links.Add(ComponentLink.FromData(MiniJson.AsObject(row)));
            }
            if (d.TryGetValue("observable", out object oObj) && oObj != null)
            {
                foreach (var pair in MiniJson.AsObject(oObj))
                    obj.ObservableAttributes[pair.Key] = MiniJson.AsString(pair.Value);
            }
            return obj;
        }
    }

    public sealed class SocialRelationship
    {
        public string EntityA = "";
        public string EntityB = "";
        public string Role = "acquaintance";
        public float Trust = 0.5f;
        public float Familiarity;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "a", EntityA ?? "" },
            { "b", EntityB ?? "" },
            { "role", Role ?? "acquaintance" },
            { "trust", Trust },
            { "familiarity", Familiarity }
        };

        public static SocialRelationship FromData(Dictionary<string, object> d) => new SocialRelationship
        {
            EntityA = d.TryGetValue("a", out object a) ? MiniJson.AsString(a) : "",
            EntityB = d.TryGetValue("b", out object b) ? MiniJson.AsString(b) : "",
            Role = d.TryGetValue("role", out object r) ? MiniJson.AsString(r) : "acquaintance",
            Trust = d.TryGetValue("trust", out object t) ? MiniJson.AsFloat(t) : 0.5f,
            Familiarity = d.TryGetValue("familiarity", out object f) ? MiniJson.AsFloat(f) : 0f
        };
    }

    public sealed class SocialInstitution
    {
        public string Id = "";
        public string Name = "";
        public string Kind = "";
        public string LocationId = "";
        public readonly List<string> MemberIds = new List<string>();

        public Dictionary<string, object> ToData()
        {
            var members = new List<object>(MemberIds.Count);
            for (int i = 0; i < MemberIds.Count; i++) members.Add(MemberIds[i]);
            return new Dictionary<string, object>
            {
                { "id", Id ?? "" },
                { "name", Name ?? "" },
                { "kind", Kind ?? "" },
                { "locationId", LocationId ?? "" },
                { "members", members }
            };
        }

        public static SocialInstitution FromData(Dictionary<string, object> d)
        {
            var inst = new SocialInstitution
            {
                Id = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
                Name = d.TryGetValue("name", out object nm) ? MiniJson.AsString(nm) : "",
                Kind = d.TryGetValue("kind", out object kd) ? MiniJson.AsString(kd) : "",
                LocationId = d.TryGetValue("locationId", out object lc) ? MiniJson.AsString(lc) : ""
            };
            if (d.TryGetValue("members", out object mObj) && mObj != null)
            {
                foreach (object row in MiniJson.AsArray(mObj))
                    inst.MemberIds.Add(MiniJson.AsString(row));
            }
            return inst;
        }
    }

    public sealed class UniverseAffordance
    {
        public string AffordanceId = "";
        public string TargetObjectId = "";
        public string TargetComponentId = "";
        public string Verb = "";
        public string Description = "";
        public float EstimatedCost = 0.2f;
        public readonly List<string> RequiredTools = new List<string>();
    }

    public sealed class ActionExecutionRequest
    {
        public int ActionId;
        public string ActorId = "";
        public string LocationId = "";
        public string TargetObjectId = "";
        public string TargetComponentId = "";
        public string Verb = "";
        public string ToolObjectId = "";
        public readonly Dictionary<string, string> Parameters = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public sealed class ObservableConsequence
    {
        public string Channel = "visual";
        public string Summary = "";
        public float Salience = 0.6f;
        public readonly Dictionary<string, string> ObservedSignals = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public sealed class ActionExecutionResult
    {
        public int ActionId;
        public ActionOutcomeStatus Status;
        public bool StateChanged;
        public string FailureReason = "";
        public string Provenance = "";
        public readonly List<ObservableConsequence> Consequences = new List<ObservableConsequence>();
    }

    public sealed class UniverseEventRecord
    {
        public long EventId;
        public long Tick;
        public long CoordinateMs;
        public string BranchId = "main-timeline";
        public string LocationId = "";
        public string ActorId = "";
        public string TargetId = "";
        public string Kind = "";
        public WorldEventProvenance Provenance;
        public string Summary = "";
        public bool ObservableOnly = true;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "eventId", EventId },
            { "tick", Tick },
            { "coordinateMs", CoordinateMs },
            { "branchId", BranchId ?? "" },
            { "locationId", LocationId ?? "" },
            { "actorId", ActorId ?? "" },
            { "targetId", TargetId ?? "" },
            { "kind", Kind ?? "" },
            { "provenance", (int)Provenance },
            { "summary", Summary ?? "" },
            { "observableOnly", ObservableOnly }
        };

        public static UniverseEventRecord FromData(Dictionary<string, object> d) => new UniverseEventRecord
        {
            EventId = d.TryGetValue("eventId", out object e) ? Convert.ToInt64(e, CultureInfo.InvariantCulture) : 0L,
            Tick = d.TryGetValue("tick", out object t) ? Convert.ToInt64(t, CultureInfo.InvariantCulture) : 0L,
            CoordinateMs = d.TryGetValue("coordinateMs", out object cm) ? Convert.ToInt64(cm, CultureInfo.InvariantCulture) : 0L,
            BranchId = d.TryGetValue("branchId", out object br) ? MiniJson.AsString(br) : "main-timeline",
            LocationId = d.TryGetValue("locationId", out object lc) ? MiniJson.AsString(lc) : "",
            ActorId = d.TryGetValue("actorId", out object ac) ? MiniJson.AsString(ac) : "",
            TargetId = d.TryGetValue("targetId", out object tg) ? MiniJson.AsString(tg) : "",
            Kind = d.TryGetValue("kind", out object kd) ? MiniJson.AsString(kd) : "",
            Provenance = d.TryGetValue("provenance", out object pr) ? (WorldEventProvenance)MiniJson.AsInt(pr) : WorldEventProvenance.NaturalExecution,
            Summary = d.TryGetValue("summary", out object sm) ? MiniJson.AsString(sm) : "",
            ObservableOnly = !d.TryGetValue("observableOnly", out object oo) || Convert.ToBoolean(oo, CultureInfo.InvariantCulture)
        };
    }

    public interface IUniverseEnvironment
    {
        UniverseWorldState State { get; }
        IReadOnlyList<UniverseAffordance> ListPerceivedAffordances(string actorId, string locationId);
        ActionExecutionResult ExecuteAction(ActionExecutionRequest request);
        void AdvanceFixedStep(double dtSeconds);
    }

    public sealed class UniverseWorldState
    {
        public const int CurrentSchemaVersion = 1;

        public string WorldId = "default-universe";
        public UniverseClock Clock = new UniverseClock();
        public readonly List<UniverseLocation> Locations = new List<UniverseLocation>();
        public readonly List<FunctionalObject> Objects = new List<FunctionalObject>();
        public readonly List<SocialRelationship> Relationships = new List<SocialRelationship>();
        public readonly List<SocialInstitution> Institutions = new List<SocialInstitution>();
        public readonly List<IndividualTimeDomains> TimeDomains = new List<IndividualTimeDomains>();
        public readonly List<SubsystemScheduleContract> Schedules = new List<SubsystemScheduleContract>();
        public readonly List<UniverseEventRecord> EventLedger = new List<UniverseEventRecord>();

        long _nextEventId;

        public UniverseLocation FindLocation(string locationId)
        {
            for (int i = 0; i < Locations.Count; i++)
                if (string.Equals(Locations[i].Id, locationId, StringComparison.Ordinal))
                    return Locations[i];
            return null;
        }

        public FunctionalObject FindObject(string objectId)
        {
            for (int i = 0; i < Objects.Count; i++)
                if (string.Equals(Objects[i].Id, objectId, StringComparison.Ordinal))
                    return Objects[i];
            return null;
        }

        public UniverseEventRecord AppendEvent(
            string locationId,
            string actorId,
            string targetId,
            string kind,
            WorldEventProvenance provenance,
            string summary,
            bool observableOnly = true)
        {
            _nextEventId++;
            var record = new UniverseEventRecord
            {
                EventId = _nextEventId,
                Tick = Clock.TickIndex,
                CoordinateMs = Clock.CoordinateMilliseconds,
                BranchId = Clock.BranchId,
                LocationId = locationId ?? "",
                ActorId = actorId ?? "",
                TargetId = targetId ?? "",
                Kind = kind ?? "",
                Provenance = provenance,
                Summary = summary ?? "",
                ObservableOnly = observableOnly
            };
            EventLedger.Add(record);
            return record;
        }

        public Dictionary<string, object> ToData()
        {
            var locs = new List<object>(Locations.Count);
            for (int i = 0; i < Locations.Count; i++) locs.Add(Locations[i].ToData());
            var objs = new List<object>(Objects.Count);
            for (int i = 0; i < Objects.Count; i++) objs.Add(Objects[i].ToData());
            var rels = new List<object>(Relationships.Count);
            for (int i = 0; i < Relationships.Count; i++) rels.Add(Relationships[i].ToData());
            var insts = new List<object>(Institutions.Count);
            for (int i = 0; i < Institutions.Count; i++) insts.Add(Institutions[i].ToData());
            var tds = new List<object>(TimeDomains.Count);
            for (int i = 0; i < TimeDomains.Count; i++) tds.Add(TimeDomains[i].ToData());
            var schs = new List<object>(Schedules.Count);
            for (int i = 0; i < Schedules.Count; i++) schs.Add(Schedules[i].ToData());
            var evs = new List<object>(EventLedger.Count);
            for (int i = 0; i < EventLedger.Count; i++) evs.Add(EventLedger[i].ToData());

            return new Dictionary<string, object>
            {
                { "schemaVersion", CurrentSchemaVersion },
                { "worldId", WorldId ?? "default-universe" },
                { "nextEventId", _nextEventId },
                { "clock", Clock.ToData() },
                { "locations", locs },
                { "objects", objs },
                { "relationships", rels },
                { "institutions", insts },
                { "timeDomains", tds },
                { "schedules", schs },
                { "events", evs }
            };
        }

        public static UniverseWorldState FromData(Dictionary<string, object> d)
        {
            if (d == null) throw new ArgumentNullException(nameof(d));
            var state = new UniverseWorldState
            {
                WorldId = d.TryGetValue("worldId", out object w) ? MiniJson.AsString(w) : "default-universe",
                _nextEventId = d.TryGetValue("nextEventId", out object ne) ? Convert.ToInt64(ne, CultureInfo.InvariantCulture) : 0L,
                Clock = d.TryGetValue("clock", out object cl) && cl != null
                    ? UniverseClock.FromData(MiniJson.AsObject(cl))
                    : new UniverseClock()
            };
            if (d.TryGetValue("locations", out object lObj) && lObj != null)
                foreach (object row in MiniJson.AsArray(lObj)) state.Locations.Add(UniverseLocation.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("objects", out object oObj) && oObj != null)
                foreach (object row in MiniJson.AsArray(oObj)) state.Objects.Add(FunctionalObject.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("relationships", out object rObj) && rObj != null)
                foreach (object row in MiniJson.AsArray(rObj)) state.Relationships.Add(SocialRelationship.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("institutions", out object iObj) && iObj != null)
                foreach (object row in MiniJson.AsArray(iObj)) state.Institutions.Add(SocialInstitution.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("timeDomains", out object tObj) && tObj != null)
                foreach (object row in MiniJson.AsArray(tObj)) state.TimeDomains.Add(IndividualTimeDomains.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("schedules", out object sObj) && sObj != null)
                foreach (object row in MiniJson.AsArray(sObj)) state.Schedules.Add(SubsystemScheduleContract.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("events", out object eObj) && eObj != null)
                foreach (object row in MiniJson.AsArray(eObj)) state.EventLedger.Add(UniverseEventRecord.FromData(MiniJson.AsObject(row)));
            return state;
        }
    }
}
