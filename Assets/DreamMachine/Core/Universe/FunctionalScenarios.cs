using DreamMachine.Social;

namespace DreamMachine.Universe
{
    /// <summary>
    /// Reusable functional commissioning scenarios built purely from <see cref="SceneDirectorSpec"/>
    /// contracts without scripted cognitive outcomes or scenario-specific engine branches.
    /// </summary>
    public static class FunctionalScenarios
    {
        public static SceneDirectorSpec BuildUniversityFestivalSpec(bool enableHybridWetware = false)
        {
            var spec = new SceneDirectorSpec
            {
                WorldId = "university-music-festival",
                Title = "University Music Festival (Stage Audio Fault)",
                Domain = "university-festival",
                Description = "Arthur and Alice arrive around age 18 at a university outdoor music pavilion with a multi-stage amplifier fault and repair tools.",
                Seed = 41,
                TranslatorProvenance = "commissioned-spec-v1",
                Arrival = new ArrivalPredicateSpec
                {
                    MinAgeYears = 17.5,
                    MaxAgeYears = 19.0,
                    RequiredLocationId = "main-stage",
                    RequiredParticipantIds = { "son", "daughter" },
                    RequiredObjectIds = { "stage-amplifier", "spare-part-kit" }
                }
            };

            spec.Locations.Add(new UniverseLocation
            {
                Id = "main-stage",
                Name = "Outdoor Festival Stage",
                Domain = "university-festival",
                Ambient = new AmbientConditions { TemperatureC = 17.0f, Illumination = 0.65f, AmbientNoiseDb = 64.0f, Weather = "clear-evening" },
                ConnectedLocationIds = { "backstage-storage" }
            });
            spec.Locations.Add(new UniverseLocation
            {
                Id = "backstage-storage",
                Name = "Backstage Equipment Locker",
                Domain = "university-festival",
                Ambient = new AmbientConditions { TemperatureC = 19.0f, Illumination = 0.75f, AmbientNoiseDb = 48.0f, Weather = "indoor" },
                ConnectedLocationIds = { "main-stage" }
            });

            var amp = new FunctionalObject
            {
                Id = "stage-amplifier",
                Name = "Stage PA Amplifier",
                Category = "audio-equipment",
                LocationId = "main-stage",
                OwnerEntityId = "campus-music-guild",
                MassKg = 14.5f,
                ObservableAttributes = { ["faultSymptom"] = "hum-and-silent-main-bus", ["powerSwitch"] = "on" }
            };
            amp.Components.Add(new ComponentState { ComponentId = "psu", Kind = "power-supply", Operational = true, ObservableIndicators = { ["led"] = "green" } });
            amp.Components.Add(new ComponentState { ComponentId = "preamp", Kind = "analog-preamp", Operational = false, InternalFaultCode = "loose-input-jack", ObservableIndicators = { ["clip"] = "off" } });
            amp.Components.Add(new ComponentState { ComponentId = "power-stage", Kind = "amplifier-stage", Operational = false, InternalFaultCode = "blown-coupling-capacitor", ObservableIndicators = { ["heat"] = "cold" } });
            amp.Links.Add(new ComponentLink { FromComponentId = "psu", ToComponentId = "preamp", SignalKind = "dc-24v", Conducting = true });
            amp.Links.Add(new ComponentLink { FromComponentId = "preamp", ToComponentId = "power-stage", SignalKind = "line-audio", Conducting = false });
            spec.FunctionalObjects.Add(amp);

            spec.FunctionalObjects.Add(new FunctionalObject
            {
                Id = "spare-part-kit",
                Name = "Festival Bench Repair & Meter Kit",
                Category = "spare-part-meter-tool",
                LocationId = "main-stage",
                MassKg = 2.2f
            });

            spec.Cast.Add(new CastMemberSpec
            {
                Id = "son",
                DisplayName = "Arthur",
                Sex = Sex.Male,
                BirthSeed = 303,
                StartingLocationId = "main-stage",
                ArrivalAgeYears = 18.0,
                BackgroundOrigin = HistoryOrigin.ReconstructedHistory,
                BackgroundNotes = "Participated in electronics & circuitry troubleshooting clubs.",
                EnableHybridWetware = enableHybridWetware,
                Interests = { "engineering", "circuits" },
                AttributedTopics = { "signal-continuity", "capacitor-safety" }
            });
            spec.Cast.Add(new CastMemberSpec
            {
                Id = "daughter",
                DisplayName = "Alice",
                Sex = Sex.Female,
                BirthSeed = 404,
                StartingLocationId = "main-stage",
                ArrivalAgeYears = 18.0,
                BackgroundOrigin = HistoryOrigin.ReconstructedHistory,
                BackgroundNotes = "Performed live stage acoustics and ensemble sound checks.",
                EnableHybridWetware = enableHybridWetware,
                Interests = { "music", "acoustics" },
                AttributedTopics = { "stage-monitoring", "line-hum-diagnostics" }
            });

            spec.Relationships.Add(new SocialRelationship { EntityA = "son", EntityB = "daughter", Role = "first-encounter-peers", Trust = 0.50f, Familiarity = 0.10f });
            spec.Institutions.Add(new SocialInstitution
            {
                Id = "campus-music-guild",
                Name = "Campus Music & Tech Guild",
                Kind = "student-society",
                LocationId = "main-stage",
                MemberIds = { "daughter" }
            });
            spec.Circumstances.Add(new SceneCircumstance
            {
                Id = "circ-soundcheck-failure",
                TriggerTick = 0,
                LocationId = "main-stage",
                Kind = "equipment-fault-discovered",
                TargetObjectId = "stage-amplifier",
                Summary = "Stage amplifier produces low hum instead of clear audio during sound check."
            });
            return spec;
        }

