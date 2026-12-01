using System;
using System.Globalization;

namespace SneakHouse
{
    // Pure C# CSV schema formatter for event telemetry and mission summary dataset (P12.1 & P13.1/13.6).
    // Strictly anonymous local gameplay fields; no personal identifiers.
    public static class TelemetryCsv
    {
        public const string EventsHeader = "mission_id,timestamp_sec,mode,level_or_day,event,x,z,detail";
        public const string MissionsHeader =
            "mission_id,profile_id,mode,level_or_day,elapsed_sec,reference_sec,time_ratio," +
            "alerts,times_detected,chase_sec,hits_taken,max_hits,cans_used,battery_used," +
            "hiding_entries,hiding_sec,sprint_sec,retries,loot_value,quota,loot_ratio," +
            "difficulty_d,won,skill_p,skill_s,ghost,hider,distractor,speedrunner,risk_taker";

        public static string FormatEventRow(string missionId, float timestampSec, RunMode mode, int levelOrDay,
            string eventType, float x, float z, string detail = "")
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0},{1:F2},{2},{3},{4},{5:F2},{6:F2},{7}",
                Sanitize(missionId), Math.Max(0f, timestampSec), mode, levelOrDay,
                Sanitize(eventType), x, z, Sanitize(detail));
        }

        public static string FormatMissionRow(string missionId, RunMode mode, int levelOrDay,
            PlayerPerformance perf, int hidingEntries, float hidingSec, float sprintSec,
            float difficultyD, float skillP, float skillS, StyleVector style)
        {
            if (perf == null) throw new ArgumentNullException(nameof(perf));
            float timeRatio = perf.ElapsedSec / Math.Max(1f, perf.ReferenceSec);
            float lootRatio = perf.Quota == 0 ? 1f : perf.LootValue / (float)perf.Quota;
            return string.Format(CultureInfo.InvariantCulture,
                "{0},local,{1},{2},{3:F2},{4:F2},{5:F4},{6},{7},{8:F2},{9},{10},{11},{12:F4}," +
                "{13},{14:F2},{15:F2},{16},{17},{18},{19:F4},{20:F4},{21},{22:F4},{23:F4}," +
                "{24:F4},{25:F4},{26:F4},{27:F4},{28:F4}",
                Sanitize(missionId), mode, levelOrDay,
                perf.ElapsedSec, perf.ReferenceSec, timeRatio,
                perf.Alerts, perf.TimesDetected, perf.ChaseSec,
                perf.HitsTaken, perf.MaxHits, perf.CansUsed, perf.BatteryUsed,
                hidingEntries, hidingSec, sprintSec, perf.Retries,
                perf.LootValue, perf.Quota, lootRatio,
                difficultyD, perf.Won ? 1 : 0, skillP, skillS,
                style.Ghost, style.Hider, style.Distractor, style.Speedrunner, style.RiskTaker);
        }

        private static string Sanitize(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace(',', ';').Replace('\n', ' ').Replace('\r', ' ');
        }
    }
}
