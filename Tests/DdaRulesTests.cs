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
        var quickDeath = new PlayerPerformance(false, true, 60, 240, 2, 1, 10, 3, 3, 0, 3);
        var longDeath = new PlayerPerformance(false, true, 200, 240, 2, 1, 10, 3, 3, 0, 3);
        Check(Near(SkillModel.Score(quickDeath), SkillModel.Score(longDeath)), "Mati cepat tidak dinilai lebih terampil dari mati lama");
        var quickExit = new PlayerPerformance(false, false, 60, 240, 2, 1, 10, 0, 3, 2, 3);
        var slowExit = new PlayerPerformance(false, false, 200, 240, 2, 1, 10, 0, 3, 2, 3);
        Check(SkillModel.Score(quickExit) > SkillModel.Score(slowExit), "Keluar hidup dengan cepat tetap dihargai");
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
        // Naik pelan (+.10), turun cepat (-.15): satu run bagus tidak melompatkan D (AUDIT P2-2).
        Check(Near(DifficultyDirector.Next(.5f, .9f).D, .60f), "Naik dibatasi +.10");
        Check(Near(DifficultyDirector.Next(.5f, .1f).D, .35f), "Turun dibatasi -.15");
        // Alasan ditampilkan di Results/F2 (UI berbahasa Inggris).
        Check(DifficultyDirector.Next(.5f, .9f).Reason.StartsWith("Harder"), "Alasan naik");
        Check(DifficultyDirector.Next(.5f, .1f).Reason.StartsWith("Easier"), "Alasan turun");
        Check(DifficultyDirector.Next(.5f, .55f).Reason.StartsWith("Hold"), "Alasan tetap");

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
            Check(p.LampNoticeMul >= prev.LampNoticeMul && (!prev.ChecksNearbyHiding || p.ChecksNearbyHiding)
                && (!prev.InterceptorRole || p.InterceptorRole) && (!prev.AmbushUnclaimedLoot || p.AmbushUnclaimedLoot), "Flag perilaku monoton");
            prev = p;
        }
        Check(prev.MonsterDelta == 1 && prev.ExtraCans == -1 && Near(prev.LampNoticeMul, 1.15f) && prev.AmbushUnclaimedLoot, "Nilai D=1");

        // RunConfig.
        var cfg = new RunConfig(RunMode.Endless, 3, 120, 4, 8, 5, 60, 4, DifficultyProfile.FromD(1));
        Check(cfg.Monsters == DifficultyProfile.MaxMonsters && RunConfig.SlotCapacity == 4, "Monster dijepit ke maks 4");
        Check(new RunConfig(RunMode.Campaign, 1, 0, 3, 3, 1, 1, 1, DifficultyProfile.FromD(0)).Monsters == 1, "Monster minimal 1");
        Throws(() => new RunConfig(RunMode.Campaign, 1, -1, 3, 6, 5, 60, 2, DifficultyProfile.FromD(.5f)), "Quota negatif ditolak");
        Throws(() => new RunConfig(RunMode.Campaign, 7, 10, 3, 6, 5, 60, 2, DifficultyProfile.FromD(.5f)), "Campaign level 7 ditolak");
        Throws(() => new RunConfig(RunMode.Endless, 1, 10, 6, 3, 5, 60, 2, DifficultyProfile.FromD(.5f)), "Rentang ruang terbalik ditolak");
        Throws(() => new RunConfig(RunMode.Endless, 1, 10, 3, 6, 5, 60, 2, null), "Profile null ditolak");

        // Rubber banding (11.6).
        var rb = new RubberBandRules();
        Check(!rb.RecordHit(10f) && !rb.ReliefActive, "1 hit tidak memicu rubber band");
        Check(!rb.RecordHit(75f) && !rb.ReliefActive, "2 hit > 60 dtk tidak memicu rubber band");
        Check(rb.RecordHit(90f) && rb.ReliefActive && Near(rb.SuspicionMultiplier, .85f), "2 hit dalam 60 dtk memicu relief");
        rb.Tick(136f, 10f, .2f);
        Check(!rb.ReliefActive && Near(rb.SuspicionMultiplier, 1f), "Relief selesai setelah 45 dtk");
        rb.Tick(140f, 95f, .4f);
        Check(!rb.PressureHunterActive, "Progress <= 50% tidak memicu pressure Hunter");
        rb.Tick(145f, 95f, .6f);
        Check(rb.PressureHunterActive, ">90 dtk tidak terdeteksi + >50% progress memicu Hunter");

        // SkillPredictor & ML blend (13.2).
        var weights = new float[SkillPredictor.FeatureCount];
        var means = new float[SkillPredictor.FeatureCount];
        var scales = new float[SkillPredictor.FeatureCount];
        for (int i = 0; i < SkillPredictor.FeatureCount; i++) scales[i] = 1f;
        weights[4] = 2f; // hit_norm
        weights[8] = -2f; // won
        var predictor = new SkillPredictor(1, 150, .82f, .71f, 0f, weights, means, scales);
        string json = predictor.ToJson();
        Check(SkillPredictor.TryParse(json, out SkillPredictor parsed), "JSON skill model terbaca ulang");
        float pFailDead = parsed.PredictFailProbability(dead, .5f); // z = 2*1 - 2*0 = 2 => sigmoid(2) ~= .8808
        float pFailWin = parsed.PredictFailProbability(win, .5f); // z = 2*(1/3) - 2*1 = -1.333 => sigmoid(-1.333) ~= .2086
        Check(Near(pFailDead, (float)(1.0 / (1.0 + Math.Exp(-2.0)))), "Sigmoid P(gagal) sesuai hitung tangan");
        Check(pFailDead > pFailWin, "Kalah dengan hit tinggi punya P(gagal) lebih tinggi");
        Check(Near(SkillPredictor.BlendSkill(.5f, .25f), .6f * .5f + .4f * .75f), "Rumus S' = 0.6*EMA + 0.4*(1-P(gagal))");
        Check(predictor.BeatsBaseline && Near(predictor.Blend(.5f, .25f), .6f * .5f + .4f * .75f), "Model AUC > aturan: ikut memberi suara 0.4");
        var weaker = new SkillPredictor(1, 160, .5706f, .5896f, 0f, weights, means, scales);
        Check(!weaker.BeatsBaseline && weaker.BlendWeight == 0f, "Model AUC < aturan: bobot 0");
        Check(Near(weaker.Blend(.5f, .25f), .5f) && Near(weaker.Blend(.5f, .95f), .5f), "Model lemah tidak menggeser S'");
        Check(!SkillPredictor.TryParse("{\"bias\":0,\"weights\":[1,2]}", out _), "Model JSON dimensi salah ditolak");

        // Diff parameter dan simulasi stabilitas 10 misi (11.4 & 11.7).
        var beforeProf = DifficultyProfile.FromD(.80f);
        var afterProf = DifficultyProfile.FromD(.20f);
        string diff = AdaptationSummary.BuildDiff(beforeProf, afterProf, 3, 4, 6.5f, 1, 1);
        Check(diff.Contains("monsters 4->2") && diff.Contains("vision") && diff.Contains("cans"), "Diff mencakup 3 kelompok parameter");

        var tenLosses = new PlayerPerformance[10];
        var tenWins = new PlayerPerformance[10];
        for (int i = 0; i < 10; i++)
        {
            tenLosses[i] = new PlayerPerformance(false, true, 160, 100, 4, 3, 40, 3, 3, 2, 8);
            tenWins[i] = new PlayerPerformance(true, false, 60, 100, 0, 0, 5, 0, 3, 10, 8);
        }
        DdaHistoryPoint[] lossSim = AdaptationSummary.SimulateMissions(.5f, .5f, tenLosses);
        DdaHistoryPoint[] winSim = AdaptationSummary.SimulateMissions(.5f, .5f, tenWins);
        Check(lossSim[9].D < .5f && winSim[9].D > .5f, "Simulasi 10 misi menurunkan D saat kalah dan menaikkan D saat menang");
        for (int i = 1; i < 10; i++)
        {
            Check(Math.Abs(lossSim[i].D - lossSim[i - 1].D) <= DifficultyDirector.MaxStep + 1e-4f, "Langkah D <= 0.15");
            Check(Math.Abs(winSim[i].D - winSim[i - 1].D) <= DifficultyDirector.MaxStep + 1e-4f, "Langkah naik D <= 0.15");
        }

        // Demo segment (eas-adaptive.md bagian 6, "Skrip rekaman DDA"): from a reset profile, get spotted, chased and
        // caught twice on level 3; the next run must look visibly easier. Uses the shipped model's AUCs (weight 0).
        var caughtOnLevel3 = new PlayerPerformance(false, true, 200, 240, 7, 9, 90, 3, 3, 0, 3);
        var demo = AdaptationSummary.SimulateMissions(SkillModel.InitialSkill, DifficultyDirector.InitialD,
            new[] { caughtOnLevel3, caughtOnLevel3 }, new SkillPredictor(1, 160, .5706f, .5896f, 0f, weights, means, scales));
        DifficultyProfile start = DifficultyProfile.FromD(DifficultyDirector.InitialD), eased = DifficultyProfile.FromD(demo[1].D);
        Console.WriteLine($"DEMO: D {DifficultyDirector.InitialD:0.00} -> {demo[0].D:0.00} -> {demo[1].D:0.00}; " +
            $"cans {start.ExtraCans:+0;-0;0} -> {eased.ExtraCans:+0;-0;0}, batteries {start.ExtraBatteries} -> {eased.ExtraBatteries}, " +
            $"pills {start.ExtraSanityPills} -> {eased.ExtraSanityPills}, monsters {start.MonsterDelta:+0;-0;0} -> {eased.MonsterDelta:+0;-0;0}");
        Check(demo[0].D < DifficultyDirector.InitialD && demo[1].D < demo[0].D, "Demo: each loss lowers D");
        Check(DifficultyDirector.InitialD - demo[1].D >= .2f, "Demo: two losses move D far enough to see");
        Check(eased.MonsterDelta < start.MonsterDelta, "Demo: one fewer monster");
        Check(eased.ExtraCans >= start.ExtraCans && eased.ExtraBatteries > start.ExtraBatteries &&
              eased.ExtraSanityPills > start.ExtraSanityPills, "Demo: the next run gets more batteries and pills");
        Check(start.ChecksNearbyHiding && !eased.ChecksNearbyHiding, "Demo: guards stop sweeping nearby hiding spots");
        Check(eased.VisionMul < start.VisionMul && eased.AttackCooldownSec > start.AttackCooldownSec, "Demo: monsters see less and strike slower");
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
