using System;
using System.Collections.Generic;
using DreamMachine.Development;
using DreamMachine.Elements;
using DreamMachine.Libraries;
using DreamMachine.Sim;

namespace DreamMachine.Social
{
    public enum HouseholdOutingPhase : byte
    {
        Home = 0,
        Deciding = 1,
        Preparing = 2,
        Delayed = 3,
        Leaving = 4,
        Traveling = 5,
        AtLocation = 6,
        Returning = 7
    }

    /// <summary>
    /// Ordinary household outing. The town schedule in <see cref="FamilyTravel"/> is the route.
    /// Parents accept, delay, or (after a cap) take that route from needs, curiosity, weather, and what the last trip felt like.
    /// Caregiving can postpone departure. It cannot postpone it forever.
    /// </summary>
    public sealed class HouseholdOutingDirector
    {
        public const int MaxConsecutiveCancels = 2;
        public const float MaxDelaySeconds = 4f;
        public const float LearnedStayThreshold = 0.30f;
        public const int LogCapacity = 24;

        public HouseholdOutingPhase Phase = HouseholdOutingPhase.Home;
        public string Destination = "home";
        public string Activity = "at home";
        public string Reason = "At home.";
        public int ConsecutiveCancels;
        public float DelaySeconds;
        public float LearnedOutingValue = 0.55f;
        public int CompletedOutings;
        public float SuppressUntilSimSeconds = -1f;
        public readonly List<string> Log = new List<string>(LogCapacity);

        bool _force;
        string _loggedPlace = "home";

        public void RequestForce()
        {
            _force = true;
            SuppressUntilSimSeconds = -1f;
        }

        public void RequestCancel(float simSeconds)
        {
            _force = false;
            float dayStart = (float)Math.Floor(simSeconds / WorldSimulation.DayLength) * WorldSimulation.DayLength;
            float homeAgain = dayStart + 30f;
            if (simSeconds >= homeAgain) homeAgain = dayStart + WorldSimulation.DayLength + 30f;
            SuppressUntilSimSeconds = homeAgain;
        }

        public void BeforeTravel(WorldSimulation world)
        {
            if (world?.Skeleton == null) return;
            FamilyTravel travel = world.Skeleton.Travel;
            if (_force)
            {
                _force = false;
                SuppressUntilSimSeconds = -1f;
                ConsecutiveCancels = 0;
                travel.HoldDepartureFromHome = false;
                travel.ReturnHomeNow = false;
                if (travel.Place == "home") travel.ForceDepart = true;
                Reason = "Researcher forced the outing.";
                Push(Reason);
                return;
            }

            if (SuppressUntilSimSeconds >= 0f && world.SimSeconds < SuppressUntilSimSeconds)
            {
                travel.ForceDepart = false;
                travel.HoldDepartureFromHome = true;
                travel.ReturnHomeNow = travel.Place != "home";
                Phase = travel.Place == "home" ? HouseholdOutingPhase.Home : HouseholdOutingPhase.Returning;
                Reason = "Researcher cancelled the outing until the scheduled return home.";
                return;
            }

            bool wantDelay = WantDelay(world, travel, out string why);
            bool block = wantDelay && ConsecutiveCancels < MaxConsecutiveCancels && travel.Place == "home";
            travel.HoldDepartureFromHome = block;
            travel.ReturnHomeNow = false;
            if (!block)
            {
                if (Phase == HouseholdOutingPhase.Delayed) DelaySeconds = 0f;
                return;
            }

            Phase = HouseholdOutingPhase.Delayed;
            DelaySeconds = travel.HeldSeconds;
            Reason = why;
            if (travel.HeldSeconds < MaxDelaySeconds) return;
            ConsecutiveCancels++;
            travel.HeldSeconds = 0f;
            Push("Cancelled departure " + ConsecutiveCancels + "/" + MaxConsecutiveCancels + ": " + why);
            if (ConsecutiveCancels < MaxConsecutiveCancels) return;
            travel.HoldDepartureFromHome = false;
            Reason = "Delay cap reached after caregiving or a poor last trip. The family leaves anyway.";
            Push(Reason);
        }

