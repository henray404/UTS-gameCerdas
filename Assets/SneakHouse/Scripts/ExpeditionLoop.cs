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

        // A house is picked from a pool of candidate seeds poolSeed, poolSeed + 1, ... (ModularLayout). Which candidate
        // wins depends on the DDA layout target and on the previous day's topology, so replaying only the pool seed can
        // build another house. A replay therefore also keeps the winner's slot: 1 + (winner - poolSeed), 0 = unknown.
        internal const int HousePoolSize = 12;

        // Slot of a winning candidate seed in its pool; 0 when it is not a member (unknown or corrupt).
        internal static int HouseSlot(int poolSeed, int houseSeed)
        {
            int offset = unchecked(houseSeed - poolSeed);
            return offset >= 0 && offset < HousePoolSize ? offset + 1 : 0;
        }

        internal static bool ValidSlot(int slot) => slot >= 1 && slot <= HousePoolSize;

        // Candidate seed to rebuild for a saved slot; false = pick from the pool again (old saves have no slot).
        internal static bool TryHouseSeed(int poolSeed, int slot, out int houseSeed)
        {
            houseSeed = ValidSlot(slot) ? unchecked(poolSeed + slot - 1) : 0;
            return ValidSlot(slot);
        }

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
        // PendingHouse: slot of the house built from PendingSeed (ExpeditionLoop.HouseSlot), 0 = unknown.
        // InRunSeconds: time inside at the last checkpoint of the open run, so a recovered abandon is weighted by it.
        internal int PendingDay = 1, PendingSeed, PendingHouse, InRun, InRunDay, InRunSeconds;
        internal int Runs, Extractions, Retreats, Deaths, BestDay, BestHaul, Rites, MarksEarned, LongestStreak;

        // What the results screen highlights for the run just recorded.
        internal sealed class Entry
        {
            internal RunOutcome Outcome;
            internal int Day, NextDay, Marks, Haul;
            internal bool NewBestDay, NewBestHaul, RiteDone;
            // Recovered abandons only: seconds inside at the last checkpoint before the game closed.
            internal int Seconds;
        }

        // Repairs values loaded from an older or edited save. LongestStreak was added after BestDay and always equals
        // it (both take the highest extracted day), so an old save that has only BestDay gets it back.
        internal void Repair()
        {
            LongestStreak = Math.Max(LongestStreak, BestDay);
            if (PendingSeed == 0 || !ExpeditionLoop.ValidSlot(PendingHouse)) PendingHouse = 0;
            InRunSeconds = Math.Max(0, InRunSeconds);
        }

        internal void Begin(int day)
        {
            InRun = 1;
            InRunDay = ExpeditionLoop.ClampDay(day);
            InRunSeconds = 0;
        }

        // Time inside the open run, saved now and then so an interrupted run can be weighted. Never moves backwards.
        internal bool Checkpoint(float seconds)
        {
            if (InRun == 0 || float.IsNaN(seconds)) return false;
            int whole = seconds >= int.MaxValue ? int.MaxValue : Math.Max(0, (int)seconds);
            if (whole <= InRunSeconds) return false;
            InRunSeconds = whole;
            return true;
        }

        // A freshly rolled house is kept for the day the player will continue, so backing out of the briefing brings
        // the same house back. house is the winner's slot (0 = unknown). Returns true when something changed.
        internal bool Reserve(int day, int seed, int house)
        {
            if (seed == 0 || ExpeditionLoop.ClampDay(day) != ContinueDay) return false;
            if (!ExpeditionLoop.ValidSlot(house)) house = 0;
            if (PendingSeed == seed && PendingHouse == house) return false;
            PendingSeed = seed;
            PendingHouse = house;
            return true;
        }

        // quota is the day's quota: marks pay for the surplus above it. house is the slot of the house that was
        // played (ExpeditionLoop.HouseSlot); a retreat keeps it with the seed.
        internal Entry Record(int day, RunOutcome outcome, int haul, int quota, bool riteDone, int seed, int house = 0)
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
            bool keep = ExpeditionLoop.KeepsSeed(outcome) && seed != 0;
            PendingSeed = keep ? seed : 0;
            PendingHouse = keep && ExpeditionLoop.ValidSlot(house) ? house : 0;
            InRunSeconds = 0;
            return entry;
        }

        // An in-run flag left from a closed tab or crash: count it as abandoned so quitting never dodges a loss.
        // The entry carries the last checkpointed time inside, so DDA can weigh it like a pause-menu abandon.
        internal Entry RecoverInterrupted()
        {
            if (InRun == 0) return null;
            int seconds = InRunSeconds;
            Entry entry = Record(InRunDay, RunOutcome.Abandoned, 0, 0, false, 0);
            entry.Seconds = seconds;
            return entry;
        }

        // Only the saved day can be recorded: a run on any other day (e.g. one reached through F3 practice runs,
        // which are not saved) must not pay marks, move Best Day or replace the pending house.
        internal bool AcceptsDay(int day) => ExpeditionLoop.ClampDay(day) == ContinueDay;

        // Seed to replay when continuing: only a retreat keeps its house.
        internal int ContinueSeed => PendingSeed;
        // Slot of that house in its pool (0 = pick again: no seed, or an old save without the slot).
        internal int ContinueHouse => PendingSeed != 0 ? PendingHouse : 0;
        internal int ContinueDay => ExpeditionLoop.ClampDay(PendingDay);

        private static int Add(int value, int amount) => value > int.MaxValue - amount ? int.MaxValue : value + amount;
    }
}
