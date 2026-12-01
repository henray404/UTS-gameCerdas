using System;

namespace SneakHouse
{
    // Butir 11.4. Antar-misi, deterministik, tanpa state global (eas-adaptive.md bagian 3):
    //   target = clamp(S, .1, .95); D hanya berubah bila |target − D| > 0.08 (hysteresis),
    //   perubahan dibatasi ±0.15 per misi, hasil dijepit .1..0.95.
    public static class DifficultyDirector
    {
        public const float MinD = .1f, MaxD = .95f, MaxStep = .15f, Hysteresis = .08f;
        public const float InitialD = .5f;

        public static DifficultyProfile Next(float currentD, float skill)
        {
            float d = Clamp(currentD);
            float target = Clamp(skill);
            float delta = target - d;
            if (Math.Abs(delta) <= Hysteresis)
                return DifficultyProfile.FromD(d, string.Format("Tetap D={0:0.00}: skill {1:0.00} dalam zona ±{2:0.00}", d, skill, Hysteresis));
            float next = Clamp(d + Math.Max(-MaxStep, Math.Min(MaxStep, delta)));
            return DifficultyProfile.FromD(next, string.Format("{0} D {1:0.00}→{2:0.00}: skill {3:0.00}",
                delta > 0 ? "Naik" : "Turun", d, next, skill));
        }

        private static float Clamp(float v) => float.IsNaN(v) ? InitialD : Math.Max(MinD, Math.Min(MaxD, v));
    }
}
