using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SneakHouse.EditorTools
{
    // Automated ThiefBot telemetry collector for P13.1/P13.6 supervised skill prediction (non-RL).
    // Batch: Unity -batchmode -nographics -projectPath <copy> -executeMethod SneakHouse.EditorTools.TelemetryCollectionRunner.Run -thiefbot -telemetry-episodes 160
    [InitializeOnLoad]
    public static class TelemetryCollectionRunner
    {
        private const string ActiveKey = "SneakHouse.TelemetryCollect.active";
        private const string TargetKey = "SneakHouse.TelemetryCollect.target";
        private const string CountKey = "SneakHouse.TelemetryCollect.count";
        private const string DeadlineKey = "SneakHouse.TelemetryCollect.deadline";
        private const string OutDirKey = "SneakHouse.TelemetryCollect.outDir";
        private const string SettleKey = "SneakHouse.TelemetryCollect.settle";
        private const string ScenePath = "Assets/SneakHouse/Scenes/PrototypeHouse.unity";
        private const float MaxMissionSeconds = 150f;
        private const float SimTimeScale = 8f;

        private static readonly System.Random Rng = new System.Random(20261202);
        private static bool handledResult;
        private static bool reloading;
        private static float restartAt;

        static TelemetryCollectionRunner()
        {
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += PlayModeChanged;
        }

        public static void Run()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("TelemetryCollectionRunner requires batch mode.");
            string[] args = Environment.GetCommandLineArgs();
            int episodes = HunterArgs.Int(args, "-telemetry-episodes", 160);
            string outDir = Path.GetFullPath(HunterArgs.Value(args, "-telemetry-out") ?? "ml/data");
            Directory.CreateDirectory(outDir);
            string csv = Path.Combine(outDir, "telemetry_missions.csv");
            if (File.Exists(csv)) File.Delete(csv);

            AdaptiveDdaController.ResetAllData();
            AdaptiveDdaController.SetDdaEnabled(true);
            TelemetryLog.DeleteAllLocalData();
            ApplyCollectionFlags(outDir);

            SessionState.SetBool(ActiveKey, true);
            SessionState.SetInt(TargetKey, episodes);
            SessionState.SetInt(CountKey, 0);
            SessionState.SetInt(SettleKey, 5);
            SessionState.SetString(OutDirKey, outDir);
            SessionState.SetFloat(DeadlineKey, (float)EditorApplication.timeSinceStartup + 1800f);
            handledResult = false;
            reloading = false;

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static void ApplyCollectionFlags(string outDir)
        {
            if (!string.IsNullOrEmpty(outDir)) TelemetryLog.SetCustomDirectory(outDir);
            TelemetryLog.SetWritingEnabled(true);
            TelemetryLog.SetWriteEventFiles(false);
            GameSession.UnlockAll = true;
            GameSession.TelemetryCollectionMode = true;
            ThiefBot.Enabled = true;
            if (GameSession.Instance != null && GameSession.Instance.player != null &&
                GameSession.Instance.player.GetComponent<ThiefBot>() == null)
                GameSession.Instance.player.gameObject.AddComponent<ThiefBot>();
        }

        private static void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
            {
                handledResult = false;
                reloading = false;
                SessionState.SetInt(SettleKey, 5);
                ApplyCollectionFlags(SessionState.GetString(OutDirKey, string.Empty));
            }
        }

        private static void Update()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            if (EditorApplication.timeSinceStartup > SessionState.GetFloat(DeadlineKey, 0f))
            {
                Debug.LogError("TELEMETRY_COLLECT_TIMEOUT");
                Finish(1);
                return;
            }
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            ApplyCollectionFlags(SessionState.GetString(OutDirKey, string.Empty));
            int settle = SessionState.GetInt(SettleKey, 0);
            if (settle > 0) { SessionState.SetInt(SettleKey, settle - 1); return; }
            GameSession game = GameSession.Instance;
            if (game == null) return;

            int count = SessionState.GetInt(CountKey, 0);
            int target = SessionState.GetInt(TargetKey, 160);

            if (game.Phase == GameSession.ScreenState.MainMenu)
            {
                if (reloading) return;
                if (count >= target) { Finish(0); return; }
                handledResult = false;
                reloading = true;
                ThiefBot.Skill = .10f + (float)Rng.NextDouble() * .85f;
                ThiefBot.Enabled = true;
                int level = Rng.Next(1, CampaignLevels.Count + 1);
                if (!game.StartLevel(level)) reloading = false;
            }
            else if (game.Phase == GameSession.ScreenState.Briefing && game.MissionReady)
            {
                reloading = false;
                handledResult = false;
                game.PersistRecords = false;
                game.BeginMission();
                Time.timeScale = SimTimeScale;
            }
            else if (game.Phase == GameSession.ScreenState.Playing)
            {
                reloading = false;
                Time.timeScale = SimTimeScale;
                if (game.Elapsed >= MaxMissionSeconds)
                    game.End(false);
            }
            else if (game.Phase == GameSession.ScreenState.Results)
            {
                if (reloading) return;
                if (!handledResult)
                {
                    handledResult = true;
                    count++;
                    SessionState.SetInt(CountKey, count);
                    restartAt = Time.unscaledTime + .05f;
                    if (count == 1 || count % 20 == 0 || count == target)
                        Debug.Log($"TELEMETRY_COLLECT progress={count}/{target} lastWon={game.Won}");
                }
                if (Time.unscaledTime >= restartAt)
                {
                    if (count >= target) { Finish(0); return; }
                    reloading = true;
                    ThiefBot.Skill = .10f + (float)Rng.NextDouble() * .85f;
                    int level = Rng.Next(1, CampaignLevels.Count + 1);
                    if (!game.StartLevel(level)) reloading = false;
                }
            }
        }

        private static void Finish(int code)
        {
            int count = SessionState.GetInt(CountKey, 0);
            SessionState.SetBool(ActiveKey, false);
            GameSession.TelemetryCollectionMode = false;
            TelemetryLog.SetWriteEventFiles(true);
            Debug.Log($"TELEMETRY_COLLECT_DONE count={count} csv={TelemetryLog.MissionsCsvPath}");
            EditorApplication.Exit(code);
        }
    }
}
