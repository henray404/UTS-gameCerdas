using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SneakHouse
{
    public enum DdaOverrideMode { Auto = 0, ForceLow = 1, ForceHigh = 2 }

    public readonly struct DdaHistoryPoint
    {
        public readonly int Mission;
        public readonly float P;
        public readonly float S;
        public readonly float D;
        public readonly float FailProb;

        public DdaHistoryPoint(int mission, float p, float s, float d, float failProb = -1f)
        {
            Mission = mission;
            P = p;
            S = s;
            D = d;
            FailProb = failProb;
        }
    }

    // Builds transparent adaptation diffs for the Results screen and runs pure-logic DDA simulations.
    public static class AdaptationSummary
    {
        public static string BuildDiff(DifficultyProfile before, DifficultyProfile after,
            int baseMonsters, int baseCans, float baseVision, int baseBatteries = 1, int basePills = 1)
        {
            if (before == null) throw new ArgumentNullException(nameof(before));
            if (after == null) throw new ArgumentNullException(nameof(after));

            int oldMonsters = Math.Max(1, Math.Min(DifficultyProfile.MaxMonsters, baseMonsters + before.MonsterDelta));
            int newMonsters = Math.Max(1, Math.Min(DifficultyProfile.MaxMonsters, baseMonsters + after.MonsterDelta));
            float oldVision = baseVision * before.VisionMul;
            float newVision = baseVision * after.VisionMul;
            int oldCans = Math.Max(1, baseCans + before.ExtraCans);
            int newCans = Math.Max(1, baseCans + after.ExtraCans);
            int oldBat = Math.Max(0, baseBatteries + before.ExtraBatteries);
            int newBat = Math.Max(0, baseBatteries + after.ExtraBatteries);
            int oldPills = Math.Max(0, basePills + before.ExtraSanityPills);
            int newPills = Math.Max(0, basePills + after.ExtraSanityPills);

            var parts = new List<string>();
            if (oldMonsters != newMonsters) parts.Add(string.Format(CultureInfo.InvariantCulture, "monsters {0}->{1}", oldMonsters, newMonsters));
            if (Math.Abs(oldVision - newVision) >= .05f) parts.Add(string.Format(CultureInfo.InvariantCulture, "vision {0:0.0}->{1:0.0}m", oldVision, newVision));
            if (Math.Abs(before.SuspicionMul - after.SuspicionMul) >= .01f) parts.Add(string.Format(CultureInfo.InvariantCulture, "suspicion x{0:0.00}->x{1:0.00}", before.SuspicionMul, after.SuspicionMul));
            if (oldCans != newCans) parts.Add(string.Format(CultureInfo.InvariantCulture, "cans {0}->{1}", oldCans, newCans));
            if (oldBat != newBat) parts.Add(string.Format(CultureInfo.InvariantCulture, "batteries {0}->{1}", oldBat, newBat));
            if (oldPills != newPills) parts.Add(string.Format(CultureInfo.InvariantCulture, "pills {0}->{1}", oldPills, newPills));
            if (Math.Abs(before.LampNoticeMul - after.LampNoticeMul) >= .05f)
                parts.Add(string.Format(CultureInfo.InvariantCulture, "lamp notice x{0:0.00}->x{1:0.00}", before.LampNoticeMul, after.LampNoticeMul));
            if (before.ChecksNearbyHiding != after.ChecksNearbyHiding)
                parts.Add(after.ChecksNearbyHiding ? "hiding checks ON" : "hiding checks OFF");
            if (before.InterceptorRole != after.InterceptorRole)
                parts.Add(after.InterceptorRole ? "Hunter active" : "Hunter OFF");

            string detail = parts.Count > 0 ? string.Join(", ", parts) : "no parameter step (hysteresis hold)";
            return string.Format(CultureInfo.InvariantCulture, "D {0:0.00} -> {1:0.00}: {2}", before.D, after.D, detail);
        }

        public static DdaHistoryPoint[] SimulateMissions(float startSkill, float startD,
            IReadOnlyList<PlayerPerformance> missions, SkillPredictor predictor = null)
        {
            if (missions == null) throw new ArgumentNullException(nameof(missions));
            var history = new DdaHistoryPoint[missions.Count];
            float s = DifficultyProfile.Clamp01(startSkill);
            float d = Math.Max(DifficultyDirector.MinD, Math.Min(DifficultyDirector.MaxD, startD));
            for (int i = 0; i < missions.Count; i++)
            {
                PlayerPerformance perf = missions[i];
                float p = SkillModel.Score(perf);
                s = SkillModel.Update(s, p);
                float failProb = -1f;
                if (predictor != null)
                {
                    failProb = predictor.PredictFailProbability(perf, d);
                    s = predictor.Blend(s, failProb);
                }
                d = DifficultyDirector.Next(d, s).D;
                history[i] = new DdaHistoryPoint(i + 1, p, s, d, failProb);
            }
            return history;
        }
    }
}
