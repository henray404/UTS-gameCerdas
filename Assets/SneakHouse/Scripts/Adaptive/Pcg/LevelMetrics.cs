using System;
using System.Collections.Generic;

namespace SneakHouse
{
    public readonly struct LevelMetrics
    {
        public readonly float RouteLength;
        public readonly float PatrolCoverage;
        public readonly int NearbyHidingSpots;
        public readonly float ClosestPatrolDistance;
        public readonly int LootCandidatesWithNearbyHidingSpotCount;
        public readonly int LootCandidateCount;

        public bool EveryLootCandidateHasNearbyHidingSpot =>
            LootCandidateCount > 0 && LootCandidatesWithNearbyHidingSpotCount == LootCandidateCount;
        public bool HasRouteSampleOutsidePatrolLineOfSight => PatrolCoverage < 1f;

        // Soft constraint score in 0..1 (P10.1): hiding coverage near loot + route shelter from patrol LOS.
        public float SoftConstraintScore
        {
            get
            {
                float hideShare = LootCandidateCount > 0
                    ? Math.Min(1f, LootCandidatesWithNearbyHidingSpotCount / (float)LootCandidateCount)
                    : (NearbyHidingSpots > 0 ? 1f : 0f);
                float shelterScore = HasRouteSampleOutsidePatrolLineOfSight ? (1f - PatrolCoverage * .6f) : 0f;
                return Math.Max(0f, Math.Min(1f, .55f * hideShare + .45f * shelterScore));
            }
        }

        public LevelMetrics(float routeLength, float patrolCoverage, int nearbyHidingSpots,
            float closestPatrolDistance)
            : this(routeLength, patrolCoverage, nearbyHidingSpots, closestPatrolDistance, 0, 0)
        {
        }

        public LevelMetrics(float routeLength, float patrolCoverage, int nearbyHidingSpots,
            float closestPatrolDistance, int lootCandidatesWithNearbyHidingSpotCount, int lootCandidateCount)
        {
            if (!IsFinite(routeLength) || routeLength < 0) throw new ArgumentOutOfRangeException(nameof(routeLength));
            if (!IsFinite(patrolCoverage) || patrolCoverage < 0 || patrolCoverage > 1)
                throw new ArgumentOutOfRangeException(nameof(patrolCoverage));
            if (nearbyHidingSpots < 0) throw new ArgumentOutOfRangeException(nameof(nearbyHidingSpots));
            if (!IsFinite(closestPatrolDistance) || closestPatrolDistance < 0)
                throw new ArgumentOutOfRangeException(nameof(closestPatrolDistance));
            if (lootCandidateCount < 0) throw new ArgumentOutOfRangeException(nameof(lootCandidateCount));
            if (lootCandidatesWithNearbyHidingSpotCount < 0 ||
                lootCandidatesWithNearbyHidingSpotCount > lootCandidateCount)
                throw new ArgumentOutOfRangeException(nameof(lootCandidatesWithNearbyHidingSpotCount));
            RouteLength = routeLength;
            PatrolCoverage = patrolCoverage;
            NearbyHidingSpots = nearbyHidingSpots;
            ClosestPatrolDistance = closestPatrolDistance;
            LootCandidatesWithNearbyHidingSpotCount = lootCandidatesWithNearbyHidingSpotCount;
            LootCandidateCount = lootCandidateCount;
        }

        public float ComplexityScore(float minRouteLength, float maxRouteLength,
            int maxHidingSpots, float maxPatrolDistance)
        {
            ValidateNormalization(minRouteLength, maxRouteLength, maxHidingSpots, maxPatrolDistance);
            float route = Normalize(RouteLength, minRouteLength, maxRouteLength);
            float hiding = Math.Min(1f, NearbyHidingSpots / (float)maxHidingSpots);
            float patrolDistance = Math.Min(1f, ClosestPatrolDistance / maxPatrolDistance);
            float raw = .35f * route + .35f * PatrolCoverage - .15f * hiding + .15f * (1f - patrolDistance);
            return Math.Max(0f, Math.Min(1f, raw + .15f));
        }

        internal static void ValidateNormalization(float minRouteLength, float maxRouteLength,
            int maxHidingSpots, float maxPatrolDistance)
        {
            if (!IsFinite(minRouteLength) || minRouteLength < 0) throw new ArgumentOutOfRangeException(nameof(minRouteLength));
            if (!IsFinite(maxRouteLength) || maxRouteLength <= minRouteLength)
                throw new ArgumentOutOfRangeException(nameof(maxRouteLength));
            if (maxHidingSpots <= 0) throw new ArgumentOutOfRangeException(nameof(maxHidingSpots));
            if (!IsFinite(maxPatrolDistance) || maxPatrolDistance <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxPatrolDistance));
        }

        private static float Normalize(float value, float min, float max)
        {
            return Math.Max(0f, Math.Min(1f, (value - min) / (max - min)));
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    public readonly struct LayoutCandidate
    {
        public readonly string Signature;
        public readonly LevelMetrics Metrics;
        public readonly bool Valid;

        public LayoutCandidate(string signature, LevelMetrics metrics, bool valid)
        {
            if (string.IsNullOrEmpty(signature)) throw new ArgumentException("A stable layout signature is required.", nameof(signature));
            Signature = signature;
            Metrics = metrics;
            Valid = valid;
        }
    }

    public static class AdaptiveLayoutPicker
    {
        public static int Select(IReadOnlyList<LayoutCandidate> candidates, float targetDifficulty,
            float minRouteLength, float maxRouteLength, int maxHidingSpots, float maxPatrolDistance)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (float.IsNaN(targetDifficulty) || float.IsInfinity(targetDifficulty) ||
                targetDifficulty < 0 || targetDifficulty > 1)
                throw new ArgumentOutOfRangeException(nameof(targetDifficulty));
            LevelMetrics.ValidateNormalization(minRouteLength, maxRouteLength, maxHidingSpots, maxPatrolDistance);

            int selected = -1;
            float bestDistance = float.PositiveInfinity;
            string bestSignature = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                LayoutCandidate candidate = candidates[i];
                if (!candidate.Valid) continue;
                float distance = Math.Abs(candidate.Metrics.ComplexityScore(minRouteLength, maxRouteLength,
                    maxHidingSpots, maxPatrolDistance) - targetDifficulty);
                if (distance > bestDistance || (distance == bestDistance &&
                    string.CompareOrdinal(candidate.Signature, bestSignature) >= 0)) continue;
                selected = i;
                bestDistance = distance;
                bestSignature = candidate.Signature;
            }
            return selected;
        }
    }
}
