using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SneakHouse;

// Simulated players for the Endless DDA loop (ml/results/sim/, plans/eas-adaptive.md bagian 6).
// A toy outcome model, not the Unity game: it tests the controller (stability, response to losing streaks,
// day/skill separation, exploits), not the absolute win rates of real players.
//
// Outcome model per run (assumption, documented in REPORT.md):
//   challenge c = DayCurve(day) + 0.56 * (D - 0.50)                    (new: D offsets the day curve)
//   challenge c = 0.6 * DayCurve(day) + 0.4 * D + 0.36 * (D - 0.50)    (old ec4240b: layout target = D)
//   challenge c = DayCurve(day)                                       (DDA off)
//   P(win) = sigmoid(8 * (skill - c)); metrics (alerts, hits, chase, loot, time) degrade with (c - skill) + noise.
// Endless loop (ExpeditionLoop.NextDay, mirrored by EndlessDifficulty.NextDay): extraction -> day + 1,
// retreat (alive below quota) -> same day, death / abandon -> Day 1. Marks = ExpeditionLoop.Marks (extractions only).
// The loop is the same for every controller; only what the controller sees and does differs.
// Common random numbers: run i of seed s draws from the same Random(seed, i) stream in every condition.
public static class DdaPlayerSim
{
    public enum Controller { Off, Old, New }
    // Die: run into a monster after ~30 s. Retreat: walk back out of the porch after ~15 s (same day, same house).
    // Abandon: quit through the pause menu after ~15 s (back to Day 1).
    public enum ThrowKind { Die, Retreat, Abandon }

    public sealed class Player
    {
        public string Name;
        public Func<int, float> SkillAt;      // run index -> skill
        public Func<int, float, bool> Throws; // run index, current D -> deliberately throw this run
        public ThrowKind Throw;               // how a thrown run ends
    }

    public sealed class RunRecord
    {
        public int Run, Day;
        public float Skill, DBefore, DAfter, Challenge, Score;
        public int Marks;
        public DdaOutcome Outcome;
        public bool Thrown, Counted;   // Counted: this loss counts towards the controller's losing streak
        public DdaRule Rule;
    }

    public sealed class Summary
    {
        public string Player, Controller;
        public int Runs, Wins, Throws;
        public double WinRate, MeanDay, MaxDay, MeanFinalD, MeanAbsStep, FlipsPer10, Marks, MeanChallengeWon;
        public double MaxLossStreak, ThreeLossRate, TwoLossEaseRate, Day1Challenge;
        public int TwoLossPairs;
    }

    public static Player[] Players()
    {
        return new[]
        {
            new Player { Name = "novice", SkillAt = i => .25f },
            new Player { Name = "stable", SkillAt = i => .50f },
            new Player { Name = "skilled", SkillAt = i => .80f },
            new Player { Name = "zigzag", SkillAt = i => i % 2 == 0 ? .80f : .20f },
            new Player { Name = "learner", SkillAt = i => Math.Min(.75f, .20f + .015f * i) },
            // Exploit: a skilled player who throws two runs each time D climbs above 0.55 (re-armed once D is back <= 0.55).
            new Player { Name = "farmer-die", SkillAt = i => .80f, Throws = (i, d) => d > .55f, Throw = ThrowKind.Die },
            new Player { Name = "farmer-retreat", SkillAt = i => .80f, Throws = (i, d) => d > .55f, Throw = ThrowKind.Retreat },
            new Player { Name = "farmer-abandon", SkillAt = i => .80f, Throws = (i, d) => d > .55f, Throw = ThrowKind.Abandon },
        };
    }

    public static float Challenge(Controller controller, int day, float d)
    {
        float curve = EndlessDifficulty.DayCurve(day);
        switch (controller)
        {
            case Controller.New: return curve + .56f * (d - .5f);
            case Controller.Old: return .6f * curve + .4f * d + .36f * (d - .5f);
            default: return curve;
        }
    }

