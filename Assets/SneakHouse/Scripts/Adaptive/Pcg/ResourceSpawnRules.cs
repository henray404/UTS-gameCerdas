using System;
using System.Collections.Generic;
using System.Globalization;

namespace SneakHouse.Pcg
{
    public enum ResourceKind { Battery = 0, SanityPills = 1, DistractionCan = 2 }

    public readonly struct ResourcePoint
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;
        public readonly float MinPatrolDistance;

        public ResourcePoint(float x, float y, float z, float minPatrolDistance = 0f)
        {
            X = x;
            Y = y;
            Z = z;
            MinPatrolDistance = minPatrolDistance;
        }
    }

    public readonly struct ResourcePlacementDecision
    {
        public readonly ResourceKind Kind;
        public readonly float X;
        public readonly float Y;
        public readonly float Z;
        public readonly bool Accepted;
        public readonly bool Repaired;
        public readonly string Reason;

        public ResourcePlacementDecision(ResourceKind kind, float x, float y, float z,
            bool accepted, bool repaired, string reason)
        {
            Kind = kind;
            X = x;
            Y = y;
            Z = z;
            Accepted = accepted;
            Repaired = repaired;
            Reason = reason ?? string.Empty;
        }
    }

    // Pure C# procedural resource spawning & repair rules (P9.2, P10.2, P10.3).
    public static class ResourceSpawnRules
    {
        public const float DefaultItemSpacing = 3.0f;
        public const float RelaxedItemSpacing = 1.6f;
        public const float HidingClearance = .9f;

        public static void ComputeTargetCounts(DifficultyProfile profile, int baseBatteries, int basePills,
            int baseCans, out int batteries, out int pills, out int cans)
        {
            int extraBat = profile != null ? profile.ExtraBatteries : 0;
            int extraPills = profile != null ? profile.ExtraSanityPills : 0;
            int extraCans = profile != null ? profile.ExtraCans : 0;
            batteries = Math.Max(1, baseBatteries + extraBat);
            pills = Math.Max(0, basePills + extraPills);
            cans = Math.Max(0, baseCans + extraCans);
        }

        public static bool CanPlace(ResourcePoint candidate, IReadOnlyList<ResourcePoint> patrolPoints,
            IReadOnlyList<ResourcePoint> hidingSpots, IReadOnlyList<ResourcePoint> alreadyPlaced,
            float minPatrolDist, float minItemDist, out string rejectionReason)
        {
            float patrolSq = minPatrolDist * minPatrolDist;
            if (patrolPoints != null)
            {
                for (int i = 0; i < patrolPoints.Count; i++)
                {
                    if (Math.Abs(candidate.Y - patrolPoints[i].Y) > 1.5f) continue;
                    if (FlatDistSq(candidate, patrolPoints[i]) < patrolSq)
                    {
                        rejectionReason = string.Format(CultureInfo.InvariantCulture,
                            "within {0:0.0}m of patrol route", minPatrolDist);
                        return false;
                    }
                }
            }

            float hideSq = HidingClearance * HidingClearance;
            if (hidingSpots != null)
            {
                for (int i = 0; i < hidingSpots.Count; i++)
                {
                    if (Math.Abs(candidate.Y - hidingSpots[i].Y) > 1.5f) continue;
                    if (FlatDistSq(candidate, hidingSpots[i]) < hideSq)
                    {
                        rejectionReason = "inside hiding spot";
                        return false;
                    }
                }
            }

            float itemSq = minItemDist * minItemDist;
            if (alreadyPlaced != null)
            {
                for (int i = 0; i < alreadyPlaced.Count; i++)
                {
                    if (Math.Abs(candidate.Y - alreadyPlaced[i].Y) > 1.5f) continue;
                    if (FlatDistSq(candidate, alreadyPlaced[i]) < itemSq)
                    {
                        rejectionReason = string.Format(CultureInfo.InvariantCulture,
                            "within {0:0.0}m of another item", minItemDist);
                        return false;
                    }
                }
            }

            rejectionReason = "accepted";
            return true;
        }

        public static List<ResourcePlacementDecision> Plan(
            IReadOnlyList<ResourcePoint> candidates,
            IReadOnlyList<ResourcePoint> patrolPoints,
            IReadOnlyList<ResourcePoint> hidingSpots,
            IReadOnlyList<ResourceKind> requests,
            float minPatrolDist,
            List<string> repairLogs)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (requests == null) throw new ArgumentNullException(nameof(requests));
            var decisions = new List<ResourcePlacementDecision>();
            var placed = new List<ResourcePoint>();
            var usedCandidate = new bool[candidates.Count];

            // Pass 1: strict constraints; Pass 2: relaxed patrol distance; Pass 3: relaxed item spacing fallback.
            float[] patrolSteps = { minPatrolDist, minPatrolDist * .6f, 1.0f };
            float[] itemSteps = { DefaultItemSpacing, DefaultItemSpacing, RelaxedItemSpacing };

            for (int r = 0; r < requests.Count; r++)
            {
                ResourceKind kind = requests[r];
                bool placedThis = false;
                for (int pass = 0; pass < patrolSteps.Length && !placedThis; pass++)
                {
                    for (int c = 0; c < candidates.Count; c++)
                    {
                        if (usedCandidate[c]) continue;
                        ResourcePoint pt = candidates[c];
                        if (CanPlace(pt, patrolPoints, hidingSpots, placed, patrolSteps[pass], itemSteps[pass], out string reason))
                        {
                            usedCandidate[c] = true;
                            placed.Add(pt);
                            bool repaired = pass > 0;
                            string note = repaired
                                ? string.Format(CultureInfo.InvariantCulture, "repaired: relaxed {0} clearance (patrol>={1:0.0}m, item>={2:0.0}m)",
                                    kind, patrolSteps[pass], itemSteps[pass])
                                : "placed";
                            if (repaired && repairLogs != null) repairLogs.Add(note);
                            decisions.Add(new ResourcePlacementDecision(kind, pt.X, pt.Y, pt.Z, true, repaired, note));
                            placedThis = true;
                            break;
                        }
                        else if (pass == 0)
                        {
                            decisions.Add(new ResourcePlacementDecision(kind, pt.X, pt.Y, pt.Z, false, false, reason));
                        }
                    }
                }
            }
            return decisions;
        }

        private static float FlatDistSq(ResourcePoint a, ResourcePoint b)
        {
            float dx = a.X - b.X;
            float dz = a.Z - b.Z;
            return dx * dx + dz * dz;
        }
    }
}
