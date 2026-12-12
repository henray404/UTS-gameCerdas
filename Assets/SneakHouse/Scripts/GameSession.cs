using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using SneakHouse.Pcg;

namespace SneakHouse
{
    [DefaultExecutionOrder(-200)]
    public class GameSession : MonoBehaviour
    {
        public enum ScreenState { MainMenu, Briefing, Playing, Paused, Results, LevelSelect }
        public ScreenState Phase { get; private set; } = ScreenState.MainMenu;
        public static GameSession Instance { get; private set; }
        public static event Action<Vector3, float, string> Noise;
        public static event Action<GuardBrain, Vector3, float> SharedAlert;
        public PlayerMotor player;
        public LootTarget[] targets;
        public GuardBrain[] guards;
        [Range(1, 4)] public int activeGuardCount = 3;
        public Font bodyFont, titleFont;
        [Min(1)] public float targetTime = 240;
        public bool DebugMode { get; private set; }
        public bool DdaDebugVisible { get; private set; }
        public bool Finished { get; private set; }
        public bool Won { get; private set; }
        public bool Paused { get; private set; }
        public int Collected { get; private set; }
        public int AlertReports { get; private set; }
        public string Message { get; private set; } = "Collect all 3 items. Return to the entrance.";
        public float Elapsed { get; private set; }
        public float LastNoiseTime { get; private set; } = -10;
        public int ResultScore { get; private set; }
        public int BestScore { get; private set; }
        public float BestTime { get; private set; }
        public int ObjectivePoints { get; private set; }
        public int StealthPoints { get; private set; }
        public int TimePoints { get; private set; }
        public bool NewRecord { get; private set; }
        public bool NewTimeRecord { get; private set; }
        public float RecordedTime { get; private set; }
        public ScoreProfile Scores { get; private set; }
        public bool PersistRecords { get; set; } = true;
        public const string ProgressKey = "SneakHouse.Campaign.v1.Completed";
        private static int selectedLevel = 1;
        public static CampaignLevel SelectedLevel => CampaignLevels.Get(selectedLevel);
        // Set only by Hunter training/eval runs (which never save records) so they can play any level on a fresh profile.
        public static bool UnlockAll;
        // Set by TelemetryCollectionRunner to log supervised ML bot missions without altering Campaign scores/unlocks.
        public static bool TelemetryCollectionMode;
        // Hunter training/eval only. SoloHunter keeps guards[0] alone; SeedOffset shifts every layout-seed reader together.
        public static bool SoloHunter;
        public static int SeedOffset;
        public static int LayoutSeed => SelectedLevel.LayoutSeed + SeedOffset;
        public CampaignLevel Level => SelectedLevel;
        public int LevelGuardCount => SoloHunter ? 1 : AdaptiveDdaController.EffectiveCampaignGuards(Level.Guards, guards.Length);
        private static int expeditionDay;
        private static string lastExpeditionTopology;
        private static bool lastRunLost;
        internal static bool LoadingExpedition => expeditionDay > 0;
        internal static bool LoadingCampaign => expeditionDay == 0 && (reopenBriefing || reopenLevels);
        internal ModularExpedition Expedition { get; private set; }
        public PlayerPerformanceTracker PerformanceTracker { get; private set; }
        public TelemetryLog Telemetry { get; private set; }
        public ResourceSpawner ResourcesSpawner { get; private set; }
        public RunConfig ActiveRunConfig { get; private set; }
        public DifficultyProfile ActiveDifficulty => ActiveRunConfig != null ? ActiveRunConfig.Difficulty : AdaptiveDdaController.EffectiveProfile;
        private GameObject menuShowcase;
        public CampaignProgress Progress { get; private set; }
        public bool NewlyUnlocked { get; private set; }
        public int RequiredTargetCount => Level.TargetCount;
        public bool MissionReady => Expedition != null ? Expedition.Layout != null : AuthoredMissionReady;
        private bool AuthoredMissionReady => GetComponent<InteriorLayout>() != null && GetComponent<InteriorLayout>().Validated &&
            !GetComponent<InteriorLayout>().UsingFallback && GetComponent<HouseShell>() != null &&
            GetComponent<HouseShell>().VariantIndex == Level.ShellIndex &&
            GetComponent<GuardEncounter>() != null && GetComponent<GuardEncounter>().Validated;
        public string MissionIssue => MissionReady ? "" : "House routes or patrol unavailable. Return to Levels and try again.";
        public int ActiveGuards => Mathf.Clamp(activeGuardCount, 1, guards.Length);
        private static bool reopenBriefing;
        private static bool reopenLevels;
        private float messageUntil;
        internal bool HasNotification => messageUntil > Time.time;
        private int heardCanCount;
        private bool ignoreCan;
        private HorrorDirector horror;
        private GUIStyle title, text, small, button, secondaryButton, marker, interaction;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null; Noise = null; SharedAlert = null;
            reopenBriefing = reopenLevels = false; selectedLevel = 1;
            expeditionDay = 0; lastExpeditionTopology = null; lastRunLost = false;
            UnlockAll = false; TelemetryCollectionMode = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallArgs()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (HunterArgs.Has(args, "-unlock-all") || HunterArgs.Has(args, "-telemetry-collect"))
                UnlockAll = true;
            if (HunterArgs.Has(args, "-telemetry-collect"))
                TelemetryCollectionMode = true;
        }
        private void Awake()
        {
            Instance = this;
            GuardBrain.SharedDecoys.Clear();
            Font.textureRebuilt += OnFontTextureRebuilt;
            Progress = new CampaignProgress(PlayerPrefs.GetInt(ProgressKey, 0));
            Scores = ScoreStore.Load();
            BestScore = Scores.BestScore(Level.Number);
            BestTime = Scores.BestTime(Level.Number);
            PlayerPerformanceTracker.PrepareContext(LoadingExpedition ? "E:" + expeditionDay : "C:" + Level.Number, lastRunLost);
            PerformanceTracker = GetComponent<PlayerPerformanceTracker>() ?? gameObject.AddComponent<PlayerPerformanceTracker>();
            ResourcesSpawner = GetComponent<ResourceSpawner>() ?? gameObject.AddComponent<ResourceSpawner>();
            if (LoadingExpedition)
            {
                Expedition = new ModularExpedition(this, expeditionDay, Guid.NewGuid().GetHashCode(),
                    lastExpeditionTopology);
                if (Expedition.Layout != null) lastExpeditionTopology = Expedition.Layout.Topology;
            }
            else if (LoadingCampaign)
            {
                for (int i = 0; i < guards.Length; i++) guards[i].gameObject.SetActive(i < activeGuardCount);
                if (!HunterDecision.Looping)
                    ResourcesSpawner.SpawnForCampaign(this, AdaptiveDdaController.EffectiveProfile);
            }
            else
                menuShowcase = ModularExpedition.CreateMenuShowcase(this, Guid.NewGuid().GetHashCode());
            ActiveRunConfig = AdaptiveDdaController.BuildRunConfig(this, LoadingExpedition ? expeditionDay : 0);
            int startCans = player != null && player.Distractions != null ? player.Distractions.startingCans : Level.Cans;
            PerformanceTracker.Initialize(this, ActiveRunConfig.Difficulty, Expedition != null, startCans);
            Telemetry = GetComponent<TelemetryLog>() ?? gameObject.AddComponent<TelemetryLog>();
            Telemetry.BeginMission(this, ActiveRunConfig.Mode, ActiveRunConfig.Number);
            HunterDecision.EnsureDdaHunter(this);
            gameObject.AddComponent<MissionFlowUI>();
            horror = gameObject.AddComponent<HorrorDirector>();
            Message = Expedition == null ? "Collect all " + RequiredTargetCount + " items. Return to the entrance."
                : Expedition.Layout == null ? "No valid layout. Reroll or check F2 for details."
                : "Explore, pick your relics, and return to the lantern.";
            SetScreen(reopenLevels ? ScreenState.LevelSelect : reopenBriefing ? ScreenState.Briefing : ScreenState.MainMenu);
            reopenBriefing = reopenLevels = false;
        }
        // Unity objects are configured in place before their Awake and the NavMesh build.
        public void ApplyLevelConfiguration()
        {
            DifficultyProfile profile = AdaptiveDdaController.EffectiveProfile;
            ActiveRunConfig = AdaptiveDdaController.BuildRunConfig(this, 0);
            activeGuardCount = LevelGuardCount; targetTime = Level.ReferenceSeconds;
            for (int i = 0; i < targets.Length; i++) targets[i].gameObject.SetActive(IsRequiredTarget(targets[i]));
            for (int i = 0; i < guards.Length; i++)
            {
                ConfigureGuard(guards[i], Level, profile);
                guards[i].gameObject.SetActive(i < activeGuardCount);
            }
            PlayerDistraction distraction = player.GetComponent<PlayerDistraction>();
            if (distraction != null) distraction.SetStartingCans(Mathf.Max(1, Level.Cans + profile.ExtraCans));
        }
        internal static void ConfigureGuard(GuardBrain guard, CampaignLevel level, DifficultyProfile profile = null)
        {
            float visionMul = profile != null ? profile.VisionMul : 1f;
            float fovMul = profile != null ? profile.FovMul : 1f;
            float searchMul = profile != null ? profile.SearchMul : 1f;
            float suspMul = profile != null ? profile.SuspicionMul : 1f;
            float hearMul = profile != null ? profile.HearingMul : 1f;
            float alertMul = profile != null ? profile.AlertRadiusMul : 1f;
            guard.visionDistance = level.VisionDistance * visionMul;
            guard.fieldOfView = Mathf.Clamp(level.FieldOfView * fovMul, 30f, 180f);
            guard.searchDuration = level.SearchSeconds * searchMul;
            guard.suspicionRate = level.SuspicionRate * suspMul;
            guard.chaseSpeed = level.ChaseSpeed;
            guard.hearingSuspicion = level.HearingSuspicion;
            guard.loseSightSeconds = level.LoseSightSeconds;
            guard.idleMin = level.IdleMin;
            guard.idleMax = level.IdleMax;
            guard.idleChance = level.IdleChance;
            guard.hearingScale = level.HearingScale * hearMul;
            guard.hearingError = level.HearingError;
            guard.alertRadius = level.AlertRadius * alertMul;
            guard.SanityDamage = profile != null ? profile.SanityDamage : 34f;
            guard.AttackCooldown = profile != null ? profile.AttackCooldownSec : 2.5f;
        }
        public int TargetIndex(LootTarget target) => Array.IndexOf(targets, target);
        public bool IsRequiredTarget(LootTarget target)
        {
            int index = TargetIndex(target);
            foreach (int required in Level.TargetIndices) if (required == index) return true;
            return false;
        }
        internal bool TryAmbushPoint(Vector3 from, out Vector3 point)
        {
            if (Expedition != null) return Expedition.TryAmbushPoint(from, out point);
            LootTarget nearest = null;
            float best = float.PositiveInfinity;
            foreach (LootTarget target in targets)
            {
                if (target == null || target.Collected || !target.isActiveAndEnabled || !IsRequiredTarget(target)) continue;
                float distance = (target.transform.position - from).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = target;
            }
            point = nearest != null ? ThiefBot.ApproachOf(nearest, this) : default;
            return nearest != null;
        }
        private void SetScreen(ScreenState screen)
        {
            Phase = screen;
            Paused = screen != ScreenState.Playing;
            Time.timeScale = Paused ? 0 : 1;
        }
        public void ShowBriefing()
        {
            if (Phase == ScreenState.MainMenu) SetScreen(ScreenState.Briefing);
        }
        public void ShowLevelSelect()
        {
            if (Expedition != null) return;
            if (Phase == ScreenState.MainMenu || Phase == ScreenState.Briefing || Phase == ScreenState.LevelSelect)
                SetScreen(ScreenState.LevelSelect);
            else
            {
                reopenLevels = true; reopenBriefing = false;
                Time.timeScale = 1; SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            }
        }
        public bool StartLevel(int number)
        {
            if (Phase == ScreenState.Playing || Phase == ScreenState.Paused || !(Expedition != null || UnlockAll || Progress.IsUnlocked(number))) return false;
            expeditionDay = 0;
            selectedLevel = number; reopenBriefing = true; reopenLevels = false;
            Time.timeScale = 1; SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            return true;
        }
        public bool StartExpedition()
        {
            if (Phase != ScreenState.MainMenu || LoadingExpedition) return false;
            expeditionDay = 1;
            reopenBriefing = true; reopenLevels = false;
            Time.timeScale = 1; SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            return true;
        }
        public void ShowMainMenu()
        {
            if (Expedition != null || menuShowcase == null)
            {
                expeditionDay = 0; reopenBriefing = reopenLevels = false;
                Time.timeScale = 1; SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                return;
            }
            if (Phase == ScreenState.Briefing || Phase == ScreenState.LevelSelect) SetScreen(ScreenState.MainMenu);
            else if (Phase == ScreenState.Playing || Phase == ScreenState.Paused || Phase == ScreenState.Results)
            {
                reopenBriefing = reopenLevels = false; Time.timeScale = 1;
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            }
        }
        public void BeginMission()
        {
            if (Phase == ScreenState.Briefing && (Expedition != null || UnlockAll || Progress.IsUnlocked(Level.Number)) && MissionReady)
            {
                Expedition?.EnterHouse();
                SetScreen(ScreenState.Playing);
            }
        }
        internal void CycleBriefingDifficulty()
        {
            if (Phase != ScreenState.Briefing) return;
            AdaptiveDdaController.CycleOverride();
            Restart();
        }
        public void TogglePause()
        {
            if (Phase == ScreenState.Playing) SetScreen(ScreenState.Paused);
            else if (Phase == ScreenState.Paused) SetScreen(ScreenState.Playing);
        }
        private void Update()
        {
            if ((Phase == ScreenState.Playing || Phase == ScreenState.Paused) && Input.GetKeyDown(KeyCode.F1)) DebugMode = !DebugMode;
            if (Expedition == null && (Phase == ScreenState.Briefing || Phase == ScreenState.Playing || Phase == ScreenState.Paused) && Input.GetKeyDown(KeyCode.F2))
                DdaDebugVisible = !DdaDebugVisible;
            if (Phase == ScreenState.Briefing && Input.GetKeyDown(KeyCode.F3))
            {
                CycleBriefingDifficulty();
                return;
            }
            if (Expedition == null && (Phase == ScreenState.Playing || Phase == ScreenState.Paused || Finished)
                && Input.GetKeyDown(KeyCode.R)) Restart();
            if (Input.GetKeyDown(KeyCode.Escape)) TogglePause();
            if (Phase == ScreenState.Playing)
            {
                Elapsed += Time.deltaTime;
                PerformanceTracker?.Tick(Time.deltaTime, horror != null && horror.FlashlightOn,
                    Expedition != null, Expedition != null && Expedition.AtExit);
                Telemetry?.TickPlayer(player);
                Expedition?.Tick(Time.deltaTime, horror.FlashlightOn);
            }
            if (Expedition != null) Expedition.ReadInput();
            if (messageUntil > 0 && Time.time > messageUntil)
            {
                Message = Expedition != null ? string.Empty
                    : Collected == RequiredTargetCount ? "All relics taken. Get back to the entrance."
                    : "Something is listening. Running makes noise.";
                messageUntil = 0;
            }
        }
        public void Notify(string message) { Message = message; messageUntil = Time.time + 3; }
        public void AddLoot(LootTarget target)
        {
            if (Expedition != null || Phase != ScreenState.Playing || target == null ||
                !IsRequiredTarget(target) || target.Collected) return;
            target.MarkCollected(); Collected++;
            Telemetry?.LogEvent("TargetTaken", target.transform.position, target.Label);
            Notify("Collected: " + target.Label);
        }
        public void EmitNoise(Vector3 point, float radius, string kind)
        {
            heardCanCount = 0;
            LastNoiseTime = Time.time; Noise?.Invoke(point, radius, kind);
            NoisePulse.Show(point, radius);
        }
        // Noise dispatch is synchronous. Only the first guard in earshot records this impact.
        internal bool IgnoreCan(Vector3 point, out int repeatCount)
        {
            if (heardCanCount == 0)
                ignoreCan = GuardBrain.SharedDecoys.RegisterCanAndCheckIgnore(point.x, point.z, Time.time,
                    TelemetryLog.CurrentPolicy, out heardCanCount);
            repeatCount = heardCanCount;
            return ignoreCan;
        }
        public void Broadcast(GuardBrain sender, Vector3 point, float timestamp)
        {
            AlertReports++; SharedAlert?.Invoke(sender, point, timestamp);
        }
        public void End(bool win)
        {
            if (Expedition != null)
            {
                if (!win) EndExpedition(false, "Something caught you in the dark.", true);
                return;
            }
            if (Phase != ScreenState.Playing || (win && (Collected != RequiredTargetCount || !MissionReady))) return;
            Finished = true; Won = win;
            ScoreBreakdown score = ScoreRules.Calculate(win, AlertReports, Elapsed, targetTime);
            ObjectivePoints = score.Objective; StealthPoints = score.Stealth; TimePoints = score.Time;
            ResultScore = score.Total;
            RecordedTime = Mathf.Max(.01f, Elapsed);
            NewRecord = win && ResultScore > BestScore;
            NewTimeRecord = win && (BestTime <= 0 || RecordedTime < BestTime);
            if (win)
            {
                Scores.Record(Level.Number, new ScoreEntry(ResultScore, RecordedTime, AlertReports, DateTime.UtcNow.ToString("yyyy-MM-dd")));
                BestScore = Scores.BestScore(Level.Number);
                BestTime = Scores.BestTime(Level.Number);
                if (PersistRecords) ScoreStore.Save(Scores);
                int before = Progress.HighestUnlocked;
                Progress = Progress.Complete(Level.Number);
                NewlyUnlocked = Progress.HighestUnlocked > before;
                if (PersistRecords) PlayerPrefs.SetInt(ProgressKey, Progress.HighestCompleted);
            }
            if (PersistRecords && win) PlayerPrefs.Save();
            lastRunLost = !win;
            if (win) PlayerPerformanceTracker.ClearRetryOnWin();
            if ((PersistRecords || TelemetryCollectionMode) && !HunterDecision.Looping && PerformanceTracker != null)
            {
                PlayerPerformance perf = PerformanceTracker.BuildSnapshot(win, !win);
                float dBefore = ActiveDifficulty.D;
                AdaptiveDdaController.RecordMissionEnd(perf, Level.Guards, Level.Cans, Level.VisionDistance,
                    1, 1, PersistRecords, PerformanceTracker.RubberBand.LastEvent);
                if (Telemetry != null)
                {
                    Telemetry.LogEvent(win ? "Escaped" : "Caught", player != null ? player.transform.position : Vector3.zero,
                        string.Format("value={0};quota={1};won={2}", perf.LootValue, perf.Quota, win));
                    Telemetry.FinalizeMission(perf, PerformanceTracker, dBefore,
                        AdaptiveDdaController.LastPerformanceScore, AdaptiveDdaController.CurrentSkill, PersistRecords);
                }
            }
            SetScreen(ScreenState.Results);
            Message = win ? "You made it out alive." : "Something caught you in the dark.";
        }
        internal void EndExpedition(bool won, string reason, bool caught = false)
        {
            if (Expedition == null || Phase != ScreenState.Playing) return;
            Finished = true; Won = won;
            Expedition.RecordResult(reason, caught);
            if (PersistRecords && !HunterDecision.Looping && !TelemetryCollectionMode)
                HouseProgress.Finish(Expedition.Day, won, Expedition.CarriedValue - Expedition.Quota);
            lastRunLost = !won;
            if (won) PlayerPerformanceTracker.ClearRetryOnWin();
            if (PersistRecords && !HunterDecision.Looping && PerformanceTracker != null)
            {
                PlayerPerformance perf = PerformanceTracker.BuildSnapshot(won && !caught, caught || !won);
                float dBefore = ActiveDifficulty.D;
                int day = Expedition.Day;
                int baseMonsters = Mathf.Clamp(2 + (day - 1) / 2, 1, DifficultyProfile.MaxMonsters);
                int pressure = Math.Min(day - 1, 5);
                int baseCans = Math.Max(2, 4 - pressure / 2);
                CampaignLevel tuning = CampaignLevels.Get(Mathf.Min(CampaignLevels.Count, day + (day < CampaignLevels.Count ? 1 : 0)));
                AdaptiveDdaController.RecordMissionEnd(perf, baseMonsters, baseCans, tuning.VisionDistance,
                    1, 1, PersistRecords, PerformanceTracker.RubberBand.LastEvent);
                if (Telemetry != null)
                {
                    Telemetry.LogEvent(caught ? "Caught" : "Extracted",
                        player != null ? player.transform.position : Vector3.zero,
                        string.Format("value={0};quota={1};won={2}", perf.LootValue, perf.Quota, won));
                    Telemetry.FinalizeMission(perf, PerformanceTracker, dBefore,
                        AdaptiveDdaController.LastPerformanceScore, AdaptiveDdaController.CurrentSkill, PersistRecords);
                }
            }
            SetScreen(ScreenState.Results);
            Message = reason;
        }
        public void Restart()
        {
            if (Expedition != null && Phase != ScreenState.Briefing)
                expeditionDay = ExpeditionRules.NextDay(Expedition.Day, Finished && Won);
            reopenBriefing = true; reopenLevels = false;
            Time.timeScale = 1; SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
        public void NewContract()
        {
            ShowLevelSelect();
        }
        private void OnFontTextureRebuilt(Font font)
        {
            if ((font == bodyFont || font == titleFont) && font != null && font.material != null && font.material.mainTexture != null)
                font.material.mainTexture.filterMode = FilterMode.Point;
        }
        private void OnEnable()
        {
            if (Progress == null && !LoadingExpedition && !LoadingCampaign)
            {
                Time.timeScale = 1;
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                return;
            }
            if (Instance == null) Instance = this;
        }

        private void OnDestroy()
        {
            Font.textureRebuilt -= OnFontTextureRebuilt;
            Expedition?.Dispose();
            if (menuShowcase != null) Destroy(menuShowcase);
            if (Instance == this) { Instance = null; Time.timeScale = 1; }
        }

        private void DrawTargetMarkers(float w, float h, float scale)
        {
            Camera view = Camera.main;
            if (view == null) return;
            for (int i = 0; i < targets.Length; i++)
            {
                LootTarget target = targets[i];
                if (target == null || target.Collected || !target.gameObject.activeInHierarchy || !IsRequiredTarget(target)) continue;
                Vector3 point = view.WorldToScreenPoint(target.transform.position + Vector3.up * .72f);
                bool behind = point.z <= 0;
                float x = point.x / scale, y = (Screen.height - point.y) / scale;
                if (behind) { x = w - x; y = h - y; }
                int distance = Mathf.RoundToInt(Vector3.Distance(player.transform.position, target.transform.position));
                string label = target.Label + "  " + distance + "m";
                const float halfWidth = 88, halfHeight = 15;
                bool visible = !behind && x >= halfWidth && x <= w - halfWidth &&
                    y >= halfHeight + 120 && y <= h - halfHeight - 86;
                Rect badge;
                if (visible) badge = new Rect(x - halfWidth, y - halfHeight, halfWidth * 2, halfHeight * 2);
                else
                {
                    Vector2 direction = new Vector2(x, y) - new Vector2(w * .5f, h * .5f);
                    if (direction.sqrMagnitude < .001f) direction = Vector2.up;
                    float reach = Mathf.Min((w * .5f - 112) / Mathf.Max(.001f, Mathf.Abs(direction.x)),
                        (h * .5f - 112) / Mathf.Max(.001f, Mathf.Abs(direction.y)));
                    Vector2 edge = new Vector2(w * .5f, h * .5f) + direction * reach;
                    badge = new Rect(edge.x - halfWidth, edge.y - halfHeight, halfWidth * 2, halfHeight * 2);
                }
                Rect(badge, new Color(.02f, .01f, .01f, .7f));
                GUI.Label(badge, label, marker);
            }
        }

        private void EnsureStyles()
        {
            if (text != null) return;
            text = new GUIStyle(GUI.skin.label) { font = bodyFont, fontSize = 22, wordWrap = true };
            foreach (GUIStyleState state in new[] { text.normal, text.hover, text.active, text.focused })
                state.textColor = LowPolyUI.Ink;
            small = new GUIStyle(text) { fontSize = 17 };
            title = new GUIStyle(text) { font = titleFont, fontSize = 37 };
            button = LowPolyUI.ButtonStyle(bodyFont, 23, true);
            secondaryButton = LowPolyUI.ButtonStyle(bodyFont, 23, false);
            marker = new GUIStyle(small) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
            foreach (GUIStyleState state in new[] { marker.normal, marker.hover, marker.active, marker.focused })
                state.textColor = LowPolyUI.Cream;
            interaction = new GUIStyle(marker) { fontSize = 24 };
        }
        private static void Rect(Rect r, Color colour)
        {
            Color old = GUI.color; GUI.color = colour; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = old;
        }
        private void DrawInteraction(Rect area, string label)
        {
            Rect(area, new Color(.02f, .01f, .01f, .85f));
            GUI.Label(area, label, interaction);
        }

        private void OnGUI()
        {
            if (Expedition != null || (Phase != ScreenState.Playing && Phase != ScreenState.Paused)) return;
            EnsureStyles();
            float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
            Matrix4x4 old = GUI.matrix; GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
            float w = Screen.width / scale, h = Screen.height / scale;
            LowPolyUI.Board(new Rect(24, 22, 300, 120));
            int portrait = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                if (!IsRequiredTarget(targets[i])) continue;
                LowPolyUI.Portrait(new Rect(46 + portrait * 58, 42, 44, 44), i);
                if (targets[i].Collected) GUI.Label(new Rect(51 + portrait * 58, 82, 44, 24), "OK", small);
                portrait++;
            }
            GUI.Label(new Rect(232, 55, 72, 36), Collected + " / " + RequiredTargetCount, text);
            GUI.Label(new Rect(46, 104, 240, 24), "LEVEL " + Level.Number + " / " + CampaignLevels.Count, small);
            FloorCutaway floor = GetComponent<FloorCutaway>();
            if (GetComponent<HouseShell>() != null && GetComponent<HouseShell>().HasUpperFloor && floor != null)
                GUI.Label(new Rect(232,89,72,28),floor.FloorNumber+"F",small);
            if(player!=null && player.Distractions!=null)
            {
                LowPolyUI.Inset(new Rect(24,144,222,42));
                GUI.Label(new Rect(42,151,190,30),"[Q] Can  x "+player.Distractions.Remaining,small);
            }
            if (PerformanceTracker != null)
            {
                LowPolyUI.Inset(new Rect(254, 144, 232, 42));
                GUI.Label(new Rect(270, 151, 206, 30),
                    "Bat " + PerformanceTracker.FlashlightCharge.ToString("P0") + "  |  Sanity " + PerformanceTracker.Sanity.ToString("P0"), small);
            }
            float suspicion = 0;
            foreach (GuardBrain g in guards) if (g.gameObject.activeInHierarchy) suspicion = Mathf.Max(suspicion, g.Suspicion);
            LowPolyUI.Board(new Rect(w - 262, 22, 238, 106));
            GUI.Label(new Rect(w - 238, 40, 190, 28), player.IsHidden ? player.Hiding.Compromised ? "Compromised" : "Hidden" : suspicion >= 1 ? "Detected" : suspicion > .05f ? "Suspicious" : "Undetected", small);
            LowPolyUI.Inset(new Rect(w - 240, 70, 194, 14));
            Rect(new Rect(w - 235, 74, 184 * suspicion, 6), suspicion >= 1 ? LowPolyUI.Red : LowPolyUI.Green);
            GUI.Label(new Rect(w - 238, 89, 190, 24), MissionFlowUI.FormatTime(Elapsed), small);
            if (player.Stamina != null)
            {
                PlayerStamina stamina = player.Stamina;
                LowPolyUI.Inset(new Rect(w - 262, 144, 238, 64));
                GUI.Label(new Rect(w - 238, 151, 190, 24), stamina.Exhausted ? "RECOVERING" : "STAMINA", small);
                Color fill = stamina.Exhausted ? LowPolyUI.Red : stamina.Normalized < .3f ? LowPolyUI.Gold : LowPolyUI.Green;
                for (int i = 0; i < 10; i++)
                {
                    Rect(new Rect(w - 238 + i * 19, 183, 16, 8), new Color(.24f, .21f, .16f, .22f));
                    float amount = Mathf.Clamp01(stamina.Normalized * 10 - i);
                    if (amount > 0) Rect(new Rect(w - 238 + i * 19, 183, 16 * amount, 8), fill);
                }
            }
            LowPolyUI.Board(new Rect(w / 2 - 310, h - 86, 620, 62));
            string hint=player.IsHidden?(player.Hiding.Compromised?"Spotted entering! Leave this hiding spot.":player.Hiding.CurrentSpot.HiddenText+". [F] Leave"):Message;
            GUI.Label(new Rect(w / 2 - 286, h - 70, 572, 33), hint, text);
            if(!player.IsHidden && player.Hiding!=null && player.Hiding.NearestSpot!=null)
            {
                HidingSpot spot=player.Hiding.NearestSpot;Vector3 p=Camera.main.WorldToScreenPoint(spot.Approach+Vector3.up*.45f);
                bool firstPerson=player.View!=null && player.View.FirstPersonControls;
                if(firstPerson || p.z>0) DrawInteraction(firstPerson ? new Rect(w/2-180,h/2+86,360,40)
                    : new Rect(p.x/scale-150,(Screen.height-p.y)/scale-30,300,45),"[F] Hide: "+spot.displayName);
            }
            if (player != null && !player.IsHidden && !Finished && !Paused && (player.NearestLoot != null || player.NearestResource != null))
            {
                Transform targetTransform = player.NearestLoot != null ? player.NearestLoot.transform : player.NearestResource.transform;
                string promptLabel = player.NearestLoot != null ? player.NearestLoot.Label : player.NearestResource.Label;
                Vector3 p = Camera.main.WorldToScreenPoint(targetTransform.position + Vector3.up * .45f);
                bool firstPerson=player.View!=null && player.View.FirstPersonControls;
                if(firstPerson || p.z>0) DrawInteraction(firstPerson ? new Rect(w/2-180,h/2+38,360,40)
                    : new Rect(p.x / scale - 130, (Screen.height - p.y) / scale - 45, 260, 60), "[E] " + promptLabel);
            }
            if (Phase == ScreenState.Playing && !Finished && !Paused && player != null && !player.IsHidden)
                DrawTargetMarkers(w, h, scale);
            if (DebugMode)
            {
                InteriorLayout interior = GetComponent<InteriorLayout>();
                if (interior != null)
                {
                    LowPolyUI.Inset(new Rect(24, 197, 430, 32));
                    GUI.Label(new Rect(42, 200, 400, 28), "Interior " + interior.CurrentSeed +
                        (interior.UsingFallback ? " / Fallback" : interior.Validated ? " / Valid" : " / Invalid"), small);
                }
                GuardEncounter encounter = GetComponent<GuardEncounter>();
                if (encounter != null)
                {
                    LowPolyUI.Inset(new Rect(24, 234, 430, 42));
                    GUI.Label(new Rect(42, 242, 400, 30), "Encounter " + (encounter.CurrentPlan == null ? "fallback" : encounter.CurrentPlan.seed.ToString()) +
                        (encounter.Validated ? " / Valid" : " / Fallback"), small);
                }
                HouseShell shell = GetComponent<HouseShell>();
                if (shell != null)
                {
                    LowPolyUI.Inset(new Rect(24,282,560,38));
                    GUI.Label(new Rect(42,287,530,28),shell.Label + " / " + shell.UsableArea.ToString("0") + " m2 / seed " + shell.CurrentSeed,small);
                }
                AdaptiveDebugUI.DrawGuardCards(this, small);
            }
            if (DdaDebugVisible && (Phase == ScreenState.Briefing || Phase == ScreenState.Playing || Phase == ScreenState.Paused))
                AdaptiveDebugUI.DrawDdaPanel(this, text, small);
            if (Phase == ScreenState.Paused)
            {
                LowPolyUI.Board(new Rect(w / 2 - 270, h / 2 - 185, 540, 370));
                GUIStyle centeredTitle = new GUIStyle(title) { alignment = TextAnchor.MiddleCenter };
                LowPolyUI.Title(new Rect(w / 2 - 230, h / 2 - 151, 460, 64), "PAUSED", centeredTitle);
                if (LowPolyUI.Button(new Rect(w / 2 - 220, h / 2 - 32, 440, 70), "Resume", button)) TogglePause();
                if (LowPolyUI.Button(new Rect(w / 2 - 220, h / 2 + 72, 440, 64), "Main Menu", secondaryButton)) ShowMainMenu();
            }
            GUI.matrix = old;
        }
    }
}
