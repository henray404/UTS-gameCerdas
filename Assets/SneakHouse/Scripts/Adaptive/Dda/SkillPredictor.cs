using System;
using System.Globalization;
using System.Text;

namespace SneakHouse
{
    // Pure C# logistic regression inference for P(fail on next mission) (P13.2).
    // Exported by ml/train_skill_model.py to Resources/Adaptive/skill_model.json.
    public sealed class SkillPredictor
    {
        public const int FeatureCount = 10;
        public const float EmaWeight = .6f;
        public const float MlWeight = .4f;

        public int Version { get; }
        public int TrainingRows { get; }
        public float CvAuc { get; }
        public float BaselineAuc { get; }
        public float Bias { get; }
        public float[] Weights { get; }
        public float[] Means { get; }
        public float[] Scales { get; }

        public SkillPredictor(int version, int trainingRows, float cvAuc, float baselineAuc,
            float bias, float[] weights, float[] means, float[] scales)
        {
            if (weights == null || weights.Length != FeatureCount)
                throw new ArgumentException("Weights length must match FeatureCount.", nameof(weights));
            if (means == null || means.Length != FeatureCount)
                throw new ArgumentException("Means length must match FeatureCount.", nameof(means));
            if (scales == null || scales.Length != FeatureCount)
                throw new ArgumentException("Scales length must match FeatureCount.", nameof(scales));
            for (int i = 0; i < FeatureCount; i++)
            {
                if (!IsFinite(weights[i]) || !IsFinite(means[i]) || !IsFinite(scales[i]) || scales[i] < 0f)
                    throw new ArgumentOutOfRangeException(nameof(scales), "Model parameters must be finite with non-negative scales.");
            }
            if (!IsFinite(bias)) throw new ArgumentOutOfRangeException(nameof(bias));

            Version = version;
            TrainingRows = Math.Max(0, trainingRows);
            CvAuc = cvAuc;
            BaselineAuc = baselineAuc;
            Bias = bias;
            Weights = (float[])weights.Clone();
            Means = (float[])means.Clone();
            Scales = (float[])scales.Clone();
        }

        public static float[] ExtractFeatures(PlayerPerformance p, float currentD)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            return new[]
            {
                Math.Min(3f, p.ElapsedSec / Math.Max(1f, p.ReferenceSec)),
                p.AlertNorm,
                p.DetectedNorm,
                p.ChaseNorm,
                p.HitNorm,
                p.LootNorm,
                Math.Min(1f, p.CansUsed / 4f),
                DifficultyProfile.Clamp01(p.BatteryUsed),
                p.Won ? 1f : 0f,
                DifficultyProfile.Clamp01(currentD)
            };
        }

        public float PredictFailProbability(PlayerPerformance p, float currentD)
        {
            float[] features = ExtractFeatures(p, currentD);
            double z = Bias;
            for (int i = 0; i < FeatureCount; i++)
            {
                float scale = Scales[i] > 1e-6f ? Scales[i] : 1f;
                double standardized = (features[i] - Means[i]) / scale;
                z += Weights[i] * standardized;
            }
            if (z > 20.0) z = 20.0;
            else if (z < -20.0) z = -20.0;
            return DifficultyProfile.Clamp01((float)(1.0 / (1.0 + Math.Exp(-z))));
        }

        // eas-adaptive.md bagian 7 & tasks 13.2: S' = 0.6 * EMA + 0.4 * (1 - P(gagal))
        public static float BlendSkill(float emaSkill, float failProbability) =>
            DifficultyProfile.Clamp01(EmaWeight * DifficultyProfile.Clamp01(emaSkill) +
                MlWeight * (1f - DifficultyProfile.Clamp01(failProbability)));

