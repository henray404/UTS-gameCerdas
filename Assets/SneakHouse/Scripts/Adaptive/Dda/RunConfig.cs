using System;

namespace SneakHouse
{
    public enum RunMode { Campaign, Endless }

    // Konfigurasi satu run, dibekukan saat dibuat (semua properti getter-only).
    // Retry = RunConfig baru (map, loot, spawn baru).
    public sealed class RunConfig
    {
        public const int SlotCapacity = 4;

        public RunMode Mode { get; }
        public int Number { get; }            // level (Campaign, 1..6) atau day (Endless, mulai 1)
        public int Quota { get; }             // nilai loot minimum untuk extraction sukses
        public int MinRooms { get; }
        public int MaxRooms { get; }
        public int LootMinValue { get; }
        public int LootMaxValue { get; }
        public int BaseMonsters { get; }
        public DifficultyProfile Difficulty { get; }

        // Jumlah monster setelah DDA, dijepit 1..MaxMonsters.
        public int Monsters => Math.Max(1, Math.Min(DifficultyProfile.MaxMonsters, BaseMonsters + Difficulty.MonsterDelta));

        public RunConfig(RunMode mode, int number, int quota, int minRooms, int maxRooms,
            int lootMinValue, int lootMaxValue, int baseMonsters, DifficultyProfile difficulty)
        {
            if (number < 1) throw new ArgumentOutOfRangeException(nameof(number), "Level/day mulai dari 1");
            if (mode == RunMode.Campaign && number > 6) throw new ArgumentOutOfRangeException(nameof(number), "Campaign hanya 6 level");
            if (quota < 0) throw new ArgumentOutOfRangeException(nameof(quota), "Quota tidak boleh negatif");
            if (minRooms < 1 || maxRooms < minRooms) throw new ArgumentOutOfRangeException(nameof(maxRooms), "Rentang ruang tidak valid");
            if (lootMinValue < 0 || lootMaxValue < lootMinValue) throw new ArgumentOutOfRangeException(nameof(lootMaxValue), "Rentang nilai loot tidak valid");
            if (baseMonsters < 1 || baseMonsters > DifficultyProfile.MaxMonsters) throw new ArgumentOutOfRangeException(nameof(baseMonsters));
            Mode = mode; Number = number; Quota = quota;
            MinRooms = minRooms; MaxRooms = maxRooms;
            LootMinValue = lootMinValue; LootMaxValue = lootMaxValue;
            BaseMonsters = baseMonsters;
            Difficulty = difficulty ?? throw new ArgumentNullException(nameof(difficulty));
        }
    }
}
