using System;
using SneakHouse.Pcg;

namespace SneakHouse
{
    // Endless Expedition: what one day plus the DDA offset means for the next run. Pure, so the Results screen,
    // F2 and the simulation use the same numbers as the runtime (plans/eas-adaptive.md bagian 3b).
    //
    // Two separate axes:
    //   day curve  = ExpeditionRules.Difficulty(day): the designed ramp (rooms, quota, pressure, monsters).
    //   DDA offset = D - 0.50: the player's measured skill. D = 0.50 plays exactly the designed curve.
    // Levers DDA may move between runs (never during a run, never in front of the player):
    //   route complexity (layout target), arrival timing, spawn distance, spare resources, search time.
    public static class EndlessDifficulty
    {
        public const float NeutralD = .5f;
        // Layout target = day curve + LayoutGain * (D - 0.50); D 0.10 -> -0.20, D 0.95 -> +0.225.
        public const float LayoutGain = .5f, MinLayoutTarget = .05f, MaxLayoutTarget = .95f;
        // Monster arrival distance from the player (ModularExpedition SpawnDistance = 8 m at D 0.50).
        public const float BaseSpawnDistance = 8f, SpawnDistanceGain = .4f, MinSpawnDistance = 6.5f;
        // Reference duration of an Endless run: 60 s + 20 s per room (12 rooms = 5:00, 16 rooms = 6:20).
        // Calibration guess from layout size; UNVERIFIED until playtest telemetry exists.
        public const float ReferenceBaseSeconds = 60f, ReferenceSecondsPerRoom = 20f;

        public static float DayCurve(int day) => ExpeditionRules.Difficulty(Math.Max(1, day));

        public static float LayoutTarget(int day, float d, bool adaptive)
        {
            float curve = DayCurve(day);
            if (!adaptive) return curve;
            float offset = LayoutGain * (Clamp01(d) - NeutralD);
            return Math.Max(MinLayoutTarget, Math.Min(MaxLayoutTarget, curve + offset));
        }

        public static int Pressure(int day) => Math.Min(Math.Max(1, day) - 1, 5);

        // ---- Mirrors of the Endless loop rules on expedition-overhaul (13408e4..d07f414). ----
        // MERGE: replace each body with the named call (ExpeditionRules / ExpeditionLoop are not in this branch yet).
        // Tests/DdaPolicyTests.cs pins the values so the switch is checked.

        // ExpeditionRules.BaseMonsters(day): 1, 2, 2, 3, 3, 4, 4 ... (Day 1 teaches one threat).
        public const int MaxEndlessMonsters = 4;
        public static int BaseMonsters(int day) => Math.Min(MaxEndlessMonsters, 1 + Math.Max(1, day) / 2);

        // ExpeditionRules.MonsterCount(day, ddaDelta, available): Day 1 always 1; later base + delta (-1..+1),
        // never more than the day number or the usable roster.
        public static int MonsterCount(int day, int ddaDelta, int available)
        {
            int cap = Math.Min(MaxEndlessMonsters, Math.Max(0, available));
            if (cap == 0) return 0;
            if (day <= 1) return 1;
            int wanted = BaseMonsters(day) + Math.Max(-1, Math.Min(1, ddaDelta));
            return Math.Max(1, Math.Min(Math.Min(cap, day), wanted));
        }

        // ExpeditionRules.FirstArrival / ArrivalInterval, fed with the run's target difficulty (the layout target).
        public static float FirstArrivalSeconds(int day, float layoutTarget) => day <= 1
            ? 40f * Lerp(1.15f, .90f, layoutTarget)
            : Math.Max(10f, 16f - Pressure(day) * 2f) * Lerp(1.25f, .80f, layoutTarget);
        public static float SpawnIntervalSeconds(int day, float layoutTarget) =>
            (30f - Pressure(day) * 2f) * Lerp(1.25f, .80f, layoutTarget);

        // ExpeditionLoop.NextDay(day, outcome): extraction advances, a retreat repeats the day, death/abandon -> Day 1.
        public static int NextDay(int day, DdaOutcome outcome)
        {
            day = Math.Max(1, day);
            switch (outcome)
            {
                case DdaOutcome.Extracted: return Math.Min(999, day + 1);
                case DdaOutcome.Retreated: return day;
                default: return 1;
            }
        }

        // ExpeditionLoop.Marks(day, outcome, surplus, riteDone): only extractions pay.
        public static int Marks(int day, DdaOutcome outcome, int surplus, bool riteDone)
        {
            if (outcome != DdaOutcome.Extracted) return 0;
            day = Math.Max(1, day);
            return 3 + Math.Min(3, day - 1) + (surplus <= 0 ? 0 : Math.Min(3, surplus / 30)) + (riteDone ? 2 : 0);
        }
        // ---- end of mirrors ----

        private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Max(0f, Math.Min(1f, t));

        public static float SpawnDistance(float d) =>
            Math.Max(MinSpawnDistance, BaseSpawnDistance * (1f + SpawnDistanceGain * (NeutralD - Clamp01(d))));

        public static int Monsters(int day, DifficultyProfile profile, int rosterCap) =>
            MonsterCount(day, profile != null ? profile.MonsterDelta : 0, Math.Max(1, rosterCap));

        public static int BaseCans(int day) => Math.Max(2, 4 - Pressure(day) / 2);

        public static int Cans(int day, DifficultyProfile profile, int packRank) =>
            Math.Max(1, BaseCans(day) + (profile != null ? profile.ExtraCans : 0)) + Math.Max(0, packRank);

        // Same as ResourceSpawnRules.ComputeTargetCounts(profile, 1, 1, ...).
        public static int Batteries(DifficultyProfile profile) => Math.Max(1, 1 + (profile != null ? profile.ExtraBatteries : 0));
        public static int Pills(DifficultyProfile profile) => Math.Max(0, 1 + (profile != null ? profile.ExtraSanityPills : 0));

        public static float ReferenceSeconds(int rooms) =>
            ReferenceBaseSeconds + ReferenceSecondsPerRoom * Math.Max(1, rooms);

        public static float ReferenceSecondsForDay(int day) => ReferenceSeconds(ExpeditionRules.RoomCount(Math.Max(1, day)));

        // 0 for Campaign (endlessDay 0) and Day 1; +0.05 per day up to Day 6 (+0.25). Defined in DdaPolicy.
        public static float ChallengeCredit(int endlessDay) => DdaPolicy.ChallengeCredit(endlessDay);

        private static float Clamp01(float v) => float.IsNaN(v) ? NeutralD : Math.Max(0f, Math.Min(1f, v));
    }
}
