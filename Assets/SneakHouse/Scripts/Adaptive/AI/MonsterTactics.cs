using System;
using System.Collections.Generic;
using System.Globalization;

namespace SneakHouse
{
    public enum HfsmLayer { Calm, Alert, Hostile, Recover }
    public enum TacticalRole { Sweeper, Chaser, Interceptor, Ambusher }
    public enum UtilityAction { Investigate = 0, Search = 1, CheckHidingSpot = 2, Intercept = 3, Ambush = 4, Return = 5 }

    public struct TacticalContext
    {
        public float DistanceToLastKnown;
        public float MemoryAge;
        public float Suspicion;
        public bool HasMemory;
        public bool HasHidingSpotNearEvidence;
        public float HidingSpotDistance;
        public bool HasUnclaimedTarget;
        public bool TeammateChasing;
        public bool TeammateIntercepting;
        public bool TeammateAmbushing;
        public float DifficultyD;
        public bool ChecksNearbyHiding;
        public bool InterceptorEnabled;
        public bool AmbushEnabled;
        // This guard intercepted recently; stops one monster from parking on the exit.
        public bool InterceptOnCooldown;
        public StylePolicy Policy;
    }

    public readonly struct UtilityDecision
    {
        public readonly UtilityAction Chosen;
        public readonly TacticalRole Role;
        public readonly float[] Scores;
        public readonly string Reason;

        public UtilityDecision(UtilityAction chosen, TacticalRole role, float[] scores, string reason)
        {
            Chosen = chosen;
            Role = role;
            Scores = scores;
            Reason = reason ?? string.Empty;
        }
    }

    // Pure C# Utility AI, HFSM layer mapping, Distractor decoy filter, exit stand-off and Hunter D>=0.6 gate (P12.5, P14.7).
    // Light no longer scares monsters: see LightRules in MonsterRules.cs.
    public static class MonsterTactics
    {
        public const int ActionCount = 6;
        public const float HunterMinD = .60f;
        public const float AttackRangeMeters = 1.40f;
        // Touch: inside this radius a guard notices an unhidden player whatever its facing, so bumping into
        // its back is never free. Kept below AttackRangeMeters so sneaking past behind a guard still works.
        public const float ContactRangeMeters = .90f;
        public const float AttackTelegraphSec = .45f;
        // Chase pressure: level speeds (2.35..3.05 m/s) were below the player's walk (2.6 m/s), so a walking
        // player could never be caught. The bonus puts every chase above walking and below sprinting (4.2 m/s).
        public const float ChaseBonusMps = .8f, MinChaseMemorySec = 2.0f;
        public static float ReactiveChaseSpeed(float levelSpeed) => levelSpeed + ChaseBonusMps;
        public static float ReactiveLoseSight(float levelSeconds) => Math.Max(levelSeconds, MinChaseMemorySec);
        public const float DecoyRadiusMeters = 4.0f;
        public const float DecoyMemoryHorizonSec = 90f;
        // An interceptor waits on the route to the exit, never on top of it, and not twice in a row.
        public const float MinExitStandoffMeters = 5f;
        public const float InterceptCooldownSec = 25f;
        public const float InterceptLerp = .60f;

        public static bool SensesContact(float distanceMeters, bool playerHidden, bool wallBetween) =>
            !playerHidden && !wallBetween && distanceMeters <= ContactRangeMeters;

        public static HfsmLayer LayerOf(string modeName)
        {
            switch (modeName)
            {
                case "Chase":
                case "Attack":
                case "Charge":
                case "Flank":
                    return HfsmLayer.Hostile;
                case "Investigate":
                case "Search":
                case "CheckHidingSpot":
                    return HfsmLayer.Alert;
                case "Flee":
                case "Retreat":
                case "Return":
                    return HfsmLayer.Recover;
                default:
                    return HfsmLayer.Calm;
            }
        }

