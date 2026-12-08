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
        public static string Clock(int dayIndex, float simSeconds, float dayLength)
        {
            float span = dayLength > 1f ? dayLength : 52f;
            float into = simSeconds % span;
            if (into < 0f) into += span;
            int minutes = (int)(into / span * 24f * 60f);
            if (minutes < 0) minutes = 0;
            if (minutes > 1439) minutes = 1439;
            return "Day " + (dayIndex + 1) + " · " + (minutes / 60).ToString("00") + ":" + (minutes % 60).ToString("00");
        }

        public static void Move(float x, float y, float dx, float dy, float minX, float maxX, float minY, float maxY, out float ox, out float oy)
        {
            ox = x + dx;
            oy = y + dy;
            if (ox < minX) ox = minX;
            if (ox > maxX) ox = maxX;
            if (oy < minY) oy = minY;
            if (oy > maxY) oy = maxY;
        }

        public static void Resize(float w, float h, float dw, float dh, float minW, float minH, float maxW, float maxH, out float ow, out float oh)
        {
            ow = w + dw;
            oh = h + dh;
            if (ow < minW) ow = minW;
            if (oh < minH) oh = minH;
            if (ow > maxW) ow = maxW;
            if (oh > maxH) oh = maxH;
        }

        public static string Heading(string who, string what, int width, int height, long tick, string provenance, string status)
        {
            string whoText = string.IsNullOrEmpty(who) ? "No one selected" : who;
            string res = width > 0 && height > 0 ? width + "×" + height : "no frame";
            string state = string.IsNullOrEmpty(status) ? "No data yet" : status;
            return whoText + " — " + what + "\n" + res + "  tick " + tick + "  " + provenance + "  " + state;
        }

        public static string VisualStatus(bool hasFrame, bool asleep, string phase, bool backendReachable)
        {
            if (phase == "failed") return "Rendering failed";
            if (phase == "queued" || phase == "submitted") return "Dream generation queued";
            if (phase == "progress" || phase == "retry-wait") return "Rendering in progress";
            if (!hasFrame && !backendReachable) return "External renderer disconnected";
            if (!hasFrame && asleep) return "Awaiting sleep";
            if (!hasFrame) return "No retained memory available";
            return "frame";
        }

        public static string Workstation(string section)
        {
            return section + "\nView only. Opening this section does not start an experiment or change the simulation.";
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
