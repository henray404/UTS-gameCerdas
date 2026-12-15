using System;
using System.IO;
using SneakHouse.Pcg;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SneakHouse.EditorTools
{
    // End-to-end Unity Play Mode validation for Adaptive AI (DDA, Telemetry, Player Modeling, ResourceSpawner, Hunter D>=0.6 gate, ML SkillModel).
    // Run on isolated copy: Unity -batchmode -nographics -projectPath <isolated> -executeMethod SneakHouse.EditorTools.AdaptiveValidation.Run
    [InitializeOnLoad]
    public static class AdaptiveValidation
    {
        private const string Prefix = "SneakHouse.AdaptiveValidation.";
        private const string ScenePath = "Assets/SneakHouse/Scenes/PrototypeHouse.unity";
        private static bool exiting;

        static AdaptiveValidation()
        {
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += PlayModeChanged;
            Application.logMessageReceived += LogReceived;
        }

        public static void Run()
        {
            ValidationSandbox.Require();
            if (!TelemetryLog.DeleteAllLocalData()) throw new IOException("Could not clear validation telemetry.");
            AdaptiveDdaController.SetDdaEnabled(true);
            TelemetryLog.SetWritingEnabled(true);
            TelemetryLog.SetWriteEventFiles(true);
            GameSession.UnlockAll = true;

            SessionState.SetBool(Prefix + "active", true);
            SessionState.SetInt(Prefix + "checks", 0);
            SessionState.SetInt(Prefix + "step", 0);
            SessionState.SetInt(Prefix + "settle", 3);
            SessionState.SetFloat(Prefix + "deadline", (float)EditorApplication.timeSinceStartup + 240f);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static bool Active => SessionState.GetBool(Prefix + "active", false);

        private static void PlayModeChanged(PlayModeStateChange state)
        {
            if (!Active) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                GameSession.UnlockAll = true;
                SessionState.SetInt(Prefix + "settle", 3);
            }
            if (state == PlayModeStateChange.EnteredEditMode && !exiting)
                Fail(new Exception("Play Mode exited before AdaptiveValidation finished."));
        }

        private static void Update()
        {
            if (!Active || exiting) return;
            try
            {
                if (EditorApplication.timeSinceStartup > SessionState.GetFloat(Prefix + "deadline", 0))
                    throw new TimeoutException("AdaptiveValidation timed out.");
                if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
                GameSession.UnlockAll = true;
                int settle = SessionState.GetInt(Prefix + "settle", 0);
                if (settle > 0) { SessionState.SetInt(Prefix + "settle", settle - 1); return; }
                GameSession game = GameSession.Instance;
                if (game == null) return;
                Tick(game, SessionState.GetInt(Prefix + "step", 0));
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static void Tick(GameSession game, int step)
        {
            switch (step)
            {
                case 0:
                    Check(AdaptiveDdaController.DdaEnabled, "DDA enabled by default");
                    Check(Mathf.Approximately(AdaptiveDdaController.CurrentD, .5f), "Initial D is 0.50");
                    Check(!TelemetryLog.CurrentProfile.StyleAdaptationActive, "Cold start inactive before 3 missions");
                    SetStep(1);
                    Check(game.StartLevel(3), "Launch Level 3 for DDA loss test");
                    break;
                case 1:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.MissionReady, "Level 3 briefing ready");
                    Check(game.ResourcesSpawner != null && game.ResourcesSpawner.AcceptedCount >= 1,
                        "ResourceSpawner placed Campaign batteries/pills");
                    Check(game.guards[0].hunter == null, "Hunter inactive at D=0.50 (< 0.6)");
                    SessionState.SetInt(Prefix + "guardsBefore", game.ActiveGuards);
                    SessionState.SetFloat(Prefix + "visionBefore", game.guards[0].visionDistance);
                    SessionState.SetInt(Prefix + "cansBefore", game.player.Distractions.Remaining);
                    game.BeginMission();
                    CheckStealth(game);
                    // Test mid-mission rubber band: 2 hits within 60s triggers 45s relief, then fatal 3rd hit + alerts.
                    Check(!game.PerformanceTracker.ApplySanityDamage(20f, out bool r1) && !r1, "1st hit does not trigger relief");
                    Check(!game.PerformanceTracker.ApplySanityDamage(20f, out bool r2) && r2, "2nd hit triggers 45s relief");
                    Check(game.PerformanceTracker.RubberBand.ReliefActive, "Rubber band relief active");
                    game.PerformanceTracker.ApplySanityDamage(60f, out _);
                    for (int a = 0; a < 5; a++) game.Broadcast(game.guards[0], Vector3.zero, a);
                    game.End(false);
                    Check(game.Finished && !game.Won, "Loss 1 completes");
                    Check(File.Exists(TelemetryLog.MissionsCsvPath), "Telemetry missions CSV created");
                    Check(File.Exists(TelemetryLog.LastEventCsvWritten), "Telemetry per-mission event CSV created");
                    SetStep(2);
                    game.Restart();
                    break;
                case 2:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    game.BeginMission();
                    game.PerformanceTracker.ApplySanityDamage(35f, out _);
                    game.PerformanceTracker.ApplySanityDamage(35f, out _);
                    game.PerformanceTracker.ApplySanityDamage(35f, out _);
                    for (int a = 0; a < 5; a++) game.Broadcast(game.guards[0], Vector3.zero, a);
                    game.End(false); // Loss 2
                    Check(AdaptiveDdaController.CurrentD < .5f, "Two losses on Level 3 lower D");
                    SetStep(3);
                    game.Restart();
                    break;
                case 3:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    int guardsAfter = game.ActiveGuards;
                    float visionAfter = game.guards[0].visionDistance;
                    int cansAfter = game.player.Distractions.Remaining;
                    Check(visionAfter < SessionState.GetFloat(Prefix + "visionBefore", 99f), "Vision reduced at lower D");
                    Check(cansAfter >= SessionState.GetInt(Prefix + "cansBefore", 0), "Cans maintained/increased at lower D");
                    Check(guardsAfter <= SessionState.GetInt(Prefix + "guardsBefore", 3), "Monster count reduced or maintained at lower D");
                    Check(!string.IsNullOrEmpty(AdaptiveDdaController.LastAdaptationSummary), "Adaptation summary recorded");
                    // Test ML SkillPredictor loaded if skill_model.json exists.
                    if (AdaptiveDdaController.HasMlModel)
                        Check(AdaptiveDdaController.LastFailProbability >= 0f && AdaptiveDdaController.LastFailProbability <= 1f,
                            "ML skill predictor outputs valid P(fail)");
                    // Complete mission 3 to exit cold start (< 3 missions -> >= 3 missions).
                    game.BeginMission();
                    game.End(false);
                    Check(TelemetryLog.CurrentProfile.MissionCount == 3 && TelemetryLog.CurrentProfile.StyleAdaptationActive,
                        "Style adaptation activates at mission 3");
                    SetStep(4);
                    game.Restart();
                    break;
                case 4:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    SetStep(5);
                    game.CycleBriefingDifficulty();
                    break;
                case 5:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Level.Number == 3 && AdaptiveDdaController.OverrideMode == DdaOverrideMode.ForceLow &&
                        Mathf.Approximately(game.ActiveDifficulty.D, .15f), "Briefing override reloads the same level at Low D");
                    SetStep(6);
                    game.CycleBriefingDifficulty();
                    break;
                case 6:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(AdaptiveDdaController.OverrideMode == DdaOverrideMode.ForceHigh &&
                        Mathf.Approximately(game.ActiveDifficulty.D, .85f), "Briefing override reloads at High D");
                    Check(game.guards[0].hunter == null, "The learned Hunter stays off in normal play, even at High D (lab only, -hunter flags)");
                    float autoDifficulty = AdaptiveDdaController.CurrentD;
                    game.BeginMission();
                    game.End(false);
                    Check(Mathf.Approximately(AdaptiveDdaController.CurrentD, autoDifficulty) &&
                        AdaptiveDdaController.LastAdaptationSummary.StartsWith("Debug preset", StringComparison.Ordinal),
                        "Forced result keeps Auto D unchanged and describes the debug preset");
                    ValidatePrivacyDeletion();
                    Finish();
                    break;
            }
        }

        private static void CheckStealth(GameSession game)
        {
            GuardBrain guard = game.guards[0];
            Vector3 origin = guard.transform.position;
            game.EmitNoise(origin, 200f, "Dropped can");
            Check(guard.State == GuardBrain.Mode.Investigate && game.guards[1].State == GuardBrain.Mode.Investigate,
                "One can draws multiple guards");
            GuardBrain.SharedDecoys.RegisterCanAndCheckIgnore(origin.x, origin.z, Time.time, TelemetryLog.CurrentPolicy, out int count);
            Check(count == 2, "Two impacts count twice, not once per listening guard");

            Vector3 forward = guard.transform.forward;
            for (int i = 0; i < 4 && !guard.Sees(origin + forward * .65f); i++)
            {
                guard.transform.Rotate(0, 90, 0);
                forward = guard.transform.forward;
            }
            float now = Time.time;
            game.player.Teleport(origin - forward * .65f);
            guard.Step(0, now);
            Check(!guard.IsThreat, "A silent approach behind a guard does not trigger an attack");
            game.player.Teleport(origin + forward * .65f);
            guard.Step(0, now);
            Check(guard.State == GuardBrain.Mode.Attack && guard.IsThreat, "Facing the player starts a visible windup");
            game.player.Teleport(origin + forward * 1.6f);
            guard.Step(0, now + guard.Windup + .01f);
            Check(guard.State == GuardBrain.Mode.Retreat && game.PerformanceTracker.HitsTaken == 0,
                "Stepping beyond reach during windup avoids damage");
            game.player.Teleport(origin - forward * .65f);
            guard.Step(0, now + guard.Windup + .05f);
            game.EmitNoise(origin, 10f, "Running footsteps");
            Check(guard.State == GuardBrain.Mode.Retreat, "Footsteps do not cancel recovery");
        }

        private static void ValidatePrivacyDeletion()
        {
#if UNITY_EDITOR_WIN
            string locked = Path.Combine(TelemetryLog.TelemetryDirectory, "telemetry_events_locked.csv");
            using (var stream = new FileStream(locked, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                Check(!TelemetryLog.DeleteAllLocalData() && File.Exists(locked) && !File.Exists(TelemetryLog.MissionsCsvPath),
                    "Locked CSV reports partial deletion without retaining the other mission CSV");
            }
#endif
            Check(TelemetryLog.DeleteAllLocalData() && !File.Exists(TelemetryLog.MissionsCsvPath) &&
                Directory.GetFiles(TelemetryLog.TelemetryDirectory, "*.csv").Length == 0 &&
                TelemetryLog.CurrentProfile.MissionCount == 0, "Retry clears remaining CSVs and resets profiles");
        }

        private static void SetStep(int step)
        {
            SessionState.SetInt(Prefix + "step", step);
            SessionState.SetInt(Prefix + "settle", 3);
        }

        private static void Check(bool condition, string message)
        {
            SessionState.SetInt(Prefix + "checks", SessionState.GetInt(Prefix + "checks", 0) + 1);
            if (!condition) throw new Exception("AdaptiveValidation assertion failed: " + message);
        }

        private static void LogReceived(string condition, string stackTrace, LogType type)
        {
            if (Active && stackTrace.Contains("UnityEditor.Search.SearchDatabase") &&
                stackTrace.Contains("UnityEditor.Search.SearchInit")) return;
            if (Active && EditorApplication.isPlaying && !exiting &&
                (type == LogType.Error || type == LogType.Exception || type == LogType.Assert))
                Fail(new Exception($"Unity runtime error: {condition}\n{stackTrace}"));
        }

        private static void Fail(Exception ex)
        {
            if (exiting) return;
            exiting = true;
            SessionState.SetBool(Prefix + "active", false);
            Debug.LogError("ADAPTIVE_VALIDATION_FAILED: " + ex);
            EditorApplication.Exit(1);
        }

        private static void Finish()
        {
            exiting = true;
            SessionState.SetBool(Prefix + "active", false);
            Debug.Log("ADAPTIVE_VALIDATION_PASS: " + SessionState.GetInt(Prefix + "checks", 0) + " assertions.");
            EditorApplication.Exit(0);
        }
    }
}
