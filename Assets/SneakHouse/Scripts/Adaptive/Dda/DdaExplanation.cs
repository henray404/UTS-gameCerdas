using System;
using System.Collections.Generic;
using System.Globalization;

namespace SneakHouse
{
    // What the next run will be, so the explanation can name concrete numbers.
    public readonly struct DdaNextRun
    {
        public readonly bool Endless;
        public readonly int Number;        // next Endless day (1 after a loss) or the Campaign level
        public readonly int RosterCap;     // Endless: guards available in the scene
        public readonly int PackRank;      // Endless: Pack upgrade adds cans
        // Campaign baseline of the level (DDA multiplies/adds on top of it).
        public readonly int BaseMonsters, BaseCans;
        public readonly float BaseVision;

        private DdaNextRun(bool endless, int number, int rosterCap, int packRank, int baseMonsters, int baseCans, float baseVision)
        {
            Endless = endless; Number = Math.Max(1, number); RosterCap = Math.Max(1, rosterCap); PackRank = Math.Max(0, packRank);
            BaseMonsters = Math.Max(1, baseMonsters); BaseCans = Math.Max(0, baseCans); BaseVision = Math.Max(0f, baseVision);
        }

        public static DdaNextRun EndlessDay(int day, int rosterCap = DifficultyProfile.MaxMonsters, int packRank = 0) =>
            new DdaNextRun(true, day, rosterCap, packRank, EndlessDifficulty.BaseMonsters(day), EndlessDifficulty.BaseCans(day), 0f);

        public static DdaNextRun Campaign(int level, int baseMonsters, int baseCans, float baseVision) =>
            new DdaNextRun(false, level, DifficultyProfile.MaxMonsters, 0, baseMonsters, baseCans, baseVision);
    }

    // Input -> score -> skill -> D before/after -> next-run parameters + short reason.
    // Lines are short (<= ~90 chars) so the Results card and F2 can show them without wrapping into each other.
    public sealed class DdaExplanation
    {
        public string Input { get; }      // what the run measured
        public string Score { get; }      // how the run was scored
        public string Change { get; }     // skill and D before -> after
        public string Reason { get; }     // why D moved or held (director rule)
        public string NextRun { get; }    // effective parameters of the next run, before -> after DDA
        public string NextRunBrief { get; }  // the first BriefParts of NextRun, for the Results card
        public DdaRule Rule { get; }
        public float DBefore { get; }
        public float DAfter { get; }

        internal DdaExplanation(string input, string score, string change, string reason, string nextRun,
            string nextRunBrief, DdaRule rule, float dBefore, float dAfter)
        {
            Input = input; Score = score; Change = change; Reason = reason; NextRun = nextRun; NextRunBrief = nextRunBrief;
            Rule = rule; DBefore = dBefore; DAfter = dAfter;
        }

        // Three lines for the Results card.
        public string ToResultsText() => Input + "\n" + Change + "  /  " + Reason + "\n" + NextRunBrief;

        // Everything, for F2 and logs.
        public string ToDebugText() => Input + "\n" + Score + "\n" + Change + "\n" + Reason + "\n" + NextRun;
    }

    public static class DdaExplain
    {
        public const int BriefParts = 4;

        public static string OutcomeLabel(DdaOutcome outcome)
        {
            switch (outcome)
            {
                case DdaOutcome.Extracted: return "Cleared";
                case DdaOutcome.Retreated: return "Retreated";
                case DdaOutcome.Abandoned: return "Abandoned";
                case DdaOutcome.Caught: return "Caught";
                default: return "Lost nerve";
            }
        }

        public static string RuleLabel(DdaRule rule)
        {
            switch (rule)
            {
                case DdaRule.Rise: return "harder";
                case DdaRule.Ease: return "easier";
                case DdaRule.StreakEase: return "easier (losing streak)";
                case DdaRule.LossCannotRaise: return "hold (loss)";
                case DdaRule.WinCannotLower: return "hold (win)";
                case DdaRule.Disabled: return "off";
                case DdaRule.DebugFixed: return "debug preset";
                default: return "hold";
            }
        }

