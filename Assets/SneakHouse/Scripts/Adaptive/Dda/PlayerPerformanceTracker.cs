using System;
using UnityEngine;

namespace SneakHouse
{
    // Live mission metrics, sanity/flashlight charge tracking, and mid-mission rubber banding (P11.2 & P11.6).
    [DisallowMultipleComponent]
    public sealed class PlayerPerformanceTracker : MonoBehaviour
    {
        private static string retryContextKey;
        private static int retryCounter;

        public RubberBandRules RubberBand { get; } = new RubberBandRules();
        public float Sanity { get; private set; } = 1f;
        public float FlashlightCharge { get; private set; } = 1f;
        public float BatteryUsed { get; private set; }
        public float ChaseSeconds { get; private set; }
        public float UndetectedSeconds { get; private set; }
        public float HidingSeconds { get; private set; }
        public float SprintSeconds { get; private set; }
        public int TimesDetected { get; private set; }
        public int HitsTaken { get; private set; }
        public int MaxHits { get; private set; } = 3;
        public int HidingEntries { get; private set; }
        public int StartingCans { get; private set; }
        public int CansThrown { get; private set; }
        public int Retries => retryCounter;
        public bool IsChasedNow { get; private set; }

        private GameSession game;
        private bool wasAnyChasing;
        private bool wasAnySeeing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            retryContextKey = null;
            retryCounter = 0;
        }

        public static void PrepareContext(string key, bool wasRetryAfterLoss)
        {
            if (retryContextKey == key && wasRetryAfterLoss) retryCounter++;
            else if (retryContextKey != key) { retryContextKey = key; retryCounter = 0; }
        }

        public static void ClearRetryOnWin() => retryCounter = 0;

        public void Initialize(GameSession session, DifficultyProfile profile, bool expedition, int cans)
        {
            game = session;
            RubberBand.Reset();
            Sanity = 1f;
            FlashlightCharge = expedition ? .80f : 1f;
            BatteryUsed = 0f;
            ChaseSeconds = 0f;
            UndetectedSeconds = 0f;
            HidingSeconds = 0f;
            SprintSeconds = 0f;
            TimesDetected = 0;
            HitsTaken = 0;
            HidingEntries = 0;
            StartingCans = Math.Max(0, cans);
            CansThrown = 0;
            wasAnyChasing = false;
            wasAnySeeing = false;
            float dmg = profile != null ? Mathf.Max(10f, profile.SanityDamage) : 34f;
            MaxHits = Mathf.Max(1, Mathf.CeilToInt(100f / dmg));
        }

        public void Tick(float delta, bool flashlightOn, bool isExpedition, bool atExit)
        {
            if (game == null || game.Phase != GameSession.ScreenState.Playing || delta <= 0f) return;

            bool chasing = false;
            bool seeing = false;
            foreach (GuardBrain g in game.guards)
            {
                if (g == null || !g.isActiveAndEnabled) continue;
                if (g.IsThreat) chasing = true;
                if (g.CanSeePlayer) seeing = true;
            }
            IsChasedNow = chasing;
            Vector3 playerPos = game.player != null ? game.player.transform.position : Vector3.zero;
            if (seeing && !wasAnySeeing) game.Telemetry?.LogEvent("Seen", playerPos);
            if (chasing && !wasAnyChasing)
            {
                TimesDetected++;
                game.Telemetry?.LogEvent("Chased", playerPos);
            }
            wasAnySeeing = seeing;
            wasAnyChasing = chasing;

            if (chasing)
            {
                ChaseSeconds += delta;
                UndetectedSeconds = 0f;
            }
            else if (!seeing)
            {
                UndetectedSeconds += delta;
            }

            if (game.player != null)
            {
                if (game.player.IsSprinting) SprintSeconds += delta;
                if (game.player.IsHidden) HidingSeconds += delta;
            }

            if (!atExit)
            {
                if (flashlightOn && FlashlightCharge > 0f)
                {
                    float drain = Mathf.Min(FlashlightCharge, delta * .006f * (isExpedition ? HouseProgress.DrainMultiplier : 1f));
                    FlashlightCharge = Mathf.Max(0f, FlashlightCharge - drain);
                    BatteryUsed = Mathf.Clamp01(BatteryUsed + drain);
                }
                if (isExpedition)
                    Sanity = Mathf.Max(0f, Sanity - delta * (chasing ? .013f : .0028f));
            }

            float progress = isExpedition && game.Expedition != null
                ? (game.Expedition.Quota > 0 ? Mathf.Clamp01(game.Expedition.CarriedValue / (float)game.Expedition.Quota) : 1f)
                : (game.RequiredTargetCount > 0 ? Mathf.Clamp01(game.Collected / (float)game.RequiredTargetCount) : 1f);

            bool pressureJustTriggered = RubberBand.Tick(game.Elapsed, UndetectedSeconds, progress);
            if (pressureJustTriggered)
            {
                HunterDecision.EnsureDdaHunter(game);
                game.Telemetry?.LogEvent("RubberBand", playerPos, RubberBand.LastEvent);
                game.Notify("The house grows restless — something guards the exit.");
            }
        }

        public void RecordHidingEntry() => HidingEntries++;
        public void RecordCanThrown() => CansThrown++;

        public bool ApplySanityDamage(float damagePoints, out bool reliefTriggered)
        {
            HitsTaken++;
            Sanity = Mathf.Max(0f, Sanity - Mathf.Clamp(damagePoints, 0f, 100f) / 100f);
            float now = game != null ? game.Elapsed : Time.time;
            reliefTriggered = RubberBand.RecordHit(now);
            Vector3 pos = game != null && game.player != null ? game.player.transform.position : Vector3.zero;
            game?.Telemetry?.LogEvent("HitTaken", pos, "dmg=" + damagePoints.ToString("0") + ";sanity=" + Sanity.ToString("0.00"));
            if (reliefTriggered && game != null)
            {
                game.Telemetry?.LogEvent("RubberBand", pos, RubberBand.LastEvent);
                game.Notify("The monsters recoil briefly — suspicion slowed for 45s.");
            }
            return Sanity <= 0.001f;
        }

        public void RestoreBattery(float amount = .60f) =>
            FlashlightCharge = Mathf.Min(1f, FlashlightCharge + Mathf.Max(0f, amount));

        public void RestoreSanity(float amount = .45f) =>
            Sanity = Mathf.Min(1f, Sanity + Mathf.Max(0f, amount));

        public PlayerPerformance BuildSnapshot(bool extracted, bool died)
        {
            int cansRemaining = game != null && game.player != null && game.player.Distractions != null
                ? game.player.Distractions.Remaining : StartingCans;
            int cansUsed = Math.Max(CansThrown, Math.Max(0, StartingCans - cansRemaining));
            float refSec = game != null ? Mathf.Max(1f, game.targetTime) : 240f;
            float elapsed = game != null ? game.Elapsed : 0f;
            int alerts = game != null ? game.AlertReports : 0;

            int lootValue, quota;
            if (game != null && game.Expedition != null)
            {
                lootValue = game.Expedition.CarriedValue;
                quota = game.Expedition.Quota;
            }
            else
            {
                lootValue = game != null ? game.Collected : 0;
                quota = game != null ? game.RequiredTargetCount : 1;
            }

            return new PlayerPerformance(extracted, died, elapsed, refSec, alerts, TimesDetected,
                ChaseSeconds, HitsTaken, MaxHits, lootValue, quota, cansUsed, BatteryUsed, retryCounter);
        }
    }
}
