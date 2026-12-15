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
}