        public static string InputLine(PlayerPerformance p)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            return Format("{0}: loot {1}/{2}, {3} alert{4}, {5} hit{6}, chased {7:0}s, {8} / ref {9}",
                OutcomeLabel(p.Outcome), p.LootValue, p.Quota, p.Alerts, p.Alerts == 1 ? "" : "s",
                p.HitsTaken, p.HitsTaken == 1 ? "" : "s", p.ChaseSec, Clock(p.ElapsedSec), Clock(p.ReferenceSec));
        }

        // Automatic update.
        public static DdaExplanation Build(DdaStep step, PlayerPerformance perf, DdaNextRun next)
        {
            if (step == null) throw new ArgumentNullException(nameof(step));
            string score = Format("Score {0:0.00}", step.RawScore);
            if (step.Credit > 0f) score += Format(" + Day {0} credit {1:0.00}", perf.EndlessDay, step.Credit);
            score += Format(" = {0:0.00}", step.Score);
            if (step.Evidence < 1f) score += Format(", weight {0:0.00} (short exit)", step.Evidence);
            if (step.FailProbability >= 0f)
                score += Format(", ML P(fail) {0:0.00} x{1:0.0}", step.FailProbability, step.ModelWeight);
            string change = Format("Skill {0:0.00}->{1:0.00}, D {2:0.00}->{3:0.00}", step.SkillBefore, step.SkillAfter,
                step.DBefore, step.DAfter);
            DifficultyProfile before = DifficultyProfile.FromD(step.DBefore, null, Kit(step.LossStreakBefore));
            DifficultyProfile after = DifficultyProfile.FromD(step.DAfter, null, Kit(step.LossStreakAfter));
            return new DdaExplanation(InputLine(perf), score, change, step.Reason,
                NextRunLine(next, before, after, true), NextRunLine(next, before, after, true, BriefParts),
                step.Rule, step.DBefore, step.DAfter);
        }

        // DDA switched off by the player, or an F3 preset: nothing learned, parameters shown as they will be.
        public static DdaExplanation BuildFixed(DdaRule rule, PlayerPerformance perf, DifficultyProfile active, DdaNextRun next)
        {
            if (active == null) throw new ArgumentNullException(nameof(active));
            bool adaptive = rule != DdaRule.Disabled;
            string reason = rule == DdaRule.Disabled ? "Adaptive difficulty is off: the designed day curve only"
                : Format("F3 debug preset D {0:0.00}: automatic difficulty not updated", active.D);
            string change = adaptive ? Format("D {0:0.00} (fixed)", active.D) : "D not used";
            return new DdaExplanation(InputLine(perf), Format("Score {0:0.00} (not applied)", SkillModel.Score(perf)),
                change, reason, NextRunLine(next, active, active, adaptive), NextRunLine(next, active, active, adaptive, BriefParts),
                rule, active.D, active.D);
        }

