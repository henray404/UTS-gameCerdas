using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using SneakHouse.Pcg;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SneakHouse.EditorTools
{
    [InitializeOnLoad]
    public static class ExpeditionValidation
    {
        private const string Prefix = "SneakHouse.ExpeditionValidation.";
        private const string ScenePath = "Assets/SneakHouse/Scenes/PrototypeHouse.unity";
        private static readonly BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool exiting;

        static ExpeditionValidation()
        {
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += PlayModeChanged;
            Application.logMessageReceived += LogReceived;
        }

        // Batch: Unity -batchmode -nographics -quit -projectPath <isolated> -executeMethod SneakHouse.EditorTools.ExpeditionValidation.RunMultiSeedBatch
        public static void RunMultiSeedBatch()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Multi-seed validation requires Unity batch mode.");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);
            ModularHouseArt art = ModularHouseArt.Load();
            if (art == null)
                throw new InvalidOperationException("ModularHouseArt.asset is missing. Run ModularHouseArtBuilder.Build first.");

            var host = new GameObject("Expedition Seed Probe");
            SceneManager.MoveGameObjectToScene(host, scene);
            if (!host.activeInHierarchy)
                throw new InvalidOperationException($"Host not active in scene '{scene.name}' (loaded={scene.isLoaded}).");

            int[] seeds =
            {
                0, 1, 2, 3, 4, 5, 7, 11, 17, 23,
                42, 77, 101, 256, 512, 777, 1337, 2048, 4096, 9999,
                -1, -42, -1337, 31415, 104729, 271828, 424242, 765432, 900001, 1234567
            };
            int[] days = { 1, 3, 5 };

            int checks = 0;
            var distinctTopologies = new HashSet<string>(StringComparer.Ordinal);
            float minScore = float.PositiveInfinity, maxScore = float.NegativeInfinity;

            for (int i = 0; i < seeds.Length; i++)
            {
                int seed = seeds[i];
                int day = days[i % days.Length];
                int rooms = ExpeditionRules.RoomCount(day);
                int quota = ExpeditionRules.Quota(day);
                float difficulty = ExpeditionRules.Difficulty(day);

                if (!ModularLayout.TryGenerate(host.transform, art, seed, rooms, difficulty, quota, null,
                    out ModularLayout layout, out string report))
                    throw new InvalidOperationException($"Seed {seed} (Day {day}) failed: {report}");
                checks++;
                try
                {
                    if (layout.Placements.Count == 0 || layout.Hiding.Length == 0 || layout.Metrics.RouteLength <= 0f)
                        throw new InvalidOperationException($"Seed {seed} produced incomplete layout data.");
                    distinctTopologies.Add(layout.Topology);
                    minScore = Mathf.Min(minScore, layout.Score);
                    maxScore = Mathf.Max(maxScore, layout.Score);

                    // Verify retry skips previous topology.
                    string previousTopology = layout.Topology;
                    layout.Dispose();
                    layout = null;
                    if (!ModularLayout.TryGenerate(host.transform, art, seed, rooms, difficulty, quota,
                        previousTopology, out ModularLayout retryLayout, out string retryReport))
                        throw new InvalidOperationException($"Retry for seed {seed} failed: {retryReport}");
                    checks++;
                    try
                    {
                        if (retryLayout.Topology == previousTopology)
                            throw new InvalidOperationException($"Retry for seed {seed} repeated previous topology.");
                    }
                    finally { retryLayout.Dispose(); }

                    if (i < 6)
                        Debug.Log(string.Format(CultureInfo.InvariantCulture,
                            "EXPEDITION SEED {0} (Day {1}, D={2:F2}): score={3:F3}",
                            seed, day, difficulty, maxScore));
                }
                finally
                {
                    if (layout != null) layout.Dispose();
                }
            }

            if (distinctTopologies.Count < 10)
                throw new InvalidOperationException($"Expected diverse topologies across {seeds.Length} seeds, got {distinctTopologies.Count}.");

            // Low-D vs High-D comparison on same seed pool.
            if (!ModularLayout.TryGenerate(host.transform, art, 42, 12, 0.10f, 96, null, out ModularLayout lowD, out string lowReport))
                throw new InvalidOperationException("Low-D probe failed: " + lowReport);
            float lowScore = lowD.Score;
            lowD.Dispose();
            if (!ModularLayout.TryGenerate(host.transform, art, 42, 12, 0.90f, 96, null, out ModularLayout highD, out string highReport))
                throw new InvalidOperationException("High-D probe failed: " + highReport);
            float highScore = highD.Score;
            highD.Dispose();
            checks += 2;

            // Impossible quota must fail cleanly.
            if (ModularLayout.TryGenerate(host.transform, art, 42, 12, 0.50f, 99999, null, out ModularLayout impossible, out string impossibleReport))
            {
                impossible.Dispose();
                throw new InvalidOperationException("Impossible quota 99999 was unexpectedly accepted.");
            }
            if (string.IsNullOrEmpty(impossibleReport))
                throw new InvalidOperationException("Rejected impossible quota returned empty report.");
            checks++;

            Object.DestroyImmediate(host);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "EXPEDITION MULTI-SEED PASS: {0} checks across {1} seeds | {2} unique topologies | score range {3:F3}..{4:F3} | lowD={5:F3} highD={6:F3}",
                checks, seeds.Length, distinctTopologies.Count, minScore, maxScore, lowScore, highScore));
        }

        // Batch: Unity -batchmode -force-d3d11 -screen-width 1280 -screen-height 720 -projectPath <isolated> -executeMethod SneakHouse.EditorTools.ExpeditionValidation.RunPlayModeBatch
        public static void RunPlayModeBatch()
        {
            ValidationSandbox.Require();
            SessionState.SetBool(Prefix + "active", true);
            SessionState.SetInt(Prefix + "checks", 0);
            SessionState.SetInt(Prefix + "step", 0);
            SessionState.SetInt(Prefix + "settle", 3);
            SessionState.SetFloat(Prefix + "deadline", (float)EditorApplication.timeSinceStartup + 240);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static bool Active => SessionState.GetBool(Prefix + "active", false);

        private static void PlayModeChanged(PlayModeStateChange state)
        {
            if (!Active) return;
            if (state == PlayModeStateChange.EnteredPlayMode) SessionState.SetInt(Prefix + "settle", 3);
            if (state == PlayModeStateChange.EnteredEditMode && !exiting)
                Fail(new Exception("Play Mode exited before ExpeditionValidation finished."));
        }

        private static void Update()
        {
            if (!Active || exiting) return;
            try
            {
                if (EditorApplication.timeSinceStartup > SessionState.GetFloat(Prefix + "deadline", 0))
                    throw new TimeoutException("ExpeditionValidation timed out.");
                if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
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
                    Check(game.Phase == GameSession.ScreenState.MainMenu, "Starts on MainMenu");
                    Check(game.Expedition == null, "MainMenu has no active expedition");
                    Check(GameObject.Find("Menu PCG Showcase") != null, "MainMenu shows new PCG showcase");
                    RuntimeNavigation nav = game.GetComponent<RuntimeNavigation>();
                    Check(nav != null && nav.geometry != null && !nav.geometry.gameObject.activeInHierarchy,
                        "MainMenu hides old authored house geometry");
                    Capture("menu-pcg-showcase.png");
                    SetStep(10);
                    Check(game.StartExpedition(), "Endless Expedition launches from MainMenu");
                    break;
                case 10:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    SetStep(11);
                    game.CycleBriefingDifficulty();
                    break;
                case 11:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition.Day == 1 && game.MissionReady &&
                        Mathf.Approximately(game.Expedition.TargetDifficulty, .15f), "Low preset regenerates the Day 1 layout");
                    SessionState.SetFloat(Prefix + "lowArrival", game.Expedition.NextSpawnAt.Value);
                    SetStep(12);
                    game.CycleBriefingDifficulty();
                    break;
                case 12:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition.Day == 1 && game.MissionReady &&
                        Mathf.Approximately(game.Expedition.TargetDifficulty, .85f) &&
                        game.Expedition.NextSpawnAt is float arrival &&
                        arrival < SessionState.GetFloat(Prefix + "lowArrival", 0),
                        "High preset reloads the layout and schedules an earlier first arrival");
                    SetStep(1);
                    game.CycleBriefingDifficulty();
                    break;
                case 1:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition != null && game.Expedition.Layout != null && game.MissionReady,
                        "Expedition layout ready");
                    SessionState.SetString(Prefix + "topo1", game.Expedition.Layout.Topology);
                    Capture("expedition-briefing.png");
                    game.BeginMission();
                    Check(game.Phase == GameSession.ScreenState.Playing, "Expedition enters Playing");
                    SetStep(2);
                    break;
                case 2:
                    game.player.View.AdvanceView(5f);
                    Capture("expedition-entrance.png");
                    CaptureEstateCollections(game.Expedition.Layout);
                    CheckNearSpawnDeferral(game);
                    TestExpeditionLoop(game);
                    // Exit below quota -> fail and reset to Day 1 on Restart.
                    game.player.Teleport(game.Expedition.Layout.Exit + Vector3.up * .03f);
                    Check(game.Expedition.AtExit, "Player at exit porch");
                    Check(game.Expedition.TryInteract(), "First exit press requests confirmation");
                    Check(game.Expedition.ConfirmingExit, "Confirmation flag set");
                    Check(game.Expedition.TryInteract(), "Second exit press resolves run");
                    Check(game.Finished && !game.Won && game.Phase == GameSession.ScreenState.Results,
                        "Exiting below quota fails expedition");
                    SetStep(3);
                    game.Restart();
                    break;
                case 3:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition != null && game.Expedition.Layout != null, "Retry expedition generated");
                    Check(game.Expedition.Day == 1, "Failed run keeps endless at Day 1");
                    Check(game.Expedition.Layout.Topology != SessionState.GetString(Prefix + "topo1", ""),
                        "Retry chooses a different topology");
                    game.BeginMission();
                    CollectQuotaAndExtract(game);
                    Check(game.Finished && game.Won && game.Phase == GameSession.ScreenState.Results,
                        "Exiting >= quota wins Day 1");
                    SetStep(4);
                    game.Restart();
                    break;
                case 4:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition != null && game.Expedition.Layout != null, "Day 2 expedition generated");
                    Check(game.Expedition.Day == 2 && game.Expedition.Quota > ExpeditionRules.Quota(1),
                        "Winning Day 1 advances to Day 2 with higher quota");
                    game.BeginMission();
                    game.player.Teleport(game.Expedition.Layout.Exit + Vector3.up * .03f);
                    Check(game.Expedition.TryInteract() && game.Expedition.TryInteract() && game.Finished && !game.Won,
                        "Day 2 under-quota extraction loses the expedition");
                    SetStep(7);
                    game.Restart();
                    break;
                case 7:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition.Day == 1, "Losing after Day 1 really resets to Day 1");
                    SetStep(5);
                    game.ShowMainMenu();
                    break;
                case 5:
                    if (game.Phase != GameSession.ScreenState.MainMenu) return;
                    Check(GameObject.Find("Menu PCG Showcase") != null, "Returning to MainMenu restores PCG showcase");
                    SetStep(6);
                    Check(game.StartLevel(1), "Campaign Level 1 still launches");
                    break;
                case 6:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition == null, "Campaign Level 1 loads authored briefing");
                    Check(game.MissionReady && game.GetComponent<InteriorLayout>().Validated,
                        "Campaign Level 1 routes remain valid");
                    Finish();
                    break;
            }
        }

        private static void CheckNearSpawnDeferral(GameSession game)
        {
            ModularExpedition run = game.Expedition;
            var points = (List<Vector3>)typeof(ModularExpedition).GetField("enemyPoints", Members).GetValue(run);
            Vector3[] original = points.ToArray();
            Vector3 playerStart = game.player.transform.position;
            float due = run.NextSpawnAt.Value, originalElapsed = game.Elapsed;
            var elapsed = typeof(GameSession).GetProperty(nameof(GameSession.Elapsed), Members);
            game.player.Teleport(original[0]);
            for (int i = 0; i < points.Count; i++) points[i] = original[0];
            elapsed.SetValue(game, due);
            run.Tick(0f, false);
            Check(run.ActiveEnemies == 0 && run.NextSpawnAt > due && run.SpawnLog.Contains($"dist={points.Count}"),
                "Wave skips the too-close candidates and defers when no safe spawn exists");
            for (int i = 0; i < points.Count; i++) points[i] = original[i];
            elapsed.SetValue(game, originalElapsed);
            game.player.Teleport(playerStart);
        }

        private static void CaptureEstateCollections(ModularLayout layout)
        {
            Transform collections = layout.View.transform.Find("Estate collections");
            Camera camera = Camera.main;
            if (collections == null || camera == null) return;
            Vector3 position = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            var captured = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                foreach (Transform nook in collections)
                {
                    Transform mount = nook.Find("Estate wall collection");
                    if (mount == null || mount.childCount == 0) continue;
                    string family = mount.GetChild(0).name;
                    if (!captured.Add(family)) continue;
                    Vector3 offset = mount.right * 2.05f + mount.forward * .35f;
                    camera.transform.SetPositionAndRotation(mount.position + offset, Quaternion.LookRotation(-offset));
                    Capture("expedition-" + family.ToLowerInvariant().Replace(' ', '-') + ".png");
                }
            }
            finally { camera.transform.SetPositionAndRotation(position, rotation); }
        }

        private static void TestExpeditionLoop(GameSession game)
        {
            var pickups = (List<ModularPickup>)typeof(ModularExpedition)
                .GetField("pickups", Members).GetValue(game.Expedition);
            int taken = 0;
            ModularPickup firstLoot = null;
            ModularPickup fifthLoot = null;
            foreach (ModularPickup item in pickups)
            {
                if (item.Value <= 0) continue;
                game.player.Teleport(item.Root.transform.position);
                if (taken < 4)
                {
                    if (firstLoot == null) firstLoot = item;
                    Check(game.Expedition.TryInteract(), $"Pickup relic #{taken + 1} succeeds");
                    taken++;
                }
                else
                {
                    fifthLoot = item;
                    break;
                }
            }
            Check(taken == 4 && game.Expedition.CarriedValue > 0, "Filled all 4 inventory slots");
            if (fifthLoot != null)
            {
                game.player.Teleport(fifthLoot.Root.transform.position);
                Check(!game.Expedition.TryInteract(), "5th relic rejected when 4 slots full");
            }
            int valueBeforeDrop = game.Expedition.CarriedValue;
            game.Expedition.SelectSlot(0);
            Vector3 roomCenter = game.Expedition.Layout.View.RoomCenter(0);
            game.player.transform.SetPositionAndRotation(roomCenter, Quaternion.identity);
            Check(game.Expedition.DropSelected(), "Manual drop of slot 1 succeeds in clear space");
            Check(game.Expedition.CarriedValue == valueBeforeDrop - firstLoot.Value,
                "Drop reduces CarriedValue accurately");
            // Pick back up, then drop all so below-quota test fails cleanly.
            game.player.Teleport(firstLoot.Root.transform.position);
            Check(game.Expedition.TryInteract(), "Dropped relic can be picked back up");
            Check(game.Expedition.CarriedValue == valueBeforeDrop, "Re-pickup restores exact value");
            if (game.player.View != null) game.player.View.AdvanceView(5f);
            Capture("expedition-room.png");
            for (int s = 0; s < 4; s++)
            {
                game.Expedition.SelectSlot(s);
                game.player.transform.SetPositionAndRotation(roomCenter, Quaternion.Euler(0f, s * 90f, 0f));
                Check(game.Expedition.DropSelected(), $"Drop slot {s + 1} succeeds");
            }
            Check(game.Expedition.CarriedValue < game.Expedition.Quota, "Dropped value falls below quota");
        }

        private static void CollectQuotaAndExtract(GameSession game)
        {
            var pickups = (List<ModularPickup>)typeof(ModularExpedition)
                .GetField("pickups", Members).GetValue(game.Expedition);
            var loot = new List<ModularPickup>();
            foreach (ModularPickup item in pickups)
                if (item.Value > 0) loot.Add(item);
            loot.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < 4 && i < loot.Count; i++)
            {
                game.player.Teleport(loot[i].Root.transform.position);
                Check(game.Expedition.TryInteract(), $"Collect top relic #{i + 1}");
            }
            Check(game.Expedition.CarriedValue >= game.Expedition.Quota, "Top 4 relics meet quota");
            game.player.Teleport(game.Expedition.Layout.Exit + Vector3.up * .03f);
            Check(game.Expedition.TryInteract() && game.Expedition.TryInteract(), "Confirm extraction at porch");
        }

        private static void Capture(string fileName)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            var rt = new RenderTexture(1280, 720, 24);
            RenderTexture prevCam = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevCam;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            Directory.CreateDirectory("Tests/screenshots");
            File.WriteAllBytes(Path.Combine("Tests/screenshots", fileName), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        private static void SetStep(int step)
        {
            SessionState.SetInt(Prefix + "step", step);
            SessionState.SetInt(Prefix + "settle", 3);
        }

        private static void Check(bool condition, string message)
        {
            SessionState.SetInt(Prefix + "checks", SessionState.GetInt(Prefix + "checks", 0) + 1);
            if (!condition) throw new Exception("Expedition assertion failed: " + message);
        }

        private static void LogReceived(string condition, string stackTrace, LogType type)
        {
            if (Active && stackTrace.Contains("UnityEditor.Search.SearchDatabase") &&
                stackTrace.Contains("UnityEditor.Search.SearchInit"))
                return;
            if (Active && EditorApplication.isPlaying && !exiting &&
                (type == LogType.Error || type == LogType.Exception || type == LogType.Assert))
                Fail(new Exception($"Unity runtime error: {condition}\n{stackTrace}"));
        }

        private static void Fail(Exception ex)
        {
            if (exiting) return;
            exiting = true;
            SessionState.SetBool(Prefix + "active", false);
            Debug.LogError("EXPEDITION VALIDATION FAILED: " + ex);
            EditorApplication.Exit(1);
        }

        private static void Finish()
        {
            exiting = true;
            SessionState.SetBool(Prefix + "active", false);
            Debug.Log("EXPEDITION PLAYMODE PASS: " + SessionState.GetInt(Prefix + "checks", 0) + " assertions.");
            EditorApplication.Exit(0);
        }
    }
}
