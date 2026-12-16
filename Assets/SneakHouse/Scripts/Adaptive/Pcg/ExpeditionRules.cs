using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]

namespace SneakHouse.Pcg
{
    internal static class ExpeditionRules
    {
        internal const int SlotCount = 4;
        internal const int MaxMonsters = 4;
        // Day 1 teaches one readable threat: the Warden (roster id "bogo") when the roster has it.
        internal const string IntroMonsterId = "bogo";
        // Later days escalate through count, quota, rooms and pacing, not chase speed. The chase band sits above the
        // player's walk (2.6 m/s) so a seen player must sprint or break sight, and below the sprint (4.2 m/s).
        internal const float MinChaseSpeed = 3.2f, MaxChaseSpeed = 3.6f;

        internal static int LootValue(int depth) => 24 + 6 * Math.Min(depth, 6);
        internal static int Quota(int day) => 96 + 12 * (Math.Min(day, 5) - 1);
        internal static int RoomCount(int day) => 12 + 2 * Math.Min(2, (day - 1) / 2);
        internal static float Difficulty(int day) => .22f + .13f * (Math.Min(day, 6) - 1);
        // Win/death table for callers that only know won or lost. ExpeditionLoop.NextDay adds the retreat case.
        internal static int NextDay(int day, bool won) => won ? Math.Min(day, int.MaxValue - 1) + 1 : 1;

        // 1, 2, 2, 3, 3, 4, 4 ...: one threat on Day 1, then one more every second day, capped.
        internal static int BaseMonsters(int day) => Math.Min(MaxMonsters, 1 + Math.Max(1, day) / 2);

        // Day 1 always has exactly one monster. Later the DDA delta (-1..+1) applies,
        // but never more monsters than the day number or the usable roster.
        internal static int MonsterCount(int day, int ddaDelta, int available)
        {
            int cap = Math.Min(MaxMonsters, Math.Max(0, available));
            if (cap == 0) return 0;
            if (day <= 1) return 1;
            int wanted = BaseMonsters(day) + Math.Max(-1, Math.Min(1, ddaDelta));
            return Math.Max(1, Math.Min(Math.Min(cap, day), wanted));
        }

        private static int Pressure(int day) => Math.Max(0, Math.Min(day - 1, 5));
        private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Max(0f, Math.Min(1f, t));

        // Seconds before the first monster enters. Day 1 leaves time to read the house and find the first relic;
        // later days shorten the calm but never below 10 s (8 s at the highest D).
        internal static float FirstArrival(int day, float difficulty) => day <= 1
            ? 40f * Lerp(1.15f, .90f, difficulty)
            : Math.Max(10f, 16f - Pressure(day) * 2f) * Lerp(1.25f, .80f, difficulty);

        internal static float ArrivalInterval(int day, float difficulty) =>
            (30f - Pressure(day) * 2f) * Lerp(1.25f, .80f, difficulty);

        // Taking the first relic wakes the house: the first arrival moves up to this many seconds later.
        internal static float LootArrivalDelay(int day) => day <= 1 ? 12f : 6f;

        // Campaign tuning row used for monster perception on this day (1-based, at most 6).
        internal static int TuningLevel(int day) => Math.Max(1, Math.Min(6, day + (day < 6 ? 1 : 0)));

        internal static float ChaseSpeed(float tunedSpeed) => Math.Max(MinChaseSpeed, Math.Min(tunedSpeed, MaxChaseSpeed));
    }
}
