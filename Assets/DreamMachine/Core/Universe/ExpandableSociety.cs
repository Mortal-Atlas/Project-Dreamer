using System;
using System.Collections.Generic;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Social;
using DreamMachine.Util;

namespace DreamMachine.Universe
{
    public sealed class SocietyMemberRecord
    {
        public PersonSpec Spec;
        public AgentPersistentState State;
        public string HomeLocationId;
        public string CurrentLocationId;
        public float SleepPressure;
        public bool IsSleeping;
        public bool DreamRecordedThisSleep;
        public List<string> PersonalInterests = new List<string>();
        public Dictionary<string, float> PeerAffinity = new Dictionary<string, float>(StringComparer.Ordinal);
    }

    public sealed class PeerCommunicationEvent
    {
        public long TimestampMs;
        public string SenderId;
        public string ReceiverId;
        public string LocationId;
        public string Topic;
        public string UtteranceSummary;
        public bool Voluntary = true;
    }

    public sealed class MentorOpportunity
    {
        public string OpportunityId;
        public string MentorId;
        public string LocationId;
        public string ActivityDomain;
        public string Description;
        public bool Prescribed;
    }

    public sealed class SocietyReadOnlySnapshot
    {
        public long TimestampMs;
        public int MemberCount;
        public int MentorCount;
        public int SquireCount;
        public List<string> MemberIds = new List<string>();
        public Dictionary<string, bool> SleepingById = new Dictionary<string, bool>(StringComparer.Ordinal);
        public Dictionary<string, int> DecisionsById = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, int> LibraryThreeCountById = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, string> LocationById = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Persistent expandable society connecting 3+ independent Mentor-Squire pairs to the
    /// FunctionalUniverseEngine without copying private cognitive states or prescribing mentor outcomes.
    /// </summary>
    public sealed class ExpandableSocietySession
    {
        readonly SeededRandom _rng;
        readonly List<PeerCommunicationEvent> _communications = new List<PeerCommunicationEvent>();
        readonly List<MentorOpportunity> _opportunities = new List<MentorOpportunity>();
        readonly Dictionary<string, SocietyMemberRecord> _members = new Dictionary<string, SocietyMemberRecord>(StringComparer.Ordinal);

        public PopulationConfig Population { get; }
        public FunctionalUniverseEngine Engine { get; }
        public IReadOnlyList<PeerCommunicationEvent> Communications => _communications;
        public IReadOnlyList<MentorOpportunity> Opportunities => _opportunities;

        public ExpandableSocietySession(PopulationConfig population, UniverseWorldState worldState, int seed)
        {
            Population = population ?? throw new ArgumentNullException(nameof(population));
            Population.Validate();
            if (worldState == null) throw new ArgumentNullException(nameof(worldState));

            Engine = new FunctionalUniverseEngine(worldState);
            _rng = new SeededRandom(seed);

            string defaultLocation = worldState.Locations.Count > 0 ? worldState.Locations[0].Id : "courtyard";
            for (int i = 0; i < Population.People.Count; i++)
            {
                PersonSpec spec = Population.People[i];
                string locId = worldState.Locations.Count > 0
                    ? worldState.Locations[i % worldState.Locations.Count].Id
                    : defaultLocation;
                var state = AgentPersistentState.CreateNew(spec);
                Engine.SetActorLocation(spec.Id, locId);

                var record = new SocietyMemberRecord
                {
                    Spec = spec,
                    State = state,
                    HomeLocationId = locId,
                    CurrentLocationId = locId,
                    SleepPressure = (spec.BirthSeed % 17) * 0.01f,
                    IsSleeping = false
                };
                if (spec.Role == MemberRole.Baby)
                {
                    record.PersonalInterests.Add(i % 2 == 0 ? "sound-play" : "object-inspection");
                }
                _members[spec.Id] = record;
            }
        }