        public static SceneDirectorSpec BuildRailSignalStationSpec(bool enableHybridWetware = false)
        {
            var spec = new SceneDirectorSpec
            {
                WorldId = "eastbound-rail-station",
                Title = "Eastbound Rail Signal Station (Relay Fault)",
                Domain = "transit-station",
                Description = "Dissimilar outdoor rail junction cabin under steady rain with an interlock relay signal fault.",
                Seed = 73,
                TranslatorProvenance = "commissioned-spec-v1",
                Arrival = new ArrivalPredicateSpec
                {
                    MinAgeYears = 17.5,
                    MaxAgeYears = 25.0,
                    RequiredLocationId = "platform-junction",
                    RequiredParticipantIds = { "son", "daughter" },
                    RequiredObjectIds = { "junction-signal-panel", "spare-part-kit" }
                }
            };

            spec.Locations.Add(new UniverseLocation
            {
                Id = "platform-junction",
                Name = "Eastbound Signal Junction",
                Domain = "transit-station",
                Ambient = new AmbientConditions { TemperatureC = 9.5f, Illumination = 0.45f, AmbientNoiseDb = 58.0f, Weather = "rainy-wind" },
                ConnectedLocationIds = { "relay-shed" }
            });
            spec.Locations.Add(new UniverseLocation
            {
                Id = "relay-shed",
                Name = "Trackside Relay Locker",
                Domain = "transit-station",
                Ambient = new AmbientConditions { TemperatureC = 14.0f, Illumination = 0.70f, AmbientNoiseDb = 40.0f, Weather = "sheltered" },
                ConnectedLocationIds = { "platform-junction" }
            });

            var relay = new FunctionalObject
            {
                Id = "junction-signal-panel",
                Name = "Track Interlock Signal Panel",
                Category = "rail-signaling",
                LocationId = "platform-junction",
                OwnerEntityId = "regional-transit",
                MassKg = 22.0f,
                ObservableAttributes = { ["faultSymptom"] = "amber-lockout-no-clear-aspect" }
            };
            relay.Components.Add(new ComponentState { ComponentId = "power-bus", Kind = "bus-24v", Operational = true });
            relay.Components.Add(new ComponentState { ComponentId = "interlock-relay", Kind = "mechanical-relay", Operational = false, InternalFaultCode = "unseated-connector" });
            relay.Links.Add(new ComponentLink { FromComponentId = "power-bus", ToComponentId = "interlock-relay", SignalKind = "interlock-24v", Conducting = false });
            spec.FunctionalObjects.Add(relay);

            spec.FunctionalObjects.Add(new FunctionalObject
            {
                Id = "spare-part-kit",
                Name = "Trackside Multimeter & Relay Kit",
                Category = "spare-part-meter-tool",
                LocationId = "platform-junction",
                MassKg = 3.0f
            });

            spec.Cast.Add(new CastMemberSpec
            {
                Id = "son",
                DisplayName = "Arthur",
                Sex = Sex.Male,
                BirthSeed = 303,
                StartingLocationId = "platform-junction",
                ArrivalAgeYears = 18.0,
                BackgroundOrigin = HistoryOrigin.ReconstructedHistory,
                EnableHybridWetware = enableHybridWetware
            });
            spec.Cast.Add(new CastMemberSpec
            {
                Id = "daughter",
                DisplayName = "Alice",
                Sex = Sex.Female,
                BirthSeed = 404,
                StartingLocationId = "platform-junction",
                ArrivalAgeYears = 18.0,
                BackgroundOrigin = HistoryOrigin.ReconstructedHistory,
                EnableHybridWetware = enableHybridWetware
            });

            spec.Circumstances.Add(new SceneCircumstance
            {
                Id = "circ-rail-lockout",
                TriggerTick = 0,
                LocationId = "platform-junction",
                Kind = "signal-fault-notice",
                TargetObjectId = "junction-signal-panel",
                Summary = "Interlock signal indicator remains in amber lockout under heavy rain."
            });
            return spec;
        }
    }
}
