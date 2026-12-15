using UnityEngine;

namespace SneakHouse
{
    // Equipment only affects expeditions. Campaign scores and training share the original tuning.
    internal static class HouseProgress
    {
        internal enum Gear { Pack, Lamp, Boots }
        internal const int MaxRank = 3;
        private const string Prefix = "HollowHouse.Workshop.v1.";
        private static readonly int[] ranks = new int[3];
        internal static int Credits { get; private set; }
        internal static int BestDay { get; private set; }
        internal static int LastReward { get; private set; }
        internal static int Rank(Gear gear) => ranks[(int)gear];
        internal static int Cost(Gear gear) => (Rank(gear) + 1) * 3;
        internal static float DrainMultiplier => 1f - Rank(Gear.Lamp) * .1f;
        internal static float SprintMultiplier => 1f - Rank(Gear.Boots) * .1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        internal static void Load()
        {
            Credits = Mathf.Max(0, PlayerPrefs.GetInt(Prefix + "Marks"));
            BestDay = Mathf.Max(0, PlayerPrefs.GetInt(Prefix + "BestDay"));
            for (int i = 0; i < ranks.Length; i++)
                ranks[i] = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + (Gear)i), 0, MaxRank);
            LastReward = 0;
        }

        // Finish is skipped for training and telemetry runs, so each run clears the previous run's reward first.
        internal static void BeginRun() => LastReward = 0;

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

        internal static void Finish(int day, bool won, int surplus)
        {
            LastReward = won ? 3 + Mathf.Min(3, day - 1) + Mathf.Clamp(surplus / 30, 0, 3) : 0;
            if (!won) return;
            Credits = Mathf.Min(Credits, int.MaxValue - LastReward) + LastReward;
            BestDay = Mathf.Max(BestDay, day);
            Save();
        }

        private static void Save()
        {
            PlayerPrefs.SetInt(Prefix + "Marks", Credits);
            PlayerPrefs.SetInt(Prefix + "BestDay", BestDay);
            PlayerPrefs.Save();
        }
    }
}