        public void AfterTravel(WorldSimulation world)
        {
            if (world?.Skeleton == null) return;
            FamilyTravel travel = world.Skeleton.Travel;
            string place = travel.Place ?? "home";
            Destination = place;
            float day = DayClock(world.SimSeconds);

            if (place == "home")
            {
                if (_loggedPlace != "home")
                {
                    Phase = HouseholdOutingPhase.Returning;
                    Activity = "returning";
                    RememberReturn(world);
                    CompletedOutings++;
                    ConsecutiveCancels = 0;
                    Reason = "Returned home. Learned outing value " + LearnedOutingValue.ToString("0.00") + ".";
                    Push(Reason);
                }
                if (world.SimSeconds < SuppressUntilSimSeconds)
                {
                    Phase = HouseholdOutingPhase.Home;
                    Activity = "at home";
                    Destination = "home";
                    Reason = "Researcher cancelled the outing until the scheduled return home.";
                    _loggedPlace = "home";
                    return;
                }
                if (_loggedPlace == "home" && Phase != HouseholdOutingPhase.Delayed)
                {
                    if (day >= 4f && day < 6f)
                    {
                        Phase = HouseholdOutingPhase.Preparing;
                        bool baby = YoungerStage(world) < TownContract.WalkStage;
                        Activity = baby ? "dress children, check care, stroller" : "dress children, check care, walk together";
                        Reason = DecideText(world, "street");
                    }
                    else if (day >= 1f)
                    {
                        Phase = HouseholdOutingPhase.Deciding;
                        Activity = "weighing a trip";
                        Reason = DecideText(world, "street");
                    }
                    else
                    {
                        Phase = HouseholdOutingPhase.Home;
                        Activity = "at home";
                        Reason = "At home.";
                    }
                }
                _loggedPlace = "home";
                return;
            }

            bool arrived = place != _loggedPlace;
            Phase = arrived ? HouseholdOutingPhase.Leaving : HouseholdOutingPhase.AtLocation;
            Activity = ActivityFor(place, travel);
            if (arrived)
            {
                Reason = DecideText(world, place);
                Push(place + ": " + Reason);
                RememberArrival(world, place);
                AskAboutPlace(world, place);
                Phase = HouseholdOutingPhase.Traveling;
            }
            if (Phase == HouseholdOutingPhase.Traveling && !arrived)
                Phase = HouseholdOutingPhase.AtLocation;
            _loggedPlace = place;
        }

        public static string MemoryId(string place, int day) => "outing:" + place + ":day" + day;

        public static bool HasDayMemory(LibraryThree library, int day)
        {
            if (library == null) return false;
            return library.GetOrNull(MemoryId("street", day)) != null
                || library.GetOrNull(MemoryId("store", day)) != null
                || library.GetOrNull(MemoryId("playground", day)) != null
                || library.GetOrNull(MemoryId("return", day)) != null;
        }

        bool WantDelay(WorldSimulation world, FamilyTravel travel, out string why)
        {
            why = "";
            if (SuppressUntilSimSeconds >= 0f && world.SimSeconds < SuppressUntilSimSeconds)
            {
                why = "Cancelled until the next scheduled return-home time.";
                return true;
            }
            if (travel.Place != "home") return false;
            if (CareBlocks(world, out why)) return true;
            if (LearnedOutingValue < LearnedStayThreshold)
            {
                why = "The last outing felt costly, so departure waits.";
                return true;
            }
            return false;
        }

        static bool CareBlocks(WorldSimulation world, out string why)
        {
            why = "";
            float hunger = 0f;
            float energy = 0f;
            int n = 0;
            for (int i = 0; i < world.Children.Count; i++)
            {
                SimChild child = world.Children[i];
                if (child?.Body != null)
                {
                    hunger += child.Body.Hunger;
                    energy += child.Body.Energy;
                    n++;
                }
                InfantState infant = child?.State?.Infant;
                if (infant != null && infant.NeedsCaregiverAttention)
                {
                    why = "Caregiving delay: discomfort, crying, or an open need.";
                    return true;
                }
            }
            if (n > 0)
            {
                hunger /= n;
                energy /= n;
            }
            if (hunger >= 0.82f)
            {
                why = "Caregiving delay: hunger.";
                return true;
            }
            if (energy <= 0.20f)
            {
                why = "Caregiving delay: low energy, nap first.";
                return true;
            }
            return false;
        }

        string DecideText(WorldSimulation world, string toward)
        {
            float day = DayClock(world.SimSeconds);
            float temp = WeatherC(world);
            string weather = temp < 0f || temp > 40f ? "harsh" : "mild";
            bool baby = YoungerStage(world) < TownContract.WalkStage;
            string carry = baby ? "stroller" : "walking together";
            return "Parents choose " + toward
                + " from the town schedule at " + day.ToString("0.0") + "s"
                + ", curiosity " + Curiosity(world).ToString("0.00")
                + ", learned " + LearnedOutingValue.ToString("0.00")
                + ", weather " + weather
                + ", " + carry + ".";
        }

