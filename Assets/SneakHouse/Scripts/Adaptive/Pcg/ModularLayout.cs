using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace SneakHouse.Pcg
{
    internal readonly struct ModularPlacement
    {
        internal readonly GridSpawnKind Kind;
        internal readonly Vector3 Position;
        internal readonly int RoomDepth;

        internal ModularPlacement(GridSpawnKind kind, Vector3 position, int roomDepth)
        {
            Kind = kind;
            Position = position;
            RoomDepth = roomDepth;
        }
    }

    internal sealed class ModularLayout : IDisposable
    {
        private const int MaxAttempts = ExpeditionLoop.HousePoolSize;
        private const int CandidateCount = 4;
        private const int SafeZoneDepth = 1;
        private const float AgentRadius = .42f;
        private const float AgentHeight = 1.8f;
        private const float PlayerRadius = .30f;
        private const float PlayerHeight = 1.6f;
        private const float EnemyToExitDistance = 8f;
        private const float EnemyToEnemyDistance = 2f;
        private const float ItemClearance = .35f;
        private const float ItemToPatrolDistance = 4f;
        private static readonly Vector2Int[] Directions =
            { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
        private static readonly Vector3[] PlacementOffsets =
        {
            Vector3.zero, new Vector3(1.5f, 0f, 0f), new Vector3(-1.5f, 0f, 0f),
            new Vector3(0f, 0f, 1.5f), new Vector3(0f, 0f, -1.5f), new Vector3(1.8f, 0f, 1.8f),
            new Vector3(-1.8f, 0f, 1.8f), new Vector3(1.8f, 0f, -1.8f), new Vector3(-1.8f, 0f, -1.8f)
        };

        private NavMeshData data;
        private NavMeshDataInstance handle;
        private string placementReport;

        internal ModularGridView View { get; }
        internal Vector3 Exit { get; private set; }
        internal HidingSpot[] Hiding { get; private set; }
        internal IReadOnlyList<ModularPlacement> Placements { get; private set; }
        internal LevelMetrics Metrics { get; private set; }
        internal string Topology { get; private set; }
        internal float Score { get; private set; }

        private ModularLayout(Transform parent, int seed)
        {
            var root = new GameObject("Expedition House " + seed);
            root.transform.SetParent(parent, false);
            View = root.AddComponent<ModularGridView>();
        }

        // houseSlot pins a replay to the candidate that won before (ExpeditionLoop.HouseSlot): the pick depends on
        // difficulty and previousTopology, which may differ on a replay (DDA moved, app restarted), so only that
        // candidate is built. 0 = pick from the pool. If the pinned candidate fails, the pool is used as before.
        internal static bool TryGenerate(Transform parent, ModularHouseArt art, int seed, int roomCount,
            float difficulty, int quota, string previousTopology, out ModularLayout layout, out string report,
            int houseSlot = 0)
        {
            layout = null;
            report = null;
            if (parent == null || !parent.gameObject.activeInHierarchy || art == null)
                return Fail("Expedition requires an active parent and house art.", out report);
            if (roomCount < 3 || quota < 0 || float.IsNaN(difficulty) || difficulty < 0f || difficulty > 1f)
                return Fail("Invalid expedition room count, quota or difficulty.", out report);
            int architectureLayer = LayerMask.NameToLayer("Architecture");
            if (architectureLayer < 0) return Fail("Architecture layer is missing.", out report);
            if (NavMesh.CalculateTriangulation().vertices.Length != 0)
                return Fail("Other NavMesh data is active; expedition generation requires an isolated scene.", out report);
            int mask = 1 << architectureLayer;
            var accepted = new List<ModularLayout>(CandidateCount);
            var measurements = new List<LayoutCandidate>(CandidateCount);
            var topologies = new HashSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(previousTopology)) topologies.Add(previousTopology);
            var cells = new GridCell[roomCount];
            var attempts = new StringBuilder();
            int tried = 0;
            try
            {
                bool pinned = false;
                if (ExpeditionLoop.TryHouseSeed(seed, houseSlot, out int pinnedSeed))
                {
                    // The replayed house was accepted once with this topology; it is not a repeat of itself.
                    topologies.Clear();
                    Evaluate(pinnedSeed);
                    pinned = accepted.Count == 1;
                    if (pinned) tried = 1;
                    else
                    {
                        attempts.AppendLine($"Replay of seed {pinnedSeed} failed; picking from the pool again.");
                        topologies.Clear();
                        if (!string.IsNullOrEmpty(previousTopology)) topologies.Add(previousTopology);
                    }
                }

                // Houses without a single loop have no second way back to the porch. Try them only when no
                // looped candidate in the pool survives validation (about 9% of 12-room seeds are loop-free).
                var deferred = new List<int>();
                for (; !pinned && tried < MaxAttempts && accepted.Count < CandidateCount; tried++)
                {
                    int candidateSeed = unchecked(seed + tried);
                    if (ModularGrid.LoopCount(ModularGrid.Generate(candidateSeed, roomCount)) == 0)
                    {
                        deferred.Add(candidateSeed);
                        attempts.AppendLine($"Seed {candidateSeed}: no return loop, kept as fallback.");
                        continue;
                    }
                    Evaluate(candidateSeed);
                }
                if (accepted.Count == 0)
                    foreach (int candidateSeed in deferred)
                    {
                        Evaluate(candidateSeed);
                        if (accepted.Count >= CandidateCount) break;
                    }

                void Evaluate(int candidateSeed)
                {
                    var candidate = new ModularLayout(parent, candidateSeed);
                    bool keep = false;
                    try
                    {
                        candidate.View.Generate(candidateSeed, roomCount);
                        for (int i = 0; i < cells.Length; i++) cells[i] = candidate.View.Cells[i];
                        candidate.Topology = ModularGrid.TopologySignature(cells);
                        if (!topologies.Add(candidate.Topology))
                        {
                            attempts.AppendLine($"Seed {candidateSeed}: repeat topology.");
                            return;
                        }
                        if (!candidate.TryPrepare(art, cells, mask, quota, out string reason))
                        {
                            attempts.AppendLine($"Seed {candidateSeed}: {reason}");
                            return;
                        }
                        accepted.Add(candidate);
                        measurements.Add(new LayoutCandidate(candidate.View.GeneratedSignature, candidate.Metrics, true));
                        keep = true;
                    }
                    finally
                    {
                        if (keep) candidate.Deactivate();
                        else candidate.Dispose();
                    }
                }

                if (accepted.Count == 0)
                    return Fail("No usable expedition layout.\n" + attempts, out report);

                float minRoute = 2f * ModularGridView.CellSize;
                float maxRoute = minRoute * roomCount;
                float maxPatrolDistance = 2f * ModularGridView.CellSize;
                List<LayoutCandidate> pool = measurements;
                if (difficulty < .35f)
                {
                    bool anySafeHide = false;
                    for (int i = 0; i < measurements.Count; i++)
                        if (measurements[i].Valid && measurements[i].Metrics.EveryLootCandidateHasNearbyHidingSpot) { anySafeHide = true; break; }
                    if (anySafeHide)
                    {
                        pool = new List<LayoutCandidate>(measurements.Count);
                        for (int i = 0; i < measurements.Count; i++)
                        {
                            LayoutCandidate c = measurements[i];
                            pool.Add(c.Metrics.EveryLootCandidateHasNearbyHidingSpot
                                ? c : new LayoutCandidate(c.Signature, c.Metrics, false));
                        }
                    }
                }
                int winnerIndex = pinned ? 0 : AdaptiveLayoutPicker.Select(pool, difficulty, minRoute, maxRoute,
                    roomCount, maxPatrolDistance);
                ModularLayout winner = accepted[winnerIndex];
                winner.Score = winner.Metrics.ComplexityScore(minRoute, maxRoute, roomCount, maxPatrolDistance);
                winner.View.gameObject.SetActive(true);
                winner.handle = NavMesh.AddNavMeshData(winner.data);
                if (!winner.handle.valid)
                    return Fail("Could not activate the selected expedition NavMesh.\n" + attempts, out report);
                Physics.SyncTransforms();

                LevelMetrics m = winner.Metrics;
                report = string.Format(CultureInfo.InvariantCulture,
                    "Pool seed {13} | {15} {0} | {1}/{2} usable\n" +
                    "Score {3:F2} / Target {4:F2} | Soft {14:F2} | Route {5:F1} m\n" +
                    "Patrol LOS {6:P0} | Hiding {7} | Patrol gap {8:F1} m\n" +
                    "Loot near hiding {9}/{10} | Route LOS gap {11}\n{12}",
                    winner.View.GeneratedSeed, accepted.Count, tried, winner.Score, difficulty,
                    m.RouteLength, m.PatrolCoverage, m.NearbyHidingSpots, m.ClosestPatrolDistance,
                    m.LootCandidatesWithNearbyHidingSpotCount, m.LootCandidateCount,
                    m.HasRouteSampleOutsidePatrolLineOfSight ? "yes" : "no", winner.placementReport, seed,
                    m.SoftConstraintScore, pinned ? "Replayed" : "Selected");
                for (int i = 0; i < accepted.Count; i++)
                {
                    ModularLayout candidate = accepted[i];
                    LevelMetrics metrics = candidate.Metrics;
                    float score = i == winnerIndex ? winner.Score : metrics.ComplexityScore(minRoute, maxRoute,
                        roomCount, maxPatrolDistance);
                    attempts.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "Seed {0}: {1} {2:F3} (soft {6:F2}), hiding {3}/{4}, LOS gap {5}.",
                        candidate.View.GeneratedSeed, i == winnerIndex ? "selected" : "valid", score,
                        metrics.LootCandidatesWithNearbyHidingSpotCount, metrics.LootCandidateCount,
                        metrics.HasRouteSampleOutsidePatrolLineOfSight ? "yes" : "no",
                        metrics.SoftConstraintScore));
                }
                report += "\n" + attempts.ToString().TrimEnd();
                art.DressSelected(winner.View);
                layout = winner;
                return true;
            }
            finally
            {
                foreach (ModularLayout candidate in accepted)
                    if (candidate != layout) candidate.Dispose();
            }
        }

        private bool TryPrepare(ModularHouseArt art, GridCell[] cells, int mask, int quota, out string reason)
        {
            HidingSpot[] dressedHiding = art.PrepareCollision(View);
            Physics.SyncTransforms();
            if (!TryBuildNavigation(mask, out reason)) return false;

            var points = new PlacementSearch(View, mask);
            if (!points.TryValidateGeometry(cells, out reason)) return false;
            List<HidingSpot> hiding = points.ValidateHiding(dressedHiding);
            if (hiding.Count == 0) return Fail("No reachable hiding approach with player clearance.", out reason);
            if (!points.TryPlace(quota, out reason)) return false;
            if (!LevelMetricsSampler.TryMeasure(cells.Length, mask, points.Exit, points.Loot, points.Patrol,
                points.HidingApproaches, out LevelMetrics metrics, out reason)) return false;

            Exit = points.Exit;
            Hiding = hiding.ToArray();
            Placements = points.Placements;
            Metrics = metrics;
            placementReport = points.Describe(dressedHiding.Length - hiding.Count);
            return true;
        }

        private bool TryBuildNavigation(int mask, out string reason)
        {
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(View.transform, mask, NavMeshCollectGeometry.PhysicsColliders, 0,
                new List<NavMeshBuildMarkup>(), sources);
            Bounds bounds = default;
            bool hasBounds = false;
            foreach (Collider collider in View.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger || (mask & (1 << collider.gameObject.layer)) == 0) continue;
                if (hasBounds) bounds.Encapsulate(collider.bounds);
                else { bounds = collider.bounds; hasBounds = true; }
            }
            if (!hasBounds || sources.Count == 0) return Fail("No navigation geometry found.", out reason);
            bounds.Expand(new Vector3(2f, 4f, 2f));
            // Match RuntimeNavigation's agent and voxel settings for the authored guards.
            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = AgentRadius;
            settings.agentHeight = AgentHeight;
            settings.agentClimb = .24f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = .09f;
            data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null) return Fail("Could not build candidate NavMesh.", out reason);
            handle = NavMesh.AddNavMeshData(data);
            if (!handle.valid) return Fail("Could not attach candidate NavMesh.", out reason);
            reason = null;
            return true;
        }

        private void Deactivate()
        {
            if (handle.valid) handle.Remove();
            handle = default;
            if (View != null) View.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            Deactivate();
            if (View != null) DestroyOwned(View.gameObject);
            if (data != null) DestroyOwned(data);
            data = null;
        }

        private static void DestroyOwned(Object owned)
        {
            if (Application.isPlaying) Object.Destroy(owned);
            else Object.DestroyImmediate(owned);
        }

        private static bool Fail(string message, out string reason)
        {
            reason = message;
            return false;
        }

        private sealed class PlacementSearch
        {
            private const int RequiredLoot = 5;
            private const int RequiredResources = 2;
            private readonly ModularGridView view;
            private readonly int mask;
            private readonly NavMeshPath path = new NavMeshPath();
            private readonly Vector3[] centers;
            private readonly int[] depths;
            private readonly int[] roomKinds;
            private readonly (int Index, int Tie)[] roomOrder;
            private readonly Vector3[] offsets = new Vector3[PlacementOffsets.Length];
            private readonly int[] counts = new int[4];
            private readonly int[] fallbackCounts = new int[4];
            private readonly int[] bestLoot = new int[ExpeditionRules.SlotCount];
            private string firstPlacementFailure;
            private int moved, omitted, fourSlotValue;

            internal Vector3 Exit { get; private set; }
            internal List<ModularPlacement> Placements { get; } = new List<ModularPlacement>();
            internal List<Vector3> Loot { get; } = new List<Vector3>();
            internal List<Vector3> Patrol { get; } = new List<Vector3>();
            internal List<Vector3> HidingApproaches { get; } = new List<Vector3>();

            internal PlacementSearch(ModularGridView view, int mask)
            {
                this.view = view;
                this.mask = mask;
                int count = view.Cells.Count;
                centers = new Vector3[count];
                depths = new int[count];
                roomKinds = new int[count];
                roomOrder = new (int, int)[count];
                var random = new System.Random(view.GeneratedSeed);
                for (int i = 0; i < count; i++)
                {
                    centers[i] = view.RoomCenter(i);
                    depths[i] = -1;
                    roomOrder[i] = (i, random.Next());
                }
                for (int i = 0; i < offsets.Length; i++) offsets[i] = view.transform.TransformVector(PlacementOffsets[i]);
                for (int i = offsets.Length - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    (offsets[i], offsets[j]) = (offsets[j], offsets[i]);
                }
            }

            internal bool TryValidateGeometry(GridCell[] cells, out string reason)
            {
                if (!TryStand(view.EntranceExitPosition, PlayerRadius, PlayerHeight, out Vector3 exit))
                    return Fail("Exit porch has no walkable player capsule at its center.", out reason);
                Exit = exit;
                if (!DoorConnects(0, 2)) return Fail("Entrance doorway is blocked.", out reason);

                var indices = new Dictionary<Vector2Int, int>(cells.Length);
                for (int i = 0; i < cells.Length; i++) indices.Add(new Vector2Int(cells[i].X, cells[i].Z), i);
                var queue = new int[cells.Length];
                int head = 0, tail = 1;
                depths[0] = 0;
                while (head < tail)
                {
                    int room = queue[head++];
                    if (!HasReachableFloor(room)) return Fail($"Room {room} has no reachable floor.", out reason);
                    GridCell cell = cells[room];
                    for (int direction = 0; direction < Directions.Length; direction++)
                    {
                        if ((cell.Openings & (1 << direction)) == 0) continue;
                        int neighbor = indices[new Vector2Int(cell.X, cell.Z) + Directions[direction]];
                        // Check every physical crossing once, including shortcuts not used by BFS.
                        if (room < neighbor && !DoorConnects(room, direction))
                            return Fail($"Door between rooms {room} and {neighbor} is blocked.", out reason);
                        if (depths[neighbor] >= 0) continue;
                        depths[neighbor] = depths[room] + 1;
                        queue[tail++] = neighbor;
                    }
                }
                if (tail != cells.Length) return Fail("House has disconnected rooms.", out reason);
                if (!DoorConnects(view.AnnexRoom, view.AnnexWall)) return Fail("Annex doorway is blocked.", out reason);
                if (!TryStand(view.Annex.TransformPoint(ModularAnnex.RoomCenter), AgentRadius, AgentHeight,
                    out Vector3 annexFloor) || !Reachable(annexFloor))
                    return Fail("Upstairs annex is not reachable over the stairs.", out reason);
                Array.Sort(roomOrder, (a, b) =>
                {
                    int byDepth = depths[b.Index].CompareTo(depths[a.Index]);
                    if (byDepth != 0) return byDepth;
                    int byTie = a.Tie.CompareTo(b.Tie);
                    return byTie != 0 ? byTie : a.Index.CompareTo(b.Index);
                });
                reason = null;
                return true;
            }

            private bool DoorConnects(int room, int direction)
            {
                Vector3 middle = view.transform.TransformPoint(view.Door(room, direction).Center);
                Vector3 side = view.transform.TransformDirection((direction & 1) == 0 ? Vector3.forward : Vector3.right) * .65f;
                return TryStand(middle, AgentRadius, AgentHeight, out _) &&
                    TryGround(middle - side, out Vector3 entry) && TryGround(middle + side, out Vector3 exit) &&
                    !NavMesh.Raycast(entry, exit, out _, NavMesh.AllAreas) && Reachable(entry);
            }

            private bool HasReachableFloor(int room)
            {
                if (TryStand(centers[room], PlayerRadius, PlayerHeight, out Vector3 center) && Reachable(center))
                    return true;
                foreach (Vector3 offset in offsets)
                    if (offset != Vector3.zero && TryStand(centers[room] + offset, PlayerRadius, PlayerHeight,
                        out Vector3 ground) && Reachable(ground)) return true;
                return false;
            }

            internal List<HidingSpot> ValidateHiding(HidingSpot[] dressed)
            {
                var valid = new List<HidingSpot>(dressed.Length);
                foreach (HidingSpot spot in dressed)
                {
                    if (spot == null || !spot.isActiveAndEnabled) continue;
                    if (!TryStand(spot.Approach, PlayerRadius, PlayerHeight, out Vector3 ground) || !Reachable(ground))
                    {
                        spot.enabled = false;
                        continue;
                    }
                    if (spot.inspectionPoint != null) spot.inspectionPoint.position = ground;
                    valid.Add(spot);
                    HidingApproaches.Add(ground);
                }
                return valid;
            }

            internal bool TryPlace(int quota, out string reason)
            {
                IReadOnlyList<GridSpawnPoint> planned = view.SpawnPoints;
                int battery = -1;
                for (int i = 0; i < planned.Count; i++)
                {
                    GridSpawnPoint point = planned[i];
                    if (point.Kind != GridSpawnKind.Resource || point.RoomDepth != 1 ||
                        !TryAdd(point.Kind, point.RoomIndex, view.SpawnPosition(point), out _)) continue;
                    battery = i;
                    break;
                }
                if (battery < 0 && !TryFallback(GridSpawnKind.Resource, 1, 1) &&
                    !TryFallback(GridSpawnKind.Resource, 0, 0))
                    return Fail("No reachable battery near entrance.", out reason);

                int patrolIndex = 0;
                for (; patrolIndex < planned.Count; patrolIndex++)
                    if (planned[patrolIndex].Kind == GridSpawnKind.Patrol && TryPlanned(planned[patrolIndex])) break;
                if (Patrol.Count == 0 && !TryFallback(GridSpawnKind.Patrol, SafeZoneDepth + 1))
                    return Fail("No reachable patrol waypoint outside entry safe zone.", out reason);

                for (int i = 0; i < planned.Count; i++)
                    if (i != battery && planned[i].Kind != GridSpawnKind.Patrol) TryPlanned(planned[i]);
                if (counts[(int)GridSpawnKind.Enemy] == 0 && !TryFallback(GridSpawnKind.Enemy, SafeZoneDepth + 1))
                    return Fail("No reachable enemy spawn outside entry safe zone.", out reason);

                while (Loot.Count < RequiredLoot || fourSlotValue < quota)
                    if (!TryFallback(GridSpawnKind.Loot, 1) && !TryFallback(GridSpawnKind.Loot, 1, unusedRoom: false))
                        return Fail($"Cannot place quota loot: {Loot.Count}/{RequiredLoot} items, best four {fourSlotValue}/{quota}.", out reason);
                while (counts[(int)GridSpawnKind.Resource] < RequiredResources)
                    if (!TryFallback(GridSpawnKind.Resource, 1) && !TryFallback(GridSpawnKind.Resource, 1, unusedRoom: false))
                        return Fail("Could not place a second reachable resource.", out reason);

                if (counts[(int)GridSpawnKind.Enemy] < 2 && !TryFallback(GridSpawnKind.Enemy, SafeZoneDepth + 1))
                    TryFallback(GridSpawnKind.Enemy, SafeZoneDepth + 1, unusedRoom: false);
                for (int i = patrolIndex + 1; i < planned.Count; i++)
                    if (planned[i].Kind == GridSpawnKind.Patrol) TryPlanned(planned[i]);
                if (Patrol.Count == 1) TryFallback(GridSpawnKind.Patrol, SafeZoneDepth + 1);
                if (!TryAdd(GridSpawnKind.Loot, view.AnnexRoom,
                    view.Annex.TransformPoint(ModularAnnex.LootPoint), out string annexFailure))
                    return Fail("Cannot place the upper annex relic: " + annexFailure, out reason);
                reason = null;
                return true;
            }

            private bool TryPlanned(GridSpawnPoint point)
            {
                if (TryAdd(point.Kind, point.RoomIndex, view.SpawnPosition(point), out string failure)) return true;
                firstPlacementFailure ??= $"{point.Kind} in room {point.RoomIndex}: {failure}";
                if (!TryRoom(point.Kind, point.RoomIndex)) { omitted++; return false; }
                moved++;
                return true;
            }

            private bool TryFallback(GridSpawnKind kind, int minDepth, int maxDepth = int.MaxValue, bool unusedRoom = true)
            {
                int bit = 1 << (int)kind;
                foreach (var (room, _) in roomOrder)
                {
                    int depth = depths[room];
                    if (depth < minDepth || depth > maxDepth || (unusedRoom && (roomKinds[room] & bit) != 0)) continue;
                    if (kind == GridSpawnKind.Loot && Loot.Count >= RequiredLoot &&
                        ExpeditionRules.LootValue(depth) <= bestLoot[bestLoot.Length - 1]) continue;
                    if (!TryRoom(kind, room)) continue;
                    fallbackCounts[(int)kind]++;
                    return true;
                }
                return false;
            }

            private bool TryRoom(GridSpawnKind kind, int room)
            {
                foreach (Vector3 offset in offsets)
                    if (TryAdd(kind, room, centers[room] + offset, out _)) return true;
                return false;
            }

            private bool TryAdd(GridSpawnKind kind, int room, Vector3 requested, out string reason)
            {
                reason = null;
                bool threat = kind == GridSpawnKind.Enemy || kind == GridSpawnKind.Patrol;
                int depth = depths[room];
                if (threat && depth <= SafeZoneDepth) return Fail("in entry safe zone", out reason);
                if (!TryGround(requested, out Vector3 position)) return Fail("off navigable floor", out reason);
                float exitSpacing = kind == GridSpawnKind.Enemy ? EnemyToExitDistance :
                    threat ? ModularGridView.CellSize : 1.4f;
                if (Near(position, Exit, exitSpacing)) return Fail("too close to exit", out reason);
                if (!CapsuleClear(position, threat ? AgentRadius : PlayerRadius, threat ? AgentHeight : PlayerHeight) ||
                    (!threat && Physics.CheckSphere(position + Vector3.up * (ItemClearance + .03f), ItemClearance,
                        mask, QueryTriggerInteraction.Ignore))) return Fail("obstructed by geometry", out reason);
                if (kind == GridSpawnKind.Enemy && !Physics.Linecast(Exit + Vector3.up * 1.45f,
                    position + Vector3.up * 1.2f, mask, QueryTriggerInteraction.Ignore))
                    return Fail("visible from the exit", out reason);
                foreach (Vector3 hiding in HidingApproaches)
                    if (Near(position, hiding, .9f)) return Fail("too close to a hiding approach", out reason);
                foreach (ModularPlacement other in Placements)
                {
                    bool itemPatrolPair = (kind == GridSpawnKind.Patrol && IsItem(other.Kind)) ||
                        (other.Kind == GridSpawnKind.Patrol && IsItem(kind));
                    bool enemyPair = kind == GridSpawnKind.Enemy && other.Kind == GridSpawnKind.Enemy;
                    float spacing = itemPatrolPair ? ItemToPatrolDistance : enemyPair ? EnemyToEnemyDistance : 1.25f;
                    if (Near(position, other.Position, spacing))
                        return Fail(itemPatrolPair ? "within 4 m of item/patrol" :
                            enemyPair ? "too close to another enemy spawn" : "overlaps another placement", out reason);
                }
                if (!Reachable(position)) return Fail("unreachable from exit", out reason);

                Placements.Add(new ModularPlacement(kind, position, depth));
                counts[(int)kind]++;
                roomKinds[room] |= 1 << (int)kind;
                if (kind == GridSpawnKind.Patrol) Patrol.Add(position);
                else if (kind == GridSpawnKind.Loot)
                {
                    Loot.Add(position);
                    int value = ExpeditionRules.LootValue(depth);
                    int last = bestLoot.Length - 1;
                    if (value > bestLoot[last])
                    {
                        fourSlotValue += value - bestLoot[last];
                        while (last > 0 && value > bestLoot[last - 1])
                        {
                            bestLoot[last] = bestLoot[last - 1];
                            last--;
                        }
                        bestLoot[last] = value;
                    }
                }
                return true;
            }

            private bool TryStand(Vector3 requested, float radius, float height, out Vector3 ground) =>
                TryGround(requested, out ground) && CapsuleClear(ground, radius, height);

            private bool TryGround(Vector3 requested, out Vector3 ground)
            {
                ground = default;
                if (!NavMesh.SamplePosition(requested, out NavMeshHit hit, .4f, NavMesh.AllAreas) ||
                    Mathf.Abs(hit.position.y - requested.y) > .25f || !Near(hit.position, requested, .2f) ||
                    !Physics.Raycast(hit.position + Vector3.up * .18f, Vector3.down, .38f, mask,
                        QueryTriggerInteraction.Ignore)) return false;
                ground = hit.position;
                return true;
            }

            private bool CapsuleClear(Vector3 ground, float radius, float height)
            {
                Vector3 foot = ground + Vector3.up * .03f;
                return !Physics.CheckCapsule(foot + Vector3.up * radius, foot + Vector3.up * (height - radius),
                    radius, mask, QueryTriggerInteraction.Ignore);
            }

            private bool Reachable(Vector3 target) => NavMesh.CalculatePath(Exit, target, NavMesh.AllAreas, path) &&
                path.status == NavMeshPathStatus.PathComplete;

            private static bool IsItem(GridSpawnKind kind) =>
                kind == GridSpawnKind.Loot || kind == GridSpawnKind.Resource;

            private static bool Near(Vector3 a, Vector3 b, float distance)
            {
                float x = a.x - b.x, z = a.z - b.z;
                return x * x + z * z < distance * distance;
            }

            internal string Describe(int disabledHiding) =>
                $"Loot {Loot.Count} | Resources {counts[(int)GridSpawnKind.Resource]} | " +
                $"Enemy spawns {counts[(int)GridSpawnKind.Enemy]} | Patrol {Patrol.Count} | Best four ${fourSlotValue}\n" +
                $"repaired: {moved} relocated, {omitted} omitted, {disabledHiding} hiding disabled; " +
                $"added L/R/E/P {fallbackCounts[0]}/{fallbackCounts[1]}/{fallbackCounts[3]}/{fallbackCounts[2]}" +
                (firstPlacementFailure == null ? "." : $". First invalid point: {firstPlacementFailure}.");
        }
    }
}
