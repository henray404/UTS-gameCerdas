using System;
using SneakHouse;
using SneakHouse.Pcg;

public static class ExpeditionLoopTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    public static int Main()
    {
        Outcomes();
        Marks();
        StreakAndStats();
        HouseReplay();
        DayCurve();
        TipsAndPause();
        FieldNotes();
        Console.WriteLine("PASS: " + checks + " expedition loop assertions");
        return 0;
    }

    private static void Outcomes()
    {
        Check(ExpeditionLoop.Classify(true, true, false) == RunOutcome.Extracted, "Porch with quota extracts");
        Check(ExpeditionLoop.Classify(true, false, false) == RunOutcome.Retreated, "Porch under quota retreats");
        Check(ExpeditionLoop.Classify(true, true, true) == RunOutcome.Died, "A catch on the porch is still a death");
        Check(ExpeditionLoop.Classify(false, true, false) == RunOutcome.Died, "Ending inside the house (lost nerve) is a death");
        for (int day = 1; day <= 12; day++)
        {
            Check(ExpeditionLoop.NextDay(day, RunOutcome.Extracted) == day + 1, "Extraction advances the day");
            Check(ExpeditionLoop.NextDay(day, RunOutcome.Retreated) == day, "Retreat repeats the day");
            Check(ExpeditionLoop.NextDay(day, RunOutcome.Died) == 1, "Death resets to Day 1");
            Check(ExpeditionLoop.NextDay(day, RunOutcome.Abandoned) == 1, "Abandoning costs as much as dying");
            // The old table (used by PCG tests) agrees with the new one for wins and deaths.
            Check(ExpeditionRules.NextDay(day, true) == ExpeditionLoop.NextDay(day, RunOutcome.Extracted) &&
                ExpeditionRules.NextDay(day, false) == ExpeditionLoop.NextDay(day, RunOutcome.Died), "Rule tables agree");
        }
        Check(ExpeditionLoop.NextDay(ExpeditionLoop.MaxDay, RunOutcome.Extracted) == ExpeditionLoop.MaxDay, "Day is bounded");
        Check(ExpeditionLoop.NextDay(-4, RunOutcome.Retreated) == 1, "Corrupt day clamps to 1");
        Check(ExpeditionLoop.KeepsSeed(RunOutcome.Retreated) && !ExpeditionLoop.KeepsSeed(RunOutcome.Extracted) &&
            !ExpeditionLoop.KeepsSeed(RunOutcome.Died) && !ExpeditionLoop.KeepsSeed(RunOutcome.Abandoned),
            "Only a retreat replays its house (no reroll by walking out)");
    }

    private static void Marks()
    {
        Check(ExpeditionLoop.Marks(1, RunOutcome.Extracted, 0, false) == 3, "Day 1 base reward");
        Check(ExpeditionLoop.Marks(4, RunOutcome.Extracted, 0, false) == 6, "Day bonus +1 per day");
        Check(ExpeditionLoop.Marks(40, RunOutcome.Extracted, 0, false) == 6, "Day bonus capped at +3");
        Check(ExpeditionLoop.Marks(1, RunOutcome.Extracted, 65, false) == 5, "+1 per 30 surplus");
        Check(ExpeditionLoop.Marks(1, RunOutcome.Extracted, 10000, false) == 6, "Surplus bonus capped at +3");
        Check(ExpeditionLoop.Marks(1, RunOutcome.Extracted, -50, false) == 3, "Negative surplus never subtracts");
        Check(ExpeditionLoop.Marks(2, RunOutcome.Extracted, 0, true) == 4 + ExpeditionLoop.RiteBonus, "Rite bonus");
        foreach (RunOutcome lost in new[] { RunOutcome.Retreated, RunOutcome.Died, RunOutcome.Abandoned })
            Check(ExpeditionLoop.Marks(9, lost, 500, true) == 0, "Only extraction pays marks: " + lost);
        int best = 0;
        for (int day = 1; day <= 50; day++) best = Math.Max(best, ExpeditionLoop.Marks(day, RunOutcome.Extracted, 1000, true));
        Check(best == 3 + 3 + 3 + ExpeditionLoop.RiteBonus, "One run can never pay more than 11 marks");

        // Anti-farming: re-running Day 1 after a death pays less per run than continuing the streak.
        int farm = 0, push = 0;
        for (int i = 0; i < 6; i++)
        {
            farm += ExpeditionLoop.Marks(1, RunOutcome.Extracted, 0, false);
            push += ExpeditionLoop.Marks(1 + i, RunOutcome.Extracted, 0, false);
        }
        Check(push > farm, "Pushing the streak out-earns farming Day 1");
    }

    private static void StreakAndStats()
    {
        var stats = new ExpeditionStats();
        Check(stats.ContinueDay == 1 && stats.ContinueSeed == 0, "Fresh profile starts Day 1 with a new house");

        stats.Begin(1);
        Check(stats.AcceptsDay(1) && !stats.AcceptsDay(2) && !stats.AcceptsDay(6),
            "Only the saved day can be recorded (an F3 practice day skip cannot pay marks or move Best Day)");
        ExpeditionStats.Entry win = stats.Record(1, RunOutcome.Extracted, 130, 96, false, 777);
        Check(win.NextDay == 2 && stats.ContinueDay == 2 && stats.ContinueSeed == 0, "Win leaves Day 2 pending, new seed");
        Check(win.NewBestDay && win.NewBestHaul && stats.BestDay == 1 && stats.BestHaul == 130, "First win sets bests");
        Check(win.Marks == 4 && stats.MarksEarned == 4, "Marks recorded with surplus (34 over quota)");
        Check(stats.InRun == 0, "Finished run clears the in-run flag");

        stats.Begin(2);
        ExpeditionStats.Entry retreat = stats.Record(2, RunOutcome.Retreated, 60, 108, true, 4242);
        Check(retreat.NextDay == 2 && stats.ContinueDay == 2 && stats.ContinueSeed == 4242, "Retreat keeps day and house");
        Check(retreat.Marks == 0 && !retreat.NewBestDay && !retreat.NewBestHaul, "Retreat pays nothing, sets no best");
        Check(stats.Rites == 1, "A finished rite counts even without extraction");

        // Menu visits, Workshop and app restarts only read PendingDay: the streak survives them (P0-1).
        Check(stats.ContinueDay == 2, "Streak survives leaving to the menu");

        stats.Begin(2);
        ExpeditionStats.Entry again = stats.Record(2, RunOutcome.Extracted, 100, 108, false, 4242);
        Check(again.NextDay == 3 && stats.ContinueSeed == 0 && !again.NewBestHaul && again.NewBestDay, "Second try advances");

        // Quit-before-loss: an interrupted run is recorded as abandoned at the next start (P0-2).
        stats.Begin(3);
        Check(stats.InRun == 1 && stats.InRunDay == 3, "Entering the house raises the in-run flag");
        ExpeditionStats.Entry abandoned = stats.RecoverInterrupted();
        Check(abandoned != null && abandoned.Outcome == RunOutcome.Abandoned && stats.ContinueDay == 1 &&
            stats.Deaths == 1 && stats.InRun == 0, "Interrupted run resets the streak and counts as a loss");
        Check(stats.RecoverInterrupted() == null, "Recovery runs once");

        Check(stats.Runs == 4 && stats.Extractions == 2 && stats.Retreats == 1 && stats.BestDay == 2 &&
            stats.LongestStreak == 2, "Statistics add up");

        stats.Begin(1);
        stats.Record(1, RunOutcome.Died, 40, 96, false, 1);
        Check(stats.ContinueDay == 1 && stats.ContinueSeed == 0 && stats.BestDay == 2, "Death keeps personal bests");

        var overflow = new ExpeditionStats { Runs = int.MaxValue, MarksEarned = int.MaxValue - 1 };
        overflow.Record(3, RunOutcome.Extracted, 999, 100, true, 0);
        Check(overflow.Runs == int.MaxValue && overflow.MarksEarned == int.MaxValue, "Counters saturate");
    }

    // Same seed, same house: a replay keeps the winning candidate's slot, not only the pool seed (review P2-1).
    private static void HouseReplay()
    {
        Check(ExpeditionLoop.HouseSlot(1000, 1000) == 1 && ExpeditionLoop.HouseSlot(1000, 1011) == 12, "Pool members map to slots 1..12");
        Check(ExpeditionLoop.HouseSlot(1000, 999) == 0 && ExpeditionLoop.HouseSlot(1000, 1012) == 0, "Seeds outside the pool have no slot");
        Check(ExpeditionLoop.HouseSlot(int.MaxValue - 1, unchecked(int.MaxValue + 2)) == 4, "Slots wrap like the pool's unchecked seed + i");
        Check(ExpeditionLoop.HouseSlot(-3, 0) == 4, "A winner seed of 0 still has a slot (no 0 = unknown clash)");
        for (int pool = -40; pool <= 40; pool += 7)
            for (int i = 0; i < ExpeditionLoop.HousePoolSize; i++)
            {
                int house = unchecked(pool + i);
                int slot = ExpeditionLoop.HouseSlot(pool, house);
                Check(ExpeditionLoop.TryHouseSeed(pool, slot, out int back) && back == house, "Slot round-trips to the winner seed");
            }
        Check(!ExpeditionLoop.TryHouseSeed(5, 0, out _) && !ExpeditionLoop.TryHouseSeed(5, 13, out _) &&
            !ExpeditionLoop.TryHouseSeed(5, -1, out _), "Unknown or corrupt slots fall back to picking from the pool");

        // Reserve at the briefing, then retreat: both keep seed and house; extraction and death clear them.
        var stats = new ExpeditionStats();
        Check(stats.Reserve(1, 555, 3) && stats.ContinueSeed == 555 && stats.ContinueHouse == 3, "A new house is reserved with its slot");
        Check(!stats.Reserve(1, 555, 3), "Reserving the same house again changes nothing (no extra save)");
        Check(stats.Reserve(1, 555, 0) == true && stats.ContinueHouse == 0 && stats.Reserve(1, 555, 3), "A slot can be added to a known seed");
        Check(!stats.Reserve(2, 777, 1) && stats.ContinueSeed == 555, "Only the day the player will continue is reserved");
        Check(!stats.Reserve(1, 0, 2) && stats.ContinueSeed == 555, "Seed 0 is never reserved");
        stats.Reserve(1, 556, 99);
        Check(stats.ContinueSeed == 556 && stats.ContinueHouse == 0, "An out-of-range slot is stored as unknown");
        stats.Begin(1);
        stats.Record(1, RunOutcome.Retreated, 10, 96, false, 900, 5);
        Check(stats.ContinueSeed == 900 && stats.ContinueHouse == 5, "Retreat keeps seed and house");
        stats.Begin(1);
        stats.Record(1, RunOutcome.Extracted, 100, 96, false, 900, 5);
        Check(stats.ContinueSeed == 0 && stats.ContinueHouse == 0, "Extraction rolls a new house next day");
        stats.Reserve(2, 31, 2);
        stats.Begin(2);
        stats.Record(2, RunOutcome.Died, 0, 108, false, 31, 2);
        Check(stats.ContinueSeed == 0 && stats.ContinueHouse == 0, "Death rolls a new house");
        stats.Begin(1);
        stats.Record(1, RunOutcome.Retreated, 0, 96, false, 44);
        Check(stats.ContinueSeed == 44 && stats.ContinueHouse == 0, "Old callers without a slot keep the old behaviour");

        // Old saves: no PendingHouse key (0) and no LongestStreak key (0) next to a BestDay.
        var old = new ExpeditionStats { BestDay = 7, LongestStreak = 0, PendingSeed = 1234, PendingHouse = 0 };
        old.Repair();
        Check(old.LongestStreak == 7, "An old save shows its longest streak from BestDay");
        Check(old.ContinueSeed == 1234 && old.ContinueHouse == 0, "An old pending seed replays by picking from its pool once");
        var stale = new ExpeditionStats { PendingSeed = 0, PendingHouse = 4, InRunSeconds = -5 };
        stale.Repair();
        Check(stale.ContinueHouse == 0 && stale.InRunSeconds == 0, "A slot without a seed and negative time are repaired");

        // An interrupted run carries the last checkpoint, so DDA can weigh the abandon by time inside.
        var run = new ExpeditionStats();
        Check(!run.Checkpoint(30f), "No checkpoint outside a run");
        run.Begin(2);
        Check(run.Checkpoint(20.7f) && run.InRunSeconds == 20, "Checkpoint keeps whole seconds");
        Check(!run.Checkpoint(12f) && !run.Checkpoint(float.NaN) && run.InRunSeconds == 20, "Checkpoint never moves back");
        Check(run.Checkpoint(95f) && run.InRunSeconds == 95, "Later checkpoint");
        ExpeditionStats.Entry cut = run.RecoverInterrupted();
        Check(cut != null && cut.Seconds == 95 && cut.Day == 2 && run.InRunSeconds == 0, "Recovered abandon carries its time inside");
        run.Begin(1);
        Check(run.InRunSeconds == 0, "A new run starts its own clock");
    }

    private static void DayCurve()
    {
        for (int delta = -3; delta <= 3; delta++)
            for (int available = 1; available <= 6; available++)
                Check(ExpeditionRules.MonsterCount(1, delta, available) == 1, "Day 1 always introduces exactly one threat");
        Check(ExpeditionRules.MonsterCount(1, 0, 0) == 0, "No roster means no monsters (layout repair path)");
        int previous = 0;
        for (int day = 1; day <= 30; day++)
        {
            int count = ExpeditionRules.MonsterCount(day, 0, 4);
            Check(count >= previous && count <= ExpeditionRules.MaxMonsters, "Monster count rises monotonically, bounded");
            Check(count <= day, "Never more monsters than days survived");
            for (int delta = -1; delta <= 1; delta++)
            {
                int adapted = ExpeditionRules.MonsterCount(day, delta, 4);
                Check(adapted >= 1 && Math.Abs(adapted - count) <= 1, "DDA moves the count by at most one");
            }
            previous = count;
            Check(ExpeditionRules.ChaseSpeed(3.05f) <= ExpeditionRules.MaxChaseSpeed, "Chase speed capped");
            float first = ExpeditionRules.FirstArrival(day, .5f), interval = ExpeditionRules.ArrivalInterval(day, .5f);
            Check(first >= 8f && interval >= 16f, "Arrival pacing stays bounded on day " + day);
            Check(ExpeditionRules.FirstArrival(day, .9f) < ExpeditionRules.FirstArrival(day, .1f), "Higher D arrives earlier");
            Check(ExpeditionRules.TuningLevel(day) >= 1 && ExpeditionRules.TuningLevel(day) <= 6, "Tuning row valid");
        }
        Check(ExpeditionRules.MonsterCount(2, 0, 4) == 2 && ExpeditionRules.MonsterCount(4, 0, 4) == 3 &&
            ExpeditionRules.MonsterCount(6, 0, 4) == 4, "Combinations arrive from Day 2, four at most");
        Check(ExpeditionRules.FirstArrival(1, 1f) >= 35f, "Day 1 safe start of at least 35 s even at high D");
        Check(ExpeditionRules.LootArrivalDelay(1) >= 12f && ExpeditionRules.LootArrivalDelay(5) >= 6f,
            "First relic leaves time to reach cover");
        Check(ExpeditionRules.FirstArrival(1, .5f) > ExpeditionRules.FirstArrival(2, .5f), "Day 1 is the calmest");
        Check(ExpeditionRules.ChaseSpeed(2.45f) == ExpeditionRules.MinChaseSpeed, "Slow tunings are raised to the chase floor");
        Check(ExpeditionRules.MinChaseSpeed > 2.6f && ExpeditionRules.MaxChaseSpeed < 4.2f,
            "A chase outpaces a walking player (2.6 m/s) but not a sprint (4.2 m/s)");
        Console.WriteLine("DAY CURVE: monsters d1..d7 = " + ExpeditionRules.MonsterCount(1, 0, 4) + "," +
            ExpeditionRules.MonsterCount(2, 0, 4) + "," + ExpeditionRules.MonsterCount(3, 0, 4) + "," +
            ExpeditionRules.MonsterCount(4, 0, 4) + "," + ExpeditionRules.MonsterCount(5, 0, 4) + "," +
            ExpeditionRules.MonsterCount(6, 0, 4) + "," + ExpeditionRules.MonsterCount(7, 0, 4) +
            "; first arrival d1/d2/d6 at D.5 = " + ExpeditionRules.FirstArrival(1, .5f).ToString("0.0") + "/" +
            ExpeditionRules.FirstArrival(2, .5f).ToString("0.0") + "/" + ExpeditionRules.FirstArrival(6, .5f).ToString("0.0") + " s");
    }

    private static void TipsAndPause()
    {
        Check(ExpeditionLoop.InitialTips(false, 0, 0) == 0, "New player sees every tip");
        Check(ExpeditionLoop.InitialTips(false, 0, 3) == ExpeditionLoop.BasicTips, "Veteran profile skips basic tips");
        Check(ExpeditionLoop.InitialTips(true, 5, 9) == 5, "Stored mask wins");
        int seen = 0;
        Check(ExpeditionLoop.ShouldShowTip(seen, LoopTip.Loot), "Unseen tip shows");
        seen = ExpeditionLoop.MarkTip(seen, LoopTip.Loot);
        Check(!ExpeditionLoop.ShouldShowTip(seen, LoopTip.Loot) && ExpeditionLoop.ShouldShowTip(seen, LoopTip.Exit),
            "Tips show once each");
        Check(!ExpeditionLoop.ShouldShowTip(seen, LoopTip.None), "None never shows");
        Check(ExpeditionLoop.ShouldShowTip(ExpeditionLoop.BasicTips, LoopTip.Rite), "Rite tip is not basic");

        Check(ExpeditionLoop.ShouldAutoPause(true, false, true, true, true), "Focus loss pauses");
        Check(ExpeditionLoop.ShouldAutoPause(true, true, true, true, false), "Losing a granted pointer lock pauses");
        Check(!ExpeditionLoop.ShouldAutoPause(true, true, true, false, false), "Lock never granted (WebGL) does not pause");
        Check(!ExpeditionLoop.ShouldAutoPause(true, true, false, true, false), "No lock wanted, nothing to lose");
        Check(!ExpeditionLoop.ShouldAutoPause(false, false, true, true, false), "Menus never auto-pause");
    }

    private static void FieldNotes()
    {
        string[] roster = { "The Warden", "The Hare", "The Glutton", "The Crawler", "Sentry Bull", "The Hollow Man" };
        foreach (string name in roster)
        {
            FieldNote note = ExpeditionFieldNotes.Find(name);
            Check(note != null && note.Tell.Length > 0 && note.Counter.Length > 0, "Field note for " + name);
            Check(note.Tell.Length <= 90 && note.Counter.Length <= 90, "Field note stays short: " + name);
            Check(note.Counter.IndexOf("light on it", StringComparison.OrdinalIgnoreCase) < 0 &&
                note.Counter.IndexOf("flee", StringComparison.OrdinalIgnoreCase) < 0,
                "No universal flashlight-stun advice: " + name);
        }
        Check(ExpeditionFieldNotes.LampRule.StartsWith("No monster fears your lamp"), "Lamp rule matches the AI notes");
        Check(ExpeditionFieldNotes.Find("the warden") != null && ExpeditionFieldNotes.Find("Bogo") == null,
            "Lookup by display name, case-insensitive");
        // Drift guard: the display table is the AI area's MonsterFieldNotes, row for row.
        Check(ExpeditionFieldNotes.All.Count == MonsterFieldNotes.Count, "One field note per AI entry");
        for (int i = 0; i < MonsterFieldNotes.Count; i++)
        {
            MonsterFieldNotes.Entry entry = MonsterFieldNotes.Get(i);
            FieldNote row = ExpeditionFieldNotes.All[i];
            Check(row.Name == entry.Name && row.Tell == entry.Tell && row.Counter == entry.Short,
                "Field note mirrors MonsterFieldNotes: " + entry.Name);
            Check(ExpeditionFieldNotes.Find(entry.Name) == row, "Lookup returns the AI row: " + entry.Name);
        }
        Check(ExpeditionFieldNotes.LampRule == MonsterFieldNotes.LampRule, "Lamp rule is the AI lamp rule");
    }
}
