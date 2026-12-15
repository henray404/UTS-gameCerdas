using System;
using SneakHouse.Pcg;
using UnityEngine;

namespace SneakHouse
{
    // Live mission metrics, sanity/flashlight charge tracking, and mid-mission rubber banding (P11.2 & P11.6).
    // Mid-run pressure (promoting a guard to an exit Hunter after long stealth) is off: DDA changes the next run,
    // never the enemies in front of the player (plans/eas-adaptive.md; HunterDecision.ProductionHunter).
    [DisallowMultipleComponent]
    public sealed class PlayerPerformanceTracker : MonoBehaviour
    {
        public const bool MidRunPressureEnabled = false;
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

            bool pressureJustTriggered = RubberBand.Tick(game.Elapsed, UndetectedSeconds,
                MidRunPressureEnabled ? progress : 0f);
            if (pressureJustTriggered)
            {
                HunterDecision.EnsureDdaHunter(game);
                game.Telemetry?.LogEvent("RubberBand", playerPos, RubberBand.LastEvent);
                game.Notify("The house grows restless — something guards the exit.", NoticeLevel.Warning);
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
                game.Notify("The monsters recoil briefly — suspicion slowed for 45s.", NoticeLevel.Warning);
            }
            return SanityDepleted(Sanity);
        }

        // One threshold for "sanity ran out", shared by hits (ApplySanityDamage), the drain death in
        // ModularExpedition.Tick and the DDA snapshot, so a run can never be alive in one and dead in another.
        public const float DepletedSanity = .001f;
        public static bool SanityDepleted(float sanity) => sanity <= DepletedSanity;

        public void RestoreBattery(float amount = .60f) =>
            FlashlightCharge = Mathf.Min(1f, FlashlightCharge + Mathf.Max(0f, amount));

        public void RestoreSanity(float amount = .45f) =>
            Sanity = Mathf.Min(1f, Sanity + Mathf.Max(0f, amount));

        // extracted/died come from the caller; a finished Endless run is reclassified from the expedition itself,
        // because GameSession passes died = !won, which turned every short exit into a death (AUDIT.md P1-3).
        public PlayerPerformance BuildSnapshot(bool extracted, bool died) => BuildSnapshot(extracted, died, null);

        // Endless: pass how the loop ended the day (GameSession.EndExpedition maps its RunOutcome; see REPORT.md).
        // Without it a finished Endless run is classified from the run state (caught / sanity / otherwise retreated).
        public PlayerPerformance BuildSnapshot(bool extracted, bool died, DdaOutcome? endlessOutcome)
        {
            int cansRemaining = game != null && game.player != null && game.player.Distractions != null
                ? game.player.Distractions.Remaining : StartingCans;
            int cansUsed = Math.Max(CansThrown, Math.Max(0, StartingCans - cansRemaining));
            float refSec = game != null ? Mathf.Max(1f, game.targetTime) : 240f;
            float elapsed = game != null ? game.Elapsed : 0f;
            int alerts = game != null ? game.AlertReports : 0;

            int lootValue, quota, endlessDay = 0;
            bool lostNerve = false, objectiveMet = true, abandoned = false;
            if (game != null && game.Expedition != null)
            {
                ModularExpedition run = game.Expedition;
                lootValue = run.CarriedValue;
                quota = run.Quota;
                endlessDay = Math.Max(1, run.Day);
                refSec = run.Layout != null && run.Layout.View != null && run.Layout.View.Cells.Count > 0
                    ? EndlessDifficulty.ReferenceSeconds(run.Layout.View.Cells.Count)
                    : EndlessDifficulty.ReferenceSecondsForDay(endlessDay);
                // The rite is optional (bonus marks only); the quota alone decides an Endless win, as in ExpeditionLoop.
                objectiveMet = true;
                if (game.Finished || endlessOutcome.HasValue)
                {
                    bool caught = run.WasCaught;
                    lostNerve = !caught && SanityDepleted(Sanity);
                    died = caught || lostNerve;
                    if (endlessOutcome.HasValue)
                    {
                        // The loop already decided how the run ended: sanity only splits a death into caught / lost
                        // nerve, it never turns an extraction, retreat or abandon into a death.
                        DdaOutcome o = endlessOutcome.Value;
                        died = o == DdaOutcome.Caught || o == DdaOutcome.NerveLost;
                        lostNerve = died && !caught && (o == DdaOutcome.NerveLost || SanityDepleted(Sanity));
                        abandoned = o == DdaOutcome.Abandoned;
                    }
                    extracted = !died && !abandoned; // alive and not quit: the player walked out of the porch
                }
            }
            else
            {
                lootValue = game != null ? game.Collected : 0;
                quota = game != null ? game.RequiredTargetCount : 1;
            }

            return new PlayerPerformance(extracted, died, elapsed, refSec, alerts, TimesDetected,
                ChaseSeconds, HitsTaken, MaxHits, lootValue, quota, cansUsed, BatteryUsed, retryCounter,
                endlessDay, lostNerve, objectiveMet, abandoned);
        }
    }
}
