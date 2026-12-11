using System;
using System.Collections.Generic;
using DreamMachine.Development;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Util;

namespace DreamMachine.Social
{
    public sealed class TownResidentState
    {
        public string Id = "";
        public string DisplayName = "";
        public string Role = "";
        public string LocationId = "town_center";
        public float X;
        public float Z;
        public float BaseX;
        public float BaseZ;
        public float StrollRadius;
        public string RoutineLabel = "";
        public int SocialEncounters;
    }

    public sealed class HouseholdPantryInventory
    {
        public int GroceriesCarried;
        public int HomePantryStock = 4;
        public int TotalGroceryTripsCompleted;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "carried", GroceriesCarried },
            { "pantry", HomePantryStock },
            { "trips", TotalGroceryTripsCompleted }
        };

        public void LoadData(Dictionary<string, object> d)
        {
            if (d == null) return;
            if (d.TryGetValue("carried", out var c)) GroceriesCarried = MiniJson.AsInt(c);
            if (d.TryGetValue("pantry", out var p)) HomePantryStock = MiniJson.AsInt(p);
            if (d.TryGetValue("trips", out var t)) TotalGroceryTripsCompleted = MiniJson.AsInt(t);
        }
    }

    /// <summary>
    /// Drives persistent town residents and meaningful destination activities across the
    /// Grocery Store, Playground, Library, School, and Town Center, recording genuine
    /// experiential memories into each learner's append-only Library III and SharedMentalCanvas
    /// without ever granting unearned physical competence.
    /// </summary>
    public sealed class TownActivityDirector
    {
        public readonly List<TownResidentState> Residents = new List<TownResidentState>();
        public readonly HouseholdPantryInventory Inventory = new HouseholdPantryInventory();
        public readonly Dictionary<string, int> LastActivityTickByKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public int TotalActivitiesCompleted { get; private set; }
        public string LastActivitySummary { get; private set; } = "";

        public TownActivityDirector()
        {
            Residents.Add(new TownResidentState
            {
                Id = "grocer_clara",
                DisplayName = "Clara",
                Role = "Grocer",
                LocationId = "store",
                BaseX = 15.8f, BaseZ = -25.1f, X = 15.8f, Z = -25.1f,
                StrollRadius = 0.8f,
                RoutineLabel = "Tending produce and bakery display"
            });
            Residents.Add(new TownResidentState
            {
                Id = "librarian_eli",
                DisplayName = "Eli",
                Role = "Librarian",
                LocationId = "library",
                BaseX = 16.2f, BaseZ = -38.8f, X = 16.2f, Z = -38.8f,
                StrollRadius = 0.9f,
                RoutineLabel = "Organizing books and reading aloud"
            });
            Residents.Add(new TownResidentState
            {
                Id = "teacher_nora",
                DisplayName = "Nora",
                Role = "Teacher",
                LocationId = "school",
                BaseX = -18.6f, BaseZ = -40.0f, X = -18.6f, Z = -40.0f,
                StrollRadius = 0.7f,
                RoutineLabel = "Preparing classroom inquiry lessons"
            });
            Residents.Add(new TownResidentState
            {
                Id = "neighbor_sam",
                DisplayName = "Sam",
                Role = "Town Resident",
                LocationId = "town_center",
                BaseX = -2.2f, BaseZ = -22.2f, X = -2.2f, Z = -22.2f,
                StrollRadius = 2.4f,
                RoutineLabel = "Walking around Town Center and Playground"
            });
        }

        public void StepResidents(float simSeconds, bool isNight)
        {
            for (int i = 0; i < Residents.Count; i++)
            {
                var r = Residents[i];
                if (isNight)
                {
                    r.X = r.BaseX;
                    r.Z = r.BaseZ;
                    continue;
                }
                float phase = simSeconds * 0.25f + i * 1.7f;
                r.X = r.BaseX + (float)Math.Cos(phase) * r.StrollRadius;
                r.Z = r.BaseZ + (float)Math.Sin(phase * 0.7f) * (r.StrollRadius * 0.5f);
            }
        }

        public TownResidentState FindResidentAt(string locationId)
        {
            string norm = WorldLocationRegistry.NormalizeId(locationId);
            for (int i = 0; i < Residents.Count; i++)
                if (string.Equals(Residents[i].LocationId, norm, StringComparison.OrdinalIgnoreCase))
                    return Residents[i];
            return null;
        }

        public bool TryPerformDestinationActivity(
            WorldSimulation sim,
            string locationId,
            string mentorName,
            SimChild child,
            int minTickInterval = 120)
        {
            if (sim == null || child?.State == null) return false;
            string loc = WorldLocationRegistry.NormalizeId(locationId);
            string key = $"{loc}:{child.Spec.Id}";
            if (LastActivityTickByKey.TryGetValue(key, out int prevTick) && (sim.TickCount - prevTick) < minTickInterval)
                return false;

            string who = string.IsNullOrEmpty(mentorName) ? "Mentor" : mentorName;
            AgentPersistentState st = child.State;
            var resident = FindResidentAt(loc);
            string statement;
            string evidence;
            string provenance;
            float salience;
            float valence;

            switch (loc)
            {
                case "store":
                    Inventory.GroceriesCarried += 3;
                    if (resident != null) resident.SocialEncounters++;
                    statement = $"{who} browsed the Grocery Store with Clara and obtained fresh food for home.";
                    evidence = $"location=store; resident=Clara; groceriesCarried={Inventory.GroceriesCarried}";
                    provenance = "town-grocery-activity";
                    salience = 0.78f;
                    valence = 0.45f;
                    break;

                case "playground":
                    if (resident != null) resident.SocialEncounters++;
                    statement = $"{who} visited the Playground for exploration, outdoor sounds, and social play.";
                    evidence = "location=playground; activity=exploration-social-play; motorCopied=false";
                    provenance = "town-playground-activity";
                    salience = 0.82f;
                    valence = 0.62f;
                    break;

                case "library":
                    if (resident != null) resident.SocialEncounters++;
                    statement = $"{who} visited the Town Library with Eli for reading and cultural exposure.";
                    evidence = "location=library; resident=Eli; activity=reading-cultural-exposure";
                    provenance = "town-library-activity";
                    salience = 0.80f;
                    valence = 0.50f;
                    break;

                case "school":
                    if (resident != null) resident.SocialEncounters++;
                    statement = $"{who} visited the Community School with Nora for guided curiosity and social development.";
                    evidence = "location=school; resident=Nora; activity=instruction-practice-curiosity";
                    provenance = "town-school-activity";
                    salience = 0.84f;
                    valence = 0.52f;
                    break;

                case "town_center":
                    if (resident != null) resident.SocialEncounters++;
                    statement = $"{who} explored the Town Center plaza and met resident Sam by the village well.";
                    evidence = "location=town_center; resident=Sam; activity=pedestrian-encounter";
                    provenance = "town-center-activity";
                    salience = 0.72f;
                    valence = 0.40f;
                    break;

                case "home":
                    if (Inventory.GroceriesCarried <= 0) return false;
                    int delivered = Inventory.GroceriesCarried;
                    Inventory.HomePantryStock += delivered;
                    Inventory.GroceriesCarried = 0;
                    Inventory.TotalGroceryTripsCompleted++;
                    statement = $"{who} returned home and stocked {delivered} grocery items into the family pantry.";
                    evidence = $"location=home; delivered={delivered}; pantryStock={Inventory.HomePantryStock}";
                    provenance = "town-return-home-activity";
                    salience = 0.75f;
                    valence = 0.55f;
                    break;

                default:
                    return false;
            }

            LastActivityTickByKey[key] = sim.TickCount;
            TotalActivitiesCompleted++;
            LastActivitySummary = statement;

            string memId = $"town:{loc}:day{sim.DayIndex}:t{sim.TickCount}";
            st.Library?.AppendExperience(memId, statement, evidence, salience, sim.TickCount, provenance);
            st.Emotions?.Excite(0.08f, -0.04f, 0.10f, -0.03f, 0.01f);

            var canvas = st.EnsureMentalCanvas();
            var sensory = new SensoryCanvasPayload();
            sensory.SemanticSignature[0] = salience;
            sensory.SemanticSignature[1] = valence;
            canvas.ObserveMultimodalReality(
                entityId: $"town:{loc}",
                label: statement,
                category: "town-activity",
                x: resident != null ? resident.X : 0f,
                y: 0f,
                z: resident != null ? resident.Z : 0f,
                salience: salience,
                uncertainty: 0.18f,
                valence: valence,
                simMs: sim.CoordinateMilliseconds,
                sensory: sensory,
                originalRecordId: memId);

            return true;
        }
    }
}
