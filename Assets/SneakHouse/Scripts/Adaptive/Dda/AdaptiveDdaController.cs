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
        public const string SkillModelResource = "Adaptive/skill_model";
        private const int MaxHistoryCount = 15;

        private static bool initialized;
        private static bool ddaEnabled = true;
        private static float currentSkill = SkillModel.InitialSkill;
        private static float currentD = DifficultyDirector.InitialD;
        private static int missionCount;
        private static DdaOverrideMode overrideMode = DdaOverrideMode.Auto;
        private static SkillPredictor predictor;
        private static bool predictorTried;
        private static readonly List<DdaHistoryPoint> history = new List<DdaHistoryPoint>();

        public static string LastAdaptationSummary { get; private set; } = string.Empty;
        public static float LastPerformanceScore { get; private set; } = -1f;
        public static float LastFailProbability { get; private set; } = -1f;
        public static float LastBlendedSkill { get; private set; } = SkillModel.InitialSkill;
        public static string LastDirectorReason { get; private set; } = "Initial D=0.50";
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
                return DifficultyProfile.FromD(currentD, LastDirectorReason);
            }
        }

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
        }

        public static void EnsureLoaded()
        {
            if (initialized) return;
            initialized = true;
            ddaEnabled = PlayerPrefs.GetInt(DdaEnabledPrefKey, 1) != 0;
            currentSkill = DifficultyProfile.Clamp01(PlayerPrefs.GetFloat(SkillPrefKey, SkillModel.InitialSkill));
            currentD = Mathf.Clamp(PlayerPrefs.GetFloat(DifficultyPrefKey, DifficultyDirector.InitialD),
                DifficultyDirector.MinD, DifficultyDirector.MaxD);
            missionCount = Math.Max(0, PlayerPrefs.GetInt(MissionCountPrefKey, 0));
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
                int baseMonsters = Mathf.Clamp(2 + (day - 1) / 2, 1, DifficultyProfile.MaxMonsters);
                return new RunConfig(RunMode.Endless, day, quota, rooms, rooms, 24, 60, baseMonsters, profile);
            }
            CampaignLevel level = game != null ? game.Level : CampaignLevels.Get(1);
            int baseGuards = Mathf.Clamp(level.Guards, 1, DifficultyProfile.MaxMonsters);
            return new RunConfig(RunMode.Campaign, level.Number, level.TargetCount, 3, 3, 1, 1, baseGuards, profile);
        }

        public static void RecordMissionEnd(PlayerPerformance performance, int baseMonsters, int baseCans,
            float baseVision, int baseBatteries, int basePills, bool persist, string rubberBandNote = null)
        {
            if (performance == null) return;
            EnsureLoaded();
            DifficultyProfile before = EffectiveProfile;
            float p = SkillModel.Score(performance);
            float emaSkill = SkillModel.Update(currentSkill, p);
            float failProb = -1f;
            float blended = emaSkill;
            SkillPredictor model = Predictor;
            if (model != null)
            {
                failProb = model.PredictFailProbability(performance, before.D);
                blended = SkillPredictor.BlendSkill(emaSkill, failProb);
            }

            LastPerformanceScore = p;
            LastFailProbability = failProb;
            LastBlendedSkill = blended;
            if (overrideMode != DdaOverrideMode.Auto)
            {
                LastAdaptationSummary = "Debug preset stays fixed. Automatic difficulty was not updated.";
                if (!string.IsNullOrEmpty(rubberBandNote)) LastAdaptationSummary += " | " + rubberBandNote;
                return;
            }

            if (!ddaEnabled)
            {
                LastAdaptationSummary = "DDA disabled by player (static baseline active).";
                LastDirectorReason = "DDA disabled";
                return;
            }

            DifficultyProfile after = DifficultyDirector.Next(before.D, blended);
            LastDirectorReason = after.Reason;
            string diff = AdaptationSummary.BuildDiff(before, after, baseMonsters, baseCans, baseVision,
                baseBatteries, basePills);
            if (!string.IsNullOrEmpty(rubberBandNote))
                diff += " | " + rubberBandNote;
            LastAdaptationSummary = diff;

            currentSkill = blended;
            currentD = after.D;
            missionCount++;
            history.Add(new DdaHistoryPoint(missionCount, p, currentSkill, currentD, failProb));
            if (history.Count > MaxHistoryCount) history.RemoveAt(0);

            if (persist)
            {
                PlayerPrefs.SetFloat(SkillPrefKey, currentSkill);
                PlayerPrefs.SetFloat(DifficultyPrefKey, currentD);
                PlayerPrefs.SetInt(MissionCountPrefKey, missionCount);
                PlayerPrefs.SetString(HistoryPrefKey, SerializeHistory());
                PlayerPrefs.Save();
            }
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "DDA_UPDATE mission={0} won={1} P={2:F3} S={3:F3} Pfail={4:F3} D={5:F2}->{6:F2} | {7}",
                missionCount, performance.Won, p, currentSkill, failProb, before.D, after.D, diff));
        }

        public static void ResetAllData()
        {
            PlayerPrefs.DeleteKey(SkillPrefKey);
            PlayerPrefs.DeleteKey(DifficultyPrefKey);
            PlayerPrefs.DeleteKey(MissionCountPrefKey);
            PlayerPrefs.DeleteKey(HistoryPrefKey);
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
