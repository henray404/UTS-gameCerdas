using System;
using System.Collections.Generic;

namespace SneakHouse
{
    // Pure C# mid-mission rubber banding rules (P11.6 & eas-adaptive.md bagian 3).
    // Does not rebuild the level; adjusts live AI parameters and promotes a Hunter on prolonged stealth.
    public sealed class RubberBandRules
    {
        public const float HitWindowSec = 60f;
        public const int HitThreshold = 2;
        public const float ReliefDurationSec = 45f;
        public const float ReliefSuspicionMultiplier = .85f;
        public const float ReliefLampNoticeMultiplier = .75f;
        public const float PressureUndetectedSec = 90f;
        public const float PressureMinProgress = .50f;

        private readonly List<float> hitTimestamps = new List<float>();
        private float reliefUntil = -1f;

        public bool ReliefActive { get; private set; }
        public bool PressureHunterActive { get; private set; }
        public float SuspicionMultiplier => ReliefActive ? ReliefSuspicionMultiplier : 1f;
        public float LampNoticeMultiplier => ReliefActive ? ReliefLampNoticeMultiplier : 1f;
        public float ReliefRemainingSec { get; private set; }
        public string LastEvent { get; private set; } = string.Empty;
        public int TriggerCount { get; private set; }

        public void Reset()
        {
            hitTimestamps.Clear();
            reliefUntil = -1f;
            ReliefActive = false;
            PressureHunterActive = false;
            ReliefRemainingSec = 0f;
            LastEvent = string.Empty;
            TriggerCount = 0;
        }

        public bool RecordHit(float now)
        {
            if (float.IsNaN(now) || now < 0f) now = 0f;
            hitTimestamps.Add(now);
            PruneHits(now);
            if (hitTimestamps.Count >= HitThreshold && now >= reliefUntil)
            {
                reliefUntil = now + ReliefDurationSec;
                ReliefActive = true;
                ReliefRemainingSec = ReliefDurationSec;
                TriggerCount++;
                LastEvent = string.Format("Relief @ {0:0.0}s: 2 hits in 60s -> suspicion x0.85 & lamps noticed x0.75 for 45s", now);
                return true;
            }
            return false;
        }

        public bool Tick(float now, float undetectedSec, float progressRatio)
        {
            if (float.IsNaN(now) || now < 0f) now = 0f;
            ReliefActive = now < reliefUntil;
            ReliefRemainingSec = ReliefActive ? Math.Max(0f, reliefUntil - now) : 0f;

            if (!PressureHunterActive && undetectedSec > PressureUndetectedSec && progressRatio > PressureMinProgress)
            {
                PressureHunterActive = true;
                TriggerCount++;
                LastEvent = string.Format("Pressure @ {0:0.0}s: >90s undetected & >50% progress -> Hunter exit guard", now);
                return true;
            }
            return false;
        }

        private void PruneHits(float now)
        {
            float cutoff = now - HitWindowSec;
            for (int i = hitTimestamps.Count - 1; i >= 0; i--)
            {
                if (hitTimestamps[i] < cutoff) hitTimestamps.RemoveAt(i);
            }
        }
    }
}
