using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SneakHouse
{
    public readonly struct StyleVector
    {
        public readonly float Ghost;
        public readonly float Hider;
        public readonly float Distractor;
        public readonly float Speedrunner;
        public readonly float RiskTaker;

        public StyleVector(float ghost, float hider, float distractor, float speedrunner, float riskTaker)
        {
            Ghost = DifficultyProfile.Clamp01(ghost);
            Hider = DifficultyProfile.Clamp01(hider);
            Distractor = DifficultyProfile.Clamp01(distractor);
            Speedrunner = DifficultyProfile.Clamp01(speedrunner);
            RiskTaker = DifficultyProfile.Clamp01(riskTaker);
        }

        public static StyleVector Neutral => new StyleVector(.2f, .2f, .2f, .2f, .2f);

        public string DominantName()
        {
            string best = "Ghost";
            float val = Ghost;
            if (Hider > val) { best = "Hider"; val = Hider; }
            if (Distractor > val) { best = "Distractor"; val = Distractor; }
            if (Speedrunner > val) { best = "Speedrunner"; val = Speedrunner; }
            if (RiskTaker > val) { best = "Risk-taker"; }
            return best;
        }
    }

    // Adaptation policy table outputs (P12.5). Inactive during cold start (< 3 missions).
    public readonly struct StylePolicy
    {
        public readonly bool Active;
        public readonly bool BoostHidingChecks;
        public readonly float HidingCheckWeightBoost;
        public readonly bool IgnoreRepeatedCans;
        public readonly int RepeatedCanThreshold;
        public readonly bool BoostExitIntercept;
        public readonly float ExitInterceptWeightBoost;
        public readonly bool BoostPeekPatrol;
        public readonly bool BoostAmbushChase;
        public readonly string Summary;

        public StylePolicy(bool active, bool boostHidingChecks, float hidingBoost,
            bool ignoreRepeatedCans, int repeatedCanThreshold, bool boostExitIntercept,
            float exitInterceptBoost, bool boostPeekPatrol, bool boostAmbushChase, string summary)
        {
            Active = active;
            BoostHidingChecks = boostHidingChecks;
            HidingCheckWeightBoost = hidingBoost;
            IgnoreRepeatedCans = ignoreRepeatedCans;
            RepeatedCanThreshold = repeatedCanThreshold;
            BoostExitIntercept = boostExitIntercept;
            ExitInterceptWeightBoost = exitInterceptBoost;
            BoostPeekPatrol = boostPeekPatrol;
            BoostAmbushChase = boostAmbushChase;
            Summary = summary ?? "None";
        }

        public static StylePolicy Inactive(int missionCount, int minMissions) =>
            new StylePolicy(false, false, 0f, false, 99, false, 0f, false, false,
                string.Format(CultureInfo.InvariantCulture, "Cold start ({0}/{1} missions)", missionCount, minMissions));
    }

    // Pure C# multi-label stealth player modeling (P12.2 - P12.5).
    public sealed class PlayerProfile
    {
        public const int MinMissionsForAdaptation = 3;
        public const int FullConfidenceMissions = 6;
        public const float EmaAlpha = .35f;
        public const float StyleActivationThreshold = .48f;

        public int MissionCount { get; private set; }
        public StyleVector LastMission { get; private set; }
        public StyleVector LongTerm { get; private set; }

        public float Confidence => DifficultyProfile.Clamp01(MissionCount / (float)FullConfidenceMissions);
        public bool StyleAdaptationActive => MissionCount >= MinMissionsForAdaptation;

        public PlayerProfile()
        {
            MissionCount = 0;
            LastMission = StyleVector.Neutral;
            LongTerm = StyleVector.Neutral;
        }

        public PlayerProfile(int missionCount, StyleVector lastMission, StyleVector longTerm)
        {
            MissionCount = Math.Max(0, missionCount);
            LastMission = lastMission;
            LongTerm = longTerm;
        }

        public static StyleVector ScoreMission(PlayerPerformance p, int hidingEntries, float hidingSec,
            float sprintSec, int startingCans)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            float refSec = Math.Max(1f, p.ReferenceSec);
            float elapsed = Math.Max(1f, p.ElapsedSec);

            float ghostDetect = p.TimesDetected == 0 ? .55f : Math.Max(0f, .40f - .15f * p.TimesDetected);
            float ghostAlert = p.Alerts == 0 ? .35f : Math.Max(0f, .25f - .08f * p.Alerts);
            float ghost = ghostDetect + ghostAlert + .10f * (1f - p.ChaseNorm);

            float hideCountTerm = Math.Min(1f, Math.Max(0, hidingEntries) / 3f);
            float hideTimeTerm = Math.Min(1f, Math.Max(0f, hidingSec) / Math.Max(15f, refSec * .25f));
            float hider = .60f * hideCountTerm + .40f * hideTimeTerm;

            float canCountTerm = Math.Min(1f, p.CansUsed / 3f);
            float canRatioTerm = startingCans > 0 ? Math.Min(1f, p.CansUsed / (float)startingCans) : 0f;
            float distractor = .55f * canCountTerm + .45f * canRatioTerm;

            float speedPace = DifficultyProfile.Clamp01(1f - (p.ElapsedSec / refSec) / 1.15f);
            float sprintRate = Math.Min(1f, Math.Max(0f, sprintSec) / Math.Max(10f, elapsed * .35f));
            float speedrunner = (p.Won ? .70f * speedPace : .25f * speedPace) + .30f * sprintRate;

            float sprintDurationNorm = Math.Min(1f, Math.Max(0f, sprintSec) / Math.Max(12f, refSec * .25f));
            float riskTaker = .35f * sprintDurationNorm + .35f * p.ChaseNorm + .15f * p.DetectedNorm + .15f * p.HitNorm;

            return new StyleVector(ghost, hider, distractor, speedrunner, riskTaker);
        }

        public void RecordMission(PlayerPerformance p, int hidingEntries, float hidingSec,
            float sprintSec, int startingCans)
        {
            StyleVector current = ScoreMission(p, hidingEntries, hidingSec, sprintSec, startingCans);
            LastMission = current;
            LongTerm = new StyleVector(
                Lerp(LongTerm.Ghost, current.Ghost, EmaAlpha),
                Lerp(LongTerm.Hider, current.Hider, EmaAlpha),
                Lerp(LongTerm.Distractor, current.Distractor, EmaAlpha),
                Lerp(LongTerm.Speedrunner, current.Speedrunner, EmaAlpha),
                Lerp(LongTerm.RiskTaker, current.RiskTaker, EmaAlpha));
            MissionCount++;
        }

        public StylePolicy EvaluatePolicy()
        {
            if (!StyleAdaptationActive)
                return StylePolicy.Inactive(MissionCount, MinMissionsForAdaptation);

            bool hider = LongTerm.Hider >= StyleActivationThreshold;
            bool distractor = LongTerm.Distractor >= StyleActivationThreshold;
            bool speedrunner = LongTerm.Speedrunner >= StyleActivationThreshold;
            bool ghost = LongTerm.Ghost >= StyleActivationThreshold;
            bool risk = LongTerm.RiskTaker >= StyleActivationThreshold;

            var activeNames = new List<string>();
            if (hider) activeNames.Add("Hider->check hiding");
            if (distractor) activeNames.Add("Distractor->ignore repeat cans");
            if (speedrunner) activeNames.Add("Speedrunner->guard exit");
            if (ghost) activeNames.Add("Ghost->more peek patrols");
            if (risk) activeNames.Add("Risk->ambush/chase");

            string summary = activeNames.Count > 0
                ? string.Join(", ", activeNames)
                : string.Format(CultureInfo.InvariantCulture, "Balanced (dominant: {0})", LongTerm.DominantName());

            return new StylePolicy(
                true,
                hider, hider ? .35f : 0f,
                distractor, distractor ? 2 : 99,
                speedrunner, speedrunner ? .40f : 0f,
                ghost,
                risk,
                summary);
        }

        public string Serialize()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0}|{1:F4},{2:F4},{3:F4},{4:F4},{5:F4}|{6:F4},{7:F4},{8:F4},{9:F4},{10:F4}",
                MissionCount,
                LastMission.Ghost, LastMission.Hider, LastMission.Distractor, LastMission.Speedrunner, LastMission.RiskTaker,
                LongTerm.Ghost, LongTerm.Hider, LongTerm.Distractor, LongTerm.Speedrunner, LongTerm.RiskTaker);
        }

        public static bool TryDeserialize(string raw, out PlayerProfile profile)
        {
            profile = null;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string[] sections = raw.Split('|');
            if (sections.Length != 3) return false;
            if (!int.TryParse(sections[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) || count < 0)
                return false;
            if (!TryParseVector(sections[1], out StyleVector last) || !TryParseVector(sections[2], out StyleVector ema))
                return false;
            profile = new PlayerProfile(count, last, ema);
            return true;
        }

        private static bool TryParseVector(string raw, out StyleVector vec)
        {
            vec = StyleVector.Neutral;
            string[] parts = raw.Split(',');
            if (parts.Length != 5) return false;
            var values = new float[5];
            for (int i = 0; i < 5; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) ||
                    float.IsNaN(values[i]) || float.IsInfinity(values[i]))
                    return false;
            }
            vec = new StyleVector(values[0], values[1], values[2], values[3], values[4]);
            return true;
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
