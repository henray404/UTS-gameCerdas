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
        // The monster whose hit ended the run; null for a win or a quit. Survived hits never set it.
        public GuardBrain LastAttacker { get; private set; }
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
        // 0 = generate a new house. A retreat replays its house so walking out is never a free reroll.
        private static int expeditionSeed;
        // Slot of the replayed house in expeditionSeed's candidate pool (ExpeditionLoop.HouseSlot), 0 = pick again.
        private static int expeditionHouse;
        private static string lastExpeditionTopology;
        // Topology that preceded the current day, so a replayed seed sees the same "avoid" input.
        private static string dayPreviousTopology;
        private static bool lastRunLost;
        internal static bool LoadingExpedition => expeditionDay > 0;
        internal static bool LoadingCampaign => expeditionDay == 0 && (reopenBriefing || reopenLevels);
        internal ModularExpedition Expedition { get; private set; }
        public PlayerPerformanceTracker PerformanceTracker { get; private set; }
        public TelemetryLog Telemetry { get; private set; }
        public ResourceSpawner ResourcesSpawner { get; private set; }
        public RunConfig ActiveRunConfig { get; private set; }
        public DifficultyProfile ActiveDifficulty => ActiveRunConfig != null ? ActiveRunConfig.Difficulty : AdaptiveDdaController.EffectiveProfile;
        private bool titleScene;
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
        // Single notification channel: every Notify goes through this queue, the HUD draws only its current entry.
        private readonly NoticeQueue notices = new NoticeQueue();
        private int seenTips;
        private string campaignHint, campaignReturnHint, campaignQuietHint;
        internal bool HasNotification => notices.Text != null;
        internal NoticeLevel MessageLevel => notices.Level;
        // Audio captions (separate lane, one line). Fed by AudioCaptions.Raised (SoundPool, MonsterVoice) and by
        // direct Caption(text, source) calls. A warning (wind-up) shows even with captions off and is not replaced
        // by a lesser caption while it is up.
        private string captionText, captionSource, captionDirection;
        private float captionUntil, captionWarningUntil;
        internal string CaptionText => captionUntil > Time.unscaledTime ? captionText : null;
        internal bool CaptionIsWarning => captionWarningUntil > Time.unscaledTime;
        // Pointer lock the current play stretch already had; losing it pauses the run.
        private bool hadCursorLock;
        internal bool WantsCursor => player != null && player.View != null && player.View.FirstPersonControls &&
            Cursor.lockState != CursorLockMode.Locked;
        private int heardCanCount;
        private bool ignoreCan;
        private HorrorDirector horror;
        private GUIStyle title, text, small, button, secondaryButton, marker, interaction;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null; Noise = null; SharedAlert = null;
            reopenBriefing = reopenLevels = false; selectedLevel = 1;
            expeditionDay = 0; expeditionSeed = expeditionHouse = 0; lastExpeditionTopology = dayPreviousTopology = null;
            lastRunLost = false;
            nextExpeditionDay = 1; nextExpeditionSeed = nextExpeditionHouse = 0;
            UnlockAll = false; TelemetryCollectionMode = false; SoloHunter = false; SeedOffset = 0;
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
            Progress = new CampaignProgress(PlayerPrefs.GetInt(ProgressKey, 0));
            Scores = ScoreStore.Load();
            BestScore = Scores.BestScore(Level.Number);
            BestTime = Scores.BestTime(Level.Number);
            PerformanceTracker = GetComponent<PlayerPerformanceTracker>() ?? gameObject.AddComponent<PlayerPerformanceTracker>();
            ResourcesSpawner = GetComponent<ResourceSpawner>() ?? gameObject.AddComponent<ResourceSpawner>();
            // Before any expedition reads D for its layout.
            RecordRecoveredAbandon();
            if (LoadingExpedition)
            {
                HouseProgress.BeginRun();
                seenTips = HouseProgress.Tips;
                LowPolyUI.PrewarmRelicIcons();
                bool replay = expeditionSeed != 0;
                int seed = replay ? expeditionSeed : Guid.NewGuid().GetHashCode();
                if (seed == 0) seed = 1;
                // A replay rebuilds the saved winner (house slot) directly; the topology input only matters when an
                // old save has no slot and the pool picks again.
                Expedition = new ModularExpedition(this, expeditionDay, seed, replay ? expeditionHouse : 0,
                    replay ? dayPreviousTopology : lastExpeditionTopology);
                if (!replay) dayPreviousTopology = lastExpeditionTopology;
                if (Expedition.Layout != null) lastExpeditionTopology = Expedition.Layout.Topology;
                // Seed and winner are saved together, so Continue after a restart builds this exact house.
                if (Expedition.Layout != null && RecordsExpedition)
                    HouseProgress.ReserveSeed(expeditionDay, seed, Expedition.HouseSlot);
            }
            else if (LoadingCampaign)
            {
                for (int i = 0; i < guards.Length; i++) guards[i].gameObject.SetActive(i < activeGuardCount);
                if (!HunterDecision.Looping)
                    ResourcesSpawner.SpawnForCampaign(this, AdaptiveDdaController.EffectiveProfile);
            }
            else
            {
                // The illustrated title covers the entire view. Build the first house on entry, not behind the menu.
                titleScene = true;
                ModularExpedition.HideAuthoredScene(this);
                if (player != null) player.gameObject.SetActive(false);
                Camera view = Camera.main;
                if (view != null) view.cullingMask = 0;
            }
            // The "last run was interrupted" banner belongs to the menu visit right after the restart.
            if (LoadingExpedition || LoadingCampaign) HouseProgress.ClearRecoveredAbandon();
            ActiveRunConfig = AdaptiveDdaController.BuildRunConfig(this, LoadingExpedition ? expeditionDay : 0);
            int startCans = player != null && player.Distractions != null ? player.Distractions.startingCans : Level.Cans;
            PerformanceTracker.Initialize(this, ActiveRunConfig.Difficulty, Expedition != null, startCans);
            Telemetry = GetComponent<TelemetryLog>() ?? gameObject.AddComponent<TelemetryLog>();
            Telemetry.BeginMission(this, ActiveRunConfig.Mode, ActiveRunConfig.Number);
            HunterDecision.EnsureDdaHunter(this);
            gameObject.AddComponent<MissionFlowUI>();
            horror = gameObject.AddComponent<HorrorDirector>();
            campaignHint = Expedition == null ? "Collect all " + RequiredTargetCount + " items. Return to the entrance."
                : Expedition.Layout == null ? "No valid layout. Reroll or check F2 for details." : string.Empty;
            campaignReturnHint = Expedition == null ? "All relics taken. Get back to the entrance." : string.Empty;
            campaignQuietHint = Expedition == null ? "Something is listening. Running makes noise." : string.Empty;
            Message = campaignHint;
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
            // Outside RL lab loops a chasing monster outpaces a walking player and keeps chasing for a while after
            // losing sight; only a sprint (stamina) or a broken line of sight shakes it.
            bool reactive = !HunterDecision.Looping;
            guard.chaseSpeed = reactive ? MonsterTactics.ReactiveChaseSpeed(level.ChaseSpeed) : level.ChaseSpeed;
            guard.hearingSuspicion = level.HearingSuspicion;
            guard.loseSightSeconds = reactive ? MonsterTactics.ReactiveLoseSight(level.LoseSightSeconds) : level.LoseSightSeconds;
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
            if (screen != Phase) hadCursorLock = false;
            Phase = screen;
            Paused = screen != ScreenState.Playing;
            Time.timeScale = Paused ? 0 : 1;
            if (screen == ScreenState.Paused) CheckpointRun();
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
        // Continues the saved streak: the day after the last extraction, the same day (and house) after a retreat,
        // Day 1 after a death or abandon. Menus, the Workshop and restarting the game never reset it.
        public bool StartExpedition()
        {
            if (Phase != ScreenState.MainMenu || LoadingExpedition) return false;
            // A forced F3 difficulty never carries into a new Endless session from the menu.
            AdaptiveDdaController.ResetOverride();
            expeditionDay = HouseProgress.Stats.ContinueDay;
            expeditionSeed = HouseProgress.Stats.ContinueSeed;
            expeditionHouse = HouseProgress.Stats.ContinueHouse;
            reopenBriefing = true; reopenLevels = false;
            Time.timeScale = 1; SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            return true;
        }
        public void ShowMainMenu()
        {
            // Leaving a live expedition is recorded as abandoned (Day 1) before the scene reloads.
            if (Expedition != null && (Phase == ScreenState.Playing || Phase == ScreenState.Paused))
                EndExpedition(RunOutcome.Abandoned, "You abandoned the expedition.");
            if (!titleScene)
            {
                if (Expedition != null) AdaptiveDdaController.ResetOverride();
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
                // Briefing reloads and practice do not consume a retry.
                if (!PracticeRun)
                {
                    PlayerPerformanceTracker.PrepareContext(Expedition != null ? "E:" + Expedition.Day : "C:" + Level.Number, lastRunLost);
                    lastRunLost = false;
                }
                if (Expedition != null && RecordsExpedition) HouseProgress.EnterHouse(Expedition.Day);
                Expedition?.EnterHouse();
                SetScreen(ScreenState.Playing);
            }
        }
        // A forced F3 demo difficulty is practice: it does not advance the saved streak, marks or personal bests.
        internal bool PracticeRun => Expedition != null && PersistRecords && !HunterDecision.Looping && !TelemetryCollectionMode &&
                                     AdaptiveDdaController.OverrideMode != DdaOverrideMode.Auto;
        private bool RecordsExpedition => PersistRecords && !HunterDecision.Looping && !TelemetryCollectionMode &&
                                          AdaptiveDdaController.OverrideMode == DdaOverrideMode.Auto;
        private bool AutoPauseAllowed => !Application.isBatchMode && !HunterDecision.Looping && !TelemetryCollectionMode &&
            (player == null || !player.externalControl);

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
            // An open settings card takes Esc as "back" (SettingsPanel), so it does not also resume the run.
            if (Input.GetKeyDown(KeyCode.Escape) && !SettingsPanel.IsOpen) TogglePause();
            if (Phase == ScreenState.Playing && AutoPauseAllowed)
            {
                bool wantsLock = player != null && player.View != null && player.View.FirstPersonControls;
                bool locked = Cursor.lockState == CursorLockMode.Locked;
                if (wantsLock && locked) hadCursorLock = true;
                if (ExpeditionLoop.ShouldAutoPause(true, Application.isFocused, wantsLock, hadCursorLock, locked))
                    SetScreen(ScreenState.Paused);
            }
            if (Phase == ScreenState.Playing)
            {
                Elapsed += Time.deltaTime;
                PerformanceTracker?.Tick(Time.deltaTime, horror != null && horror.FlashlightOn,
                    Expedition != null, Expedition != null && Expedition.AtExit);
                Telemetry?.TickPlayer(player);
                Expedition?.Tick(Time.deltaTime, horror.FlashlightOn);
                if (Expedition != null && Elapsed >= nextCheckpoint) CheckpointRun();
            }
            if (Expedition != null) Expedition.ReadInput();
            RefreshMessage();
        }
        private void RefreshMessage()
        {
            notices.Advance(Time.time);
            MarkReadTip();
            Message = notices.Text ?? (Expedition != null && Expedition.Layout != null ? string.Empty
                : Expedition == null && Collected == RequiredTargetCount ? campaignReturnHint
                : Expedition == null && Elapsed > 12f ? campaignQuietHint : campaignHint);
        }
        public void Notify(string message) => Notify(message, NoticeLevel.Info);
        internal void Notify(string message, NoticeLevel level)
        {
            notices.Push(message, level, Time.time);
            RefreshMessage();
        }
        // One-shot contextual tip for new players; each tip shows once per profile. It counts as seen only after it
        // was on screen for TipReadSeconds (MarkReadTip): a tip dropped from a busy queue or cut short comes back
        // the next time its situation does.
        internal void Tip(LoopTip tip, string text)
        {
            if (Expedition == null || HunterDecision.Looping || !ExpeditionLoop.ShouldShowTip(seenTips, tip)) return;
            notices.Push(text, NoticeLevel.Tip, Time.time, (int)tip);
            RefreshMessage();
        }
        private const float TipReadSeconds = 2f;
        private void MarkReadTip()
        {
            int tag = notices.VisibleTag;
            if (tag == 0 || notices.ShownFor(Time.time) < TipReadSeconds) return;
            seenTips = ExpeditionLoop.MarkTip(seenTips, (LoopTip)tag);
            if (RecordsExpedition) HouseProgress.SetTips(seenTips);
        }
        // Visual caption for a sound the player should know about. Sounds played through SoundPool/MonsterVoice are
        // captioned automatically (OnAudioCaption); call this only for a sound that bypasses them. Direction is
        // relative to the view. Allocates only when the caption changes.
        public void Caption(string text, Vector3 source) => ShowCaption(text, source, null, false, CaptionSeconds);

        private const float CaptionSeconds = 2.5f, MinCaptionSeconds = 1.6f;

        // Audio cues raise captions in one place (AudioCaptions); this is the HUD's only subscriber.
        private void OnAudioCaption(AudioCaption caption)
        {
            if (!AudioCaptions.Shows(caption)) return;
            // 2D cues (no position) carry no direction; positional ones use the audio area's facing-relative word,
            // except across floors, where "upstairs"/"downstairs" (CaptionRules) says more than "left".
            string direction = !caption.Positional ? string.Empty
                : caption.Direction == null || player == null ||
                  Mathf.Abs(caption.Position.y - player.transform.position.y) > CaptionRules.FloorHeight ? null
                : caption.Direction == "close" ? "nearby" : caption.Direction;
            ShowCaption(caption.Text, caption.Position, direction, caption.Role == CueRole.Warning,
                Mathf.Max(MinCaptionSeconds, caption.Seconds));
        }

        // direction: null = work it out from source (floors included), "" = none.
        private void ShowCaption(string text, Vector3 source, string direction, bool warning, float seconds)
        {
            if (string.IsNullOrEmpty(text) || player == null || Phase != ScreenState.Playing) return;
            if (!warning && !AudioSettingsStore.Captions) return;
            float now = Time.unscaledTime;
            if (!warning && captionWarningUntil > now) return;
            if (direction == null)
            {
                Transform eye = Camera.main != null ? Camera.main.transform : player.transform;
                Vector3 d = source - eye.position;
                direction = CaptionRules.Direction(eye.eulerAngles.y, d.x, source.y - player.transform.position.y, d.z);
            }
            captionUntil = now + seconds;
            if (warning) captionWarningUntil = captionUntil;
            // Same text from the same side: extend it without allocating a new line.
            if (captionText != null && ReferenceEquals(captionSource, text) && string.Equals(captionDirection, direction, StringComparison.Ordinal))
                return;
            captionSource = text;
            captionDirection = direction;
            captionText = direction.Length == 0 ? text : text + "  \u00b7  " + direction;
        }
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
        // The only way a monster ends a run: the jumpscare and the hunter's terminal reward read what it records.
        internal void Catch(GuardBrain attacker)
        {
            if (Phase != ScreenState.Playing) return;
            LastAttacker = attacker;
            if (attacker != null) attacker.CaughtPlayer = true;
            End(false);
        }
        public void End(bool win)
        {
            if (Expedition != null)
            {
                if (!win) EndExpedition(RunOutcome.Died, "Something caught you in the dark.");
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
        // The only way an Endless day ends. Extracted pays marks and advances; Retreated repeats the day and house;
        // Died and Abandoned reset to Day 1. Practice gets a difficulty summary but does not record progression or telemetry.
        // (A run cut off by closing the game is recovered at the next start: RecordRecoveredAbandon, DDA only.)
        internal void EndExpedition(RunOutcome outcome, string reason)
        {
            if (Expedition == null || (Phase != ScreenState.Playing && Phase != ScreenState.Paused)) return;
            bool won = ExpeditionLoop.IsWin(outcome);
            bool practice = PracticeRun;
            Finished = true; Won = won;
            int day = Expedition.Day;
            Expedition.RecordResult(reason, outcome);
            nextExpeditionDay = ExpeditionLoop.NextDay(day, outcome);
            nextExpeditionSeed = ExpeditionLoop.KeepsSeed(outcome) ? Expedition.Seed : 0;
            nextExpeditionHouse = ExpeditionLoop.KeepsSeed(outcome) ? Expedition.HouseSlot : 0;
            if (practice)
            {
                // F3 practice is not recorded, so it cannot move the streak either: the next run is the saved day.
                nextExpeditionDay = HouseProgress.Stats.ContinueDay;
                nextExpeditionSeed = HouseProgress.Stats.ContinueSeed;
                nextExpeditionHouse = HouseProgress.Stats.ContinueHouse;
            }
            if (RecordsExpedition)
                HouseProgress.Finish(day, outcome, Expedition.CarriedValue, Expedition.Quota, Expedition.RiteDone,
                    Expedition.Seed, Expedition.HouseSlot);
            if (!practice)
            {
                lastRunLost = !won;
                if (won) PlayerPerformanceTracker.ClearRetryOnWin();
            }
            if (PersistRecords && !HunterDecision.Looping && PerformanceTracker != null)
            {
                DdaOutcome ddaOutcome = outcome == RunOutcome.Extracted ? DdaOutcome.Extracted
                    : outcome == RunOutcome.Retreated ? DdaOutcome.Retreated
                    : outcome == RunOutcome.Abandoned ? DdaOutcome.Abandoned : DdaOutcome.Caught; // tracker splits NerveLost
                PlayerPerformance perf = PerformanceTracker.BuildSnapshot(won, !won, ddaOutcome);
                float dBefore = ActiveDifficulty.D;
                RecordEndlessDda(perf, day, !practice, PerformanceTracker.RubberBand.LastEvent);
                if (!practice && Telemetry != null)
                {
                    Telemetry.LogEvent(outcome == RunOutcome.Extracted ? "Extracted" : outcome == RunOutcome.Retreated ? "Retreated"
                        : outcome == RunOutcome.Abandoned ? "Abandoned" : "Caught",
                        player != null ? player.transform.position : Vector3.zero,
                        string.Format("value={0};quota={1};won={2}", perf.LootValue, perf.Quota, won));
                    Telemetry.FinalizeMission(perf, PerformanceTracker, dBefore,
                        AdaptiveDdaController.LastPerformanceScore, AdaptiveDdaController.CurrentSkill, PersistRecords);
                }
            }
            notices.Clear();
            SetScreen(ScreenState.Results);
            Message = reason;
        }
        private static int nextExpeditionDay = 1, nextExpeditionSeed, nextExpeditionHouse;

        // Endless DDA update; the base numbers describe the day (EndlessDifficulty), not a Campaign level.
        private static void RecordEndlessDda(PlayerPerformance perf, int day, bool persist, string note)
        {
            int pressure = Math.Min(day - 1, 5);
            int baseCans = Math.Max(2, 4 - pressure / 2);
            CampaignLevel tuning = CampaignLevels.Get(ExpeditionRules.TuningLevel(day));
            AdaptiveDdaController.RecordMissionEnd(perf, ExpeditionRules.BaseMonsters(day), baseCans, tuning.VisionDistance,
                1, 1, persist, note);
        }

        // A run the previous session left open (closed tab, crash, kill) was recorded as abandoned by HouseProgress at
        // start-up. DDA hears of it once, as an Abandoned run weighted by the last checkpointed time inside, under
        // the same policy as a pause-menu abandon (DdaPolicy.Evidence: short quits are weak evidence and do not count
        // towards the losing streak; a non-win never raises skill). No telemetry: that run's log was never finished.
        private void RecordRecoveredAbandon()
        {
            if (!PersistRecords || HunterDecision.Looping || TelemetryCollectionMode) return;
            ExpeditionStats.Entry entry = HouseProgress.TakeRecoveredAbandon();
            if (entry == null) return;
            int day = ExpeditionLoop.ClampDay(entry.Day);
            RecordEndlessDda(PlayerPerformance.RecoveredAbandon(day, entry.Seconds,
                EndlessDifficulty.ReferenceSecondsForDay(day), ExpeditionRules.Quota(day)), day, true,
                "Recovered: the last run was interrupted and counted as abandoned.");
        }

        // Time inside the open run, for a run the game is closed during (RecordRecoveredAbandon).
        private const float CheckpointSeconds = 20f;
        private float nextCheckpoint;
        private void CheckpointRun()
        {
            if (Expedition == null || !RecordsExpedition || (Phase != ScreenState.Playing && Phase != ScreenState.Paused)) return;
            HouseProgress.Checkpoint(Elapsed);
            nextCheckpoint = Elapsed + CheckpointSeconds;
        }

        public void Restart()
        {
            if (Expedition != null)
            {
                if (Phase == ScreenState.Briefing)
                {
                    // F3 rebuilds the same house at another difficulty; a failed layout needs a new seed.
                    expeditionSeed = Expedition.Layout != null ? Expedition.Seed : 0;
                    expeditionHouse = Expedition.HouseSlot;
                }
                else if (Finished)
                {
                    if (PracticeRun) AdaptiveDdaController.ResetOverride();
                    expeditionDay = nextExpeditionDay;
                    expeditionSeed = nextExpeditionSeed;
                    expeditionHouse = nextExpeditionHouse;
                }
                else return; // a live expedition ends only through EndExpedition (exit, death or abandon)
            }
            reopenBriefing = true; reopenLevels = false;
            Time.timeScale = 1; SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
        public void NewContract()
        {
            ShowLevelSelect();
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
            AudioCaptions.Raised -= OnAudioCaption;
            AudioCaptions.Raised += OnAudioCaption;
        }

        private void OnDisable() { AudioCaptions.Raised -= OnAudioCaption; }

        // Alt-tab, a browser tab switch or a minimised window pauses a live run instead of letting it play on unseen.
        private void OnApplicationFocus(bool focused)
        {
            if (!focused && Phase == ScreenState.Playing && AutoPauseAllowed) SetScreen(ScreenState.Paused);
            if (!focused) CheckpointRun();
        }

        private void OnApplicationQuit() => CheckpointRun();

        private void OnDestroy()
        {
            Expedition?.Dispose();
            if (Instance == this) { Instance = null; Time.timeScale = 1; }
        }

        private GUIStyle debugLine;
        private Rect[] markerAreas;
        private readonly GUIContent hudHint = new GUIContent();
        private readonly HudText levelLine = new HudText(), relicLine = new HudText(), cansLine = new HudText(),
            vitalsLine = new HudText(), clockLine = new HudText();
        private HudText[] targetLines = System.Array.Empty<HudText>();

        private void DrawTargetMarkers(float w, float h, float scale)
        {
            Camera view = Camera.main;
            if (view == null || Event.current.type != EventType.Repaint) return;
            if (markerAreas == null) markerAreas = new Rect[targets.Length];
            int placed = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                LootTarget target = targets[i];
                if (target == null || target.Collected || !target.gameObject.activeInHierarchy || !IsRequiredTarget(target)) continue;
                Vector3 point = view.WorldToScreenPoint(target.transform.position + Vector3.up * .72f);
                bool behind = point.z <= 0;
                float x = point.x / scale, y = (Screen.height - point.y) / scale;
                if (behind) { x = w - x; y = h - y; }
                int distance = Mathf.RoundToInt(Vector3.Distance(player.transform.position, target.transform.position));
                if (targetLines.Length != targets.Length)
                {
                    targetLines = new HudText[targets.Length];
                    for (int t = 0; t < targetLines.Length; t++) targetLines[t] = new HudText();
                }
                string label = targetLines[i].Get(target.Label, "  ", distance, "m");
                const float halfWidth = 128, halfHeight = 20;
                bool visible = !behind && x >= halfWidth && x <= w - halfWidth &&
                    y >= halfHeight + 24 && y <= h - halfHeight - 140;
                Rect badge;
                if (visible) badge = new Rect(x - halfWidth, y - halfHeight, halfWidth * 2, halfHeight * 2);
                else
                {
                    Vector2 direction = new Vector2(x, y) - new Vector2(w * .5f, h * .5f);
                    if (direction.sqrMagnitude < .001f) direction = Vector2.up;
                    float reach = Mathf.Min((w * .5f - halfWidth - 16) / Mathf.Max(.001f, Mathf.Abs(direction.x)),
                        (h * .5f - (direction.y > 0 ? 164 : 44)) / Mathf.Max(.001f, Mathf.Abs(direction.y)));
                    Vector2 edge = new Vector2(w * .5f, h * .5f) + direction * reach;
                    badge = new Rect(edge.x - halfWidth, edge.y - halfHeight, halfWidth * 2, halfHeight * 2);
                }
                // Keep markers out of the status panels, the crosshair and the interaction prompts.
                if (badge.xMin < 445 || badge.xMax > w - 290) badge.y = Mathf.Max(220, badge.y);
                if (badge.xMax > w * .5f - 240 && badge.xMin < w * .5f + 240 &&
                    badge.yMax > h * .5f - 24 && badge.yMin < h * .5f + 150)
                    badge.y = h * .5f - 68;
                float step = badge.center.y < h * .5f - 130 ? 44 : -44;
                for (int j = 0; j < placed; j++)
                {
                    if (!badge.Overlaps(markerAreas[j])) continue;
                    badge.y = markerAreas[j].y + step;
                    j = -1;
                }
                markerAreas[placed++] = badge;
                Rect(badge, new Color(.018f, .04f, .045f, .94f));
                GUI.Label(badge, label, marker);
            }
        }

        private void EnsureStyles()
        {
            if (text != null) return;
            text = new GUIStyle(GUI.skin.label) { font = bodyFont, fontSize = 27, wordWrap = true, alignment = TextAnchor.MiddleLeft };
            foreach (GUIStyleState state in new[] { text.normal, text.hover, text.active, text.focused })
                state.textColor = LowPolyUI.Ink;
            small = new GUIStyle(text) { fontSize = 24 };
            debugLine = new GUIStyle(text) { fontSize = 18 };
            title = new GUIStyle(text) { font = titleFont, fontSize = 42, alignment = TextAnchor.MiddleCenter };
            button = LowPolyUI.ButtonStyle(titleFont, 27, true);
            secondaryButton = LowPolyUI.ButtonStyle(titleFont, 26, false);
            marker = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
            foreach (GUIStyleState state in new[] { marker.normal, marker.hover, marker.active, marker.focused })
                state.textColor = LowPolyUI.Cream;
            interaction = new GUIStyle(marker) { fontSize = 28 };
        }
        private static void Rect(Rect r, Color colour)
        {
            Color old = GUI.color; GUI.color = colour; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = old;
        }
        // Audio captions in Campaign (Expedition draws them in ExpeditionUI.Hud): one line above the hint board.
        // Wind-up warnings show even with captions off (ShowCaption), in the warning colour.
        private void DrawCampaignCaption(float w, float bottom)
        {
            string line = CaptionText;
            if (line == null) return;
            bool warning = CaptionIsWarning;
            if (captionStyle == null)
            {
                captionStyle = new GUIStyle(marker) { fontSize = 24, wordWrap = false, clipping = TextClipping.Clip };
                captionWarningStyle = new GUIStyle(captionStyle);
                foreach (GUIStyleState state in new[] { captionWarningStyle.normal, captionWarningStyle.hover,
                    captionWarningStyle.active, captionWarningStyle.focused })
                    state.textColor = LowPolyUI.Red;
            }
            GUIStyle style = warning ? captionWarningStyle : captionStyle;
            if (!ReferenceEquals(captionContent.text, line)) captionContent.text = line;
            float width = Mathf.Min(760f, style.CalcSize(captionContent).x + 48f);
            var box = new Rect(w / 2 - width / 2, bottom - 58f, width, 46f);
            Rect(box, new Color(.02f, .01f, .01f, warning ? .9f : .75f));
            GUI.Label(box, captionContent, style);
        }
        private GUIStyle captionStyle, captionWarningStyle;
        private readonly GUIContent captionContent = new GUIContent();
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
            LowPolyUI.Board(new Rect(24, 22, 404, 116));
            GUI.Label(new Rect(50, 36, 126, 40), levelLine.Get(Level.Number, CampaignLevels.Count, 0, (n, c, _) => "Level " + n + " / " + c), text);
            GUI.Label(new Rect(50, 78, 164, 40), relicLine.Get(Collected, RequiredTargetCount, 0, (n, r, _) => "Relics  " + n + " / " + r), text);
            int portrait = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                if (!IsRequiredTarget(targets[i])) continue;
                float x = 226 + portrait++ * 60;
                LowPolyUI.Portrait(new Rect(x, 52, 52, 52), i);
                if (targets[i].Collected) LowPolyUI.Fill(new Rect(x, 110, 52, 5), LowPolyUI.Green);
            }
            FloorCutaway floor = GetComponent<FloorCutaway>();
            if (floor != null && TryGetComponent(out HouseShell shellView) && shellView.HasUpperFloor)
            {
                LowPolyUI.Inset(new Rect(178, 38, 42, 36));
                GUI.Label(new Rect(178, 38, 42, 36), floor.FloorNumber + "F", marker);
            }
            LowPolyUI.Inset(new Rect(24, 144, 404, 54));
            if (player.Distractions != null)
                GUI.Label(new Rect(42, 151, 132, 40), cansLine.Get(player.Distractions.Remaining, n => "[Q] Cans " + n), small);
            if (PerformanceTracker != null)
                GUI.Label(new Rect(162, 151, 256, 40),
                    vitalsLine.Get(HudText.Percent(PerformanceTracker.FlashlightCharge), HudText.Percent(PerformanceTracker.Sanity), 0,
                        (l, s, _) => $"Light {l}%   Sanity {s}%"), small);
            float suspicion = 0;
            foreach (GuardBrain g in guards) if (g.gameObject.activeInHierarchy) suspicion = Mathf.Max(suspicion, g.Suspicion);
            LowPolyUI.Board(new Rect(w - 280, 22, 256, 116));
            string status = player.IsHidden ? player.Hiding.Compromised ? "Compromised" : "Hidden"
                : suspicion >= 1 ? "Detected" : suspicion > .05f ? "Suspicious" : "Undetected";
            GUI.Label(new Rect(w - 252, 36, 205, 36), status, text);
            LowPolyUI.Fill(new Rect(w - 252, 76, 200, 8), new Color(.3f, .36f, .35f));
            LowPolyUI.Fill(new Rect(w - 252, 76, 200 * suspicion, 8), suspicion >= 1 ? LowPolyUI.Red : LowPolyUI.Gold);
            GUI.Label(new Rect(w - 252, 87, 200, 36), clockLine.Get(Mathf.Max(0, Mathf.FloorToInt(Elapsed)), s => MissionFlowUI.FormatTime(s)), small);
            if (player.Stamina != null)
            {
                PlayerStamina stamina = player.Stamina;
                LowPolyUI.Inset(new Rect(w - 280, 144, 256, 64));
                GUI.Label(new Rect(w - 252, 148, 208, 36), stamina.Exhausted ? "Recovering" : "Stamina", small);
                Color fill = stamina.Exhausted ? LowPolyUI.Red : stamina.Normalized < .3f ? LowPolyUI.Gold : LowPolyUI.Green;
                LowPolyUI.Fill(new Rect(w - 252, 186, 200, 9), new Color(.3f, .36f, .35f));
                LowPolyUI.Fill(new Rect(w - 252, 186, 200 * stamina.Normalized, 9), fill);
            }
            hudHint.text = player.IsHidden ? (player.Hiding.Compromised ? "Spotted!  [F] Leave this hiding spot."
                : player.Hiding.CurrentSpot.HiddenText + "    [F] Leave") : Message;
            float hintTop = h - 24;
            if (!string.IsNullOrEmpty(hudHint.text))
            {
                float height = interaction.CalcHeight(hudHint, 850) + 34;
                LowPolyUI.Board(new Rect(w / 2 - 452, h - height - 24, 904, height));
                GUI.Label(new Rect(w / 2 - 425, h - height - 7, 850, height - 34), hudHint, interaction);
                hintTop = h - height - 24;
            }
            DrawCampaignCaption(w, hintTop);
            if(!player.IsHidden && player.Hiding!=null && player.Hiding.NearestSpot!=null)
            {
                HidingSpot spot=player.Hiding.NearestSpot;Vector3 p=Camera.main.WorldToScreenPoint(spot.Approach+Vector3.up*.45f);
                bool firstPerson=player.View!=null && player.View.FirstPersonControls;
                if(firstPerson || p.z>0) DrawInteraction(firstPerson ? new Rect(w/2-232,h/2+94,464,50)
                    : new Rect(p.x/scale-150,(Screen.height-p.y)/scale-30,300,45),spot.HidePrompt);
            }
            if (player != null && !player.IsHidden && !Finished && !Paused && (player.NearestLoot != null || player.NearestResource != null))
            {
                Transform targetTransform = player.NearestLoot != null ? player.NearestLoot.transform : player.NearestResource.transform;
                string promptLabel = player.NearestLoot != null ? player.NearestLoot.Label : player.NearestResource.Label;
                Vector3 p = Camera.main.WorldToScreenPoint(targetTransform.position + Vector3.up * .45f);
                bool firstPerson=player.View!=null && player.View.FirstPersonControls;
                if(firstPerson || p.z>0) DrawInteraction(firstPerson ? new Rect(w/2-232,h/2+38,464,50)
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
                AdaptiveDebugUI.DrawGuardCards(this, debugLine);
            }
            if (DdaDebugVisible && (Phase == ScreenState.Briefing || Phase == ScreenState.Playing || Phase == ScreenState.Paused))
                AdaptiveDebugUI.DrawDdaPanel(this, text, debugLine);
            if (Phase == ScreenState.Paused)
            {
                LowPolyUI.Board(new Rect(w / 2 - 270, h / 2 - 185, 540, 370));
                LowPolyUI.Title(new Rect(w / 2 - 230, h / 2 - 151, 460, 64), "Paused", title);
                if (LowPolyUI.Button(new Rect(w / 2 - 220, h / 2 - 32, 440, 70), "Resume", button)) TogglePause();
                if (LowPolyUI.Button(new Rect(w / 2 - 220, h / 2 + 72, 440, 64), "Main Menu", secondaryButton)) ShowMainMenu();
            }
            GUI.matrix = old;
        }
    }
}