        public static UtilityDecision Evaluate(in TacticalContext ctx)
        {
            var scores = new float[ActionCount];
            if (!ctx.HasMemory)
            {
                scores[(int)UtilityAction.Return] = 1f;
                return new UtilityDecision(UtilityAction.Return, TacticalRole.Sweeper, scores, "No memory -> Return");
            }

            float ageNorm = DifficultyProfile.Clamp01(ctx.MemoryAge / 15f);
            float fresh = 1f - ageNorm;
            float nearNorm = 1f - DifficultyProfile.Clamp01(ctx.DistanceToLastKnown / 18f);
            float d = DifficultyProfile.Clamp01(ctx.DifficultyD);

            scores[(int)UtilityAction.Investigate] = fresh * .55f + nearNorm * .25f + ctx.Suspicion * .20f;
            scores[(int)UtilityAction.Search] = .35f + (1f - Math.Abs(ageNorm - .35f)) * .30f + d * .15f;

            if (ctx.HasHidingSpotNearEvidence && ctx.ChecksNearbyHiding)
            {
                float hideProximity = 1f - DifficultyProfile.Clamp01(ctx.HidingSpotDistance / 10f);
                scores[(int)UtilityAction.CheckHidingSpot] = .42f + hideProximity * .32f +
                    (ctx.Policy.Active ? ctx.Policy.HidingCheckWeightBoost : 0f);
            }

            if (ctx.InterceptorEnabled && !ctx.TeammateIntercepting && !ctx.InterceptOnCooldown)
            {
                scores[(int)UtilityAction.Intercept] = .38f + d * .32f +
                    (ctx.Policy.Active ? ctx.Policy.ExitInterceptWeightBoost : 0f) +
                    (ctx.TeammateChasing ? .18f : 0f);
            }

            if (ctx.AmbushEnabled && ctx.HasUnclaimedTarget && !ctx.TeammateAmbushing)
            {
                scores[(int)UtilityAction.Ambush] = .34f + d * .28f +
                    (ctx.Policy.Active && ctx.Policy.BoostAmbushChase ? .24f : 0f);
            }

            scores[(int)UtilityAction.Return] = ageNorm > .78f ? .45f + (ageNorm - .78f) * 2.2f : .05f * ageNorm;

            int bestIdx = 0;
            for (int i = 1; i < ActionCount; i++)
                if (scores[i] > scores[bestIdx]) bestIdx = i;

            var chosen = (UtilityAction)bestIdx;
            TacticalRole role = chosen == UtilityAction.Intercept ? TacticalRole.Interceptor
                : chosen == UtilityAction.Ambush ? TacticalRole.Ambusher
                : ctx.TeammateChasing ? TacticalRole.Sweeper : TacticalRole.Chaser;

            string reason = string.Format(CultureInfo.InvariantCulture,
                "{0} ({1:0.00}) | age={2:0.0}s D={3:0.00}", chosen, scores[bestIdx], ctx.MemoryAge, d);
            return new UtilityDecision(chosen, role, scores, reason);
        }

        // Point on the lead->exit line, pulled back so it stays at least MinExitStandoffMeters from the exit.
        public static void InterceptPost(float leadX, float leadZ, float exitX, float exitZ, out float x, out float z)
        {
            x = leadX + (exitX - leadX) * InterceptLerp;
            z = leadZ + (exitZ - leadZ) * InterceptLerp;
            float dx = x - exitX, dz = z - exitZ;
            float d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d >= MinExitStandoffMeters) return;
            float lx = leadX - exitX, lz = leadZ - exitZ;
            float ld = (float)Math.Sqrt(lx * lx + lz * lz);
            if (ld < .01f) { x = leadX; z = leadZ; return; }
            x = exitX + lx / ld * MinExitStandoffMeters;
            z = exitZ + lz / ld * MinExitStandoffMeters;
        }

        public static bool ShouldEnableHunter(DifficultyProfile profile, bool rubberBandPressure,
            bool cliForced, bool cliBaseline)
        {
            if (cliBaseline) return false;
            if (cliForced) return true;
            return (profile != null && profile.D >= HunterMinD) || rubberBandPressure;
        }

        public static float StyleHunterBias(HunterAction action, StylePolicy policy)
        {
            if (!policy.Active) return 0f;
            switch (action)
            {
                case HunterAction.CheckHidingSpot: return policy.BoostHidingChecks ? .18f : 0f;
                case HunterAction.InterceptExit: return policy.BoostExitIntercept ? .20f : 0f;
                case HunterAction.AmbushTarget: return policy.BoostAmbushChase ? .12f : 0f;
                default: return 0f;
            }
        }
    }

    public sealed class DecoyMemory
    {
        private struct Entry { public float X, Z, Time; }
        private readonly List<Entry> entries = new List<Entry>();

        public void Clear() => entries.Clear();

        public bool RegisterCanAndCheckIgnore(float x, float z, float now, StylePolicy policy, out int nearCount)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
                if (now - entries[i].Time > MonsterTactics.DecoyMemoryHorizonSec) entries.RemoveAt(i);

            nearCount = 0;
            float radiusSq = MonsterTactics.DecoyRadiusMeters * MonsterTactics.DecoyRadiusMeters;
            for (int i = 0; i < entries.Count; i++)
            {
                float dx = entries[i].X - x;
                float dz = entries[i].Z - z;
                if (dx * dx + dz * dz <= radiusSq) nearCount++;
            }
            entries.Add(new Entry { X = x, Z = z, Time = now });
            nearCount++;
            return policy.Active && policy.IgnoreRepeatedCans && nearCount >= policy.RepeatedCanThreshold;
        }
    }
}
