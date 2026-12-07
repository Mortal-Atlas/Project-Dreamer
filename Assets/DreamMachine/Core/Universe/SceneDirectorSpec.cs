using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Physiology;
using DreamMachine.Social;
using DreamMachine.Util;
using DreamMachine.Vision;

namespace DreamMachine.Universe
{
    public enum HistoryOrigin : byte
    {
        NaturallyLived = 0,
        AcceleratedSimulated = 1,
        AuthoredBackground = 2,
        ReconstructedHistory = 3,
        InheritedFragment = 4,
        ExternalTestimony = 5
    }

    public sealed class CastMemberSpec
    {
        public string Id = "";
        public string DisplayName = "";
        public Sex Sex = Sex.Male;
        public MemberRole Role = MemberRole.Baby;
        public int BirthSeed = 41;
        public string StartingLocationId = "";
        public double ArrivalAgeYears = 18.0;
        public HistoryOrigin BackgroundOrigin = HistoryOrigin.ReconstructedHistory;
        public string BackgroundNotes = "";
        public bool EnableHybridWetware;
        public readonly List<string> Interests = new List<string>();
        public readonly List<string> AttributedTopics = new List<string>();

        public Dictionary<string, object> ToData()
        {
            var ints = new List<object>(Interests.Count);
            for (int i = 0; i < Interests.Count; i++) ints.Add(Interests[i]);
            var topics = new List<object>(AttributedTopics.Count);
            for (int i = 0; i < AttributedTopics.Count; i++) topics.Add(AttributedTopics[i]);
            return new Dictionary<string, object>
            {
                { "id", Id ?? "" },
                { "displayName", DisplayName ?? "" },
                { "sex", (int)Sex },
                { "role", (int)Role },
                { "birthSeed", BirthSeed },
                { "startLocation", StartingLocationId ?? "" },
                { "arrivalAgeYears", ArrivalAgeYears },
                { "backgroundOrigin", (int)BackgroundOrigin },
                { "backgroundNotes", BackgroundNotes ?? "" },
                { "enableWetware", EnableHybridWetware },
                { "interests", ints },
                { "topics", topics }
            };
        }

        public static CastMemberSpec FromData(Dictionary<string, object> d)
        {
            var c = new CastMemberSpec
            {
                Id = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
                DisplayName = d.TryGetValue("displayName", out object nm) ? MiniJson.AsString(nm) : "",
                Sex = d.TryGetValue("sex", out object sx) ? (Sex)MiniJson.AsInt(sx) : Sex.Male,
                Role = d.TryGetValue("role", out object rl) ? (MemberRole)MiniJson.AsInt(rl) : MemberRole.Baby,
                BirthSeed = d.TryGetValue("birthSeed", out object bs) ? MiniJson.AsInt(bs) : 41,
                StartingLocationId = d.TryGetValue("startLocation", out object sl) ? MiniJson.AsString(sl) : "",
                ArrivalAgeYears = d.TryGetValue("arrivalAgeYears", out object aa) ? Convert.ToDouble(aa, CultureInfo.InvariantCulture) : 18.0,
                BackgroundOrigin = d.TryGetValue("backgroundOrigin", out object bo) ? (HistoryOrigin)MiniJson.AsInt(bo) : HistoryOrigin.ReconstructedHistory,
                BackgroundNotes = d.TryGetValue("backgroundNotes", out object bn) ? MiniJson.AsString(bn) : "",
                EnableHybridWetware = d.TryGetValue("enableWetware", out object ew) && Convert.ToBoolean(ew, CultureInfo.InvariantCulture)
            };
            if (d.TryGetValue("interests", out object iObj) && iObj != null)
                foreach (object row in MiniJson.AsArray(iObj)) c.Interests.Add(MiniJson.AsString(row));
            if (d.TryGetValue("topics", out object tObj) && tObj != null)
                foreach (object row in MiniJson.AsArray(tObj)) c.AttributedTopics.Add(MiniJson.AsString(row));
            return c;
        }
    }

