using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SneakHouse.Pcg
{
    public static class LevelMetricsSampler
    {
        private const float SampleSpacing = 1f;
        private const float HidingRadius = 5f;
        private const float HidingDeduplicationDistance = 0.1f;
        private const float RayHeight = 1f;

        public static bool TryMeasure(ModularGridView view, IReadOnlyList<Vector3> hidingApproaches,
            out SneakHouse.LevelMetrics metrics, out string reason)
        {
            metrics = default;
            reason = null;
            if (view == null) return Fail("Grid view is null.", out reason);
            if (view.SpawnPoints == null || view.SpawnPoints.Count == 0)
                return Fail("Grid view has not been generated.", out reason);

            int architectureLayer = LayerMask.NameToLayer("Architecture");
            if (architectureLayer < 0) return Fail("Architecture layer is missing.", out reason);
            int architectureMask = 1 << architectureLayer;

            if (hidingApproaches == null) return Fail("Hiding approaches list is null.", out reason);
            var loot = new List<Vector3>();
            var patrols = new List<Vector3>();
            foreach (GridSpawnPoint point in view.SpawnPoints)
            {
                Vector3 requested = view.SpawnPosition(point);
                if (point.Kind == GridSpawnKind.Loot)
                {
                    if (!TrySampleNavMesh(requested, out Vector3 sampled))
                        return Fail("Loot candidate " + point.RoomIndex + " is off NavMesh.", out reason);
                    loot.Add(sampled);
                }
                else if (point.Kind == GridSpawnKind.Patrol)
                {
                    if (!TrySampleNavMesh(requested, out Vector3 sampled))
                        return Fail("Patrol candidate " + point.RoomIndex + " is off NavMesh.", out reason);
                    patrols.Add(sampled);
                }
            }
            var sampledHiding = new Vector3[hidingApproaches.Count];
            for (int i = 0; i < sampledHiding.Length; i++)
                if (!TrySampleNavMesh(hidingApproaches[i], out sampledHiding[i]))
                    return Fail("Hiding approach " + i + " is off NavMesh.", out reason);
            if (!TrySampleNavMesh(view.EntranceExitPosition, out Vector3 exit))
                return Fail("Entrance/exit is off NavMesh.", out reason);
            return TryMeasure(view.Cells.Count, architectureMask, exit, loot, patrols, sampledHiding,
                out metrics, out reason);
        }

        internal static bool TryMeasure(int roomCount, int architectureMask, Vector3 exit,
            IReadOnlyList<Vector3> loot, IReadOnlyList<Vector3> patrols,
            IReadOnlyList<Vector3> hidingApproaches, out SneakHouse.LevelMetrics metrics, out string reason)
        {
            metrics = default;
            reason = null;
            if (loot.Count == 0) return Fail("Grid has no loot candidates.", out reason);
            if (patrols.Count == 0) return Fail("Grid has no patrol candidates.", out reason);

            var uniqueHiding = new List<Vector3>(hidingApproaches.Count);
            float deduplicationSquared = HidingDeduplicationDistance * HidingDeduplicationDistance;
            for (int i = 0; i < hidingApproaches.Count; i++)
            {
                Vector3 sampled = hidingApproaches[i];
                bool duplicate = false;
                for (int j = 0; j < uniqueHiding.Count; j++)
                    if ((sampled - uniqueHiding[j]).sqrMagnitude <= deduplicationSquared)
                    {
                        duplicate = true;
                        break;
                    }
                if (!duplicate) uniqueHiding.Add(sampled);
            }

            var path = new NavMeshPath();
            for (int i = 0; i < uniqueHiding.Count; i++)
                if (!NavMesh.CalculatePath(exit, uniqueHiding[i], NavMesh.AllAreas, path) ||
                    path.status != NavMeshPathStatus.PathComplete)
                    return Fail("Hiding approach " + i + " is unreachable from entrance.", out reason);
            var route = new List<Vector3>();
            Vector3 current = exit;
            route.Add(current);
            float routeLength = 0f;
            int cornerCapacity = Math.Max(16, roomCount * 4 + 8);
            var corners = new Vector3[cornerCapacity];
            for (int i = 0; i <= loot.Count; i++)
            {
                Vector3 destination = i == loot.Count ? exit : loot[i];
                if (!NavMesh.CalculatePath(current, destination, NavMesh.AllAreas, path) ||
                    path.status != NavMeshPathStatus.PathComplete)
                    return Fail("NavMesh path is invalid or incomplete.", out reason);
                int cornerCount = path.GetCornersNonAlloc(corners);
                if (cornerCount <= 0 || cornerCount >= corners.Length)
                    return Fail("NavMesh path has no corners or exceeds the corner buffer.", out reason);
                if ((corners[0] - current).sqrMagnitude > 0.25f ||
                    (corners[cornerCount - 1] - destination).sqrMagnitude > 0.25f)
                    return Fail("NavMesh path does not reach its requested endpoints.", out reason);
                for (int c = 0; c < cornerCount; c++)
                {
                    if (!IsFinite(corners[c])) return Fail("NavMesh path contains an invalid sampled position.", out reason);
                    if ((route[route.Count - 1] - corners[c]).sqrMagnitude > 0f)
                        route.Add(corners[c]);
                }
                current = destination;
            }

            // Path corners define a piecewise-linear route; subdivide each leg to at most one metre.
            var samples = new List<Vector3>();
            samples.Add(route[0]);
            for (int i = 1; i < route.Count; i++)
            {
                Vector3 a = route[i - 1], b = route[i];
                float length = Vector3.Distance(a, b);
                routeLength += length;
                int segments = Mathf.Max(1, Mathf.CeilToInt(length / SampleSpacing));
                for (int s = 1; s <= segments; s++) samples.Add(Vector3.Lerp(a, b, (float)s / segments));
            }
            if (!IsFinite(routeLength)) return Fail("Measured route length is invalid.", out reason);

            int visible = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                Vector3 sample = samples[i];
                if (!IsFinite(sample)) return Fail("Route sample position is invalid.", out reason);
                Vector3 origin = sample + Vector3.up * RayHeight;
                for (int p = 0; p < patrols.Count; p++)
                {
                    Vector3 target = patrols[p] + Vector3.up * RayHeight;
                    if (!Physics.Linecast(origin, target, architectureMask, QueryTriggerInteraction.Ignore))
                    {
                        visible++;
                        break;
                    }
                }
            }

            float hidingRadiusSquared = HidingRadius * HidingRadius;
            int nearbyHiding = 0;
            for (int h = 0; h < uniqueHiding.Count; h++)
            {
                for (int s = 0; s < samples.Count; s++)
                    if ((uniqueHiding[h] - samples[s]).sqrMagnitude <= hidingRadiusSquared)
                    {
                        nearbyHiding++;
                        break;
                    }
            }

            int lootCandidatesWithNearbyHidingSpot = 0;
            for (int l = 0; l < loot.Count; l++)
            {
                for (int h = 0; h < uniqueHiding.Count; h++)
                    if ((loot[l] - uniqueHiding[h]).sqrMagnitude <= hidingRadiusSquared)
                    {
                        lootCandidatesWithNearbyHidingSpot++;
                        break;
                    }
            }

            // T measures closest candidate-to-candidate Euclidean distance, not route proximity.
            float closestPatrolDistance = float.PositiveInfinity;
            for (int l = 0; l < loot.Count; l++)
                for (int p = 0; p < patrols.Count; p++)
                    closestPatrolDistance = Mathf.Min(closestPatrolDistance, Vector3.Distance(loot[l], patrols[p]));
            if (!IsFinite(closestPatrolDistance)) return Fail("Closest patrol distance is invalid.", out reason);

            metrics = new SneakHouse.LevelMetrics(routeLength, (float)visible / samples.Count,
                nearbyHiding, closestPatrolDistance, lootCandidatesWithNearbyHidingSpot, loot.Count);
            return true;
        }

        private static bool TrySampleNavMesh(Vector3 requested, out Vector3 sampled)
        {
            sampled = default;
            if (!IsFinite(requested) ||
                !NavMesh.SamplePosition(requested, out NavMeshHit hit, 0.5f, NavMesh.AllAreas) ||
                (hit.position - requested).sqrMagnitude > 0.25f)
                return false;
            sampled = hit.position;
            return IsFinite(sampled);
        }

        private static bool Fail(string message, out string reason)
        {
            reason = message;
            return false;
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
