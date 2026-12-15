using UnityEngine;

namespace SneakHouse
{
    // Equipment only affects expeditions. Campaign scores and training share the original tuning.
    // Keys: the Workshop.v1 keys are unchanged from earlier builds; the Expedition.v1 keys are new and default to
    // "fresh profile" values, so old saves load without migration. The caption toggle lives in AudioSettingsStore.
    internal static class HouseProgress
    {
        internal enum Gear { Pack, Lamp, Boots }
        internal const int MaxRank = 3;
        private const string Prefix = "HollowHouse.Workshop.v1.";
        private const string RunPrefix = "HollowHouse.Expedition.v1.";
        private const string TipsKey = RunPrefix + "Tips";
        private static readonly int[] ranks = new int[3];
        internal static int Credits { get; private set; }
        internal static int BestDay => Stats.BestDay;
        internal static int LastReward { get; private set; }
        internal static int Rank(Gear gear) => ranks[(int)gear];
        internal static int Cost(Gear gear) => (Rank(gear) + 1) * 3;
        internal static float DrainMultiplier => 1f - Rank(Gear.Lamp) * .1f;
        internal static float SprintMultiplier => 1f - Rank(Gear.Boots) * .1f;
        internal static ExpeditionStats Stats { get; private set; } = new ExpeditionStats();
        // The entry recorded by the last Finish; null for training runs and before any run.
        internal static ExpeditionStats.Entry LastEntry { get; private set; }
        // Set at start-up when an in-run flag shows the previous session quit mid-expedition.
        internal static ExpeditionStats.Entry RecoveredAbandon { get; private set; }
        internal static int Tips { get; private set; }
        // One caption toggle for the whole game: AudioSettingsStore.Captions (key SneakHouse.Audio.Captions.v1).
        internal static bool Captions => AudioSettingsStore.Captions;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        internal static void Load()
        {
            Credits = Mathf.Max(0, PlayerPrefs.GetInt(Prefix + "Marks"));
            for (int i = 0; i < ranks.Length; i++)
                ranks[i] = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + (Gear)i), 0, MaxRank);
            Stats = new ExpeditionStats
            {
                BestDay = Mathf.Max(0, PlayerPrefs.GetInt(Prefix + "BestDay")),
                PendingDay = ExpeditionLoop.ClampDay(PlayerPrefs.GetInt(RunPrefix + "PendingDay", 1)),
                PendingSeed = PlayerPrefs.GetInt(RunPrefix + "PendingSeed", 0),
                PendingHouse = PlayerPrefs.GetInt(RunPrefix + "PendingHouse", 0),
                InRun = PlayerPrefs.GetInt(RunPrefix + "InRun", 0),
                InRunDay = PlayerPrefs.GetInt(RunPrefix + "InRunDay", 1),
                InRunSeconds = PlayerPrefs.GetInt(RunPrefix + "InRunSeconds", 0),
                Runs = Count("Runs"), Extractions = Count("Extractions"), Retreats = Count("Retreats"),
                Deaths = Count("Deaths"), BestHaul = Count("BestHaul"), Rites = Count("Rites"),
                MarksEarned = Count("MarksEarned"), LongestStreak = Count("LongestStreak")
            };
            // Older saves: no LongestStreak (derived from BestDay) and no PendingHouse (the house is picked again once).
            Stats.Repair();
            Tips = ExpeditionLoop.InitialTips(PlayerPrefs.HasKey(TipsKey), PlayerPrefs.GetInt(TipsKey, 0), Stats.BestDay);
            LastReward = 0;
            LastEntry = null;
            // A previous session closed during a run: it counts as abandoned, so quitting never dodges a loss.
            // GameSession passes it on to DDA once (TakeRecoveredAbandon) and the menu shows it once.
            RecoveredAbandon = Stats.RecoverInterrupted();
            recoveredForDda = RecoveredAbandon;
            if (RecoveredAbandon != null) Save();
        }

        private static ExpeditionStats.Entry recoveredForDda;

        // The recovered abandon for DDA, handed out once per start-up; null afterwards.
        internal static ExpeditionStats.Entry TakeRecoveredAbandon()
        {
            ExpeditionStats.Entry entry = recoveredForDda;
            recoveredForDda = null;
            return entry;
        }

        // The menu banner shows the recovered abandon once, then it is gone for the rest of the session.
        internal static void ClearRecoveredAbandon() => RecoveredAbandon = null;

        private static int Count(string key) => Mathf.Max(0, PlayerPrefs.GetInt(RunPrefix + key, 0));

        // Finish is skipped for training and telemetry runs, so each run clears the previous run's reward first.
        internal static void BeginRun()
        {
            LastReward = 0;
            LastEntry = null;
        }

        // Entering the house: from here a quit or crash is recorded as an abandoned run at the next start.
        internal static void EnterHouse(int day)
        {
            if (!Stats.AcceptsDay(day)) return;
            Stats.Begin(day);
            PlayerPrefs.SetInt(RunPrefix + "InRun", Stats.InRun);
            PlayerPrefs.SetInt(RunPrefix + "InRunDay", Stats.InRunDay);
            PlayerPrefs.SetInt(RunPrefix + "InRunSeconds", Stats.InRunSeconds);
            PlayerPrefs.Save();
        }

        // Time inside the open run (GameSession: on pause and every CheckpointSeconds), for a recovered abandon.
        internal static void Checkpoint(float seconds)
        {
            if (!Stats.Checkpoint(seconds)) return;
            PlayerPrefs.SetInt(RunPrefix + "InRunSeconds", Stats.InRunSeconds);
            PlayerPrefs.Save();
        }

        // A freshly rolled house is saved as soon as it exists, so backing out of the briefing (Main Menu, then
        // Continue) brings back the same house and roster instead of a free reroll. house is the winner's slot in
        // the seed's candidate pool, so the replay builds that exact house whatever D does. Finish() replaces both.
        internal static void ReserveSeed(int day, int seed, int house)
        {
            if (!Stats.Reserve(day, seed, house)) return;
            PlayerPrefs.SetInt(RunPrefix + "PendingSeed", Stats.PendingSeed);
            PlayerPrefs.SetInt(RunPrefix + "PendingHouse", Stats.PendingHouse);
            PlayerPrefs.Save();
        }

        internal static bool Buy(Gear gear)
        {
            int price = Cost(gear);
            if (Rank(gear) >= MaxRank || Credits < price) return false;
            Credits -= price;
            ranks[(int)gear]++;
            PlayerPrefs.SetInt(Prefix + gear, Rank(gear));
            Save();
            return true;
        }

        internal static ExpeditionStats.Entry Finish(int day, RunOutcome outcome, int haul, int quota, bool riteDone,
            int seed, int house)
        {
            if (!Stats.AcceptsDay(day))
            {
                // Not the saved day (see ExpeditionStats.AcceptsDay): show the result, record nothing.
                LastEntry = new ExpeditionStats.Entry { Outcome = outcome, Day = day, NextDay = Stats.ContinueDay, Haul = haul };
                LastReward = 0;
                return LastEntry;
            }
            LastEntry = Stats.Record(day, outcome, haul, quota, riteDone, seed, house);
            LastReward = LastEntry.Marks;
            Credits = Mathf.Min(Credits, int.MaxValue - LastReward) + LastReward;
            Save();
            return LastEntry;
        }

        internal static void SetTips(int mask)
        {
            if (mask == Tips) return;
            Tips = mask;
            PlayerPrefs.SetInt(TipsKey, Tips);
            PlayerPrefs.Save();
        }

        internal static void SetCaptions(bool on)
        {
            AudioSettingsStore.Captions = on;
            AudioSettingsStore.Save();
        }

        private static void Save()
        {
            PlayerPrefs.SetInt(Prefix + "Marks", Credits);
            PlayerPrefs.SetInt(Prefix + "BestDay", Stats.BestDay);
            PlayerPrefs.SetInt(RunPrefix + "PendingDay", Stats.PendingDay);
            PlayerPrefs.SetInt(RunPrefix + "PendingSeed", Stats.PendingSeed);
            PlayerPrefs.SetInt(RunPrefix + "PendingHouse", Stats.PendingHouse);
            PlayerPrefs.SetInt(RunPrefix + "InRun", Stats.InRun);
            PlayerPrefs.SetInt(RunPrefix + "InRunDay", Stats.InRunDay);
            PlayerPrefs.SetInt(RunPrefix + "InRunSeconds", Stats.InRunSeconds);
            PlayerPrefs.SetInt(RunPrefix + "Runs", Stats.Runs);
            PlayerPrefs.SetInt(RunPrefix + "Extractions", Stats.Extractions);
            PlayerPrefs.SetInt(RunPrefix + "Retreats", Stats.Retreats);
            PlayerPrefs.SetInt(RunPrefix + "Deaths", Stats.Deaths);
            PlayerPrefs.SetInt(RunPrefix + "BestHaul", Stats.BestHaul);
            PlayerPrefs.SetInt(RunPrefix + "Rites", Stats.Rites);
            PlayerPrefs.SetInt(RunPrefix + "MarksEarned", Stats.MarksEarned);
            PlayerPrefs.SetInt(RunPrefix + "LongestStreak", Stats.LongestStreak);
            PlayerPrefs.Save();
        }
    }
}