    public sealed class SceneCircumstance
    {
        public string Id = "";
        public long TriggerTick;
        public string LocationId = "";
        public string Kind = "";
        public string TargetObjectId = "";
        public string Summary = "";

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "id", Id ?? "" },
            { "triggerTick", TriggerTick },
            { "locationId", LocationId ?? "" },
            { "kind", Kind ?? "" },
            { "targetObjectId", TargetObjectId ?? "" },
            { "summary", Summary ?? "" }
        };

        public static SceneCircumstance FromData(Dictionary<string, object> d) => new SceneCircumstance
        {
            Id = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
            TriggerTick = d.TryGetValue("triggerTick", out object tt) ? Convert.ToInt64(tt, CultureInfo.InvariantCulture) : 0L,
            LocationId = d.TryGetValue("locationId", out object lc) ? MiniJson.AsString(lc) : "",
            Kind = d.TryGetValue("kind", out object kd) ? MiniJson.AsString(kd) : "",
            TargetObjectId = d.TryGetValue("targetObjectId", out object tg) ? MiniJson.AsString(tg) : "",
            Summary = d.TryGetValue("summary", out object sm) ? MiniJson.AsString(sm) : ""
        };
    }

    public sealed class ArrivalPredicateSpec
    {
        public double MinAgeYears = 0.0;
        public double MaxAgeYears = 120.0;
        public string RequiredLocationId = "";
        public readonly List<string> RequiredParticipantIds = new List<string>();
        public readonly List<string> RequiredObjectIds = new List<string>();

        public Dictionary<string, object> ToData()
        {
            var p = new List<object>(RequiredParticipantIds.Count);
            for (int i = 0; i < RequiredParticipantIds.Count; i++) p.Add(RequiredParticipantIds[i]);
            var o = new List<object>(RequiredObjectIds.Count);
            for (int i = 0; i < RequiredObjectIds.Count; i++) o.Add(RequiredObjectIds[i]);
            return new Dictionary<string, object>
            {
                { "minAgeYears", MinAgeYears },
                { "maxAgeYears", MaxAgeYears },
                { "requiredLocationId", RequiredLocationId ?? "" },
                { "participants", p },
                { "objects", o }
            };
        }

        public static ArrivalPredicateSpec FromData(Dictionary<string, object> d)
        {
            var spec = new ArrivalPredicateSpec
            {
                MinAgeYears = d.TryGetValue("minAgeYears", out object minA) ? Convert.ToDouble(minA, CultureInfo.InvariantCulture) : 0.0,
                MaxAgeYears = d.TryGetValue("maxAgeYears", out object maxA) ? Convert.ToDouble(maxA, CultureInfo.InvariantCulture) : 120.0,
                RequiredLocationId = d.TryGetValue("requiredLocationId", out object loc) ? MiniJson.AsString(loc) : ""
            };
            if (d.TryGetValue("participants", out object pObj) && pObj != null)
                foreach (object row in MiniJson.AsArray(pObj)) spec.RequiredParticipantIds.Add(MiniJson.AsString(row));
            if (d.TryGetValue("objects", out object oObj) && oObj != null)
                foreach (object row in MiniJson.AsArray(oObj)) spec.RequiredObjectIds.Add(MiniJson.AsString(row));
            return spec;
        }
    }

    public sealed class ArrivalCheckResult
    {
        public bool Passed;
        public readonly List<string> UnmetReasons = new List<string>();
    }

    /// <summary>
    /// Declarative, versioned Scene Director specification constructing circumstances and
    /// functional affordances without prescribing Squire choices or social outcomes.
    /// </summary>
    public sealed class SceneDirectorSpec
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion = CurrentSchemaVersion;
        public string WorldId = "scene-01";
        public string Title = "Untitled Functional Scene";
        public string Domain = "general";
        public string Description = "";
        public int Seed = 41;
        public string TranslatorProvenance = "declarative-spec";
        public ArrivalPredicateSpec Arrival = new ArrivalPredicateSpec();

        public readonly List<UniverseLocation> Locations = new List<UniverseLocation>();
        public readonly List<CastMemberSpec> Cast = new List<CastMemberSpec>();
        public readonly List<FunctionalObject> FunctionalObjects = new List<FunctionalObject>();
        public readonly List<SocialRelationship> Relationships = new List<SocialRelationship>();
        public readonly List<SocialInstitution> Institutions = new List<SocialInstitution>();
        public readonly List<SceneCircumstance> Circumstances = new List<SceneCircumstance>();
        public readonly List<string> UnresolvedConstraints = new List<string>();

        public bool Validate(out List<string> errors)
        {
            errors = new List<string>();
            if (SchemaVersion != CurrentSchemaVersion) errors.Add("Unsupported schemaVersion.");
            if (string.IsNullOrWhiteSpace(WorldId)) errors.Add("WorldId cannot be empty.");
            if (Locations.Count == 0) errors.Add("At least one location is required.");
            if (Cast.Count == 0) errors.Add("At least one cast member is required.");

            var locIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Locations.Count; i++)
            {
                string lid = Locations[i].Id;
                if (string.IsNullOrWhiteSpace(lid)) errors.Add("Location at index " + i + " has empty Id.");
                else if (!locIds.Add(lid)) errors.Add("Duplicate location Id: " + lid);
            }

            var castIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Cast.Count; i++)
            {
                CastMemberSpec c = Cast[i];
                if (string.IsNullOrWhiteSpace(c.Id)) errors.Add("Cast member at index " + i + " has empty Id.");
                else if (!castIds.Add(c.Id)) errors.Add("Duplicate cast Id: " + c.Id);
                if (c.ArrivalAgeYears < 0.0 || c.ArrivalAgeYears > 120.0)
                    errors.Add("Cast member " + c.Id + " arrival age out of range.");
                if (!string.IsNullOrEmpty(c.StartingLocationId) && !locIds.Contains(c.StartingLocationId))
                    errors.Add("Cast member " + c.Id + " references missing starting location: " + c.StartingLocationId);
            }

            var objIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < FunctionalObjects.Count; i++)
            {
                FunctionalObject o = FunctionalObjects[i];
                if (string.IsNullOrWhiteSpace(o.Id)) errors.Add("Object at index " + i + " has empty Id.");
                else if (!objIds.Add(o.Id)) errors.Add("Duplicate object Id: " + o.Id);
                if (!string.IsNullOrEmpty(o.LocationId) && !locIds.Contains(o.LocationId))
                    errors.Add("Object " + o.Id + " references missing location: " + o.LocationId);
            }

            if (!string.IsNullOrEmpty(Arrival.RequiredLocationId) && !locIds.Contains(Arrival.RequiredLocationId))
                errors.Add("Arrival RequiredLocationId does not exist: " + Arrival.RequiredLocationId);
            for (int i = 0; i < Arrival.RequiredParticipantIds.Count; i++)
            {
                if (!castIds.Contains(Arrival.RequiredParticipantIds[i]))
                    errors.Add("Arrival RequiredParticipant missing in cast: " + Arrival.RequiredParticipantIds[i]);
            }
            for (int i = 0; i < Arrival.RequiredObjectIds.Count; i++)
            {
                if (!objIds.Contains(Arrival.RequiredObjectIds[i]))
                    errors.Add("Arrival RequiredObject missing in objects: " + Arrival.RequiredObjectIds[i]);
            }

            return errors.Count == 0;
        }

        public Dictionary<string, object> ToData()
        {
            var locs = new List<object>(Locations.Count);
            for (int i = 0; i < Locations.Count; i++) locs.Add(Locations[i].ToData());
            var cast = new List<object>(Cast.Count);
            for (int i = 0; i < Cast.Count; i++) cast.Add(Cast[i].ToData());
            var objs = new List<object>(FunctionalObjects.Count);
            for (int i = 0; i < FunctionalObjects.Count; i++) objs.Add(FunctionalObjects[i].ToData());
            var rels = new List<object>(Relationships.Count);
            for (int i = 0; i < Relationships.Count; i++) rels.Add(Relationships[i].ToData());
            var insts = new List<object>(Institutions.Count);
            for (int i = 0; i < Institutions.Count; i++) insts.Add(Institutions[i].ToData());
            var circs = new List<object>(Circumstances.Count);
            for (int i = 0; i < Circumstances.Count; i++) circs.Add(Circumstances[i].ToData());
            var unres = new List<object>(UnresolvedConstraints.Count);
            for (int i = 0; i < UnresolvedConstraints.Count; i++) unres.Add(UnresolvedConstraints[i]);

            return new Dictionary<string, object>
            {
                { "schemaVersion", SchemaVersion },
                { "worldId", WorldId ?? "" },
                { "title", Title ?? "" },
                { "domain", Domain ?? "" },
                { "description", Description ?? "" },
                { "seed", Seed },
                { "translatorProvenance", TranslatorProvenance ?? "" },
                { "arrival", Arrival.ToData() },
                { "locations", locs },
                { "cast", cast },
                { "objects", objs },
                { "relationships", rels },
                { "institutions", insts },
                { "circumstances", circs },
                { "unresolved", unres }
            };
        }

        public static SceneDirectorSpec FromData(Dictionary<string, object> d)
        {
            if (d == null) throw new ArgumentNullException(nameof(d));
            var spec = new SceneDirectorSpec
            {
                SchemaVersion = d.TryGetValue("schemaVersion", out object sv) ? MiniJson.AsInt(sv) : CurrentSchemaVersion,
                WorldId = d.TryGetValue("worldId", out object w) ? MiniJson.AsString(w) : "",
                Title = d.TryGetValue("title", out object tl) ? MiniJson.AsString(tl) : "",
                Domain = d.TryGetValue("domain", out object dm) ? MiniJson.AsString(dm) : "general",
                Description = d.TryGetValue("description", out object ds) ? MiniJson.AsString(ds) : "",
                Seed = d.TryGetValue("seed", out object sd) ? MiniJson.AsInt(sd) : 41,
                TranslatorProvenance = d.TryGetValue("translatorProvenance", out object tp) ? MiniJson.AsString(tp) : "declarative-spec",
                Arrival = d.TryGetValue("arrival", out object arObj) && arObj != null
                    ? ArrivalPredicateSpec.FromData(MiniJson.AsObject(arObj))
                    : new ArrivalPredicateSpec()
            };
            if (d.TryGetValue("locations", out object lObj) && lObj != null)
                foreach (object row in MiniJson.AsArray(lObj)) spec.Locations.Add(UniverseLocation.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("cast", out object cObj) && cObj != null)
                foreach (object row in MiniJson.AsArray(cObj)) spec.Cast.Add(CastMemberSpec.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("objects", out object oObj) && oObj != null)
                foreach (object row in MiniJson.AsArray(oObj)) spec.FunctionalObjects.Add(FunctionalObject.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("relationships", out object rObj) && rObj != null)
                foreach (object row in MiniJson.AsArray(rObj)) spec.Relationships.Add(SocialRelationship.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("institutions", out object iObj) && iObj != null)
                foreach (object row in MiniJson.AsArray(iObj)) spec.Institutions.Add(SocialInstitution.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("circumstances", out object scObj) && scObj != null)
                foreach (object row in MiniJson.AsArray(scObj)) spec.Circumstances.Add(SceneCircumstance.FromData(MiniJson.AsObject(row)));
            if (d.TryGetValue("unresolved", out object uObj) && uObj != null)
                foreach (object row in MiniJson.AsArray(uObj)) spec.UnresolvedConstraints.Add(MiniJson.AsString(row));
            return spec;
        }
    }

    /// <summary>
    /// Bounded natural-language to declarative specification transport.
    /// Outputs only inspectable JSON specs that must pass strict schema validation;
    /// never grants direct mutation authority over simulation state.
    /// </summary>
    public interface ITextToSpecTransport
    {
        bool IsAvailable { get; }
        bool TryTranslateToJsonSpec(string naturalLanguagePrompt, out string specJson);
    }

    public sealed class NaturalLanguageSceneTranslator
    {
        public ITextToSpecTransport ModelTransport { get; set; }

        public SceneDirectorSpec Translate(string prompt, int seed = 41)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                throw new ArgumentException("Natural-language prompt cannot be empty.", nameof(prompt));

            if (ModelTransport != null && ModelTransport.IsAvailable &&
                ModelTransport.TryTranslateToJsonSpec(prompt, out string json) &&
                !string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    var parsed = SceneDirectorSpec.FromData(MiniJson.AsObject(MiniJson.Parse(json)));
                    if (parsed.Validate(out _))
                    {
                        parsed.TranslatorProvenance = "bounded-nl-transport-validated";
                        return parsed;
                    }
                }
                catch
                {
                    // Fall through to deterministic rule-based draft with explicit provenance note.
                }
            }

            return BuildDeterministicDraft(prompt, seed);
        }

        static SceneDirectorSpec BuildDeterministicDraft(string prompt, int seed)
        {
            string lower = prompt.ToLowerInvariant();
            bool isFestival = lower.Contains("festival") || lower.Contains("amplifier") || lower.Contains("stage");
            bool isStation = lower.Contains("station") || lower.Contains("train") || lower.Contains("switch");

            string worldId = isFestival ? "nl-festival-draft" : isStation ? "nl-station-draft" : "nl-general-draft";
            string domain = isFestival ? "university-festival" : isStation ? "transit-station" : "workshop";
            string locId = isFestival ? "main-stage" : isStation ? "platform-junction" : "workroom";
            string locName = isFestival ? "University Festival Pavilion" : isStation ? "Eastbound Rail Station" : "General Workshop";

            var spec = new SceneDirectorSpec
            {
                WorldId = worldId,
                Title = isFestival ? "University Music Festival" : isStation ? "Transit Junction Operations" : "Functional Scene",
                Domain = domain,
                Description = prompt,
                Seed = seed,
                TranslatorProvenance = "rule-based-nl-draft",
                Arrival = new ArrivalPredicateSpec
                {
                    MinAgeYears = lower.Contains("18") ? 17.5 : 0.0,
                    MaxAgeYears = lower.Contains("18") ? 19.0 : 120.0,
                    RequiredLocationId = locId
                }
            };
            spec.Locations.Add(new UniverseLocation
            {
                Id = locId,
                Name = locName,
                Domain = domain,
                Ambient = new AmbientConditions
                {
                    Weather = lower.Contains("rain") ? "rainy" : lower.Contains("evening") ? "clear-evening" : "clear",
                    Illumination = lower.Contains("night") || lower.Contains("evening") ? 0.55f : 0.85f,
                    AmbientNoiseDb = isFestival ? 68f : 48f
                }
            });

            bool mentionArthur = lower.Contains("arthur");
            bool mentionAlice = lower.Contains("alice");
            double targetAge = lower.Contains("18") ? 18.0 : 8.0;

            if (mentionArthur || (!mentionArthur && !mentionAlice))
            {
                spec.Cast.Add(new CastMemberSpec
                {
                    Id = "son",
                    DisplayName = "Arthur",
                    Sex = Sex.Male,
                    BirthSeed = 303,
                    StartingLocationId = locId,
                    ArrivalAgeYears = targetAge,
                    BackgroundOrigin = HistoryOrigin.ReconstructedHistory,
                    Interests = { "engineering" }
                });
                spec.Arrival.RequiredParticipantIds.Add("son");
            }
            if (mentionAlice)
            {
                spec.Cast.Add(new CastMemberSpec
                {
                    Id = "daughter",
                    DisplayName = "Alice",
                    Sex = Sex.Female,
                    BirthSeed = 404,
                    StartingLocationId = locId,
                    ArrivalAgeYears = targetAge,
                    BackgroundOrigin = HistoryOrigin.ReconstructedHistory,
                    Interests = { "music" }
                });
                spec.Arrival.RequiredParticipantIds.Add("daughter");
            }

            if (lower.Contains("amplifier") || lower.Contains("fault") || lower.Contains("signal"))
            {
                var device = new FunctionalObject
                {
                    Id = isStation ? "junction-signal-panel" : "stage-amplifier",
                    Name = isStation ? "Junction Signal Relay" : "Stage Audio Amplifier",
                    Category = isStation ? "relay-equipment" : "audio-equipment",
                    LocationId = locId,
                    ObservableAttributes = { ["faultSymptom"] = "hum-and-intermittent-dropout" }
                };
                device.Components.Add(new ComponentState { ComponentId = "input-stage", Kind = "input", Operational = false, InternalFaultCode = "loose-cable" });
                device.Components.Add(new ComponentState { ComponentId = "output-stage", Kind = "output", Operational = true });
                device.Links.Add(new ComponentLink { FromComponentId = "input-stage", ToComponentId = "output-stage", SignalKind = "signal", Conducting = false });
                spec.FunctionalObjects.Add(device);
                spec.Arrival.RequiredObjectIds.Add(device.Id);
            }
            if (lower.Contains("tool") || lower.Contains("kit") || lower.Contains("repair") || lower.Contains("spare"))
            {
                spec.FunctionalObjects.Add(new FunctionalObject
                {
                    Id = "spare-part-kit",
                    Name = "Diagnostic & Repair Kit",
                    Category = "spare-part-meter-tool",
                    LocationId = locId
                });
            }

            if (!spec.Validate(out List<string> errs))
                spec.UnresolvedConstraints.AddRange(errs);
            return spec;
        }
    }

    public static class SceneWorldBuilder
    {
        public static FunctionalUniverseEngine BuildWorld(
            SceneDirectorSpec spec,
            out Dictionary<string, AgentPersistentState> castStates)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            if (!spec.Validate(out List<string> errors))
                throw new InvalidOperationException("Invalid SceneDirectorSpec: " + string.Join("; ", errors));

            var worldState = new UniverseWorldState { WorldId = spec.WorldId };
            for (int i = 0; i < spec.Locations.Count; i++)
                worldState.Locations.Add(UniverseLocation.FromData(spec.Locations[i].ToData()));
            for (int i = 0; i < spec.FunctionalObjects.Count; i++)
                worldState.Objects.Add(FunctionalObject.FromData(spec.FunctionalObjects[i].ToData()));
            for (int i = 0; i < spec.Relationships.Count; i++)
                worldState.Relationships.Add(SocialRelationship.FromData(spec.Relationships[i].ToData()));
            for (int i = 0; i < spec.Institutions.Count; i++)
                worldState.Institutions.Add(SocialInstitution.FromData(spec.Institutions[i].ToData()));

            var engine = new FunctionalUniverseEngine(worldState);
            castStates = new Dictionary<string, AgentPersistentState>(StringComparer.Ordinal);

            for (int i = 0; i < spec.Cast.Count; i++)
            {
                CastMemberSpec m = spec.Cast[i];
                var personSpec = new PersonSpec
                {
                    Id = m.Id,
                    DisplayName = m.DisplayName,
                    Sex = m.Sex,
                    Role = m.Role,
                    BirthSeed = m.BirthSeed
                };
                AgentPersistentState agent = AgentPersistentState.CreateNew(personSpec);
                agent.Day = (int)Math.Round(m.ArrivalAgeYears * 365.0);
                agent.Physiology.AgeDays = (float)(m.ArrivalAgeYears * 365.0);
                if (m.EnableHybridWetware) agent.EnableHybridWetware(Wetware.WetwareBridgeMode.ReciprocalPlastic, 128);

                // Strictly separate reconstructed/authored/external backgrounds from lived memories.
                if (!string.IsNullOrWhiteSpace(m.BackgroundNotes))
                {
                    ExperienceOrigin origin = MapHistoryOriginToExperience(m.BackgroundOrigin);
                    agent.Library.AppendExperience(
                        "bg:" + spec.WorldId + ":" + m.Id,
                        m.BackgroundNotes,
                        "scene-director-init:origin=" + m.BackgroundOrigin,
                        0.60f,
                        0,
                        "scene-director:" + spec.TranslatorProvenance,
                        origin,
                        spec.Domain + "|background");
                }
                for (int t = 0; t < m.AttributedTopics.Count; t++)
                {
                    string topic = m.AttributedTopics[t];
                    agent.EnsureHumanExpression().RegisterExpression(new ExpressionKnowledgeItem
                    {
                        Id = "expr:" + spec.Domain + ":" + topic + ":" + t,
                        Topic = spec.Domain,
                        ClaimKind = MediaClaim.EstablishedKnowledge,
                        Attribution = "background-education:" + m.BackgroundOrigin,
                        Provenance = ExpressionProvenance.CulturalRule,
                        PriorProbability = 0.65f,
                        Statement = "Attributed familiarity with " + topic + ".",
                        Confidence = 0.55f,
                        LearnerVerified = false
                    });
                }

                string loc = !string.IsNullOrEmpty(m.StartingLocationId) ? m.StartingLocationId : spec.Locations[0].Id;
                engine.SetActorLocation(m.Id, loc);
                worldState.TimeDomains.Add(new IndividualTimeDomains
                {
                    EntityId = m.Id,
                    BirthCoordinateMs = 0L,
                    BiologicalAgeYears = m.ArrivalAgeYears
                });
                castStates[m.Id] = agent;
            }

            for (int c = 0; c < spec.Circumstances.Count; c++)
            {
                SceneCircumstance circ = spec.Circumstances[c];
                worldState.AppendEvent(circ.LocationId, "director", circ.TargetObjectId, circ.Kind,
                    WorldEventProvenance.ScheduledEvent, circ.Summary);
            }

            return engine;
        }

        public static ComposedHistoryReport CommissionMatureIndividual(
            SceneDirectorSpec spec,
            FunctionalUniverseEngine engine,
            Dictionary<string, AgentPersistentState> castStates,
            string targetId,
            DevelopmentalFoundation sourceFoundation,
            DevelopmentalArtifactRegistry artifactRegistry,
            HistoryRecontextualizationSpec historySpec,
            LegacyArchive optionalLegacy = null)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            if (engine == null) throw new ArgumentNullException(nameof(engine));
            if (castStates == null || !castStates.TryGetValue(targetId, out var target))
                throw new ArgumentException($"Target cast member '{targetId}' is not in castStates.", nameof(targetId));

            var report = LifeHistoryComposer.ComposeAndApply(
                target, sourceFoundation, artifactRegistry, historySpec, optionalLegacy, currentTick: 0);

            // Sync TimeDomain age cleanly to match composed mature arrival age.
            for (int i = 0; i < engine.State.TimeDomains.Count; i++)
            {
                if (engine.State.TimeDomains[i].EntityId == targetId)
                {
                    engine.State.TimeDomains[i].BiologicalAgeYears = report.ComposedAgeYears;
                    break;
                }
            }

            if (!report.PreArrivalCompetenciesVerified)
                throw new InvalidOperationException($"Mature arrival check failed for '{targetId}': operational competence not verified.");

            return report;
        }

        public static ArrivalCheckResult EvaluateArrival(
            SceneDirectorSpec spec,
            FunctionalUniverseEngine engine,
            IReadOnlyDictionary<string, AgentPersistentState> cast)
        {
            var result = new ArrivalCheckResult { Passed = true };
            for (int i = 0; i < spec.Arrival.RequiredParticipantIds.Count; i++)
            {
                string id = spec.Arrival.RequiredParticipantIds[i];
                if (!cast.TryGetValue(id, out AgentPersistentState st))
                {
                    result.UnmetReasons.Add("Missing participant: " + id);
                    continue;
                }
                double ageYears = st.Physiology.AgeDays / 365.0;
                if (ageYears < spec.Arrival.MinAgeYears || ageYears > spec.Arrival.MaxAgeYears)
                    result.UnmetReasons.Add(id + " age " + ageYears.ToString("0.00", CultureInfo.InvariantCulture) + " outside arrival band.");
                if (!string.IsNullOrEmpty(spec.Arrival.RequiredLocationId) &&
                    !string.Equals(engine.GetActorLocation(id), spec.Arrival.RequiredLocationId, StringComparison.Ordinal))
                    result.UnmetReasons.Add(id + " not at required arrival location " + spec.Arrival.RequiredLocationId);
            }
            for (int i = 0; i < spec.Arrival.RequiredObjectIds.Count; i++)
            {
                string oid = spec.Arrival.RequiredObjectIds[i];
                if (engine.State.FindObject(oid) == null)
                    result.UnmetReasons.Add("Missing required functional object: " + oid);
            }
            result.Passed = result.UnmetReasons.Count == 0;
            return result;
        }

        /// <summary>
        /// Advances biological physiology regulation for one commissioned individual, transitioning
        /// between wakefulness and sleep strictly from sleep pressure/energy thresholds and stepping
        /// causal ProgressiveDreamSession construction while sleeping.
        /// </summary>
        private static readonly float[] s_calmSleepDrive = new float[PhysiologyState.Joints];

        public static void BiologicalStepAndRegulateSleep(
            AgentPersistentState individual,
            FunctionalUniverseEngine engine,
            float dtSeconds,
            bool currentlySleeping,
            bool exertionActive,
            out bool nextSleeping)
        {
            nextSleeping = currentlySleeping;
            if (individual == null || individual.Physiology == null) return;

            var input = new PhysInput
            {
                Pain = 0f,
                Warmth = 0.35f,
                Smoke = 0f,
                BondSameParent = 0.5f,
                BondOtherParent = 0.5f,
                BondSibling = 0.4f,
                CoupleWarmth = 0.4f,
                Arousal = currentlySleeping ? 0.08f : (individual.Emotions != null ? individual.Emotions.Arousal : 0.3f),
                Exertion = currentlySleeping ? 0f : (exertionActive ? 0.65f : 0.05f),
                Night = currentlySleeping,
                Eating = false,
                Descending = currentlySleeping ? s_calmSleepDrive : null
            };
            individual.Physiology.Step(input, dtSeconds, individual.Emotions);
            if (individual.Emotions != null) individual.Emotions.Tick(dtSeconds);

            float sleepPressure = Math.Clamp(
                individual.Physiology.Melatonin * 0.60f + (1f - individual.Physiology.Energy) * 0.40f,
                0f, 1f);
            long coordMs = engine != null ? engine.State.Clock.CoordinateMilliseconds : 0L;
            int dayNum = Math.Max(1, (int)(individual.Physiology.AgeDays % 365f) + 1);

            if (!currentlySleeping && (sleepPressure >= 0.68f || individual.Physiology.Energy <= 0.25f))
            {
                nextSleeping = true;
                MultimodalDreamBuilder.BeginProgressiveDreamSession(
                    individual, dayNum, coordMs, allowFragmentation: false, renderConfig: null, frameIntervalMs: 250L);
            }
            else if (currentlySleeping)
            {
                if (individual.ActiveDreamSession != null && !individual.ActiveDreamSession.IsComplete)
                    MultimodalDreamBuilder.AdvanceProgressiveDreamSession(individual, individual.ActiveDreamSession, coordMs);

                if (individual.Physiology.Energy >= 0.80f &&
                    (individual.ActiveDreamSession == null || individual.ActiveDreamSession.IsComplete))
                {
                    nextSleeping = false;
                }
            }
        }

        public static void SaveCommissionedSession(
            string path,
            FunctionalUniverseEngine engine,
            IReadOnlyDictionary<string, AgentPersistentState> cast,
            IReadOnlyDictionary<string, bool> sleepingFlags)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Checkpoint path required.", nameof(path));
            if (engine == null) throw new ArgumentNullException(nameof(engine));

            var castJson = new Dictionary<string, object>();
            if (cast != null)
            {
                foreach (var kv in cast)
                    castJson[kv.Key] = kv.Value.ToJson();
            }
            var sleepJson = new Dictionary<string, object>();
            if (sleepingFlags != null)
            {
                foreach (var kv in sleepingFlags)
                    sleepJson[kv.Key] = kv.Value;
            }
            var root = new Dictionary<string, object>
            {
                { "worldState", engine.State.ToData() },
                { "castJson", castJson },
                { "sleeping", sleepJson }
            };
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, MiniJson.Stringify(root));
        }

        public static FunctionalUniverseEngine LoadCommissionedSession(
            string path,
            out Dictionary<string, AgentPersistentState> cast,
            out Dictionary<string, bool> sleepingFlags)
        {
            string json = File.ReadAllText(path);
            var root = MiniJson.AsObject(MiniJson.Parse(json));
            UniverseWorldState worldState = UniverseWorldState.FromData(MiniJson.AsObject(root["worldState"]));
            var engine = new FunctionalUniverseEngine(worldState);

            cast = new Dictionary<string, AgentPersistentState>(StringComparer.Ordinal);
            if (root.TryGetValue("castJson", out var cj) && cj != null)
            {
                foreach (var kv in MiniJson.AsObject(cj))
                    cast[kv.Key] = AgentPersistentState.FromJson(MiniJson.AsString(kv.Value), beginNewSession: false);
            }

            sleepingFlags = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (root.TryGetValue("sleeping", out var sl) && sl != null)
            {
                foreach (var kv in MiniJson.AsObject(sl))
                    sleepingFlags[kv.Key] = Convert.ToBoolean(kv.Value, CultureInfo.InvariantCulture);
            }
            return engine;
        }

        static ExperienceOrigin MapHistoryOriginToExperience(HistoryOrigin origin)
        {
            switch (origin)
            {
                case HistoryOrigin.NaturallyLived:
                case HistoryOrigin.AcceleratedSimulated:
                    return ExperienceOrigin.Lived;
                case HistoryOrigin.InheritedFragment:
                    return ExperienceOrigin.Inherited;
                case HistoryOrigin.ExternalTestimony:
                    return ExperienceOrigin.ExternalCommunicated;
                default:
                    return ExperienceOrigin.Reconstructed;
            }
        }
    }
}
