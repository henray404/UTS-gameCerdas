using System;

namespace SneakHouse
{
    // How an Endless day ended. Retreated = walked out of the porch alive below quota.
    // Abandoned = left through the pause menu or closed the game mid-run; it costs as much as a death.
    internal enum RunOutcome { Extracted, Retreated, Died, Abandoned }

    // One-shot contextual tips for new players. Stored as a bit mask, each tip shows once per profile.
    [Flags]
    internal enum LoopTip
    {
        None = 0, Enter = 1, Loot = 2, Satchel = 4, Threat = 8, Quota = 16, Exit = 32, Rite = 64, Look = 128
    }

    // The Endless loop between two days: outcome -> next day, seed reuse, marks and statistics.
    // No Unity types, so Tests/ExpeditionLoopTests.cs runs it under Mono.
    internal static class ExpeditionLoop
    {
        internal const int MaxDay = 999;
        internal const int RiteBonus = 2;
        internal const int MaxSurplusBonus = 3;
        internal const int SurplusStep = 30;
        internal const int BasicTips = (int)(LoopTip.Enter | LoopTip.Loot | LoopTip.Satchel | LoopTip.Threat |
            LoopTip.Quota | LoopTip.Exit | LoopTip.Look);

        // caught/lost nerve inside -> Died; at the porch -> extracted with quota, otherwise a retreat.
        internal static RunOutcome Classify(bool atExit, bool quotaMet, bool died)
        {
            if (died || !atExit) return RunOutcome.Died;
            return quotaMet ? RunOutcome.Extracted : RunOutcome.Retreated;
        }

        internal static bool IsWin(RunOutcome outcome) => outcome == RunOutcome.Extracted;

        // Death and abandoning both restart the expedition; a retreat repeats the day.
        internal static int NextDay(int day, RunOutcome outcome)
        {
            day = ClampDay(day);
            switch (outcome)
            {
                case RunOutcome.Extracted: return Math.Min(MaxDay, day + 1);
                case RunOutcome.Retreated: return day;
                default: return 1;
            }
        }

        // Retreating replays the same house: no free layout rerolls by walking straight out.
        internal static bool KeepsSeed(RunOutcome outcome) => outcome == RunOutcome.Retreated;

        // Base 3, +1 per day up to +3, +1 per 30 surplus up to +3, +2 for the optional rite. Only extractions pay.
        internal static int Marks(int day, RunOutcome outcome, int surplus, bool riteDone)
        {
            if (outcome != RunOutcome.Extracted) return 0;
            day = ClampDay(day);
            int dayBonus = Math.Min(3, day - 1);
            int surplusBonus = surplus <= 0 ? 0 : Math.Min(MaxSurplusBonus, surplus / SurplusStep);
            return 3 + dayBonus + surplusBonus + (riteDone ? RiteBonus : 0);
        }

        internal static int ClampDay(int day) => Math.Max(1, Math.Min(MaxDay, day));

        // A profile from before tips existed (no key) that already cleared Day 2 is not a new player.
        internal static int InitialTips(bool hasKey, int stored, int bestDay)
        {
            if (hasKey) return stored;
            return bestDay >= 2 ? BasicTips : 0;
        }

        internal static bool ShouldShowTip(int seen, LoopTip tip) => tip != LoopTip.None && (seen & (int)tip) == 0;

        internal static int MarkTip(int seen, LoopTip tip) => seen | (int)tip;

        // Losing window focus, or losing a pointer lock the run already had, pauses a live run.
        // A lock that was never granted (WebGL before the first click) only shows a "click to look" prompt.
        internal static bool ShouldAutoPause(bool playing, bool focused, bool wantsLock, bool hadLock, bool locked)
        {
            if (!playing) return false;
            if (!focused) return true;
            return wantsLock && hadLock && !locked;
        }
    }

    // Persistent Endless statistics. HouseProgress loads and saves the fields; this class only applies rules.
    internal sealed class ExpeditionStats
    {
        internal int PendingDay = 1, PendingSeed, InRun, InRunDay;
        internal int Runs, Extractions, Retreats, Deaths, BestDay, BestHaul, Rites, MarksEarned, LongestStreak;

        // What the results screen highlights for the run just recorded.
        internal sealed class Entry
        {
            internal RunOutcome Outcome;
            internal int Day, NextDay, Marks, Haul;
            internal bool NewBestDay, NewBestHaul, RiteDone;
        }

        internal void Begin(int day)
        {
            InRun = 1;
            InRunDay = ExpeditionLoop.ClampDay(day);
        }

        // quota is the day's quota: marks pay for the surplus above it.
        internal Entry Record(int day, RunOutcome outcome, int haul, int quota, bool riteDone, int seed)
        {
            day = ExpeditionLoop.ClampDay(day);
            var entry = new Entry
            {
                Outcome = outcome, Day = day, Haul = Math.Max(0, haul), RiteDone = riteDone,
                NextDay = ExpeditionLoop.NextDay(day, outcome)
            };
            InRun = 0;
            Runs = Add(Runs, 1);
            if (riteDone) Rites = Add(Rites, 1);
            switch (outcome)
            {
                case RunOutcome.Extracted:
                    Extractions = Add(Extractions, 1);
                    entry.NewBestDay = day > BestDay;
                    BestDay = Math.Max(BestDay, day);
                    LongestStreak = Math.Max(LongestStreak, day);
                    entry.NewBestHaul = entry.Haul > BestHaul;
                    BestHaul = Math.Max(BestHaul, entry.Haul);
                    break;
                case RunOutcome.Retreated: Retreats = Add(Retreats, 1); break;
                default: Deaths = Add(Deaths, 1); break;
            }
            entry.Marks = ExpeditionLoop.Marks(day, outcome, entry.Haul - quota, riteDone);
            MarksEarned = Add(MarksEarned, entry.Marks);
            PendingDay = entry.NextDay;
            PendingSeed = ExpeditionLoop.KeepsSeed(outcome) ? seed : 0;
            return entry;
        }

        // An in-run flag left from a closed tab or crash: count it as abandoned so quitting never dodges a loss.
        internal Entry RecoverInterrupted()
        {
            if (InRun == 0) return null;
            return Record(InRunDay, RunOutcome.Abandoned, 0, 0, false, 0);
        }

        // Seed to replay when continuing: only a retreat keeps its house.
        internal int ContinueSeed => PendingSeed;
        internal int ContinueDay => ExpeditionLoop.ClampDay(PendingDay);

        private static int Add(int value, int amount) => value > int.MaxValue - amount ? int.MaxValue : value + amount;
    }
}
