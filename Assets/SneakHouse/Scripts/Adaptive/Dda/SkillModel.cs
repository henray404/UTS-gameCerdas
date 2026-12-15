using System;

namespace SneakHouse
{
    // Butir 11.3. Rumus P dan EMA persis eas-adaptive.md bagian 3:
    //   P = .35·won + .20·(1 − clamp(timeRatio − .5, 0, 1)) + .20·(1 − min(alerts,5)/5)
    //     + .15·(1 − hits/maxHits) + .10·(1 − min(chaseSec,60)/60)
    //   Kalah: + .30 × (loot / quota)   [dokumen lama: target terkumpul / target wajib]
    //   Mati: suku waktu = 0. Mati cepat bukan tanda skill; tanpa ini kalah dini dinilai lebih baik dari kalah lama.
    //   S ← S + 0.35·(P − S), S awal 0.5.
    // Penyimpanan S (PlayerPrefs "SneakHouse.Skill.v1") ada di lapisan Unity, bukan di sini.
    public static class SkillModel
    {
        public const float InitialSkill = .5f;
        public const float Alpha = .35f;

        public static float Score(PlayerPerformance p)
        {
            float score = (p.Won ? .35f : 0f)
                + (p.Died ? 0f : .20f * (1 - p.TimeNorm))
                + .20f * (1 - p.AlertNorm)
                + .15f * (1 - p.HitNorm)
                + .10f * (1 - p.ChaseNorm);
            if (!p.Won) score += .30f * p.LootNorm;
            return DifficultyProfile.Clamp01(score);
        }

        public static float Update(float skill, float performance) =>
            DifficultyProfile.Clamp01(skill + Alpha * (performance - skill));
    }

    // Persistent DDA state between runs (PlayerPrefs keys live in AdaptiveDdaController).
    public struct DdaState
    {
        public float Skill;
        public float D;
        public int LossStreak;
        public int Missions;

        public static DdaState Initial => new DdaState { Skill = SkillModel.InitialSkill, D = DifficultyDirector.InitialD };

        // Corrupt or hand-edited saves (NaN, infinity, out of range) fall back to safe values instead of D = 0.
        public static DdaState Sanitize(float skill, float d, int lossStreak, int missions) => new DdaState
        {
            Skill = float.IsNaN(skill) || float.IsInfinity(skill) ? SkillModel.InitialSkill : DifficultyProfile.Clamp01(skill),
            D = DifficultyDirector.Clamp(d),
            LossStreak = Math.Max(0, Math.Min(99, lossStreak)),
            Missions = Math.Max(0, missions)
        };
    }

    // Everything one end-of-run update decided, kept for the explanation (Results, F2, logs, simulation).
    public sealed class DdaStep
    {
        public DdaOutcome Outcome;
        public bool Won;
        public float RawScore;        // SkillModel.Score
        public float Credit;          // DdaPolicy.ChallengeCredit (designed challenge of the day)
        public float Score;           // clamp01(RawScore + Credit), the P fed to the EMA
        public float Evidence;        // 0.25..1: how much this run is allowed to move skill
        public float Alpha;           // SkillModel.Alpha * Evidence
        public float SkillBefore, SkillEma, SkillAfter;
        public float FailProbability = -1f;   // ML P(fail), -1 when no model
        public float ModelWeight;             // 0 unless the model beats the rule baseline
        public float DBefore, DAfter;
        public int LossStreakBefore, LossStreakAfter;
        public bool CountedLoss;
        public DdaRule Rule;
        public string Reason;

        public DdaState After(int missionsBefore) => new DdaState
        {
            Skill = SkillAfter, D = DAfter, LossStreak = LossStreakAfter, Missions = missionsBefore + 1
        };
    }

