using System;
using System.Globalization;

namespace SneakHouse
{
    // Why D moved (or did not). Shown on Results/F2 as the short reason.
    public enum DdaRule
    {
        Hold = 0, Rise = 1, Ease = 2, StreakEase = 3, LossCannotRaise = 4, WinCannotLower = 5,
        Disabled = 6, DebugFixed = 7
    }

    public readonly struct DirectorDecision
    {
        public readonly float D;
        public readonly DdaRule Rule;
        public readonly string Reason;

        public DirectorDecision(float d, DdaRule rule, string reason)
        {
            D = d; Rule = rule; Reason = reason;
        }
    }

    // Butir 11.4. Antar-misi, deterministik, tanpa state global (eas-adaptive.md bagian 3):
    //   target = clamp(S, .1, .95); D hanya berubah bila |target − D| > 0.08 (hysteresis),
    //   naik paling banyak +0.10 per misi, turun paling banyak −0.15 (mudah cepat, sulit pelan), dijepit .1..0.95.
    // Bila hasil run diketahui (won != null):
    //   kalah tidak pernah menaikkan D, menang tidak pernah menurunkan D (direction lock);
    //   kalah ke-2+ berturut-turut menurunkan D minimal 0.08 walau skill masih di zona hysteresis.
    public static class DifficultyDirector
    {
        public const float MinD = .1f, MaxD = .95f, MaxStep = .15f, MaxStepUp = .10f, Hysteresis = .08f;
        public const float InitialD = .5f;
        public const int StreakLosses = 2;
        public const float StreakEase = .08f;

        public static DifficultyProfile Next(float currentD, float skill)
        {
            DirectorDecision decision = Decide(currentD, skill, null, 0);
            return DifficultyProfile.FromD(decision.D, decision.Reason);
        }

        // won: null = outcome unknown (skill only), true/false = run result.
        // lossStreak: consecutive counted losses including this run (0 after a win).
        public static DirectorDecision Decide(float currentD, float skill, bool? won, int lossStreak)
        {
            float d = Clamp(currentD);
            float target = Clamp(skill);
            float delta = target - d;
            bool lost = won.HasValue && !won.Value;

            if (lost && lossStreak >= StreakLosses && d > MinD)
            {
                float ease = Math.Max(StreakEase, Math.Min(MaxStep, -delta));
                float eased = Clamp(d - ease);
                return new DirectorDecision(eased, DdaRule.StreakEase,
                    Format("Easier: {0} losses in a row (D {1:0.00}->{2:0.00})", lossStreak, d, eased));
            }
            if (lost && delta > 0f)
                return new DirectorDecision(d, DdaRule.LossCannotRaise, Format("Hold D {0:0.00}: a lost run never raises difficulty", d));
            if (won == true && delta < 0f)
                return new DirectorDecision(d, DdaRule.WinCannotLower, Format("Hold D {0:0.00}: a cleared run never lowers difficulty", d));
            // Hysteresis stops jitter; a skill pinned at a bound may still walk the last few hundredths to it.
            bool saturated = (target >= MaxD || target <= MinD) && delta != 0f;
            if (Math.Abs(delta) <= Hysteresis && !saturated)
                return new DirectorDecision(d, DdaRule.Hold, Format("Hold D {0:0.00}: skill {1:0.00} is within ±{2:0.00}", d, target, Hysteresis));

            float next = Clamp(d + Math.Max(-MaxStep, Math.Min(MaxStepUp, delta)));
            return delta > 0
                ? new DirectorDecision(next, DdaRule.Rise, Format("Harder: skill {0:0.00} is above D (D {1:0.00}->{2:0.00})", target, d, next))
                : new DirectorDecision(next, DdaRule.Ease, Format("Easier: skill {0:0.00} is below D (D {1:0.00}->{2:0.00})", target, d, next));
        }

        public static float Clamp(float v) =>
            float.IsNaN(v) || float.IsInfinity(v) ? InitialD : Math.Max(MinD, Math.Min(MaxD, v));

        private static string Format(string format, params object[] args) =>
            string.Format(CultureInfo.InvariantCulture, format, args);
    }
}
