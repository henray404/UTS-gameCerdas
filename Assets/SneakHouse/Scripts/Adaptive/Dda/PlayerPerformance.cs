using System;

namespace SneakHouse
{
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

        public PlayerPerformance(bool extracted, bool died, float elapsedSec, float referenceSec,
            int alerts, int timesDetected, float chaseSec, int hitsTaken, int maxHits,
            int lootValue, int quota, int cansUsed = 0, float batteryUsed = 0, int retries = 0)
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
        }

        // Sukses = keluar hidup dengan nilai >= quota (aturan gagal di extraction-pcg bagian 3).
        public bool Won => Extracted && !Died && LootValue >= Quota;

        // Semua bernilai 0..1; makin besar = makin buruk/lambat, kecuali LootNorm.
        public float TimeNorm => DifficultyProfile.Clamp01(ElapsedSec / ReferenceSec - .5f);
        public float AlertNorm => Math.Min(Alerts, AlertCap) / (float)AlertCap;
        public float DetectedNorm => Math.Min(TimesDetected, DetectedCap) / (float)DetectedCap;
        public float HitNorm => DifficultyProfile.Clamp01(HitsTaken / (float)MaxHits);
        public float ChaseNorm => Math.Min(ChaseSec, ChaseCapSec) / ChaseCapSec;
        public float LootNorm => Quota == 0 ? 1f : DifficultyProfile.Clamp01(LootValue / (float)Quota);
    }
}
