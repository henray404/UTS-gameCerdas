using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace SneakHouse
{
    // Unity-side DDA persistence, ML SkillPredictor loading, F3 debug override, and Results adaptation diff.
    public static class AdaptiveDdaController
    {
        public const string SkillPrefKey = "SneakHouse.Skill.v1";
        public const string DifficultyPrefKey = "SneakHouse.Difficulty.v1";
        public const string DdaEnabledPrefKey = "SneakHouse.DdaEnabled.v1";
        public const string MissionCountPrefKey = "SneakHouse.MissionCount.v1";
        public const string HistoryPrefKey = "SneakHouse.DdaHistory.v1";
        public const string LossStreakPrefKey = "SneakHouse.DdaLossStreak.v1";
        public const string SkillModelResource = "Adaptive/skill_model";
        private const int MaxHistoryCount = 15;

        private static bool initialized;
        private static bool ddaEnabled = true;
        private static float currentSkill = SkillModel.InitialSkill;
        private static float currentD = DifficultyDirector.InitialD;
        private static int missionCount;
        private static int lossStreak;
        private static DdaOverrideMode overrideMode = DdaOverrideMode.Auto;
        private static SkillPredictor predictor;
        private static bool predictorTried;
        private static readonly List<DdaHistoryPoint> history = new List<DdaHistoryPoint>();

        public static string LastAdaptationSummary { get; private set; } = string.Empty;
        public static float LastPerformanceScore { get; private set; } = -1f;
        public static float LastFailProbability { get; private set; } = -1f;
        public static float LastBlendedSkill { get; private set; } = SkillModel.InitialSkill;
        public static string LastDirectorReason { get; private set; } = "Initial D=0.50";
        // Input -> score -> D before/after -> next-run parameters + reason (null until a run ends this session).
        public static DdaExplanation LastExplanation { get; private set; }
        public static DdaStep LastStep { get; private set; }
        public static bool HasMlModel => Predictor != null;
        public static DdaOverrideMode OverrideMode => overrideMode;
        public static IReadOnlyList<DdaHistoryPoint> History { get { EnsureLoaded(); return history; } }

        public static bool DdaEnabled
        {
            get { EnsureLoaded(); return ddaEnabled; }
        }

        public static float CurrentSkill
        {
            get { EnsureLoaded(); return currentSkill; }
        }

        public static float CurrentD
        {
            get { EnsureLoaded(); return currentD; }
        }

        public static int MissionCount
        {
            get { EnsureLoaded(); return missionCount; }
        }

        public static int LossStreak
        {
            get { EnsureLoaded(); return lossStreak; }
        }

        // True when D (auto or F3 preset) drives the run; false when the player switched DDA off.
        public static bool Adaptive
        {
            get { EnsureLoaded(); return ddaEnabled || overrideMode != DdaOverrideMode.Auto; }
        }

        // Endless layout target for the next run: the designed day curve, offset by D (D 0.50 = the curve).
        // ModularExpedition uses this instead of profile.D.
        public static float EndlessLayoutTarget(int day) =>
            EndlessDifficulty.LayoutTarget(day, EffectiveProfile.D, Adaptive);

        // Minimum monster arrival distance from the player for the next Endless run.
        public static float EndlessSpawnDistance =>
            Adaptive ? EndlessDifficulty.SpawnDistance(EffectiveProfile.D) : EndlessDifficulty.BaseSpawnDistance;

        public static SkillPredictor Predictor
        {
            get
            {
                if (!predictorTried)
                {
                    predictorTried = true;
                    TextAsset asset = Resources.Load<TextAsset>(SkillModelResource);
                    if (asset != null && SkillPredictor.TryParse(asset.text, out SkillPredictor loaded))
                        predictor = loaded;
                }
                return predictor;
            }
        }

        public static DifficultyProfile EffectiveProfile
        {
            get
            {
                EnsureLoaded();
                if (overrideMode == DdaOverrideMode.ForceLow)
                    return DifficultyProfile.FromD(.15f, "F3 Debug: Forced Low D=0.15");
                if (overrideMode == DdaOverrideMode.ForceHigh)
                    return DifficultyProfile.FromD(.85f, "F3 Debug: Forced High D=0.85");
                if (!ddaEnabled)
                    return DifficultyProfile.Neutral("Adaptive AI disabled by player");
                return DifficultyProfile.FromD(currentD, LastDirectorReason, DdaExplain.Kit(lossStreak));
            }
        }

        // Back to Auto (used when an Endless session starts from the menu: F3 is a per-briefing demo tool).
        public static void ResetOverride() => overrideMode = DdaOverrideMode.Auto;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            initialized = false;
            overrideMode = DdaOverrideMode.Auto;
            predictor = null;
            predictorTried = false;
            history.Clear();
            LastAdaptationSummary = string.Empty;
            LastPerformanceScore = -1f;
            LastFailProbability = -1f;
            LastBlendedSkill = SkillModel.InitialSkill;
            LastDirectorReason = "Initial D=0.50";
            LastExplanation = null;
            LastStep = null;
        }

        public static void EnsureLoaded()
        {
            if (initialized) return;
            initialized = true;
            ddaEnabled = PlayerPrefs.GetInt(DdaEnabledPrefKey, 1) != 0;
            // Old saves have no loss-streak key: they start at 0. NaN or out-of-range values are repaired.
            DdaState state = DdaState.Sanitize(PlayerPrefs.GetFloat(SkillPrefKey, SkillModel.InitialSkill),
                PlayerPrefs.GetFloat(DifficultyPrefKey, DifficultyDirector.InitialD),
                PlayerPrefs.GetInt(LossStreakPrefKey, 0), PlayerPrefs.GetInt(MissionCountPrefKey, 0));
            currentSkill = state.Skill;
            currentD = state.D;
            lossStreak = state.LossStreak;
            missionCount = state.Missions;
            LoadHistory(PlayerPrefs.GetString(HistoryPrefKey, string.Empty));
        }

        public static void SetDdaEnabled(bool enabled)
        {
            EnsureLoaded();
            ddaEnabled = enabled;
            PlayerPrefs.SetInt(DdaEnabledPrefKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static DdaOverrideMode CycleOverride()
        {
            overrideMode = (DdaOverrideMode)(((int)overrideMode + 1) % 3);
            return overrideMode;
        }

        public static int EffectiveCampaignGuards(int baseGuards, int maxRoster)
        {
            EnsureLoaded();
            DifficultyProfile profile = EffectiveProfile;
            if (!ddaEnabled && overrideMode == DdaOverrideMode.Auto)
                return Mathf.Clamp(baseGuards, 1, maxRoster);
            return Mathf.Clamp(baseGuards + profile.MonsterDelta, 1, Math.Min(DifficultyProfile.MaxMonsters, maxRoster));
        }

        public static RunConfig BuildRunConfig(GameSession game, int day = 0)
        {
            EnsureLoaded();
            DifficultyProfile profile = EffectiveProfile;
            if (day > 0)
            {
                int rooms = Pcg.ExpeditionRules.RoomCount(day);
                int quota = Pcg.ExpeditionRules.Quota(day);
                // EndlessDifficulty.BaseMonsters calls ExpeditionRules.BaseMonsters(day) (1, 2, 2, 3, 3, 4).
                int baseMonsters = Mathf.Clamp(EndlessDifficulty.BaseMonsters(day), 1, DifficultyProfile.MaxMonsters);
                return new RunConfig(RunMode.Endless, day, quota, rooms, rooms, 24, 60, baseMonsters, profile);
            }
            CampaignLevel level = game != null ? game.Level : CampaignLevels.Get(1);
            int baseGuards = Mathf.Clamp(level.Guards, 1, DifficultyProfile.MaxMonsters);
            return new RunConfig(RunMode.Campaign, level.Number, level.TargetCount, 3, 3, 1, 1, baseGuards, profile);
        }

        // Called once per finished run (GameSession.End / EndExpedition). The base* arguments describe the Campaign
        // level; Endless runs take their numbers from EndlessDifficulty and the next day instead.
        public static void RecordMissionEnd(PlayerPerformance performance, int baseMonsters, int baseCans,
            float baseVision, int baseBatteries, int basePills, bool persist, string rubberBandNote = null)
        {
            if (performance == null) return;
            EnsureLoaded();
            DifficultyProfile before = EffectiveProfile;
            DdaNextRun next = NextRunFor(performance, baseMonsters, baseCans, baseVision);
            var state = new DdaState { Skill = currentSkill, D = currentD, LossStreak = lossStreak, Missions = missionCount };
            DdaStep step = DdaPolicy.Step(state, performance, Predictor);

            LastStep = step;
            LastPerformanceScore = step.Score;
            LastFailProbability = step.FailProbability;
            LastBlendedSkill = step.SkillAfter;
            if (overrideMode != DdaOverrideMode.Auto)
            {
                LastExplanation = DdaExplain.BuildFixed(DdaRule.DebugFixed, performance, before, next);
                LastAdaptationSummary = Append(LastExplanation.ToResultsText(), rubberBandNote);
                return;
            }

            if (!ddaEnabled)
            {
                LastExplanation = DdaExplain.BuildFixed(DdaRule.Disabled, performance, before, next);
                LastAdaptationSummary = Append(LastExplanation.ToResultsText(), rubberBandNote);
                LastDirectorReason = "DDA disabled";
                return;
            }

            LastExplanation = DdaExplain.Build(step, performance, next);
            LastDirectorReason = step.Reason;
            LastAdaptationSummary = Append(LastExplanation.ToResultsText(), rubberBandNote);

            DdaState after = step.After(missionCount);
            currentSkill = after.Skill;
            currentD = after.D;
            lossStreak = after.LossStreak;
            missionCount = after.Missions;
            history.Add(new DdaHistoryPoint(missionCount, step.Score, currentSkill, currentD, step.FailProbability));
            if (history.Count > MaxHistoryCount) history.RemoveAt(0);

            if (persist)
            {
                PlayerPrefs.SetFloat(SkillPrefKey, currentSkill);
                PlayerPrefs.SetFloat(DifficultyPrefKey, currentD);
                PlayerPrefs.SetInt(MissionCountPrefKey, missionCount);
                PlayerPrefs.SetInt(LossStreakPrefKey, lossStreak);
                PlayerPrefs.SetString(HistoryPrefKey, SerializeHistory());
                PlayerPrefs.Save();
            }
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "DDA_UPDATE mission={0} outcome={1} P={2:F3} S={3:F3} Pfail={4:F3} D={5:F2}->{6:F2} streak={7} rule={8}\n{9}",
                missionCount, step.Outcome, step.Score, currentSkill, step.FailProbability, step.DBefore, step.DAfter,
                lossStreak, step.Rule, LastExplanation.ToDebugText()));
        }

        // What the update would do if the run ended with this snapshot (F2 live preview; nothing is stored).
        public static DdaStep Preview(PlayerPerformance performance)
        {
            EnsureLoaded();
            if (performance == null) return null;
            var state = new DdaState { Skill = currentSkill, D = currentD, LossStreak = lossStreak, Missions = missionCount };
            return DdaPolicy.Step(state, performance, Predictor);
        }

        private static DdaNextRun NextRunFor(PlayerPerformance performance, int baseMonsters, int baseCans, float baseVision)
        {
            if (performance.EndlessDay > 0)
            {
                GameSession game = GameSession.Instance;
                int roster = game != null && game.guards != null ? game.guards.Length : DifficultyProfile.MaxMonsters;
                int nextDay = EndlessDifficulty.NextDay(performance.EndlessDay, performance.Outcome);
                return DdaNextRun.EndlessDay(nextDay, roster, HouseProgress.Rank(HouseProgress.Gear.Pack));
            }
            GameSession session = GameSession.Instance;
            int level = session != null ? session.Level.Number : 1;
            return DdaNextRun.Campaign(level, baseMonsters, baseCans, baseVision);
        }

        private static string Append(string text, string note) =>
            string.IsNullOrEmpty(note) ? text : text + "\n" + note;

        public static void ResetAllData()
        {
            PlayerPrefs.DeleteKey(SkillPrefKey);
            PlayerPrefs.DeleteKey(DifficultyPrefKey);
            PlayerPrefs.DeleteKey(MissionCountPrefKey);
            PlayerPrefs.DeleteKey(HistoryPrefKey);
            PlayerPrefs.DeleteKey(LossStreakPrefKey);
            PlayerPrefs.Save();
            initialized = false;
            ResetStatics();
            EnsureLoaded();
        }

        private static string SerializeHistory()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < history.Count; i++)
            {
                if (i > 0) sb.Append(';');
                DdaHistoryPoint pt = history[i];
                sb.Append(pt.Mission.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(pt.P.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                    .Append(pt.S.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                    .Append(pt.D.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                    .Append(pt.FailProb.ToString("F3", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static void LoadHistory(string raw)
        {
            history.Clear();
            if (string.IsNullOrEmpty(raw)) return;
            string[] items = raw.Split(';');
            foreach (string item in items)
            {
                string[] parts = item.Split(',');
                if (parts.Length < 4) continue;
                if (int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) &&
                    float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float p) &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float s) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float d))
                {
                    float fp = parts.Length >= 5 &&
                        float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFp)
                        ? parsedFp : -1f;
                    history.Add(new DdaHistoryPoint(m, p, s, d, fp));
                }
            }
        }
    }
}