        public static ExpandableSocietySession CreateDefaultMultiPairSociety(int extraPairs = 1, int seed = 501)
        {
            PopulationConfig pop = PopulationConfig.CreateExpandedSociety(extraPairs);
            var world = new UniverseWorldState { WorldId = "expanded-society-v1" };
            world.Locations.Add(new UniverseLocation { Id = "courtyard", Name = "Courtyard", Domain = "community" });
            world.Locations.Add(new UniverseLocation { Id = "workshop", Name = "Workshop", Domain = "craft" });
            world.Locations.Add(new UniverseLocation { Id = "music-room", Name = "Music Room", Domain = "culture" });
            world.Locations.Add(new UniverseLocation { Id = "garden", Name = "Garden", Domain = "play" });

            var chime = new FunctionalObject
            {
                Id = "courtyard-chime",
                Name = "Acoustic Chime Rig",
                Category = "musical-instrument",
                LocationId = "courtyard"
            };
            chime.ObservableAttributes["resonance"] = "clear";
            chime.Components.Add(new ComponentState { ComponentId = "frame", Kind = "support-frame", Operational = true });
            chime.Components.Add(new ComponentState { ComponentId = "mallet-arm", Kind = "striker", Operational = true });
            chime.Links.Add(new ComponentLink { FromComponentId = "frame", ToComponentId = "mallet-arm", SignalKind = "mechanical", Conducting = true });
            world.Objects.Add(chime);

            var lantern = new FunctionalObject
            {
                Id = "workshop-lantern",
                Name = "Bench Lantern",
                Category = "bench-device",
                LocationId = "workshop"
            };
            lantern.ObservableAttributes["faultSymptom"] = "loose-switch-contact";
            lantern.Components.Add(new ComponentState { ComponentId = "battery", Kind = "power-supply", Operational = true });
            lantern.Components.Add(new ComponentState { ComponentId = "switch", Kind = "contact", Operational = false, InternalFaultCode = "loose-terminal" });
            lantern.Links.Add(new ComponentLink { FromComponentId = "battery", ToComponentId = "switch", SignalKind = "power", Conducting = true });
            world.Objects.Add(lantern);

            var loom = new FunctionalObject
            {
                Id = "garden-blocks",
                Name = "Unstructured Wooden Blocks",
                Category = "play-blocks",
                LocationId = "garden"
            };
            loom.ObservableAttributes["texture"] = "warm-wood";
            loom.Components.Add(new ComponentState { ComponentId = "stack-base", Kind = "block-set", Operational = true });
            world.Objects.Add(loom);

            world.Objects.Add(new FunctionalObject
            {
                Id = "shared-toolkit",
                Name = "Workshop Spare Kit",
                Category = "spare-part-meter-tool",
                LocationId = "workshop"
            });

            var session = new ExpandableSocietySession(pop, world, seed);
            foreach (PersonSpec mentor in pop.Mentors())
            {
                session.OfferMentorOpportunity(new MentorOpportunity
                {
                    OpportunityId = "opp:" + mentor.Id,
                    MentorId = mentor.Id,
                    LocationId = session.GetMember(mentor.Id).CurrentLocationId,
                    ActivityDomain = mentor.Group == GroupId.Boys ? "craft" : "play",
                    Description = mentor.DisplayName + " sets out open tools for optional exploration.",
                    Prescribed = false
                });
            }
            return session;
        }

        public SocietyMemberRecord GetMember(string agentId) =>
            _members.TryGetValue(agentId, out SocietyMemberRecord member) ? member : null;

        public IEnumerable<SocietyMemberRecord> Squires() =>
            _members.Values.Where(m => m.Spec.Role == MemberRole.Baby);

        public IEnumerable<SocietyMemberRecord> Mentors() =>
            _members.Values.Where(m => m.Spec.Role != MemberRole.Baby);

        public void OfferMentorOpportunity(MentorOpportunity opportunity)
        {
            if (opportunity == null) throw new ArgumentNullException(nameof(opportunity));
            if (opportunity.Prescribed)
                throw new InvalidOperationException("Mentors offer opportunities without prescribing outcomes.");
            _opportunities.Add(opportunity);
        }

        public void MoveMember(string agentId, string locationId)
        {
            if (_members.TryGetValue(agentId, out SocietyMemberRecord m))
            {
                m.CurrentLocationId = locationId;
                Engine.SetActorLocation(agentId, locationId);
            }
        }

        public void SetSleeping(string agentId, bool sleeping)
        {
            if (_members.TryGetValue(agentId, out SocietyMemberRecord m))
            {
                m.IsSleeping = sleeping;
                if (!sleeping) m.DreamRecordedThisSleep = false;
            }
        }