        // Next-run parameters on the same next run, before vs after the D change. Shows only what changed.
        public static string NextRunLine(DdaNextRun next, DifficultyProfile before, DifficultyProfile after, bool adaptive,
            int maxParts = int.MaxValue)
        {
            if (before == null) throw new ArgumentNullException(nameof(before));
            if (after == null) throw new ArgumentNullException(nameof(after));
            var parts = new List<string>();
            string head;
            if (next.Endless)
            {
                int day = next.Number;
                head = Format("Next: Day {0}", day);
                float routeA = EndlessDifficulty.LayoutTarget(day, before.D, adaptive);
                float routeB = EndlessDifficulty.LayoutTarget(day, after.D, adaptive);
                if (!Same(routeA, routeB, .005f)) parts.Add(Format("route {0:0.00}->{1:0.00}", routeA, routeB));
                Step(parts, "monsters", EndlessDifficulty.Monsters(day, adaptive ? before : null, next.RosterCap),
                    EndlessDifficulty.Monsters(day, adaptive ? after : null, next.RosterCap));
                float firstA = EndlessDifficulty.FirstArrivalSeconds(day, routeA), firstB = EndlessDifficulty.FirstArrivalSeconds(day, routeB);
                if (!Same(firstA, firstB, .5f)) parts.Add(Format("1st arrival {0:0}s->{1:0}s", firstA, firstB));
                float distA = adaptive ? EndlessDifficulty.SpawnDistance(before.D) : EndlessDifficulty.BaseSpawnDistance;
                float distB = adaptive ? EndlessDifficulty.SpawnDistance(after.D) : EndlessDifficulty.BaseSpawnDistance;
                if (!Same(distA, distB, .05f)) parts.Add(Format("spawn >={0:0.0}->{1:0.0}m", distA, distB));
                Step(parts, "batteries", EndlessDifficulty.Batteries(adaptive ? before : null), EndlessDifficulty.Batteries(adaptive ? after : null));
                Step(parts, "pills", EndlessDifficulty.Pills(adaptive ? before : null), EndlessDifficulty.Pills(adaptive ? after : null));
                Step(parts, "cans", EndlessDifficulty.Cans(day, adaptive ? before : null, next.PackRank),
                    EndlessDifficulty.Cans(day, adaptive ? after : null, next.PackRank));
                if (adaptive && after.ComebackKit && !before.ComebackKit) parts.Insert(0, "comeback kit");
                if (parts.Count == 0)
                    parts.Add(Format("route {0:0.00}, {1} monsters, 1st arrival {2:0}s", routeB,
                        EndlessDifficulty.Monsters(day, adaptive ? after : null, next.RosterCap), firstB));
            }
            else
            {
                head = Format("Next: Level {0}", next.Number);
                Step(parts, "monsters", Clamp(next.BaseMonsters + before.MonsterDelta), Clamp(next.BaseMonsters + after.MonsterDelta));
                float visA = next.BaseVision * before.VisionMul, visB = next.BaseVision * after.VisionMul;
                if (!Same(visA, visB, .05f)) parts.Add(Format("sight {0:0.0}->{1:0.0}m", visA, visB));
                Step(parts, "batteries", EndlessDifficulty.Batteries(before), EndlessDifficulty.Batteries(after));
                Step(parts, "pills", EndlessDifficulty.Pills(before), EndlessDifficulty.Pills(after));
                Step(parts, "cans", Math.Max(1, next.BaseCans + before.ExtraCans), Math.Max(1, next.BaseCans + after.ExtraCans));
                if (parts.Count == 0) parts.Add("same parameters");
            }
            if (adaptive && !Same(before.SearchMul, after.SearchMul, .01f))
                parts.Add(Format("search x{0:0.00}->x{1:0.00}", before.SearchMul, after.SearchMul));
            if (parts.Count > maxParts)
            {
                parts.RemoveRange(maxParts, parts.Count - maxParts);
                parts.Add("...");
            }
            return head + ": " + string.Join(", ", parts);
        }

        public static bool Kit(int lossStreak) => lossStreak >= DifficultyDirector.StreakLosses;

        private static void Step(List<string> parts, string name, int a, int b)
        {
            if (a != b) parts.Add(Format("{0} {1}->{2}", name, a, b));
        }

        private static int Clamp(int monsters) => Math.Max(1, Math.Min(DifficultyProfile.MaxMonsters, monsters));
        private static bool Same(float a, float b, float eps) => Math.Abs(a - b) < eps;

        public static string Clock(float seconds)
        {
            int s = (int)Math.Max(0f, Math.Round(seconds));
            return (s / 60).ToString(CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        private static string Format(string format, params object[] args) =>
            string.Format(CultureInfo.InvariantCulture, format, args);
    }
}
