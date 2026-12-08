using System;
using System.Collections.Generic;
using System.Text;

namespace DreamMachine.Sim
{
    /// <summary>
    /// Honest copy for the household shell. Missing fields stay missing.
    /// </summary>
    public static class HouseholdShellText
    {
        public static string Clock(int dayIndex, float simSeconds, bool night)
        {
            return "Day " + (dayIndex + 1) + " · " + simSeconds.ToString("0.0") + "s · " + (night ? "Night" : "Day");
        }

        public static string Map(string currentPlace)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Now: " + (string.IsNullOrEmpty(currentPlace) ? "No data yet" : currentPlace));
            sb.AppendLine("home — implemented");
            sb.AppendLine("street — implemented");
            sb.AppendLine("store — implemented");
            sb.AppendLine("playground — implemented");
            sb.AppendLine("BattleSummoner city — Not built yet");
            return sb.ToString();
        }

        public static string Overview(string name, string role, string activity, float? ageDays, float? hunger, float? energy, float? thirst)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.IsNullOrEmpty(name) ? "No data yet" : name);
            sb.AppendLine("Role: " + (string.IsNullOrEmpty(role) ? "No data yet" : role));
            sb.AppendLine("Age: " + (ageDays.HasValue ? ageDays.Value.ToString("0.00") + " d" : "No data yet"));
            sb.AppendLine("Stage: " + (ageDays.HasValue ? (ageDays.Value < 365f ? "developing" : "adult span") : "No data yet"));
            sb.AppendLine("Activity: " + (string.IsNullOrEmpty(activity) ? "No data yet" : activity));
            sb.AppendLine("Intention: No data yet");
            sb.AppendLine("Destination: No data yet");
            sb.AppendLine("Hunger: " + Scale(hunger));
            sb.AppendLine("Hydration: " + Scale(thirst));
            sb.AppendLine("Energy: " + Scale(energy));
            sb.AppendLine("Hygiene: Not yet implemented");
            sb.AppendLine("Mood: No data yet");
            return sb.ToString();
        }

        public static string Memories(IReadOnlyList<string> records, int keyframeCount)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Library III");
            if (records == null || records.Count == 0) sb.AppendLine("No data yet");
            else
            {
                int n = records.Count < 12 ? records.Count : 12;
                for (int i = 0; i < n; i++) sb.AppendLine(records[i]);
            }
            sb.AppendLine("Retained visual keyframes: " + keyframeCount);
            if (keyframeCount == 0) sb.AppendLine("No retained memory available");
            return sb.ToString();
        }

        public static string Dreams(int keyframes, int imaginedFrames, string renderStatus, bool backendReachable)
        {
            var sb = new StringBuilder();
            sb.AppendLine("RECALLED keyframes: " + keyframes);
            if (keyframes == 0) sb.AppendLine("No retained memory available");
            sb.AppendLine("IMAGINED frames: " + imaginedFrames);
            if (imaginedFrames == 0) sb.AppendLine("Awaiting sleep");
            sb.AppendLine("EXTERNAL render: " + (string.IsNullOrEmpty(renderStatus) ? "No data yet" : renderStatus));
            if (!backendReachable && (renderStatus == "unavailable" || string.IsNullOrEmpty(renderStatus)))
                sb.AppendLine("External renderer disconnected");
            return sb.ToString();
        }

        public static string MissingTab(string title)
        {
            return title + "\nNo data yet";
        }

        static string Scale(float? value) => value.HasValue ? value.Value.ToString("0.00") : "No data yet";
    }
}