        public void AdvanceStep(double dtSeconds = 0.05)
        {
            Engine.AdvanceFixedStep(dtSeconds);
            long timestampMs = Engine.State.Clock.CoordinateMilliseconds;

            // Update individualized sleep pressure and allow awake Squires to act independently.
            var awakeSquires = new List<SocietyMemberRecord>();
            foreach (SocietyMemberRecord m in _members.Values)
            {
                if (m.IsSleeping)
                {
                    if (m.Spec.Role == MemberRole.Baby && !m.DreamRecordedThisSleep)
                    {
                        m.State.EnsureDreams().RecordSleepDreamEpisode(
                            m.State,
                            day: (int)(timestampMs / (1000L * 600L)) + 1,
                            startMs: timestampMs,
                            endMs: timestampMs + 50L,
                            sleepPressureAtOnset: m.SleepPressure,
                            possibilities: new[] { "sleep-recombination:" + m.CurrentLocationId },
                            acousticFragments: Array.Empty<string>(),
                            queueExternalRender: false);
                        m.DreamRecordedThisSleep = true;
                    }
                    m.SleepPressure = Math.Max(0f, m.SleepPressure - (float)(dtSeconds * 0.08));
                    if (m.SleepPressure <= 0.05f)
                    {
                        m.IsSleeping = false;
                        m.DreamRecordedThisSleep = false;
                    }
                }
                else
                {
                    m.SleepPressure = Math.Min(1f, m.SleepPressure + (float)(dtSeconds * 0.008));
                    if (m.Spec.Role == MemberRole.Baby)
                        awakeSquires.Add(m);
                }
            }

            // Voluntary unstructured exploration & cognitive decisions per awake Squire (no cross-copying).
            for (int i = 0; i < awakeSquires.Count; i++)
            {
                SocietyMemberRecord squire = awakeSquires[i];
                if (_rng.NextInt(5) == 0 && Engine.State.Locations.Count > 1)
                {
                    string nextLoc = Engine.State.Locations[_rng.NextInt(Engine.State.Locations.Count)].Id;
                    MoveMember(squire.Spec.Id, nextLoc);
                }

                string goal = squire.PersonalInterests.Count > 0 ? squire.PersonalInterests[0] : "free-exploration";
                string domain = "unstructured-play";
                for (int o = 0; o < _opportunities.Count; o++)
                {
                    if (_opportunities[o].LocationId == squire.CurrentLocationId)
                    {
                        domain = _opportunities[o].ActivityDomain;
                        break;
                    }
                }

                UniverseCognitiveRunner.StepSquireDecision(squire.State, Engine, goal, domain, searchBudget: 4);
            }

            // Voluntary peer-to-peer communication between co-located awake members.
            for (int i = 0; i < awakeSquires.Count; i++)
            {
                for (int j = i + 1; j < awakeSquires.Count; j++)
                {
                    SocietyMemberRecord a = awakeSquires[i];
                    SocietyMemberRecord b = awakeSquires[j];
                    if (a.CurrentLocationId != b.CurrentLocationId) continue;

                    string topic = a.PersonalInterests.Count > 0 ? a.PersonalInterests[0] : "play";
                    string msg = $"{a.Spec.DisplayName} shares observation in {a.CurrentLocationId} ({topic})";
                    var evt = new PeerCommunicationEvent
                    {
                        TimestampMs = timestampMs,
                        SenderId = a.Spec.Id,
                        ReceiverId = b.Spec.Id,
                        LocationId = a.CurrentLocationId,
                        Topic = topic,
                        UtteranceSummary = msg,
                        Voluntary = true
                    };
                    _communications.Add(evt);

                    a.PeerAffinity.TryGetValue(b.Spec.Id, out float ab);
                    a.PeerAffinity[b.Spec.Id] = Math.Min(1f, ab + 0.05f);
                    b.PeerAffinity.TryGetValue(a.Spec.Id, out float ba);
                    b.PeerAffinity[a.Spec.Id] = Math.Min(1f, ba + 0.05f);

                    // Attributed externally communicated record (NEVER classified as firsthand Lived experience).
                    b.State.Library.AppendExperience(
                        id: "peer:" + a.Spec.Id + ":" + timestampMs,
                        statement: msg,
                        evidence: "from=" + a.Spec.Id + "; location=" + a.CurrentLocationId,
                        confidence: 0.65f,
                        timestamp: (int)Engine.State.Clock.TickIndex,
                        source: "peer-communication",
                        origin: ExperienceOrigin.ExternalCommunicated);
                }
            }
        }

        /// <summary>Returns an immutable snapshot so observatories never mutate society state.</summary>
        public SocietyReadOnlySnapshot CaptureReadOnlyRoster()
        {
            var snap = new SocietyReadOnlySnapshot
            {
                TimestampMs = Engine.State.Clock.CoordinateMilliseconds,
                MemberCount = _members.Count,
                MentorCount = Population.MentorCount,
                SquireCount = Population.BabyCount
            };

            foreach (SocietyMemberRecord m in _members.Values)
            {
                snap.MemberIds.Add(m.Spec.Id);
                snap.SleepingById[m.Spec.Id] = m.IsSleeping;
                snap.DecisionsById[m.Spec.Id] = m.State.Navigation != null ? m.State.Navigation.DecisionSequence : 0;
                snap.LibraryThreeCountById[m.Spec.Id] = m.State.Library.Count;
                snap.LocationById[m.Spec.Id] = m.CurrentLocationId ?? "";
            }
            return snap;
        }
    }
}
