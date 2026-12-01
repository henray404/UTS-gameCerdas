using System;
using SneakHouse;

public static class DdaRulesTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }
    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-4f;

    public static int Main()
    {
        // Normalisasi dan clamp.
        var win = new PlayerPerformance(true, false, 90, 100, 2, 1, 30, 1, 3, 10, 8);
        Check(win.Won, "Keluar hidup dengan loot >= quota = menang");
        Check(Near(win.TimeNorm, .4f) && Near(win.AlertNorm, .4f) && Near(win.HitNorm, 1f / 3) && Near(win.ChaseNorm, .5f), "Normalisasi menang");
        Check(win.LootNorm == 1, "Loot di atas quota dijepit ke 1");
        var dead = new PlayerPerformance(false, true, 200, 100, 7, 9, 90, 3, 3, 4, 8);
        Check(!dead.Won && dead.TimeNorm == 1 && dead.AlertNorm == 1 && dead.DetectedNorm == 1 && dead.ChaseNorm == 1 && dead.HitNorm == 1, "Nilai di atas rentang dijepit ke 1");
        Check(Near(dead.LootNorm, .5f), "Loot/quota");
        var neg = new PlayerPerformance(true, false, -5, 100, -1, -1, -3, -2, 3, -4, 0);
        Check(neg.TimeNorm == 0 && neg.AlertNorm == 0 && neg.HitNorm == 0 && neg.ChaseNorm == 0 && neg.LootNorm == 1, "Nilai negatif dijepit ke 0; quota 0 = loot penuh");
        Throws(() => new PlayerPerformance(true, false, 1, 0, 0, 0, 0, 0, 3, 0, 0), "Waktu acuan 0 ditolak");

        // Rumus P (dihitung tangan).
        // Menang: .35 + .2*.6 + .2*.6 + .15*(2/3) + .1*.5 = .74
        Check(Near(SkillModel.Score(win), .74f), "P menang = .74");
        // Mati, semua metrik terburuk, loot 4/8: .30*.5 = .15
        Check(Near(SkillModel.Score(dead), .15f), "P mati = .15");
        // Keluar dengan loot 6 < quota 8 (gagal), misi bersih: .2+.2+.15+.1 + .3*.75 = .875
        var shortLoot = new PlayerPerformance(true, false, 50, 100, 0, 0, 0, 0, 3, 6, 8);
        Check(!shortLoot.Won && Near(SkillModel.Score(shortLoot), .875f), "P keluar di bawah quota = .875");

        // EMA.
        Check(SkillModel.InitialSkill == .5f && SkillModel.Alpha == .35f, "S awal dan alpha");
        Check(Near(SkillModel.Update(.5f, .74f), .584f), "EMA naik");
        Check(Near(SkillModel.Update(.5f, .15f), .3775f), "EMA turun");
        Check(SkillModel.Update(.5f, .5f) == .5f, "EMA tetap");

        // Director: zona hysteresis, naik, turun, langkah maksimum.
        Check(DifficultyDirector.Next(.5f, .57f).D == .5f, "Dalam zona (+.07) tetap");
        Check(DifficultyDirector.Next(.5f, .43f).D == .5f, "Dalam zona (-.07) tetap");
        Check(Near(DifficultyDirector.Next(.5f, .59f).D, .59f), "Di luar zona naik ke target");
        Check(Near(DifficultyDirector.Next(.5f, .9f).D, .65f), "Naik dibatasi +.15");
        Check(Near(DifficultyDirector.Next(.5f, .1f).D, .35f), "Turun dibatasi -.15");
        Check(DifficultyDirector.Next(.5f, .9f).Reason.StartsWith("Naik"), "Alasan naik");
        Check(DifficultyDirector.Next(.5f, .1f).Reason.StartsWith("Turun"), "Alasan turun");
        Check(DifficultyDirector.Next(.5f, .55f).Reason.StartsWith("Tetap"), "Alasan tetap");

        // Batas .1 dan .95 tidak terlewati walau berulang.
        float d = DifficultyDirector.InitialD;
        for (int i = 0; i < 20; i++) { d = DifficultyDirector.Next(d, 1f).D; Check(d <= .95f, "Tidak lewat .95"); }
        Check(Near(d, .95f), "Konvergen ke .95");
        for (int i = 0; i < 20; i++) { d = DifficultyDirector.Next(d, 0f).D; Check(d >= .1f, "Tidak lewat .1"); }
        Check(Near(d, .1f), "Konvergen ke .1");
        Check(DifficultyDirector.Next(5f, 5f).D == .95f && DifficultyDirector.Next(-5f, -5f).D == .1f, "Input di luar rentang dijepit");

        // FromD: clamp dan monoton.
        Check(DifficultyProfile.FromD(-1).D == 0 && DifficultyProfile.FromD(2).D == 1, "D dijepit 0..1");
        DifficultyProfile prev = DifficultyProfile.FromD(0);
        Check(prev.MonsterDelta == -1 && prev.ExtraCans == 2 && prev.ExtraBatteries == 2 && Near(prev.VisionMul, .8f), "Nilai D=0");
        for (int i = 1; i <= 20; i++)
        {
            var p = DifficultyProfile.FromD(i / 20f);
            Check(p.VisionMul >= prev.VisionMul && p.FovMul >= prev.FovMul && p.SuspicionMul >= prev.SuspicionMul
                && p.HearingMul >= prev.HearingMul && p.SearchMul >= prev.SearchMul && p.AlertRadiusMul >= prev.AlertRadiusMul
                && p.SanityDamage >= prev.SanityDamage && p.AttackCooldownSec <= prev.AttackCooldownSec, "AI monoton");
            Check(p.MonsterDelta >= prev.MonsterDelta, "Monster monoton");
            Check(p.ExtraCans <= prev.ExtraCans && p.ExtraBatteries <= prev.ExtraBatteries && p.ExtraSanityPills <= prev.ExtraSanityPills
                && p.ResourceMinPatrolDistance <= prev.ResourceMinPatrolDistance, "Resource monoton turun");
            Check((!prev.FlashlightImmune || p.FlashlightImmune) && (!prev.ChecksNearbyHiding || p.ChecksNearbyHiding)
                && (!prev.InterceptorRole || p.InterceptorRole) && (!prev.AmbushUnclaimedLoot || p.AmbushUnclaimedLoot), "Flag perilaku monoton");
            prev = p;
        }
        Check(prev.MonsterDelta == 1 && prev.ExtraCans == -1 && prev.FlashlightImmune && prev.AmbushUnclaimedLoot, "Nilai D=1");

        // RunConfig.
        var cfg = new RunConfig(RunMode.Endless, 3, 120, 4, 8, 5, 60, 4, DifficultyProfile.FromD(1));
        Check(cfg.Monsters == DifficultyProfile.MaxMonsters && RunConfig.SlotCapacity == 4, "Monster dijepit ke maks 4");
        Check(new RunConfig(RunMode.Campaign, 1, 0, 3, 3, 1, 1, 1, DifficultyProfile.FromD(0)).Monsters == 1, "Monster minimal 1");
        Throws(() => new RunConfig(RunMode.Campaign, 1, -1, 3, 6, 5, 60, 2, DifficultyProfile.FromD(.5f)), "Quota negatif ditolak");
        Throws(() => new RunConfig(RunMode.Campaign, 7, 10, 3, 6, 5, 60, 2, DifficultyProfile.FromD(.5f)), "Campaign level 7 ditolak");
        Throws(() => new RunConfig(RunMode.Endless, 1, 10, 6, 3, 5, 60, 2, DifficultyProfile.FromD(.5f)), "Rentang ruang terbalik ditolak");
        Throws(() => new RunConfig(RunMode.Endless, 1, 10, 3, 6, 5, 60, 2, null), "Profile null ditolak");

        Console.WriteLine("PASS: " + checks + " DDA assertions");
        return 0;
    }

    private static void Throws(Func<object> make, string message)
    {
        bool threw = false;
        try { make(); } catch (ArgumentException) { threw = true; }
        Check(threw, message);
    }
}
