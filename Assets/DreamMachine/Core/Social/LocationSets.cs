namespace DreamMachine.Social
{
    public struct CarriedAgent
    {
        public string Id;
        public int Token;
    }

    /// <summary>
    /// Closed set ids the additive scenes use. Home is a door target only.
    /// </summary>
    public static class LocationSets
    {
        public static readonly string[] Ids =
        {
            "street", "store", "playground", "school", "bus", "beach", "alley", "mall", "home"
        };

        public struct Door
        {
            public string From;
            public string Target;
            public string Spawn;
        }

        public struct Spawn
        {
            public string Location;
            public string Id;
        }

        public static readonly Spawn[] Spawns =
        {
            new Spawn { Location = "street", Id = "street-hub" },
            new Spawn { Location = "street", Id = "street-from-store" },
            new Spawn { Location = "street", Id = "street-from-playground" },
            new Spawn { Location = "street", Id = "street-from-school" },
            new Spawn { Location = "street", Id = "street-from-bus" },
            new Spawn { Location = "street", Id = "street-from-beach" },
            new Spawn { Location = "street", Id = "street-from-alley" },
            new Spawn { Location = "street", Id = "street-from-mall" },
            new Spawn { Location = "street", Id = "street-from-home" },
            new Spawn { Location = "store", Id = "store-door" },
            new Spawn { Location = "playground", Id = "playground-gate" },
            new Spawn { Location = "school", Id = "school-hall" },
            new Spawn { Location = "school", Id = "school-class" },
            new Spawn { Location = "bus", Id = "bus-door" },
            new Spawn { Location = "beach", Id = "beach-path" },
            new Spawn { Location = "alley", Id = "alley-mouth" },
            new Spawn { Location = "mall", Id = "mall-concourse" },
            new Spawn { Location = "home", Id = "home-door" }
        };

        public static readonly Door[] Doors =
        {
            new Door { From = "street", Target = "store", Spawn = "store-door" },
            new Door { From = "street", Target = "playground", Spawn = "playground-gate" },
            new Door { From = "street", Target = "school", Spawn = "school-hall" },
            new Door { From = "street", Target = "bus", Spawn = "bus-door" },
            new Door { From = "street", Target = "beach", Spawn = "beach-path" },
            new Door { From = "street", Target = "alley", Spawn = "alley-mouth" },
            new Door { From = "street", Target = "mall", Spawn = "mall-concourse" },
            new Door { From = "street", Target = "home", Spawn = "home-door" },
            new Door { From = "store", Target = "street", Spawn = "street-from-store" },
            new Door { From = "playground", Target = "street", Spawn = "street-from-playground" },
            new Door { From = "school", Target = "street", Spawn = "street-from-school" },
            new Door { From = "school", Target = "school", Spawn = "school-class" },
            new Door { From = "school", Target = "school", Spawn = "school-hall" },
            new Door { From = "bus", Target = "street", Spawn = "street-from-bus" },
            new Door { From = "beach", Target = "street", Spawn = "street-from-beach" },
            new Door { From = "alley", Target = "street", Spawn = "street-from-alley" },
            new Door { From = "mall", Target = "street", Spawn = "street-from-mall" },
            new Door { From = "home", Target = "street", Spawn = "street-from-home" }
        };

        public static bool IsId(string id)
        {
            if (id == null) return false;
            for (int i = 0; i < Ids.Length; i++)
                if (Ids[i] == id) return true;
            return false;
        }

        public static bool HasBuiltScene(string id) => id != "home" && IsId(id);

        public static bool TrySpawn(string location, string spawn)
        {
            if (!IsId(location) || spawn == null) return false;
            for (int i = 0; i < Spawns.Length; i++)
                if (Spawns[i].Location == location && Spawns[i].Id == spawn) return true;
            return false;
        }

        public static string DefaultSpawn(string location)
        {
            for (int i = 0; i < Spawns.Length; i++)
                if (Spawns[i].Location == location) return Spawns[i].Id;
            return "";
        }
    }

    /// <summary>
    /// The audio branch registers <see cref="TransitionTo"/> with AmbienceDirector.TransitionTo.
    /// This branch does not play or fade sound.
    /// </summary>
    public static class AmbienceHook
    {
        public static System.Action<string, float> TransitionTo;

        public static void Notify(string locationId, float blendSeconds)
        {
            System.Action<string, float> handler = TransitionTo;
            if (handler != null) handler(locationId, blendSeconds);
        }
    }
}
