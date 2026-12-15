using System;

namespace SneakHouse
{
    // How a run ended, as DDA sees it. Values 0..3 line up with the Endless loop's RunOutcome
    // (Extracted, Retreated, Died, Abandoned); DDA additionally splits a death into Caught / NerveLost.
    // Retreated = walked out of the porch alive below quota (same day again). Abandoned = quit mid-run (Day 1).
    // Campaign runs are only Extracted or Caught.
    public enum DdaOutcome { Extracted = 0, Retreated = 1, Caught = 2, Abandoned = 3, NerveLost = 4 }

    // Metrik mentah satu misi (butir 11.2) + normalisasi 0..1 dengan rentang tetap dan clamp.
    // Metrik extraction menggantikan "target terkumpul / target wajib" di eas-adaptive.md
    // dengan "nilai loot / quota".
    public sealed class PlayerPerformance
    {
        public const int AlertCap = 5;        // alert >= 5 dianggap maksimum
        public const int DetectedCap = 5;
        public const float ChaseCapSec = 60f;

        public bool Extracted { get; }        // pemain mengonfirmasi keluar
        public bool Died { get; }
        public float ElapsedSec { get; }
        public float ReferenceSec { get; }    // waktu acuan level (mis. CampaignLevel.ReferenceSeconds)
        public int Alerts { get; }
        public int TimesDetected { get; }
        public float ChaseSec { get; }
        public int HitsTaken { get; }
        public int MaxHits { get; }
        public int LootValue { get; }         // nilai di inventory saat keluar / saat mati
        public int Quota { get; }
        public int CansUsed { get; }
        public float BatteryUsed { get; }     // 0..1 dari kapasitas
        public int Retries { get; }
        public int EndlessDay { get; }        // 0 = Campaign (or unknown); Endless day otherwise
        public bool LostNerve { get; }        // Endless: sanity ran out (counts as died)
        public bool ObjectiveMet { get; }     // Endless: archive rite done (always true without a rite)
        public bool Abandoned { get; }        // Endless: left through the pause menu / closed the game mid-run

        public PlayerPerformance(bool extracted, bool died, float elapsedSec, float referenceSec,
            int alerts, int timesDetected, float chaseSec, int hitsTaken, int maxHits,
            int lootValue, int quota, int cansUsed = 0, float batteryUsed = 0, int retries = 0,
            int endlessDay = 0, bool lostNerve = false, bool objectiveMet = true, bool abandoned = false)
        {
            if (referenceSec <= 0) throw new ArgumentOutOfRangeException(nameof(referenceSec));
            if (maxHits <= 0) throw new ArgumentOutOfRangeException(nameof(maxHits));
            if (quota < 0) throw new ArgumentOutOfRangeException(nameof(quota));
            Extracted = extracted; Died = died;
            ElapsedSec = Math.Max(0, elapsedSec); ReferenceSec = referenceSec;
            Alerts = Math.Max(0, alerts); TimesDetected = Math.Max(0, timesDetected);
            ChaseSec = Math.Max(0, chaseSec);
            HitsTaken = Math.Max(0, hitsTaken); MaxHits = maxHits;
            LootValue = Math.Max(0, lootValue); Quota = quota;
            CansUsed = Math.Max(0, cansUsed); BatteryUsed = Math.Max(0, batteryUsed); Retries = Math.Max(0, retries);
            EndlessDay = Math.Max(0, endlessDay);
            LostNerve = lostNerve;
            ObjectiveMet = objectiveMet;
            Abandoned = abandoned && !died;
        }

        // A run the game was closed during, found at the next start (HouseProgress.RecoverInterrupted). Only the day and
        // the last checkpointed time inside are known: no contact, no loot. DdaPolicy weighs it like any abandon.
        public static PlayerPerformance RecoveredAbandon(int endlessDay, float secondsInside, float referenceSec, int quota,
            int maxHits = 3) =>
            new PlayerPerformance(false, false, secondsInside, referenceSec, 0, 0, 0f, 0, maxHits, 0, Math.Max(0, quota),
                endlessDay: Math.Max(1, endlessDay), abandoned: true);

        // Sukses = keluar hidup dengan nilai >= quota (aturan gagal di extraction-pcg bagian 3) dan ritual selesai.
        public bool Won => Extracted && !Died && !Abandoned && LootValue >= Quota && ObjectiveMet;

        public DdaOutcome Outcome => Won ? DdaOutcome.Extracted
            : LostNerve ? DdaOutcome.NerveLost
            : Died ? DdaOutcome.Caught
            : Abandoned ? DdaOutcome.Abandoned
            : DdaOutcome.Retreated;

        // Semua bernilai 0..1; makin besar = makin buruk/lambat, kecuali LootNorm.
        public float TimeNorm => DifficultyProfile.Clamp01(ElapsedSec / ReferenceSec - .5f);
        public float AlertNorm => Math.Min(Alerts, AlertCap) / (float)AlertCap;
        public float DetectedNorm => Math.Min(TimesDetected, DetectedCap) / (float)DetectedCap;
        public float HitNorm => DifficultyProfile.Clamp01(HitsTaken / (float)MaxHits);
        public float ChaseNorm => Math.Min(ChaseSec, ChaseCapSec) / ChaseCapSec;
        public float LootNorm => Quota == 0 ? 1f : DifficultyProfile.Clamp01(LootValue / (float)Quota);
    }
}