    private static float Sigmoid(float z) => (float)(1.0 / (1.0 + Math.Exp(-z)));
    private static float Clamp01(float v) => Math.Max(0f, Math.Min(1f, v));
    private static float Gauss(Random r) =>
        (float)(Math.Sqrt(-2.0 * Math.Log(1.0 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble()));

    // One run's measured performance as the new pipeline records it. rng is the run's own stream (paired).
    public static PlayerPerformance Outcome(Random rng, float skill, float challenge, int day, bool thrown, ThrowKind throwKind)
    {
        float refSec = EndlessDifficulty.ReferenceSecondsForDay(day);
        float trueRef = refSec;
        int quota = SneakHouse.Pcg.ExpeditionRules.Quota(day);
        float margin = skill - challenge;
        float roll = (float)rng.NextDouble();
        float q = Clamp01(.55f + 1.1f * margin + .15f * Gauss(rng));
        float u1 = .6f + .8f * (float)rng.NextDouble(), u2 = .6f + .8f * (float)rng.NextDouble();
        float lossKind = (float)rng.NextDouble(), exitFrac = (float)rng.NextDouble();
        int alerts = (int)Math.Round((1 - q) * 6 * u1);
        int detected = (int)Math.Round(alerts * .7f);
        float chase = (1 - q) * 70f * u2;
        const int maxHits = 3;
        if (thrown)
        {
            if (throwKind == ThrowKind.Retreat)
                return Make(true, false, false, false, 12f + 6f * exitFrac, refSec, 0, 0, 0, 0, maxHits, 0, quota, day);
            if (throwKind == ThrowKind.Abandon)
                return Make(false, false, false, true, 12f + 6f * exitFrac, refSec, 0, 0, 0, 0, maxHits, 0, quota, day);
            return Make(false, true, false, false, 25f + 10f * exitFrac, refSec, 2, 1, 8f, maxHits, maxHits, 0, quota, day);
        }
        bool win = roll < Sigmoid(8f * margin);
        float elapsed = trueRef * (.55f + .7f * (1 - q)) * (.85f + .3f * u1 / 1.4f);
        if (win)
        {
            int hits = Math.Min(maxHits - 1, (int)Math.Round((1 - q) * 2.4f));
            int loot = (int)(quota * (1f + .45f * q));
            return Make(true, false, false, false, elapsed, refSec, alerts, detected, chase, hits, maxHits, loot, quota, day);
        }
        int partial = (int)(quota * Clamp01(q * (.4f + .6f * exitFrac)));
        if (lossKind < .65f)
            return Make(false, true, false, false, elapsed * (.4f + .6f * exitFrac), refSec, alerts + 1, detected + 1, chase + 10f,
                maxHits, maxHits, partial, quota, day);
        if (lossKind < .75f)
            return Make(false, true, true, false, elapsed, refSec, alerts, detected, chase + 20f, 1, maxHits, partial, quota, day);
        // Retreated (walked out short): usually after a scare.
        return Make(true, false, false, false, elapsed * (.5f + .5f * exitFrac), refSec, alerts, detected, chase,
            Math.Min(maxHits - 1, 1), maxHits, partial, quota, day);
    }

    private static PlayerPerformance Make(bool extracted, bool died, bool nerve, bool abandoned, float elapsed, float refSec,
        int alerts, int detected, float chase, int hits, int maxHits, int loot, int quota, int day) =>
        new PlayerPerformance(extracted, died, elapsed, refSec, alerts, detected, chase, hits, maxHits, loot, quota,
            0, 0, 0, day, nerve, true, abandoned);

    // What the ec4240b controller saw: GameSession passed died = !won (a retreat, abandon or lost nerve looked like
    // a death), the 240 s default reference time and no Endless day.
    public static PlayerPerformance OldView(PlayerPerformance p)
    {
        bool won = p.Won;
        return new PlayerPerformance(won, !won, p.ElapsedSec, 240f, p.Alerts, p.TimesDetected, p.ChaseSec, p.HitsTaken,
            p.MaxHits, p.LootValue, p.Quota);
    }

    // ec4240b update: EMA of SkillModel.Score, symmetric ±0.15 director, no outcome rules.
    private static float OldNext(float d, float s)
    {
        float target = Math.Max(DifficultyDirector.MinD, Math.Min(DifficultyDirector.MaxD, s));
        float delta = target - d;
        if (Math.Abs(delta) <= DifficultyDirector.Hysteresis) return d;
        return Math.Max(DifficultyDirector.MinD, Math.Min(DifficultyDirector.MaxD, d + Math.Max(-.15f, Math.Min(.15f, delta))));
    }

    public static List<RunRecord> Play(Player player, Controller controller, int seed, int runs)
    {
        var records = new List<RunRecord>(runs);
        DdaState state = DdaState.Initial;
        float oldS = SkillModel.InitialSkill, oldD = DifficultyDirector.InitialD;
        int day = 1, throwBudget = 0;
        bool armed = true;
        for (int i = 0; i < runs; i++)
        {
            var rng = new Random(unchecked(seed * 7919 + i * 104729 + 17));
            float d = controller == Controller.New ? state.D : controller == Controller.Old ? oldD : .5f;
            bool thrown = false;
            if (player.Throws != null)
            {
                if (!player.Throws(i, d)) armed = true;
                else if (armed && throwBudget == 0) { throwBudget = 2; armed = false; }
                if (throwBudget > 0) { thrown = true; throwBudget--; }
            }
            float c = Challenge(controller, day, d);
            float skill = player.SkillAt(i);
            PlayerPerformance perf = Outcome(rng, skill, c, day, thrown, player.Throw);
            var rec = new RunRecord { Run = i + 1, Day = day, Skill = skill, DBefore = d, Challenge = c, Outcome = perf.Outcome, Thrown = thrown };
            if (controller == Controller.New)
            {
                DdaStep step = DdaPolicy.Step(state, perf);
                state = step.After(state.Missions);
                rec.DAfter = step.DAfter; rec.Score = step.Score; rec.Rule = step.Rule; rec.Counted = step.CountedLoss;
            }
            else if (controller == Controller.Old)
            {
                float p = SkillModel.Score(OldView(perf));
                oldS = SkillModel.Update(oldS, p);
                oldD = OldNext(oldD, oldS);
                rec.DAfter = oldD; rec.Score = p; rec.Counted = !perf.Won;
            }
            else { rec.DAfter = d; rec.Score = SkillModel.Score(perf); rec.Rule = DdaRule.Disabled; rec.Counted = !perf.Won; }
            records.Add(rec);
            rec.Marks = EndlessDifficulty.Marks(day, perf.Outcome, perf.LootValue - perf.Quota, false);
            day = EndlessDifficulty.NextDay(day, perf.Outcome);
        }
        return records;
    }

    public static Summary Summarize(Player player, Controller controller, int seeds, int runs)
    {
        var s = new Summary { Player = player.Name, Controller = controller.ToString() };
        double stepSum = 0, flips = 0, finalD = 0, daySum = 0, maxDay = 0, marks = 0, wonChallenge = 0, maxStreakSum = 0;
        int threeLoss = 0, pairs = 0, pairsEased = 0, day1Count = 0;
        double day1Challenge = 0;
        for (int seed = 0; seed < seeds; seed++)
        {
            List<RunRecord> recs = Play(player, controller, seed, runs);
            int streak = 0, counted = 0, maxStreak = 0, lastSign = 0, seedMaxDay = 0;
            for (int i = 0; i < recs.Count; i++)
            {
                RunRecord r = recs[i];
                s.Runs++;
                if (r.Thrown) s.Throws++;
                bool won = r.Outcome == DdaOutcome.Extracted;
                marks += r.Marks;
                if (won) { s.Wins++; wonChallenge += r.Challenge; }
                daySum += r.Day; seedMaxDay = Math.Max(seedMaxDay, r.Day);
                if (i == 0) { day1Challenge += r.Challenge; day1Count++; }
                float step = r.DAfter - r.DBefore;
                stepSum += Math.Abs(step);
                int sign = step > 1e-4f ? 1 : step < -1e-4f ? -1 : 0;
                if (sign != 0) { if (lastSign != 0 && sign != lastSign) flips++; lastSign = sign; }
                streak = won ? 0 : streak + 1;
                counted = won ? 0 : r.Counted ? counted + 1 : counted;
                maxStreak = Math.Max(maxStreak, streak);
                if (streak == 3) threeLoss++;
                // Mandate check: the 2nd (3rd, ...) counted loss in a row must lower D by >= 0.08.
                if (!won && r.Counted && counted >= 2 && r.DBefore > .18f)
                {
                    pairs++;
                    if (r.DBefore - r.DAfter >= .08f - 1e-4f) pairsEased++;
                }
            }
            finalD += recs[recs.Count - 1].DAfter;
            maxDay += seedMaxDay;
            maxStreakSum += maxStreak;
        }
        s.WinRate = (double)s.Wins / s.Runs;
        s.MeanDay = daySum / s.Runs;
        s.MaxDay = maxDay / seeds;
        s.MeanFinalD = finalD / seeds;
        s.MeanAbsStep = stepSum / s.Runs;
        s.FlipsPer10 = flips / s.Runs * 10;
        s.Marks = marks / seeds;
        s.MeanChallengeWon = s.Wins > 0 ? wonChallenge / s.Wins : double.NaN;
        s.MaxLossStreak = maxStreakSum / seeds;
        s.ThreeLossRate = (double)threeLoss / seeds;
        s.TwoLossPairs = pairs;
        s.TwoLossEaseRate = pairs > 0 ? (double)pairsEased / pairs : double.NaN;
        s.Day1Challenge = day1Challenge / Math.Max(1, day1Count);
        return s;
    }

    public static string Table(IEnumerable<Summary> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("| player | DDA | win rate | mean day | max day | marks | final D | mean |dD| | D flips/10 runs | max loss streak | >=3 losses/seed | 2-loss ease (n) | challenge on wins | run-1 challenge | throws |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---:|");
        foreach (Summary s in rows)
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "| {0} | {1} | {2:0.000} | {3:0.00} | {4:0.0} | {5:0.0} | {6:0.00} | {7:0.000} | {8:0.00} | {9:0.0} | {10:0.00} | {11} | {12:0.000} | {13:0.000} | {14} |",
                s.Player, s.Controller, s.WinRate, s.MeanDay, s.MaxDay, s.Marks, s.MeanFinalD, s.MeanAbsStep, s.FlipsPer10,
                s.MaxLossStreak, s.ThreeLossRate,
                double.IsNaN(s.TwoLossEaseRate) ? "n/a" : s.TwoLossEaseRate.ToString("0.00", CultureInfo.InvariantCulture) + " (" + s.TwoLossPairs + ")",
                s.MeanChallengeWon, s.Day1Challenge, s.Throws));
        return sb.ToString();
    }

    public static string Trace(Player player, Controller controller, int seed, int runs)
    {
        var sb = new StringBuilder("run,day,skill,challenge,outcome,thrown,score,D_before,D_after,rule\n");
        foreach (RunRecord r in Play(player, controller, seed, runs))
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:0.00},{3:0.000},{4},{5},{6:0.000},{7:0.000},{8:0.000},{9}",
                r.Run, r.Day, r.Skill, r.Challenge, r.Outcome, r.Thrown, r.Score, r.DBefore, r.DAfter, r.Rule));
        return sb.ToString();
    }

    // Writes the full comparison (used by ml/sim/run-dda-sim.sh).
    public static void Report(string dir, int seeds, int runs)
    {
        Directory.CreateDirectory(dir);
        var rows = new List<Summary>();
        foreach (Player p in Players())
            foreach (Controller c in new[] { Controller.Off, Controller.Old, Controller.New })
                rows.Add(Summarize(p, c, seeds, runs));
        string table = Table(rows);
        File.WriteAllText(Path.Combine(dir, "dda_sim_summary.md"),
            "# DDA player simulation (" + seeds + " seeds x " + runs + " runs, same seeds per condition)\n\n" +
            "Off = DDA disabled; Old = ec4240b controller and Endless pipeline; New = this change.\n\n" + table);
        foreach (Player p in Players())
            File.WriteAllText(Path.Combine(dir, "trace_" + p.Name + "_seed0.csv"), Trace(p, Controller.New, 0, runs));
        Console.WriteLine(table);
    }
}