        // The model earns its vote only by out-predicting the rule it sits next to (cross-validated AUC).
        // The shipped model (0.5706 vs 0.5896) does not, so it is display-only: F2 shows P(fail), D ignores it.
        // Retraining on better data flips this on without a code change.
        public bool BeatsBaseline => CvAuc > BaselineAuc;
        public float BlendWeight => BeatsBaseline ? MlWeight : 0f;

        public float Blend(float emaSkill, float failProbability) =>
            BeatsBaseline ? BlendSkill(emaSkill, failProbability) : DifficultyProfile.Clamp01(emaSkill);

        public string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append('{');
            sb.Append("\"version\":").Append(Version.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"training_rows\":").Append(TrainingRows.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"cv_auc\":").Append(CvAuc.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"baseline_auc\":").Append(BaselineAuc.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"bias\":").Append(Bias.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            AppendArray(sb, "weights", Weights); sb.Append(',');
            AppendArray(sb, "means", Means); sb.Append(',');
            AppendArray(sb, "scales", Scales);
            sb.Append('}');
            return sb.ToString();
        }

        public static bool TryParse(string json, out SkillPredictor model)
        {
            model = null;
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                if (!TryReadInt(json, "version", out int version)) version = 1;
                if (!TryReadInt(json, "training_rows", out int rows)) rows = 0;
                if (!TryReadFloat(json, "cv_auc", out float cvAuc)) cvAuc = 0f;
                if (!TryReadFloat(json, "baseline_auc", out float baselineAuc)) baselineAuc = 0f;
                if (!TryReadFloat(json, "bias", out float bias)) return false;
                if (!TryReadFloatArray(json, "weights", out float[] weights) || weights.Length != FeatureCount) return false;
                if (!TryReadFloatArray(json, "means", out float[] means) || means.Length != FeatureCount) return false;
                if (!TryReadFloatArray(json, "scales", out float[] scales) || scales.Length != FeatureCount) return false;
                model = new SkillPredictor(version, rows, cvAuc, baselineAuc, bias, weights, means, scales);
                return true;
            }
            catch
            {
                model = null;
                return false;
            }
        }

        private static void AppendArray(StringBuilder sb, string key, float[] values)
        {
            sb.Append('"').Append(key).Append("\":[");
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(values[i].ToString("R", CultureInfo.InvariantCulture));
            }
            sb.Append(']');
        }

        private static bool TryReadInt(string json, string key, out int value)
        {
            value = 0;
            if (!TryExtractScalar(json, key, out string raw)) return false;
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryReadFloat(string json, string key, out float value)
        {
            value = 0f;
            if (!TryExtractScalar(json, key, out string raw)) return false;
            return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && IsFinite(value);
        }

        private static bool TryExtractScalar(string json, string key, out string raw)
        {
            raw = null;
            string token = "\"" + key + "\"";
            int idx = json.IndexOf(token, StringComparison.Ordinal);
            if (idx < 0) return false;
            int colon = json.IndexOf(':', idx + token.Length);
            if (colon < 0) return false;
            int start = colon + 1;
            while (start < json.Length && char.IsWhiteSpace(json[start])) start++;
            int end = start;
            while (end < json.Length && json[end] != ',' && json[end] != '}' && !char.IsWhiteSpace(json[end])) end++;
            if (end <= start) return false;
            raw = json.Substring(start, end - start);
            return true;
        }

        private static bool TryReadFloatArray(string json, string key, out float[] values)
        {
            values = null;
            string token = "\"" + key + "\"";
            int idx = json.IndexOf(token, StringComparison.Ordinal);
            if (idx < 0) return false;
            int open = json.IndexOf('[', idx + token.Length);
            int close = open < 0 ? -1 : json.IndexOf(']', open + 1);
            if (open < 0 || close <= open) return false;
            string inner = json.Substring(open + 1, close - open - 1).Trim();
            if (string.IsNullOrEmpty(inner)) return false;
            string[] parts = inner.Split(',');
            var result = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out result[i]) ||
                    !IsFinite(result[i]))
                    return false;
            }
            values = result;
            return true;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
