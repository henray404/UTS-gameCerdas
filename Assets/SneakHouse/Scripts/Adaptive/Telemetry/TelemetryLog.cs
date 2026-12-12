using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace SneakHouse
{
    // Local-only CSV telemetry logger & PlayerProfile persistence (P12.1 - P12.5, P12.7).
    // Stores no personal data; all files stay inside Application.persistentDataPath/Telemetry.
    public sealed class TelemetryLog : MonoBehaviour
    {
        public const string ProfilePrefKey = "SneakHouse.PlayerProfile.v1";

        private static bool profileLoaded;
        private static PlayerProfile cachedProfile = new PlayerProfile();
        private static bool writingEnabled = true;
        private static bool writeEventFiles = true;
        private static string customDirectory;

        private readonly List<string> eventRows = new List<string>();
        private GameSession game;
        private string missionId;
        private RunMode runMode;
        private int levelOrDay;
        private float nextSprintLogAt;
        private bool wasSprinting;
        private bool missionFinalized;

        public static string TelemetryDirectory =>
            !string.IsNullOrEmpty(customDirectory)
                ? customDirectory
                : Path.Combine(Application.persistentDataPath, "Telemetry");

        public static string MissionsCsvPath => Path.Combine(TelemetryDirectory, "telemetry_missions.csv");
        public static string LastMissionCsvWritten { get; private set; } = string.Empty;
        public static string LastEventCsvWritten { get; private set; } = string.Empty;
        public static int LoggedEventCount { get; private set; }

        public static PlayerProfile CurrentProfile
        {
            get { EnsureProfileLoaded(); return cachedProfile; }
        }

        public static StylePolicy CurrentPolicy => CurrentProfile.EvaluatePolicy();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            profileLoaded = false;
            cachedProfile = new PlayerProfile();
            writingEnabled = true;
            writeEventFiles = true;
            customDirectory = null;
            LastMissionCsvWritten = string.Empty;
            LastEventCsvWritten = string.Empty;
            LoggedEventCount = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallFromArgs()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (HunterArgs.Has(args, "-telemetry-off")) writingEnabled = false;
            if (HunterArgs.Has(args, "-telemetry-no-events")) writeEventFiles = false;
            string dir = HunterArgs.Value(args, "-telemetry-out");
            if (!string.IsNullOrEmpty(dir)) customDirectory = dir;
        }

        public static void SetWritingEnabled(bool enabled) => writingEnabled = enabled;
        public static void SetWriteEventFiles(bool enabled) => writeEventFiles = enabled;
        public static void SetCustomDirectory(string dir) => customDirectory = dir;

        public static void EnsureProfileLoaded()
        {
            if (profileLoaded) return;
            profileLoaded = true;
            string raw = PlayerPrefs.GetString(ProfilePrefKey, string.Empty);
            if (!PlayerProfile.TryDeserialize(raw, out PlayerProfile parsed))
                parsed = new PlayerProfile();
            cachedProfile = parsed;
        }

        public void BeginMission(GameSession session, RunMode mode, int number)
        {
            game = session;
            runMode = mode;
            levelOrDay = number;
            missionId = DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff", CultureInfo.InvariantCulture) +
                "_" + (UnityEngine.Random.Range(100, 999)).ToString(CultureInfo.InvariantCulture);
            eventRows.Clear();
            LoggedEventCount = 0;
            nextSprintLogAt = 0f;
            wasSprinting = false;
            missionFinalized = false;
        }

        public void LogEvent(string eventType, Vector3 position, string detail = "")
        {
            if (!writingEnabled || missionFinalized || string.IsNullOrEmpty(missionId)) return;
            float ts = game != null ? game.Elapsed : 0f;
            eventRows.Add(TelemetryCsv.FormatEventRow(missionId, ts, runMode, levelOrDay,
                eventType, position.x, position.z, detail));
            LoggedEventCount = eventRows.Count;
        }

        public void TickPlayer(PlayerMotor player)
        {
            if (player == null || game == null || game.Phase != GameSession.ScreenState.Playing) return;
            bool sprinting = player.IsSprinting;
            if (sprinting && (!wasSprinting || game.Elapsed >= nextSprintLogAt))
            {
                LogEvent("Sprint", player.transform.position);
                nextSprintLogAt = game.Elapsed + 2.5f;
            }
            wasSprinting = sprinting;
        }

        public void FinalizeMission(PlayerPerformance perf, PlayerPerformanceTracker tracker,
            float difficultyD, float skillP, float skillS, bool persistProfile)
        {
            if (missionFinalized || perf == null) return;
            missionFinalized = true;
            EnsureProfileLoaded();

            int hidingEntries = tracker != null ? tracker.HidingEntries : 0;
            float hidingSec = tracker != null ? tracker.HidingSeconds : 0f;
            float sprintSec = tracker != null ? tracker.SprintSeconds : 0f;
            int startingCans = tracker != null ? tracker.StartingCans : 0;

            StyleVector missionStyle = PlayerProfile.ScoreMission(perf, hidingEntries, hidingSec, sprintSec, startingCans);
            if (persistProfile && !HunterDecision.Looping)
            {
                cachedProfile.RecordMission(perf, hidingEntries, hidingSec, sprintSec, startingCans);
                PlayerPrefs.SetString(ProfilePrefKey, cachedProfile.Serialize());
                PlayerPrefs.Save();
            }

            if (!writingEnabled) return;
            try
            {
                string dir = TelemetryDirectory;
                Directory.CreateDirectory(dir);
                if (writeEventFiles)
                {
                    string eventPath = Path.Combine(dir, "telemetry_events_" + missionId + ".csv");
                    using (var sw = new StreamWriter(eventPath, false))
                    {
                        sw.WriteLine(TelemetryCsv.EventsHeader);
                        for (int i = 0; i < eventRows.Count; i++) sw.WriteLine(eventRows[i]);
                    }
                    LastEventCsvWritten = eventPath;
                }

                string missionsPath = MissionsCsvPath;
                bool writeHeader = !File.Exists(missionsPath);
                using (var sw = new StreamWriter(missionsPath, true))
                {
                    if (writeHeader) sw.WriteLine(TelemetryCsv.MissionsHeader);
                    sw.WriteLine(TelemetryCsv.FormatMissionRow(missionId, runMode, levelOrDay, perf,
                        hidingEntries, hidingSec, sprintSec, difficultyD, skillP, skillS, missionStyle));
                }
                LastMissionCsvWritten = missionsPath;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("TelemetryLog failed to write local CSV: " + ex.Message);
            }
        }

        public static bool DeleteAllLocalData()
        {
            bool cleared = true;
            try
            {
                foreach (string file in Directory.EnumerateFiles(TelemetryDirectory, "*.csv"))
                {
                    try { File.Delete(file); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        cleared = false;
                        Debug.LogWarning("TelemetryLog could not clear a CSV: " + ex.Message);
                    }
                }
            }
            catch (DirectoryNotFoundException) { } // No telemetry has been written, or the folder was already removed.
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                cleared = false;
                Debug.LogWarning("TelemetryLog could not list local CSVs: " + ex.Message);
            }
            PlayerPrefs.DeleteKey(ProfilePrefKey);
            AdaptiveDdaController.ResetAllData();
            profileLoaded = false;
            cachedProfile = new PlayerProfile();
            LastMissionCsvWritten = string.Empty;
            LastEventCsvWritten = string.Empty;
            LoggedEventCount = 0;
            PlayerPrefs.Save();
            return cleared;
        }
    }
}
