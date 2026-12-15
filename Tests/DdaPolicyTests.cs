using System;
using System.Collections.Generic;
using SneakHouse;

// Endless DDA policy: outcome classification, evidence, direction lock, losing streak, day credit,
// Endless formulas, explanation text, and simulated players (Tests/DdaPlayerSim.cs).
// `mono dda-policy.exe --report <dir> [seeds] [runs]` writes the full simulation tables instead.
public static class DdaPolicyTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }
    private static bool Near(float a, float b, float eps = 1e-4f) => Math.Abs(a - b) < eps;

    // Endless run: outcome flags as PlayerPerformanceTracker.BuildSnapshot sets them for a finished expedition.
    private static PlayerPerformance Run(DdaOutcome outcome, int day, float elapsed = 240f, int alerts = 2, int hits = 1,
        float chase = 20f, int loot = 30, int quota = 96, int detected = 1)
    {
        bool died = outcome == DdaOutcome.Caught || outcome == DdaOutcome.NerveLost;
        bool abandoned = outcome == DdaOutcome.Abandoned;
        if (outcome == DdaOutcome.Caught) hits = 3;
        return new PlayerPerformance(!died && !abandoned, died, elapsed, 300f, alerts, detected, chase, hits, 3,
            outcome == DdaOutcome.Extracted ? Math.Max(loot, quota) : loot, quota, 0, 0, 0, day,
            outcome == DdaOutcome.NerveLost, true, abandoned);
    }

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--report")
        {
            string dir = args.Length > 1 ? args[1] : ".";
            int reportSeeds = args.Length > 2 ? int.Parse(args[2]) : 500;
            int reportRuns = args.Length > 3 ? int.Parse(args[3]) : 40;
            DdaPlayerSim.Report(dir, reportSeeds, reportRuns);
            return 0;
        }

        // Outcome classification (AUDIT P1-3).
        Check(Run(DdaOutcome.Extracted, 1).Outcome == DdaOutcome.Extracted, "Cleared run");
        Check(Run(DdaOutcome.Retreated, 1).Outcome == DdaOutcome.Retreated, "Alive exit below quota is Retreated, not a death");
        Check(Run(DdaOutcome.Abandoned, 1).Outcome == DdaOutcome.Abandoned && !Run(DdaOutcome.Abandoned, 1).Won, "Quit mid-run is Abandoned");
        // Values 0..3 line up with ExpeditionLoop.RunOutcome (Extracted, Retreated, Died, Abandoned) for the merge mapping.
        Check((int)DdaOutcome.Extracted == 0 && (int)DdaOutcome.Retreated == 1 && (int)DdaOutcome.Caught == 2 &&
              (int)DdaOutcome.Abandoned == 3, "Outcome values match the loop enum");
        Check(Run(DdaOutcome.Caught, 1).Outcome == DdaOutcome.Caught, "Caught");
        Check(Run(DdaOutcome.NerveLost, 1).Outcome == DdaOutcome.NerveLost, "Sanity ran out");
        var riteUnfinished = new PlayerPerformance(true, false, 200, 300, 0, 0, 0, 0, 3, 120, 96, 0, 0, 0, 3, false, false);
        Check(!riteUnfinished.Won && riteUnfinished.Outcome == DdaOutcome.Retreated, "A required objective left unfinished is not a win (Endless passes objectiveMet=true: its rite is optional)");
        {
            // Endless clears with the optional rite skipped must still count as wins and raise D (review P1).
            DdaState st = DdaState.Sanitize(.60f, .55f, 0, 10);
            for (int i = 0; i < 10; i++)
            {
                var clear = new PlayerPerformance(true, false, 200f, 340f, 0, 0, 0f, 0, 3, 160, 120, 0, 0, 0, 3, false, true, false);
                DdaStep step = DdaPolicy.Step(st, clear);
                if (i == 0) Check(step.Won && step.Outcome == DdaOutcome.Extracted, "A quota-met Endless exit is an extraction");
                st = DdaState.Sanitize(step.SkillAfter, step.DAfter, step.LossStreakAfter, st.Missions + 1);
            }
            Check(st.D > .70f, "Ten clean Day-3 clears raise D (" + st.D.ToString("0.00") + ")");
        }
        var campaignWin = new PlayerPerformance(true, false, 90, 100, 2, 1, 30, 1, 3, 10, 8);
        Check(campaignWin.Won && campaignWin.EndlessDay == 0 && campaignWin.Outcome == DdaOutcome.Extracted, "Old constructor unchanged");
        PlayerPerformance shortExit = Run(DdaOutcome.Retreated, 1, 150f);
        Check(SkillModel.Score(shortExit) > SkillModel.Score(Run(DdaOutcome.Caught, 1, 150f)), "Walking out alive scores above being caught");

        // Evidence: retreats are lighter than deaths, quick quits are weak evidence (anti-farming), deaths always count.
        Check(Near(DdaPolicy.Evidence(Run(DdaOutcome.Retreated, 1, 12f, 0, 0, 0f, 0, 96, 0)), DdaPolicy.MinEvidence), "12 s retreat: minimum weight");
        Check(Near(DdaPolicy.Evidence(Run(DdaOutcome.Retreated, 1, 12f, 1, 1, 5f, 0, 96, 1)), DdaPolicy.ContactEvidence), "Retreat after contact: 0.5");
        Check(Near(DdaPolicy.Evidence(Run(DdaOutcome.Retreated, 1, 400f)), DdaPolicy.RetreatEvidenceCap), "Long retreat: capped at 0.5, lighter than a death");
        Check(Near(DdaPolicy.Evidence(Run(DdaOutcome.Abandoned, 1, 12f, 3, 2, 20f, 0, 96, 3)), DdaPolicy.MinEvidence), "12 s abandon after contact: minimum weight");
        Check(Near(DdaPolicy.Evidence(Run(DdaOutcome.Abandoned, 1, 60f)), .5f) && DdaPolicy.Evidence(Run(DdaOutcome.Abandoned, 1, 200f)) == 1f,
            "Abandon weight grows with time inside, full after 120 s");
        Check(DdaPolicy.Evidence(Run(DdaOutcome.Caught, 1, 20f)) == 1f, "Quick death still counts fully");

        // A run the game was closed during reaches DDA at the next start as a time-weighted abandon (review P2-3),
        // with the same anti-farming rules as a pause-menu abandon.
        {
            PlayerPerformance quick = PlayerPerformance.RecoveredAbandon(3, 10f, 340f, 120);
            PlayerPerformance longQuit = PlayerPerformance.RecoveredAbandon(3, 150f, 340f, 120);
            Check(quick.Outcome == DdaOutcome.Abandoned && !quick.Won && quick.EndlessDay == 3 && quick.LootValue == 0,
                "Recovered run is an Abandoned Endless run with no loot");
            Check(Near(DdaPolicy.Evidence(quick), DdaPolicy.MinEvidence) && DdaPolicy.Evidence(longQuit) == 1f,
                "Recovered abandon is weighted by its checkpointed time like any abandon");
            Check(Near(DdaPolicy.Evidence(PlayerPerformance.RecoveredAbandon(1, 60f, 300f, 96)),
                DdaPolicy.Evidence(Run(DdaOutcome.Abandoned, 1, 60f))), "Same weight as a pause-menu abandon of the same length");
            DdaState start = DdaState.Sanitize(.6f, .6f, 1, 10);
            DdaStep q = DdaPolicy.Step(start, quick);
            Check(!q.CountedLoss && q.LossStreakAfter == 1 && q.SkillAfter <= start.Skill && q.DAfter <= start.D + 1e-6f,
                "A 10 s quit by closing the game cannot buy the streak ease and never raises skill or D");
            DdaStep l = DdaPolicy.Step(start, longQuit);
            Check(l.CountedLoss && l.LossStreakAfter == 2 && l.SkillAfter <= start.Skill, "A long interrupted run counts as a loss");
            Check(Near(DdaPolicy.Evidence(PlayerPerformance.RecoveredAbandon(0, -5f, 300f, -1)), DdaPolicy.MinEvidence),
                "Bad saved values are clamped (day >= 1, time >= 0, quota >= 0)");
        }

        // Direction lock (AUDIT P1-4): a lost run with great metrics never raises D, a scraped win never lowers it.
        var nearMiss = new PlayerPerformance(false, true, 200, 300, 0, 0, 0, 3, 3, 90, 96, 0, 0, 0, 1, true, true);
        DdaStep miss = DdaPolicy.Step(DdaState.Initial, nearMiss);
        Check(miss.DAfter <= miss.DBefore && miss.Rule != DdaRule.Rise, "Lost run never raises D");
        var cleanShort = new PlayerPerformance(true, false, 50, 100, 0, 0, 0, 0, 3, 6, 8);
        DdaStep shortStep = DdaPolicy.Step(DdaState.Initial, cleanShort);
        Check(SkillModel.Score(cleanShort) > .8f && shortStep.SkillAfter <= .5f && shortStep.DAfter == .5f,
            "P .875 short exit (old D .50->.63) now holds, skill does not rise");
        Check(DifficultyDirector.Decide(.5f, .9f, false, 1).Rule == DdaRule.LossCannotRaise, "Director: loss with high skill holds");
        var scrape = new PlayerPerformance(true, false, 400, 300, 5, 5, 60, 2, 3, 96, 96, 0, 0, 0, 1);
        DdaStep scraped = DdaPolicy.Step(new DdaState { Skill = .8f, D = .8f }, scrape);
        Check(scraped.Won && scraped.DAfter == .8f && scraped.SkillAfter >= .8f, "Cleared run never lowers D or skill");
        Check(DifficultyDirector.Decide(.8f, .3f, true, 0).Rule == DdaRule.WinCannotLower, "Director: win with low skill holds");

        // Two consecutive losses always ease by >= 0.08 (AUDIT P1-5), from any D > 0.18 and any loss quality.
        for (int di = 0; di <= 15; di++)
        {
            float d0 = .19f + di * .05f;
            foreach (float skill in new[] { .1f, .5f, .9f })
                foreach (DdaOutcome kind in new[] { DdaOutcome.Caught, DdaOutcome.NerveLost, DdaOutcome.Abandoned })
                    foreach (int alerts in new[] { 0, 3, 6 })
                    {
                        var state = new DdaState { Skill = skill, D = Math.Min(.95f, d0) };
                        PlayerPerformance loss = Run(kind, 1, 200f, alerts, 0, alerts * 10f, 60, 96, alerts);
                        DdaStep first = DdaPolicy.Step(state, loss);
                        DdaStep second = DdaPolicy.Step(first.After(0), loss);
                        Check(first.DAfter <= state.D + 1e-6f, "First loss never raises D");
                        Check(second.LossStreakAfter == 2 && state.D - second.DAfter >= .08f - 1e-4f,
                            "Two losses ease >= .08 from D " + state.D + " skill " + skill + " " + kind);
                    }
        }
        // Typical Endless Day-1 death (2 alerts, 20 s chase, 30/96 loot): first loss holds, second eases.
        DdaStep l1 = DdaPolicy.Step(DdaState.Initial, Run(DdaOutcome.Caught, 1));
        DdaStep l2 = DdaPolicy.Step(l1.After(0), Run(DdaOutcome.Caught, 1));
        Console.WriteLine("ENDLESS DEMO: two Day-1 deaths D {0:0.00} -> {1:0.00} -> {2:0.00} ({3}, {4})",
            l1.DBefore, l1.DAfter, l2.DAfter, l1.Rule, l2.Rule);
        Check(l2.DAfter <= .42f && l2.Rule == DdaRule.StreakEase, "Endless demo: second death eases visibly");
        DdaStep w = DdaPolicy.Step(l2.After(1), Run(DdaOutcome.Extracted, 1, 200f, 0, 0, 0f));
        Check(w.LossStreakAfter == 0, "A win resets the losing streak");

        // Anti-exploit: quick retreats / quits do not count as losses and barely move skill.
        var farm = DdaState.Initial;
        for (int i = 0; i < 6; i++)
            farm = DdaPolicy.Step(farm, Run(DdaOutcome.Retreated, 1, 15f, 0, 0, 0f, 0, 96, 0)).After(farm.Missions);
        Check(farm.LossStreak == 0 && farm.D == .5f, "Six 15 s retreats leave D at 0.50 and no streak");
        var quits = DdaState.Initial;
        for (int i = 0; i < 6; i++)
            quits = DdaPolicy.Step(quits, Run(DdaOutcome.Abandoned, 1, 15f, 2, 1, 10f, 0, 96, 2)).After(quits.Missions);
        Check(quits.LossStreak == 0 && quits.D == .5f, "Six 15 s abandons (even after contact) leave D at 0.50 and no streak");
        // Retreats never count towards the streak: no comeback kit or streak ease from walking out, even after a beating.
        var retreats = DdaState.Initial;
        bool streakEased = false;
        for (int i = 0; i < 6; i++)
        {
            DdaStep r = DdaPolicy.Step(retreats, Run(DdaOutcome.Retreated, 1, 300f, 5, 2, 50f, 0, 96, 5));
            streakEased |= r.Rule == DdaRule.StreakEase;
            retreats = r.After(retreats.Missions);
        }
        Check(retreats.LossStreak == 0 && !streakEased && retreats.D < .5f && retreats.D > .2f,
            "Hard retreats ease gradually through skill, never through the streak");
        DdaStep oneDeath = DdaPolicy.Step(DdaState.Initial, Run(DdaOutcome.Caught, 1, 300f, 5, 2, 50f, 0, 96, 5));
        DdaStep oneRetreat = DdaPolicy.Step(DdaState.Initial, Run(DdaOutcome.Retreated, 1, 300f, 5, 2, 50f, 0, 96, 5));
        Check(oneRetreat.SkillAfter > oneDeath.SkillAfter, "A retreat lowers skill less than a death");

        // Day credit separates day progression from skill (AUDIT P1-6).
        Check(DdaPolicy.ChallengeCredit(0) == 0 && DdaPolicy.ChallengeCredit(1) == 0, "No credit for Campaign / Day 1");
        Check(Near(DdaPolicy.ChallengeCredit(5), .20f) && Near(DdaPolicy.ChallengeCredit(9), .25f), "Credit +.05 per day, capped at Day 6");
        DdaStep day5 = DdaPolicy.Step(DdaState.Initial, Run(DdaOutcome.Caught, 5));
        DdaStep day1 = DdaPolicy.Step(DdaState.Initial, Run(DdaOutcome.Caught, 1));
        Check(Near(day5.RawScore, day1.RawScore) && day5.SkillAfter > day1.SkillAfter, "A Day 5 loss lowers skill less than a Day 1 loss");

        // Corrupt saves (AUDIT P2-1).
        DdaState bad = DdaState.Sanitize(float.NaN, float.NaN, -3, -1);
        Check(bad.Skill == .5f && bad.D == .5f && bad.LossStreak == 0 && bad.Missions == 0, "NaN save falls back to 0.50");
        Check(DdaState.Sanitize(2f, float.PositiveInfinity, 500, 3).D == .5f && DdaState.Sanitize(2f, 7f, 500, 3).D == .95f,
            "Out-of-range D clamped, infinity reset");

        // Determinism: same state + same run = same step.
        DdaStep a1 = DdaPolicy.Step(DdaState.Initial, Run(DdaOutcome.Caught, 3));
        DdaStep a2 = DdaPolicy.Step(DdaState.Initial, Run(DdaOutcome.Caught, 3));
        Check(a1.DAfter == a2.DAfter && a1.SkillAfter == a2.SkillAfter && a1.Reason == a2.Reason, "Deterministic");

        // Endless formulas (AUDIT P1-1): D 0.50 plays the designed day curve; D only offsets it.
        for (int day = 1; day <= 10; day++)
        {
            float curve = EndlessDifficulty.DayCurve(day);
            Check(Near(EndlessDifficulty.LayoutTarget(day, .5f, true), curve), "D .50 = day curve on day " + day);
            Check(EndlessDifficulty.LayoutTarget(day, .9f, false) == curve, "DDA off = day curve");
            float prev = -1f;
            for (int k = 0; k <= 20; k++)
            {
                float t = EndlessDifficulty.LayoutTarget(day, k / 20f, true);
                Check(t >= EndlessDifficulty.MinLayoutTarget && t <= EndlessDifficulty.MaxLayoutTarget && t >= prev, "Layout target bounded and monotone");
                prev = t;
            }
        }
        Check(EndlessDifficulty.LayoutTarget(1, .5f, true) < .25f, "Cold start Day 1 is the easy Day-1 layout (was 0.50)");
        Check(Near(EndlessDifficulty.FirstArrivalSeconds(1, .22f), 40f * (1.15f - .25f * .22f)) &&
              Near(EndlessDifficulty.FirstArrivalSeconds(3, .48f), 12f * (1.25f - .45f * .48f)) &&
              Near(EndlessDifficulty.FirstArrivalSeconds(9, 1f), 10f * .80f) &&
              Near(EndlessDifficulty.SpawnIntervalSeconds(2, .35f), 28f * (1.25f - .45f * .35f)), "Arrivals mirror ExpeditionRules.FirstArrival / ArrivalInterval");
        Check(Near(EndlessDifficulty.SpawnDistance(.5f), 8f) && EndlessDifficulty.SpawnDistance(.1f) > 9f &&
              EndlessDifficulty.SpawnDistance(.95f) >= EndlessDifficulty.MinSpawnDistance, "Spawn distance: 8 m neutral, farther when eased");
        int[] curveMonsters = { 1, 2, 2, 3, 3, 4, 4, 4 };
        for (int day = 1; day <= curveMonsters.Length; day++)
            Check(EndlessDifficulty.BaseMonsters(day) == curveMonsters[day - 1], "BaseMonsters mirrors ExpeditionRules day " + day);
        Check(EndlessDifficulty.Monsters(1, DifficultyProfile.FromD(.95f), 6) == 1 && EndlessDifficulty.Monsters(1, DifficultyProfile.FromD(.1f), 6) == 1,
            "Day 1 always has exactly one monster");
        Check(EndlessDifficulty.MonsterCount(2, 1, 6) == 2 && EndlessDifficulty.MonsterCount(3, -1, 6) == 1 &&
              EndlessDifficulty.MonsterCount(9, 1, 3) == 3 && EndlessDifficulty.MonsterCount(5, 5, 6) == 4 && EndlessDifficulty.MonsterCount(4, 0, 0) == 0,
            "MonsterCount: delta clamped to +-1, never above the day number or roster");
        Check(EndlessDifficulty.NextDay(3, DdaOutcome.Extracted) == 4 && EndlessDifficulty.NextDay(3, DdaOutcome.Retreated) == 3 &&
              EndlessDifficulty.NextDay(3, DdaOutcome.Caught) == 1 && EndlessDifficulty.NextDay(3, DdaOutcome.Abandoned) == 1 &&
              EndlessDifficulty.NextDay(3, DdaOutcome.NerveLost) == 1, "NextDay mirrors ExpeditionLoop.NextDay");
        Check(EndlessDifficulty.Marks(1, DdaOutcome.Extracted, 0, false) == 3 && EndlessDifficulty.Marks(5, DdaOutcome.Extracted, 95, true) == 11 &&
              EndlessDifficulty.Marks(5, DdaOutcome.Retreated, 95, false) == 0, "Marks mirror ExpeditionLoop.Marks");
        Check(EndlessDifficulty.Cans(3, null, 2) == 3 + 2 && EndlessDifficulty.Batteries(DifficultyProfile.FromD(.1f)) == 3, "Cans and batteries");
        Check(EndlessDifficulty.ReferenceSeconds(12) == 300f && EndlessDifficulty.ReferenceSecondsForDay(5) == 380f, "Reference time from room count");

        // Explanation (AUDIT P1-8): input -> score -> D -> next-run parameters + reason, next run after a loss is Day 1.
        PlayerPerformance caughtDay5 = Run(DdaOutcome.Caught, 5, 260f, 4, 3, 35f, 40, 144);
        DdaStep s5 = DdaPolicy.Step(new DdaState { Skill = .45f, D = .5f, LossStreak = 1 }, caughtDay5);
        DdaExplanation ex = DdaExplain.Build(s5, caughtDay5, DdaNextRun.EndlessDay(1, 6, 1));
        Console.WriteLine("EXPLANATION:\n" + ex.ToDebugText());
        Check(ex.Input.StartsWith("Caught: loot 40/144") && ex.Input.Contains("4 alerts") && ex.Input.Contains("4:20 / ref 5:00"), "Input line");
        Check(ex.Score.Contains("Day 5 credit 0.20"), "Score line names the day credit");
        Check(ex.Change.Contains("D 0.50->") && ex.Reason.StartsWith("Easier: 2 losses in a row"), "Change and reason");
        Check(ex.NextRun.StartsWith("Next: Day 1: comeback kit, route 0.22->0.18") && ex.NextRun.Contains("batteries 2->3") &&
              ex.NextRun.Contains("pills 2->3") && !ex.NextRun.Contains("monsters"), "Next run is Day 1 with Day-1 numbers and the comeback kit");
        DifficultyProfile kit = DifficultyProfile.FromD(.5f, null, true), plain = DifficultyProfile.FromD(.5f);
        Check(kit.ComebackKit && kit.ExtraBatteries == plain.ExtraBatteries + 1 && kit.ExtraSanityPills == plain.ExtraSanityPills + 1 &&
              kit.ExtraCans == plain.ExtraCans + 1 && kit.VisionMul == plain.VisionMul && kit.MonsterDelta == plain.MonsterDelta,
            "Comeback kit adds spare resources only, never touches monsters");
        Check(ex.ToResultsText().Split('\n').Length == 3 && ex.NextRunBrief.Split(',').Length <= DdaExplain.BriefParts + 1, "Results text: 3 short lines");
        foreach (string line in ex.ToResultsText().Split('\n')) Check(line.Length <= 100, "Results line <= 100 chars: " + line);
        Check(!ex.ToDebugText().ToLowerInvariant().Contains("light"), "Explanation does not depend on flashlight fields");
        DdaExplanation off = DdaExplain.BuildFixed(DdaRule.Disabled, caughtDay5, DifficultyProfile.Neutral(), DdaNextRun.EndlessDay(1));
        Check(off.Reason.Contains("off") && off.NextRun.Contains("route 0.22") && off.DAfter == off.DBefore, "DDA off explanation");
        DdaExplanation dbg = DdaExplain.BuildFixed(DdaRule.DebugFixed, caughtDay5, DifficultyProfile.FromD(.15f), DdaNextRun.EndlessDay(2));
        Check(dbg.Reason.StartsWith("F3 debug preset D 0.15"), "F3 preset explanation");
        DdaExplanation camp = DdaExplain.Build(DdaPolicy.Step(DdaState.Initial, cleanShort), cleanShort, DdaNextRun.Campaign(3, 3, 3, 5.5f));
        Check(camp.NextRun.StartsWith("Next: Level 3"), "Campaign explanation");

        // Simulated players on identical seeds (pinned subset; full tables: ml/sim/run-dda-sim.sh).
        const int seeds = 80, runs = 30;
        var byName = new Dictionary<string, DdaPlayerSim.Player>();
        foreach (DdaPlayerSim.Player p in DdaPlayerSim.Players()) byName[p.Name] = p;
        DdaPlayerSim.Summary novOff = DdaPlayerSim.Summarize(byName["novice"], DdaPlayerSim.Controller.Off, seeds, runs);
        DdaPlayerSim.Summary novNew = DdaPlayerSim.Summarize(byName["novice"], DdaPlayerSim.Controller.New, seeds, runs);
        DdaPlayerSim.Summary novOld = DdaPlayerSim.Summarize(byName["novice"], DdaPlayerSim.Controller.Old, seeds, runs);
        DdaPlayerSim.Summary stable = DdaPlayerSim.Summarize(byName["stable"], DdaPlayerSim.Controller.New, seeds, runs);
        DdaPlayerSim.Summary skilled = DdaPlayerSim.Summarize(byName["skilled"], DdaPlayerSim.Controller.New, seeds, runs);
        DdaPlayerSim.Summary skilledOld = DdaPlayerSim.Summarize(byName["skilled"], DdaPlayerSim.Controller.Old, seeds, runs);
        DdaPlayerSim.Summary zig = DdaPlayerSim.Summarize(byName["zigzag"], DdaPlayerSim.Controller.New, seeds, runs);
        DdaPlayerSim.Summary zigOld = DdaPlayerSim.Summarize(byName["zigzag"], DdaPlayerSim.Controller.Old, seeds, runs);
        DdaPlayerSim.Summary quit = DdaPlayerSim.Summarize(byName["farmer-retreat"], DdaPlayerSim.Controller.New, seeds, runs);
        DdaPlayerSim.Summary abandon = DdaPlayerSim.Summarize(byName["farmer-abandon"], DdaPlayerSim.Controller.New, seeds, runs);
        DdaPlayerSim.Summary die = DdaPlayerSim.Summarize(byName["farmer-die"], DdaPlayerSim.Controller.New, seeds, runs);
        DdaPlayerSim.Summary honest = skilled;
        Console.WriteLine(DdaPlayerSim.Table(new[] { novOff, novOld, novNew, stable, skilledOld, skilled, zigOld, zig, quit, abandon, die }));
        // +.05 before the retreat rule (retreats repeat the day and never feed the streak); +.046 after, pinned at +.03.
        Check(novNew.WinRate > novOff.WinRate + .03 && novNew.WinRate > novOld.WinRate, "Novice wins more with DDA on");
        Check(novNew.MaxLossStreak < novOff.MaxLossStreak, "Novice: shorter losing streaks with DDA");
        Check(novNew.TwoLossEaseRate >= .999, "Every counted second loss in a row eased D by >= .08");
        Check(novNew.Day1Challenge < novOld.Day1Challenge - .05, "Cold start: first run no longer harder than the Day-1 design");
        Check(stable.MeanFinalD > .30 && stable.MeanFinalD < .70, "Stable player stays near the middle");
        Check(skilled.MeanFinalD > .60 && skilled.MeanChallengeWon > stable.MeanChallengeWon, "Skilled player is pushed up");
        Check(skilled.MeanAbsStep <= skilledOld.MeanAbsStep + 1e-6, "Skilled player rises in smaller steps than before");
        Check(zig.FlipsPer10 <= zigOld.FlipsPer10, "Zigzag player: D does not flip more often than before");
        Check(quit.MeanFinalD >= honest.MeanFinalD - .03 && quit.Throws <= 2 * seeds, "Quick retreats do not lower D (farming by walking out fails)");
        Check(abandon.MeanFinalD >= honest.MeanFinalD - .03 && abandon.Throws <= 2 * seeds && abandon.Marks < honest.Marks,
            "Quick abandons do not lower D and cost marks");
        Check(die.Marks < honest.Marks, "Farming by dying costs more marks than it buys (loss = Day 1, no reward)");

        Console.WriteLine("PASS: " + checks + " DDA policy, explanation and simulation assertions");
        return 0;
    }
}