        void RememberArrival(WorldSimulation world, string place)
        {
            string id = MemoryId(place, world.DayIndex);
            string evidence = "place=" + place
                + "; stroller=" + world.Skeleton.Travel.Stroller
                + "; parent=" + world.Skeleton.Travel.ParentPresent
                + "; " + Reason;
            for (int i = 0; i < world.Children.Count; i++)
            {
                SimChild child = world.Children[i];
                if (child?.State?.Library == null) continue;
                if (child.State.Library.GetOrNull(id) != null) continue;
                child.State.Library.AppendExperience(id,
                    "Family outing reached " + place + ". " + Reason,
                    evidence, 0.55f, world.TickCount, "household-outing");
                if (child.State.Infant != null)
                    child.State.Infant.AttentionTargetLabel = place;
            }
        }

        void RememberReturn(WorldSimulation world)
        {
            float curiosity = Curiosity(world);
            float hunger = MeanHunger(world);
            float signal = 0.45f + (curiosity - 0.5f) * 0.5f - hunger * 0.25f;
            if (signal < 0f) signal = 0f;
            if (signal > 1f) signal = 1f;
            LearnedOutingValue = LearnedOutingValue * 0.7f + signal * 0.3f;
            string id = MemoryId("return", world.DayIndex);
            string statement = "Came home from " + _loggedPlace + ". Later trips weigh this at " + LearnedOutingValue.ToString("0.00") + ".";
            for (int i = 0; i < world.Children.Count; i++)
            {
                SimChild child = world.Children[i];
                if (child?.State?.Library == null) continue;
                if (child.State.Library.GetOrNull(id) != null) continue;
                child.State.Library.AppendExperience(id, statement,
                    "from=" + _loggedPlace + "; learned=" + LearnedOutingValue.ToString("0.00"),
                    0.6f, world.TickCount, "household-outing");
            }
        }

        void AskAboutPlace(WorldSimulation world, string place)
        {
            if (world.Skeleton.Dialogue == null) return;
            string prompt = "What should we look at at the " + place + "?";
            string spoken = world.Skeleton.Dialogue.Ask(
                world.Skeleton.Director, FamilySeats.Mother, world.TickCount, prompt, false, 1, false);
            if (!string.IsNullOrEmpty(spoken)) world.Skeleton.LastLine = spoken;
        }

        static string ActivityFor(string place, FamilyTravel travel)
        {
            if (place == "street") return travel.Stroller ? "stroller along the street" : "walking the street";
            if (place == "store") return "store visit";
            if (place == "playground") return "playground";
            return place;
        }

        static int YoungerStage(WorldSimulation world)
        {
            if (world.Skeleton == null) return 0;
            int younger = (int)world.Skeleton.Motors[FamilySeats.Son].Stage;
            int daughter = (int)world.Skeleton.Motors[FamilySeats.Daughter].Stage;
            return daughter < younger ? daughter : younger;
        }

        static float Curiosity(WorldSimulation world)
        {
            float sum = 0f;
            int n = 0;
            for (int i = 0; i < world.Children.Count; i++)
            {
                InfantState infant = world.Children[i]?.State?.Infant;
                if (infant == null) continue;
                sum += infant.PersistentCuriosity;
                n++;
            }
            return n == 0 ? 0.5f : sum / n;
        }

        static float MeanHunger(WorldSimulation world)
        {
            float sum = 0f;
            int n = 0;
            for (int i = 0; i < world.Children.Count; i++)
            {
                if (world.Children[i]?.Body == null) continue;
                sum += world.Children[i].Body.Hunger;
                n++;
            }
            return n == 0 ? 0f : sum / n;
        }

        static float WeatherC(WorldSimulation world)
        {
            if (world.Elements == null || world.Children.Count == 0) return 20f;
            SimChild child = world.Children[0];
            world.Elements.CellAt(child.X, child.Z, WorldSimulation.HalfExtent, out int cx, out int cy);
            int index = world.Elements.Index(cx, cy);
            if (index < 0 || index >= world.Elements.Temperature.Length) return 20f;
            return world.Elements.Temperature[index];
        }

        static float DayClock(float simSeconds)
        {
            float span = WorldSimulation.DayLength;
            float day = span <= 0f ? 0f : simSeconds % span;
            return day < 0f ? day + span : day;
        }

        void Push(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (Log.Count >= LogCapacity) Log.RemoveAt(0);
            Log.Add(line);
        }
    }
}
