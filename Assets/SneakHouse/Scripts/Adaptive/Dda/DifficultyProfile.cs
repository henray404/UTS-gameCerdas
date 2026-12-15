using System;

namespace SneakHouse
{
    // Hasil keputusan DDA (eas-adaptive.md bagian 3, tabel "Pemetaan D ke parameter").
    // Pengali AI dikalikan ke baseline CampaignLevel; DDA tidak menimpa baseline.
    // D tetap selama satu run (dibekukan di RunConfig). Perubahan tengah misi / rubber band
    // belum termasuk: keputusan ini perlu konfirmasi tim A/B/C.
    public sealed class DifficultyProfile
    {
        public const int MaxMonsters = 4;

        public float D { get; }
        public string Reason { get; }
        // After 2+ losses in a row (DifficultyDirector.StreakLosses): +1 battery, +1 pills, +1 can until the next win.
        public bool ComebackKit { get; }

        // AI angka (pengali baseline).
        public float VisionMul { get; }
        public float FovMul { get; }
        public float SuspicionMul { get; }
        public float HearingMul { get; }
        public float SearchMul { get; }
        public float AlertRadiusMul { get; }
        public float AttackCooldownSec { get; }
        public float SanityDamage { get; }

        // Encounter / monster: ditambahkan ke baseline, lalu dijepit ke 1..MaxMonsters oleh RunConfig.
        public int MonsterDelta { get; }

        // Resource: ditambahkan ke baseline; jarak minimum resource dari rute patroli (meter).
        public int ExtraCans { get; }
        public int ExtraBatteries { get; }
        public int ExtraSanityPills { get; }
        public float ResourceMinPatrolDistance { get; }

        // Senter: pengali seberapa cepat monster yang melihat lampu menyadarinya (LightRules.NoticeRate).
        // Kontinu dan kecil (0.85..1.15); tidak ada ambang D yang membalik reaksi terhadap cahaya.
        public float LampNoticeMul { get; }

        // AI perilaku. Ambang D adalah usulan, perlu playtest.
        public bool ChecksNearbyHiding { get; }
        public bool InterceptorRole { get; }
        public bool AmbushUnclaimedLoot { get; }

        private DifficultyProfile(float d, string reason, bool neutral, bool comebackKit = false)
        {
            D = d;
            if (neutral)
            {
                VisionMul = FovMul = SuspicionMul = HearingMul = SearchMul = AlertRadiusMul = 1f;
                AttackCooldownSec = 2.5f;
                SanityDamage = 34f;
                MonsterDelta = ExtraCans = ExtraBatteries = ExtraSanityPills = 0;
                ResourceMinPatrolDistance = 4f;
                LampNoticeMul = 1f;
                ChecksNearbyHiding = InterceptorRole = AmbushUnclaimedLoot = false;
                Reason = reason ?? "DDA disabled (baseline)";
                return;
            }
            VisionMul = Lerp(.8f, 1.2f, d);
            FovMul = Lerp(.8f, 1.2f, d);
            SuspicionMul = Lerp(.8f, 1.35f, d);
            HearingMul = Lerp(.8f, 1.35f, d);
            SearchMul = Lerp(.7f, 1.4f, d);
            AlertRadiusMul = Lerp(.7f, 1.5f, d);
            AttackCooldownSec = Lerp(4f, 1.5f, d);
            SanityDamage = Lerp(25f, 40f, d);
            MonsterDelta = Round(Lerp(-1f, 1f, d));
            ExtraCans = Round(Lerp(2f, -1f, d));
            ExtraBatteries = Round(Lerp(2f, 0f, d));
            ExtraSanityPills = Round(Lerp(2f, 0f, d));
            ResourceMinPatrolDistance = Lerp(5f, 2f, d);
            ChecksNearbyHiding = d >= .5f;
            InterceptorRole = d >= .6f;
            LampNoticeMul = Lerp(.85f, 1.15f, d);
            AmbushUnclaimedLoot = d >= .8f;
            Reason = reason ?? "D=" + d.ToString("0.00");
            if (comebackKit)
            {
                ComebackKit = true;
                ExtraBatteries += 1;
                ExtraSanityPills += 1;
                ExtraCans += 1;
            }
        }

        // Fungsi murni: D dijepit ke 0..1.
        public static DifficultyProfile FromD(float d, string reason = null) =>
            new DifficultyProfile(Clamp01(d), reason, false);

        // Same as FromD, plus the comeback kit when the player is on a losing streak (spare resources, not enemies).
        public static DifficultyProfile FromD(float d, string reason, bool comebackKit) =>
            new DifficultyProfile(Clamp01(d), reason, false, comebackKit);

        public static DifficultyProfile Neutral(string reason = null) =>
            new DifficultyProfile(.5f, reason, true);

        internal static float Clamp01(float v) => float.IsNaN(v) ? 0 : Math.Max(0f, Math.Min(1f, v));
        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
        private static int Round(float v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);
    }
}