    // One end-of-run DDA update. Pure and deterministic: same state + same run = same result.
    public static class DdaPolicy
    {
        // A run that ends without extraction or death is weaker evidence than a death, and cheap to repeat on purpose.
        //   Retreated (alive at the porch below quota, same day again): weight grows with time inside, at least
        //     MinEvidence, ContactEvidence once detected or hit, never above RetreatEvidenceCap. Never counts towards
        //     the losing streak, so walking out cannot buy the comeback kit or a streak ease.
        //   Abandoned (quit mid-run, back to Day 1): weight from time inside only (contact is too cheap to fake),
        //     at least MinEvidence, full after AbandonEvidenceSeconds. Counts towards the streak from StreakEvidence
        //     (60 s inside), so a real give-up after a long struggle is treated like a loss, a 10 s quit is not.
        //   Extracted / Caught / NerveLost: full weight.
        public const float AbandonEvidenceSeconds = 120f, MinEvidence = .25f, ContactEvidence = .5f, RetreatEvidenceCap = .5f;
        // Only losses with at least this weight count towards the losing streak (retreats never do).
        public const float StreakEvidence = .5f;
        // Skill credit for the designed challenge of an Endless day: a Day 5 loss is weaker evidence of low skill
        // than a Day 1 loss, and a Day 5 win is stronger evidence of high skill. 0 for Campaign (day 0) and Day 1.
        public const float CreditPerDay = .05f;
        public const int CreditDayCap = 6;

        public static float ChallengeCredit(int endlessDay) =>
            endlessDay <= 1 ? 0f : CreditPerDay * (Math.Min(endlessDay, CreditDayCap) - 1);

        public static float Evidence(PlayerPerformance p)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            float byTime = p.ElapsedSec / AbandonEvidenceSeconds;
            switch (p.Outcome)
            {
                case DdaOutcome.Retreated:
                    float byContact = p.TimesDetected > 0 || p.HitsTaken > 0 ? ContactEvidence : 0f;
                    return Math.Max(MinEvidence, Math.Min(RetreatEvidenceCap, Math.Max(byTime, byContact)));
                case DdaOutcome.Abandoned:
                    return Math.Max(MinEvidence, Math.Min(1f, byTime));
                default:
                    return 1f;
            }
        }

        public static DdaStep Step(DdaState state, PlayerPerformance perf, SkillPredictor model = null)
        {
            if (perf == null) throw new ArgumentNullException(nameof(perf));
            DdaState s = DdaState.Sanitize(state.Skill, state.D, state.LossStreak, state.Missions);
            var step = new DdaStep
            {
                Outcome = perf.Outcome,
                Won = perf.Won,
                RawScore = SkillModel.Score(perf),
                Credit = ChallengeCredit(perf.EndlessDay),
                Evidence = Evidence(perf),
                SkillBefore = s.Skill,
                DBefore = s.D,
                LossStreakBefore = s.LossStreak
            };
            step.Score = DifficultyProfile.Clamp01(step.RawScore + step.Credit);
            step.Alpha = SkillModel.Alpha * step.Evidence;
            step.SkillEma = DifficultyProfile.Clamp01(s.Skill + step.Alpha * (step.Score - s.Skill));
            step.SkillAfter = step.SkillEma;
            if (model != null)
            {
                step.FailProbability = model.PredictFailProbability(perf, s.D);
                step.ModelWeight = model.BlendWeight;
                step.SkillAfter = model.Blend(step.SkillEma, step.FailProbability);
            }

            // Skill moves only in the direction of the result: a quiet 15 s walk-out (P ~ .65: no alerts, no hits)
            // must not read as good play, and a scraped win must not read as bad play.
            step.SkillAfter = step.Won ? Math.Max(step.SkillAfter, s.Skill) : Math.Min(step.SkillAfter, s.Skill);

            step.CountedLoss = !step.Won && step.Outcome != DdaOutcome.Retreated && step.Evidence >= StreakEvidence;
            step.LossStreakAfter = step.Won ? 0 : step.CountedLoss ? s.LossStreak + 1 : s.LossStreak;
            DirectorDecision decision = DifficultyDirector.Decide(s.D, step.SkillAfter, step.Won,
                step.CountedLoss ? step.LossStreakAfter : 0);
            step.DAfter = decision.D;
            step.Rule = decision.Rule;
            step.Reason = decision.Reason;
            return step;
        }
    }
}
