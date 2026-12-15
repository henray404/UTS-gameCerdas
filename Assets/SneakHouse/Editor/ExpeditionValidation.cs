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
            int bends = 0, loops = 0, shifted = 0;
            var timings = new List<double>();
            var timer = new System.Diagnostics.Stopwatch();

            for (int i = 0; i < seeds.Length; i++)
            {
                int seed = seeds[i];
                int day = days[i % days.Length];
                int rooms = ExpeditionRules.RoomCount(day);
                int quota = ExpeditionRules.Quota(day);
                float difficulty = ExpeditionRules.Difficulty(day);

                timer.Restart();
                if (!ModularLayout.TryGenerate(host.transform, art, seed, rooms, difficulty, quota, null,
                    out ModularLayout layout, out string report))
                    throw new InvalidOperationException($"Seed {seed} (Day {day}) failed: {report}");
                timer.Stop();
                timings.Add(timer.Elapsed.TotalMilliseconds);
                checks++;
                try
                {
                    if (layout.Placements.Count == 0 || layout.Hiding.Length == 0 || layout.Metrics.RouteLength <= 0f)
                        throw new InvalidOperationException($"Seed {seed} produced incomplete layout data.");
                    distinctTopologies.Add(layout.Topology);
                    float score = layout.Score;
                    CheckFloorPlan(layout.View, ref bends, ref loops, ref shifted);
                    var stories = layout.View.transform.Find("Generated Modular Grid/Estate Stories");
                    if (!stories || stories.childCount != 5 || stories.GetComponentInChildren<Collider>() != null)
                        throw new InvalidOperationException($"Seed {seed}: expected five nonblocking tableaux, found {stories?.childCount}.");
                    AnnexCheck.Run(layout.View);
                    checks++;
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
                            seed, day, difficulty, score));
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
            int lowHouse = lowD.View.GeneratedSeed;
            string lowTopology = lowD.Topology;
            lowD.Dispose();
            // A replay pins the winner: another D and another "previous day" must still build the same house.
            int slot = ExpeditionLoop.HouseSlot(42, lowHouse);
            if (slot == 0) throw new InvalidOperationException($"Winner {lowHouse} is not in the pool of seed 42.");
            if (!ModularLayout.TryGenerate(host.transform, art, 42, 12, 0.90f, 96, lowTopology, out ModularLayout replay,
                out string replayReport, slot))
                throw new InvalidOperationException("Pinned replay failed: " + replayReport);
            bool same = replay.View.GeneratedSeed == lowHouse && replay.Topology == lowTopology;
            replay.Dispose();
            if (!same) throw new InvalidOperationException("Pinned replay of seed 42 built another house.");
            checks++;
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

            if (bends == 0 || loops == 0 || shifted == 0)
                throw new InvalidOperationException("No variation in gallery shape, circuit, or door alignment.");
            timings.Sort();
            Debug.Log($"EXPEDITION PLAN: {seeds.Length} layouts, {bends} bent galleries, {loops} with alternate routes, " +
                $"{shifted} with offset doors, generation median {timings[timings.Count / 2]:F1} ms in Editor.");
            Object.DestroyImmediate(host);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "EXPEDITION MULTI-SEED PASS: {0} checks across {1} seeds | {2} unique topologies | score range {3:F3}..{4:F3} | lowD={5:F3} highD={6:F3}",
                checks, seeds.Length, distinctTopologies.Count, minScore, maxScore, lowScore, highScore));
        }

        private static void CheckFloorPlan(ModularGridView view, ref int bends, ref int loops, ref int shifted)
        {
            int edges = 0;
            bool offset = false, varied = false;
            for (int i = 0; i < view.Cells.Count; i++)
            {
                var c = view.Cells[i];
                Rect room = view.RoomRect(i);
                varied |= !Mathf.Approximately(room.width, room.height);
                for (int j = 0; j < i; j++)
                    if (view.RoomRect(j).Overlaps(room))
                        throw new InvalidOperationException($"Overlapping rooms: {i} and {j}.");
                int continuous = 0;
                for (int d = 0; d < 4; d++)
                {
                    if (view.IsAnnexEntrance(i, d)) continue;
                    var door = view.Door(i, d);
                    bool open = (c.Openings & (1 << d)) != 0 || (i == 0 && d == 2);
                    if (open != (door.Width > 0f)) throw new InvalidOperationException($"Portal mismatch: {i}/{d}.");
                    if (!open) continue;
                    if (door.Continuous) continuous++;
                    if (d >= 2) continue;
                    edges++;
                    int j = 0;
                    while (view.Cells[j].X != c.X + d || view.Cells[j].Z != c.Z + 1 - d) j++;
                    var other = view.Door(j, d + 2);
                    if (other.Center != door.Center || other.Width != door.Width || other.Continuous != door.Continuous)
                        throw new InvalidOperationException($"One-way threshold between {i} and {j}.");
                    float delta = d == 0 ? door.Center.x - room.center.x : door.Center.z - room.center.y;
                    if (Mathf.Abs(delta) + door.Width / 2f > (d == 0 ? room.width : room.height) / 2f + .001f)
                        throw new InvalidOperationException($"Door extends outside room {i}.");
                    offset |= Mathf.Abs(delta) > .1f;
                }
                if (continuous == 2) bends++;
            }
            if (!varied) throw new InvalidOperationException("Selected house contains only square rooms.");
            if (edges >= view.Cells.Count) loops++;
            if (offset) shifted++;
        }

        // Batch: Unity -batchmode -force-d3d11 -screen-width 1280 -screen-height 720 -projectPath <isolated> -executeMethod SneakHouse.EditorTools.ExpeditionValidation.RunPlayModeBatch
        public static void RunPlayModeBatch()
        {
            ValidationSandbox.Require();
            // Like AdaptiveValidation: the sandbox project has its own PlayerPrefs (company/product), and each run
            // starts from an empty profile there, so a run that failed mid-expedition (InRun = 1, DDA history,
            // a pending day) cannot change the next run's checks. The developer's real profile is never touched.
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            if (!TelemetryLog.DeleteAllLocalData()) throw new IOException("Could not clear validation telemetry.");
            AdaptiveDdaController.ResetAllData();
            AdaptiveDdaController.SetDdaEnabled(true);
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
                    Check(Object.FindAnyObjectByType<ModularGridView>() == null, "The title does not construct an unused house");
                    RuntimeNavigation nav = game.GetComponent<RuntimeNavigation>();
                    Check(nav != null && nav.geometry != null && !nav.geometry.gameObject.activeInHierarchy,
                        "MainMenu hides old authored house geometry");
                    SetStep(10);
                    Check(game.StartExpedition(), "Endless Expedition launches from MainMenu");
                    break;
                case 10:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.MissionReady && game.Expedition.HouseSlot > 0, "Day 1 house knows its pool slot");
                    SessionState.SetInt(Prefix + "house", game.Expedition.Layout.View.GeneratedSeed);
                    SessionState.SetString(Prefix + "houseTopo", game.Expedition.Layout.Topology);
                    Check(HouseProgress.Stats.ContinueSeed == game.Expedition.Seed &&
                        HouseProgress.Stats.ContinueHouse == game.Expedition.HouseSlot,
                        "A new house is reserved with its winning candidate before the player enters");
                    SetStep(11);
                    game.CycleBriefingDifficulty();
                    break;
                case 11:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    // F3 Low forces D 0.15; the layout target follows EndlessDifficulty (day curve + gain * (D - .5)).
                    Check(game.Expedition.Day == 1 && game.MissionReady &&
                        Mathf.Approximately(game.Expedition.TargetDifficulty, EndlessDifficulty.LayoutTarget(1, .15f, true)),
                        "Low preset regenerates the Day 1 layout");
                    CheckSameHouse(game, "Low preset rebuilds the same house");
                    SessionState.SetFloat(Prefix + "lowArrival", game.Expedition.NextSpawnAt.Value);
                    SetStep(12);
                    game.CycleBriefingDifficulty();
                    break;
                case 12:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition.Day == 1 && game.MissionReady &&
                        Mathf.Approximately(game.Expedition.TargetDifficulty, EndlessDifficulty.LayoutTarget(1, .85f, true)) &&
                        game.Expedition.NextSpawnAt is float arrival &&
                        arrival < SessionState.GetFloat(Prefix + "lowArrival", 0),
                        "High preset reloads the layout and schedules an earlier first arrival");
                    CheckSameHouse(game, "High preset rebuilds the same house");
                    SetStep(1);
                    game.CycleBriefingDifficulty();
                    break;
                case 1:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition != null && game.Expedition.Layout != null && game.MissionReady,
                        "Expedition layout ready");
                    CheckSameHouse(game, "Back on Auto, the same house again");
                    Check(game.Expedition.Threats.Count == 1, "Day 1 introduces exactly one monster");
                    SessionState.SetString(Prefix + "topo1", game.Expedition.Layout.Topology);
                    Capture("expedition-briefing.png");
                    game.BeginMission();
                    Check(game.Phase == GameSession.ScreenState.Playing, "Expedition enters Playing");
                    SetStep(13);
                    break;
                case 13:
                    Check(game.Expedition.AtExit, "Player remains on the porch after the first movement frames");
                    var voice = game.transform.Find("Estate landmark voice")?.GetComponent<AudioSource>();
                    Check(voice != null && voice.spatialBlend == 1f, "Spatial estate voice created");
                    if (voice.clip == null && game.Elapsed < 3f) return;
                    Check(voice.clip != null && voice.clip.name == "estate-iron-wind",
                        "Porch cue selected at the actual entrance");
                    game.TogglePause();
                    SetStep(14);
                    break;
                case 14:
                    Check(game.Paused && !game.transform.Find("Estate landmark voice").GetComponent<AudioSource>().isPlaying,
                        "No landmark sound continues on pause");
                    game.TogglePause();
                    SetStep(2);
                    break;
                case 2:
                    game.player.View.AdvanceView(5f);
                    Capture("expedition-entrance.png");
                    Debug.Log($"PROFILE: entrance frame {UnityStats.drawCalls} draws, {UnityStats.triangles} triangles (Editor)");
                    CaptureGallery(game.Expedition.Layout);
                    CaptureEstateCollections(game.Expedition.Layout);
                    CheckWings(game.Expedition.Layout.View);
                    CheckNearSpawnDeferral(game);
                    TestExpeditionLoop(game);
                    // Exit below quota -> retreat: the run ends alive, the same day and house repeat.
                    game.player.Teleport(game.Expedition.Layout.Exit + Vector3.up * .03f);
                    Check(game.Expedition.AtExit, "Player at exit porch");
                    Check(game.Expedition.TryInteract(), "First exit press requests confirmation");
                    Check(game.Expedition.ConfirmingExit, "Confirmation flag set");
                    typeof(GameSession).GetProperty(nameof(GameSession.Elapsed), Members).SetValue(game, game.Elapsed + 5f);
                    Check(!game.Expedition.ConfirmingExit && game.Expedition.TryInteract() && !game.Finished,
                        "An expired exit prompt cannot lose the run on the next press");
                    SetStep(15);
                    break;
                case 15:
                    Check(game.Expedition.TryInteract(), "Second exit press resolves run");
                    Check(game.Finished && !game.Won && game.Phase == GameSession.ScreenState.Results &&
                        game.Expedition.Outcome == RunOutcome.Retreated, "Exiting below quota is a retreat, not a win");
                    SessionState.SetInt(Prefix + "seed1", game.Expedition.Seed);
                    Check(HouseProgress.Stats.ContinueSeed == game.Expedition.Seed &&
                        HouseProgress.Stats.ContinueHouse == game.Expedition.HouseSlot,
                        "A retreat saves the seed with the house that was played");
                    SetStep(3);
                    game.Restart();
                    break;
                case 3:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition != null && game.Expedition.Layout != null, "Retry expedition generated");
                    Check(game.Expedition.Day == 1, "Retreat repeats Day 1");
                    Check(game.Expedition.Seed == SessionState.GetInt(Prefix + "seed1", 0),
                        "Retreat replays the same house seed (no free reroll)");
                    CheckSameHouse(game, "Retreat rebuilds the very same house, whatever D did after the retreat");
                    SetStep(16);
                    game.CycleBriefingDifficulty();
                    break;
                case 16:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.PracticeRun, "F3 starts a forced-difficulty practice run");
                    int runs = HouseProgress.Stats.Runs, marks = HouseProgress.Credits;
                    int profileRuns = TelemetryLog.CurrentProfile.MissionCount;
                    int ddaRuns = AdaptiveDdaController.MissionCount;
                    long csvBytes = File.Exists(TelemetryLog.MissionsCsvPath) ? new FileInfo(TelemetryLog.MissionsCsvPath).Length : 0;
                    game.BeginMission();
                    Check(HouseProgress.Stats.InRun == 0, "Closing during practice cannot leave an abandon marker");
                    CollectQuotaAndExtract(game);
                    Check(HouseProgress.Stats.Runs == runs && HouseProgress.Credits == marks && HouseProgress.Stats.ContinueDay == 1,
                        "Practice extraction does not move the streak or pay marks");
                    Check(TelemetryLog.CurrentProfile.MissionCount == profileRuns && AdaptiveDdaController.MissionCount == ddaRuns,
                        "Practice does not train the player profile or difficulty");
                    long afterBytes = File.Exists(TelemetryLog.MissionsCsvPath) ? new FileInfo(TelemetryLog.MissionsCsvPath).Length : 0;
                    Check(afterBytes == csvBytes, "Practice writes no mission telemetry");
                    SetStep(17);
                    game.Restart();
                    break;
                case 17:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(AdaptiveDdaController.OverrideMode == DdaOverrideMode.Auto && !game.PracticeRun && game.Expedition.Day == 1,
                        "Back from practice returns to the saved day in Auto");
                    CheckSameHouse(game, "Back from practice restores the saved house");
                    game.BeginMission();
                    Check(game.PerformanceTracker.Retries == 1, "One real retry after a retreat, even across F3 and practice");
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
                    Check(game.Expedition.Threats.Count >= 1 && game.Expedition.Threats.Count <= 2, "Day 2 has at most two monsters");
                    game.BeginMission();
                    CheckWalkingCast(game);
                    CheckArchiveRites(game);
                    game.player.Teleport(game.Expedition.Layout.Exit + Vector3.up * .03f);
                    Check(game.Expedition.TryInteract() && game.Expedition.TryInteract() && game.Finished && !game.Won,
                        "Day 2 under-quota exit ends the run without a win");
                    SetStep(7);
                    game.Restart();
                    break;
                case 7:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition.Day == 2, "Retreat on Day 2 repeats Day 2");
                    game.BeginMission();
                    game.Catch(null);
                    Check(game.Finished && !game.Won && game.Expedition.Outcome == RunOutcome.Died, "A catch is a death");
                    SetStep(8);
                    game.Restart();
                    break;
                case 8:
                    if (game.Phase != GameSession.ScreenState.Briefing) return;
                    Check(game.Expedition.Day == 1, "Death after Day 1 really resets to Day 1");
                    game.BeginMission();
                    typeof(GameSession).GetProperty(nameof(GameSession.Elapsed), Members).SetValue(game, 9f);
                    typeof(GameSession).GetMethod("OnApplicationQuit", Members).Invoke(game, null);
                    Check(HouseProgress.Stats.InRunSeconds == 9, "A native quit checkpoints the current run time before recovery");
                    game.TogglePause();
                    SetStep(5);
                    game.ShowMainMenu();
                    Check(HouseProgress.Stats.ContinueDay == 1 && HouseProgress.Stats.InRun == 0,
                        "Leaving from pause is recorded as abandoned before the menu loads");
                    break;
                case 5:
                    if (game.Phase != GameSession.ScreenState.MainMenu) return;
                    Check(Object.FindAnyObjectByType<ModularGridView>() == null, "Returning to title releases the previous house");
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

        // Same candidate and topology as the house recorded at step 10 (pinned through ExpeditionLoop.HouseSlot).
        private static void CheckSameHouse(GameSession game, string label)
        {
            Check(game.Expedition.Layout != null &&
                game.Expedition.Layout.View.GeneratedSeed == SessionState.GetInt(Prefix + "house", 0) &&
                game.Expedition.Layout.Topology == SessionState.GetString(Prefix + "houseTopo", ""), label);
        }

        // Blender can round-trip a mesh in metres or centimetres. Unity must animate it on the original rig.
        private static void CheckWalkingCast(GameSession game)
        {
            var mesh = new Mesh();
            foreach (var member in game.GetComponent<GuardEncounter>().roster)
            {
                var visual = Object.Instantiate(member.visualPrefab);
                visual.transform.position = Vector3.zero;
                var actor = visual.GetComponent<Animator>();
                HouseCast.Dress(actor, HouseCast.Model(HouseCast.Kind(MonsterSkin.NameFor(member.displayName))));
                actor.Play("Walk", 0, .35f);
                actor.Update(0);
                var renderer = actor.GetComponentInChildren<SkinnedMeshRenderer>();
                renderer.BakeMesh(mesh);
                Bounds bounds = new Bounds();
                Vector3[] vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    // BakeMesh already includes actor and FBX scale. Only rotate into the scene axes.
                    Vector3 point = renderer.transform.rotation * vertices[i];
                    if (i == 0) bounds.center = point;
                    else bounds.Encapsulate(point);
                }
                Vector3 size = bounds.size;
                Check(size.x > .38f && size.x < 2.7f && size.y > 1.15f && size.y < 2.6f && size.z > .24f && size.z < 1.9f,
                    $"Walking {member.displayName} retains human-scale volume: {size}");
                Object.DestroyImmediate(visual);
            }
            Object.DestroyImmediate(mesh);
        }

        private static void CheckArchiveRites(GameSession game)
        {
            var run = game.Expedition;
            Transform annex = run.Layout.View.Annex;
            Vector3 memorial = annex.TransformPoint(ModularAnnex.RoomCenter + Vector3.forward);
            Check(!run.ObjectiveComplete && run.ActionPrompt == null, "No remote rite at the porch");
            game.player.Teleport(memorial);
            Check(run.ActionPrompt != null && run.TryInteract() && run.ObjectiveComplete && !run.CanExtract,
                "Toll completes once without bypassing the quota");
            Check(run.ActionPrompt == null, "Bell cannot be rung repeatedly");
            var vigil = new ArchiveRite(game, annex, 3);
            vigil.Tick(2, false);
            vigil.Tick(1, true);
            vigil.Tick(2, false);
            Check(!vigil.Complete, "Light interrupts a dark vigil");
            vigil.Tick(1.1f, false);
            Check(vigil.Complete, "Three uninterrupted dark seconds complete the vigil");
            var seal = new ArchiveRite(game, annex, 4);
            Check(!seal.Interact(), "Cannot skip the upper landing");
            game.player.Teleport(annex.TransformPoint(new Vector3(0, ModularAnnex.UpperFloor, 7.6f)));
            Check(seal.Interact() && !seal.Complete && !seal.Interact(), "Seal needs two distinct locations");
            game.player.Teleport(memorial);
            Check(seal.Interact() && seal.Complete, "Seal resolves at the memorial");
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

        private static void CheckWings(ModularGridView view)
        {
            AnnexCheck.Run(view);
            var player = GameSession.Instance.player;
            Vector3 start = player.transform.position;
            Transform annex = view.Annex;
            player.Teleport(annex.TransformPoint(new Vector3(0, .04f, .55f)));
            for (int direction = 1; direction >= -1; direction -= 2)
            {
                for (int frame = 0; frame < 600; frame++)
                {
                    Vector3 local = annex.InverseTransformPoint(player.transform.position);
                    if (direction > 0 ? local.z >= ModularAnnex.RoomCenter.z : local.z <= .65f) break;
                    player.Move(annex.forward * direction, false, false, 1f / 60);
                }
                Vector3 result = annex.InverseTransformPoint(player.transform.position);
                Check(direction > 0 ? result.z >= ModularAnnex.RoomCenter.z && result.y > 3 :
                    result.z <= .65f && result.y < .3f, $"Player crosses archive stairs {direction}: {result}");
            }
            player.Teleport(start);
            var cam = Camera.main.transform;
            Vector3 eye = cam.position;
            Quaternion rotation = cam.rotation;
            void ArchiveShot(string label, Vector3 position, Vector3 forward)
            {
                cam.SetPositionAndRotation(annex.TransformPoint(position), Quaternion.LookRotation(annex.TransformDirection(forward)));
                Capture("expedition-" + label + ".png");
            }
            ArchiveShot("stairs", new Vector3(0,1.56f,.5f), new Vector3(0,.26f,1));
            ArchiveShot("balcony", new Vector3(-.58f,4.71f,7.35f), new Vector3(.19f,0,1));
            ArchiveShot("archive", new Vector3(1.2f,4.71f,12.05f), new Vector3(-.65f,-.08f,1));
            var stories = view.transform.Find("Generated Modular Grid/Estate Stories");
            Check(stories != null && stories.childCount > 0, "Furnished estate wings");
            foreach (Transform story in stories)
            {
                cam.position = story.position + story.rotation * new Vector3(0, 1.42f, 2.65f);
                cam.LookAt(story.TransformPoint(new Vector3(0, 1.05f, .23f)));
                Capture("expedition-" + story.name.Replace(' ', '-') + ".png");
            }
            var passage = view.GetComponentInChildren<RelicPassage>();
            if (passage != null)
            {
                cam.position = passage.transform.TransformPoint(new Vector3(0, 1.5f, 2.1f));
                cam.LookAt(passage.transform.position + Vector3.up);
                Capture("expedition-seal.png");
                Check(!passage.TryUnlock(0) && passage.TryUnlock(1) && !passage.TryUnlock(1),
                    "Relic seal requires loot and opens only once");
            }
            var haunts = view.GetComponent<ExpeditionHauntings>();
            bool swing = false, shift = false;
            for (int i = 0; i < view.Cells.Count && (!swing || !shift); i++)
            {
                cam.position = view.RoomCenter(i) + Vector3.up * 1.5f;
                for (int angle = 0; angle < 360; angle += 45)
                {
                    cam.rotation = Quaternion.Euler(0, angle, 0);
                    if (!shift) shift = haunts.TryShiftProp(Camera.main, 42);
                    if (swing || !haunts.TrySwingDoor(Camera.main, 42, 0, out _)) continue;
                    swing = true;
                    haunts.AdvanceDoor(.8f);
                    Capture("expedition-haunt.png");
                    haunts.AdvanceDoor(ExpeditionHauntings.DoorSeconds);
                }
            }
            Check(shift && swing, "Off-camera prop shifts and visible hinges available");
            Check(haunts.TryFootstepPath(view.RoomCenter(0), 42, out _, out var stride) &&
                stride.sqrMagnitude > .5f, "False footsteps approach from an adjacent room");
            player.Teleport(view.RoomCenter(0) + Vector3.up * .03f);
            var director = GameSession.Instance.GetComponent<HorrorDirector>();
            Check(director.TryTriggerHaunt(ExpeditionHaunt.Blackout, 42) &&
                !director.TryTriggerHaunt(ExpeditionHaunt.FalseFootsteps, 42), "Blackout blocks overlapping scares");
            player.Teleport(start);
            cam.SetPositionAndRotation(eye, rotation);
            Debug.Log($"WINGS: {stories.childCount} stories, sealed route: {passage != null}");
        }

        private static void CaptureGallery(ModularLayout layout)
        {
            var view = layout.View;
            var camera = Camera.main;
            Vector3 original = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            try
            {
                for (int i = 1; i < view.Cells.Count; i++)
                {
                    Vector3 center = view.RoomCenter(i);
                    Vector3 aim = Vector3.zero;
                    int count = 0;
                    for (int d = 0; d < 4; d++)
                    {
                        var door = view.Door(i, d);
                        if (!door.Continuous) continue;
                        aim += (view.transform.TransformPoint(door.Center) - center).normalized;
                        count++;
                    }
                    if (count < 2) continue;
                    Vector3 stand = center - aim * 1.32f;
                    if (!NavMesh.SamplePosition(stand, out NavMeshHit hit, .85f, NavMesh.AllAreas)) continue;
                    camera.transform.SetPositionAndRotation(hit.position + Vector3.up * 1.55f,
                        Quaternion.LookRotation(aim + Vector3.down * .12f));
                    Capture("expedition-gallery.png");
                    break;
                }
            }
            finally { camera.transform.SetPositionAndRotation(original, rotation); }
        }

        private static void CaptureEstateCollections(ModularLayout layout)
        {
            Transform collections = layout.View.transform.Find("Estate collections");
            Camera camera = Camera.main;
            Check(collections != null && camera != null, "Selected estate collections and capture camera exist");
            Check(collections.GetComponentInChildren<Collider>() == null, "Estate collections do not add navigation or collision geometry");
            Vector3 position = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            var captured = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                foreach (Transform nook in collections)
                {
                    Transform mount = nook.Find("Estate wall collection");
                    if (mount == null || mount.childCount == 0) continue;
                    Transform feature = mount.GetChild(0);
                    Check(feature.GetComponentInChildren<MeshFilter>() != null, "Estate collection has an imported feature: " + feature.name);
                    string family = feature.name;
                    if (!captured.Add(family)) continue;
                    Vector3 offset = mount.right * 2.05f + mount.forward * .35f;
                    camera.transform.SetPositionAndRotation(mount.position + offset, Quaternion.LookRotation(-offset));
                    Capture("expedition-" + family.ToLowerInvariant().Replace(' ', '-') + ".png");
                }
                Check(captured.Count > 0, "Captured selected estate wall collections");

                Transform extraction = collections.Find("Carriage extraction station");
                Check(extraction != null && extraction.Find("Caged carriage lantern")?.GetComponentInChildren<MeshFilter>() != null &&
                    extraction.Find("Carriage dispatch chest")?.GetComponentInChildren<MeshFilter>() != null,
                    "Carriage extraction landmark has detailed lantern and chest meshes");
                Vector3 eye = layout.Exit + extraction.forward * .85f + Vector3.up * 1.55f;
                Vector3 aim = extraction.position + Vector3.up * 1.05f;
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye));
                Capture("expedition-carriage-extraction.png");
            }
            finally { camera.transform.SetPositionAndRotation(position, rotation); }
        }

        private static void TestExpeditionLoop(GameSession game)
        {
            var pickups = (List<ModularPickup>)typeof(ModularExpedition)
                .GetField("pickups", Members).GetValue(game.Expedition);
            ModularGridView grid = game.Expedition.Layout.View;
            Renderer[] renderers = grid.GetComponentsInChildren<Renderer>();
            int roofs = 0;
            foreach (Renderer part in renderers)
            {
                if (part.name != "Ceiling underside") continue;
                Check(part.bounds.size.y < .001f && part.bounds.min.y > grid.transform.position.y + 2.95f,
                    "Ceiling must not buckle into the playable space");
                roofs++;
            }
            Check(roofs == grid.Cells.Count + 1, "Every bay and the porch are roofed");
            Light[] lights = grid.GetComponentsInChildren<Light>();
            int lit = 0;
            foreach (Light source in lights) if (source.enabled && source.intensity > 0) lit++;
            Debug.Log($"EXPEDITION COST: {renderers.Length} renderers, {lit}/{lights.Length} lit fixtures, {pickups.Count} pickups.");
            foreach (ModularPickup pickup in pickups)
            {
                Check(pickup.Root.GetComponentInChildren<Light>() == null &&
                    pickup.Root.GetComponentInChildren<MeshFilter>() != null,
                    "Physical pickup with no realtime light: " + pickup.Label);
            }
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
                    Vector3 here = item.Root.transform.position;
                    Check(game.TryAmbushPoint(here, out Vector3 active) && active == here,
                        "Guard targets a real expedition relic");
                    Check(game.Expedition.TryInteract(), $"Pickup relic #{taken + 1} succeeds");
                    Check(!game.TryAmbushPoint(here, out Vector3 remaining) || remaining != here,
                        "Packed relic is no longer an ambush target");
                    Check(game.Expedition.NextSpawnAt <= game.Elapsed + ExpeditionRules.LootArrivalDelay(game.Expedition.Day),
                        "Early theft advances the first wave");
                    taken++;
                }
                else
                {
                    fifthLoot = item;
                    break;
                }
            }
            Check(taken == 4 && game.Expedition.CarriedValue > 0, "Filled all 4 inventory slots");
            Vector3 roomCenter = grid.RoomCenter(0);
            if (fifthLoot != null)
            {
                // The satchel swap still works when an unusable resource is closer than the relic.
                int before = game.Expedition.CarriedValue;
                ModularPickup pills = pickups.Find(item => item.Kind == EstatePickup.Pills);
                Vector3 pillsHome = pills.Root.transform.position, lootHome = fifthLoot.Root.transform.position;
                pills.Root.transform.position = roomCenter;
                fifthLoot.Root.transform.position = roomCenter + Vector3.forward * .93f;
                game.PerformanceTracker.RestoreSanity();
                game.Expedition.SelectSlot(0);
                game.player.Teleport(roomCenter);
                Check(game.Expedition.TryInteract() && game.Expedition.Slots[0] == fifthLoot && firstLoot.Root.activeSelf &&
                    pills.Root.activeSelf && game.Expedition.CarriedValue == before - firstLoot.Value + fifthLoot.Value,
                    "Closer unusable pills do not block a full-satchel swap");
                pills.Root.transform.position = pillsHome;
                game.player.Teleport(firstLoot.Root.transform.position);
                Check(game.Expedition.TryInteract() && game.Expedition.Slots[0] == firstLoot &&
                    game.Expedition.CarriedValue == before, "Swapping back restores the satchel");
                fifthLoot.Root.transform.position = lootHome;
            }
            int valueBeforeDrop = game.Expedition.CarriedValue;
            game.Expedition.SelectSlot(0);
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
            Check(game.Expedition.TryInteract() && game.Expedition.Outcome == RunOutcome.Extracted,
                "One press extracts once the quota is met");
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
