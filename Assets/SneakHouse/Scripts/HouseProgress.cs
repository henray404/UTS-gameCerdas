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
                InRun = PlayerPrefs.GetInt(RunPrefix + "InRun", 0),
                InRunDay = PlayerPrefs.GetInt(RunPrefix + "InRunDay", 1),
                Runs = Count("Runs"), Extractions = Count("Extractions"), Retreats = Count("Retreats"),
                Deaths = Count("Deaths"), BestHaul = Count("BestHaul"), Rites = Count("Rites"),
                MarksEarned = Count("MarksEarned"), LongestStreak = Count("LongestStreak")
            };
            Tips = ExpeditionLoop.InitialTips(PlayerPrefs.HasKey(TipsKey), PlayerPrefs.GetInt(TipsKey, 0), Stats.BestDay);
            LastReward = 0;
            LastEntry = null;
            // A previous session closed during a run: it counts as abandoned, so quitting never dodges a loss.
            RecoveredAbandon = Stats.RecoverInterrupted();
            if (RecoveredAbandon != null) Save();
        }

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
            Stats.Begin(day);
            PlayerPrefs.SetInt(RunPrefix + "InRun", Stats.InRun);
            PlayerPrefs.SetInt(RunPrefix + "InRunDay", Stats.InRunDay);
            PlayerPrefs.Save();
        }

        // A freshly rolled house is saved as soon as it exists, so backing out of the briefing (Main Menu, then
        // Continue) brings back the same house and roster instead of a free reroll. Finish() replaces it per outcome.
        internal static void ReserveSeed(int day, int seed)
        {
            if (seed == 0 || ExpeditionLoop.ClampDay(day) != Stats.ContinueDay || Stats.PendingSeed == seed) return;
            Stats.PendingSeed = seed;
            PlayerPrefs.SetInt(RunPrefix + "PendingSeed", seed);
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

        internal static ExpeditionStats.Entry Finish(int day, RunOutcome outcome, int haul, int quota, bool riteDone, int seed)
        {
            LastEntry = Stats.Record(day, outcome, haul, quota, riteDone, seed);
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
            PlayerPrefs.SetInt(RunPrefix + "InRun", Stats.InRun);
            PlayerPrefs.SetInt(RunPrefix + "InRunDay", Stats.InRunDay);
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
