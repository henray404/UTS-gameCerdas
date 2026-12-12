using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace SneakHouse.Pcg
{
    public sealed class WorldResourcePickup : MonoBehaviour
    {
        public ResourceKind Kind;
        public string Label;
        public bool Collected { get; private set; }

        public bool Collect(GameSession game)
        {
            if (Collected || game == null || game.Phase != GameSession.ScreenState.Playing) return false;
            PlayerPerformanceTracker tracker = game.PerformanceTracker;
            if (Kind == ResourceKind.Battery)
            {
                if (tracker != null && tracker.FlashlightCharge >= .995f)
                {
                    game.Notify("Battery already full.");
                    return false;
                }
                tracker?.RestoreBattery(.60f);
                game.Telemetry?.LogEvent("BatteryUsed", transform.position, Label);
                game.Notify("Flashlight recharged.");
            }
            else if (Kind == ResourceKind.SanityPills)
            {
                if (tracker != null && tracker.Sanity >= .995f)
                {
                    game.Notify("Sanity already full.");
                    return false;
                }
                tracker?.RestoreSanity(.45f);
                game.Telemetry?.LogEvent("PillsUsed", transform.position, Label);
                game.Notify("Sanity restored.");
            }
            else
            {
                PlayerDistraction dist = game.player != null ? game.player.Distractions : null;
                if (dist == null) return false;
                dist.SetStartingCans(dist.Remaining + 1);
                game.Telemetry?.LogEvent("ResourceCanTaken", transform.position, Label);
                game.Notify("Picked up spare can.");
            }
            Collected = true;
            gameObject.SetActive(false);
            return true;
        }
    }

    // Procedural resource spawner with NavMesh/Physics validation, repair relaxation, safe-zone tracking, and Gizmos (P9.2, P10.2, P10.3).
    [DisallowMultipleComponent]
    public sealed class ResourceSpawner : MonoBehaviour
    {
        private const int ArchitectureMask = 1 << 8;
        private const float ItemCheckRadius = .32f;

        private readonly List<ResourcePlacementDecision> decisions = new List<ResourcePlacementDecision>();
        private readonly List<string> repairLogs = new List<string>();
        private readonly List<WorldResourcePickup> spawnedWorldPickups = new List<WorldResourcePickup>();
        private Vector3 safeZoneCenter;
        private float safeZoneRadius = 6f;

        public IReadOnlyList<ResourcePlacementDecision> Decisions => decisions;
        public IReadOnlyList<string> RepairLogs => repairLogs;
        public int AcceptedCount { get; private set; }
        public int RejectedCount { get; private set; }

        public void ClearSpawned()
        {
            decisions.Clear();
            repairLogs.Clear();
            AcceptedCount = 0;
            RejectedCount = 0;
            for (int i = 0; i < spawnedWorldPickups.Count; i++)
                if (spawnedWorldPickups[i] != null) Destroy(spawnedWorldPickups[i].gameObject);
            spawnedWorldPickups.Clear();
        }

        public void SpawnForCampaign(GameSession game, DifficultyProfile profile)
        {
            ClearSpawned();
            if (game == null || game.player == null) return;
            safeZoneCenter = game.player.transform.position;
            safeZoneRadius = 5f;

            var candidates = new List<ResourcePoint>();
            InteriorLayout interior = game.GetComponent<InteriorLayout>();
            Vector3 entranceNear = safeZoneCenter + game.player.transform.forward * 2.2f;
            TrySampleValidCandidate(entranceNear, candidates, null);
            if (interior != null && interior.rooms != null)
            {
                for (int i = 0; i < interior.rooms.Length; i++)
                {
                    Vector3 approach = interior.Approach(i);
                    TrySampleValidCandidate(approach + new Vector3(1.1f, 0f, 0f), candidates, null);
                    TrySampleValidCandidate(approach + new Vector3(-1.1f, 0f, 0f), candidates, null);
                    TrySampleValidCandidate(approach + new Vector3(0f, 0f, 1.1f), candidates, null);
                    TrySampleValidCandidate(approach + new Vector3(0f, 0f, -1.1f), candidates, null);
                }
            }

            var patrols = CollectPatrolPoints(game);
            var hides = CollectHidingPoints(game);
            ResourceSpawnRules.ComputeTargetCounts(profile, 1, 1, 0, out int batteries, out int pills, out int extraCans);
            var requests = BuildRequestList(batteries, pills, extraCans);
            float minPatrol = profile != null ? profile.ResourceMinPatrolDistance : 3.5f;

            List<ResourcePlacementDecision> plan = ResourceSpawnRules.Plan(candidates, patrols, hides, requests, minPatrol, repairLogs);
            decisions.AddRange(plan);

            ModularHouseArt art = ModularHouseArt.Load();
            for (int i = 0; i < plan.Count; i++)
            {
                ResourcePlacementDecision d = plan[i];
                if (!d.Accepted) { RejectedCount++; continue; }
                AcceptedCount++;
                SpawnVisualPickup(d.Kind, new Vector3(d.X, d.Y, d.Z), art);
            }
        }

        internal void RecordExpeditionPlacements(ModularLayout layout, DifficultyProfile profile,
            List<ModularPickup> pickups, ModularHouseArt art, Transform parent)
        {
            ClearSpawned();
            if (layout == null) return;
            safeZoneCenter = layout.Exit;
            safeZoneRadius = 6f;

            var already = new List<ResourcePoint>();
            var candidates = new List<ResourcePoint>();
            var patrols = new List<ResourcePoint>();
            var hides = new List<ResourcePoint>();

            if (layout.Hiding != null)
                for (int i = 0; i < layout.Hiding.Length; i++)
                    if (layout.Hiding[i] != null)
                    {
                        Vector3 a = layout.Hiding[i].Approach;
                        hides.Add(new ResourcePoint(a.x, a.y, a.z));
                    }

            foreach (ModularPlacement p in layout.Placements)
            {
                if (p.Kind == GridSpawnKind.Patrol)
                    patrols.Add(new ResourcePoint(p.Position.x, p.Position.y, p.Position.z));
                else if (p.Kind == GridSpawnKind.Loot)
                    already.Add(new ResourcePoint(p.Position.x, p.Position.y, p.Position.z));
                else if (p.Kind == GridSpawnKind.Resource)
                {
                    already.Add(new ResourcePoint(p.Position.x, p.Position.y, p.Position.z));
                    var kind = AcceptedCount % 2 == 0 ? ResourceKind.Battery : ResourceKind.SanityPills;
                    decisions.Add(new ResourcePlacementDecision(kind, p.Position.x, p.Position.y, p.Position.z,
                        true, false, "base expedition resource"));
                    AcceptedCount++;
                }
            }


            ResourceSpawnRules.ComputeTargetCounts(profile, 1, 1, 0, out int targetBat, out int targetPills, out _);
            int missingBatteries = Math.Max(0, targetBat - (AcceptedCount + 1) / 2);
            int missingPills = Math.Max(0, targetPills - AcceptedCount / 2);
            if (missingBatteries + missingPills > 0)
            {
                for (int i = 0; i < layout.View.Cells.Count; i++)
                {
                    Vector3 center = layout.View.RoomCenter(i);
                    TrySampleValidCandidate(center + new Vector3(1.2f, 0f, 1.2f), candidates, already);
                    TrySampleValidCandidate(center + new Vector3(-1.2f, 0f, -1.2f), candidates, already);
                }
                var reqs = BuildRequestList(missingBatteries, missingPills, 0);
                float minPatrol = profile != null ? profile.ResourceMinPatrolDistance : 4f;
                List<ResourcePlacementDecision> plan = ResourceSpawnRules.Plan(candidates, patrols, hides, reqs, minPatrol, repairLogs);
                foreach (ResourcePlacementDecision d in plan)
                {
                    decisions.Add(d);
                    if (!d.Accepted) { RejectedCount++; continue; }
                    AcceptedCount++;
                    if (pickups != null && art != null && parent != null)
                    {
                        EstatePickup kind = d.Kind == ResourceKind.Battery ? EstatePickup.Battery : EstatePickup.Pills;
                        pickups.Add(new ModularPickup(kind, 0, parent, new Vector3(d.X, d.Y, d.Z), art));
                    }
                }
            }
        }

        public string FormatReport()
        {
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "ResourceSpawner: {0} placed, {1} rejected", AcceptedCount, RejectedCount);
            for (int i = 0; i < repairLogs.Count; i++)
                sb.Append('\n').Append(repairLogs[i]);
            return sb.ToString();
        }

        private void TrySampleValidCandidate(Vector3 requested, List<ResourcePoint> candidates, List<ResourcePoint> exclude)
        {
            if (!NavMesh.SamplePosition(requested, out NavMeshHit hit, .75f, NavMesh.AllAreas))
            {
                decisions.Add(new ResourcePlacementDecision(ResourceKind.Battery, requested.x, requested.y, requested.z,
                    false, false, "off NavMesh"));
                RejectedCount++;
                return;
            }
            if (Physics.CheckSphere(hit.position + Vector3.up * (ItemCheckRadius + .04f), ItemCheckRadius,
                ArchitectureMask, QueryTriggerInteraction.Ignore))
            {
                decisions.Add(new ResourcePlacementDecision(ResourceKind.Battery, hit.position.x, hit.position.y, hit.position.z,
                    false, false, "CheckSphere blocked"));
                RejectedCount++;
                return;
            }
            if (exclude != null)
            {
                for (int i = 0; i < exclude.Count; i++)
                {
                    float dx = exclude[i].X - hit.position.x;
                    float dz = exclude[i].Z - hit.position.z;
                    if (dx * dx + dz * dz < ResourceSpawnRules.DefaultItemSpacing * ResourceSpawnRules.DefaultItemSpacing)
                        return;
                }
            }
            candidates.Add(new ResourcePoint(hit.position.x, hit.position.y, hit.position.z));
        }

        private void SpawnVisualPickup(ResourceKind kind, Vector3 position, ModularHouseArt art)
        {
            string label = kind == ResourceKind.Battery ? "Spare Battery"
                : kind == ResourceKind.SanityPills ? "Sanity Pills" : "Spare Can";
            var go = new GameObject("Resource / " + label);
            go.transform.SetParent(transform, false);
            go.transform.position = position;
            if (art != null)
            {
                EstatePickup itemKind = kind == ResourceKind.Battery ? EstatePickup.Battery :
                    kind == ResourceKind.SanityPills ? EstatePickup.Pills : EstatePickup.Can;
                art.DressPickup(itemKind, go.transform);
            }
            else
            {
                GameObject vis = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(vis.GetComponent<Collider>());
                vis.transform.SetParent(go.transform, false);
                vis.transform.localPosition = Vector3.up * .15f;
                vis.transform.localScale = new Vector3(.2f, .15f, .2f);
            }
            var pickup = go.AddComponent<WorldResourcePickup>();
            pickup.Kind = kind;
            pickup.Label = label;
            spawnedWorldPickups.Add(pickup);
        }

        private static List<ResourceKind> BuildRequestList(int batteries, int pills, int cans)
        {
            var list = new List<ResourceKind>();
            for (int i = 0; i < batteries; i++) list.Add(ResourceKind.Battery);
            for (int i = 0; i < pills; i++) list.Add(ResourceKind.SanityPills);
            for (int i = 0; i < cans; i++) list.Add(ResourceKind.DistractionCan);
            return list;
        }

        private static List<ResourcePoint> CollectPatrolPoints(GameSession game)
        {
            var points = new List<ResourcePoint>();
            foreach (GuardBrain g in game.guards)
            {
                if (g == null || !g.isActiveAndEnabled || g.patrol == null) continue;
                foreach (Transform t in g.patrol)
                    if (t != null) points.Add(new ResourcePoint(t.position.x, t.position.y, t.position.z));
            }
            return points;
        }

        private static List<ResourcePoint> CollectHidingPoints(GameSession game)
        {
            var points = new List<ResourcePoint>();
            if (game.player != null && game.player.Hiding != null && game.player.Hiding.spots != null)
            {
                foreach (HidingSpot spot in game.player.Hiding.spots)
                    if (spot != null && spot.isActiveAndEnabled)
                        points.Add(new ResourcePoint(spot.Approach.x, spot.Approach.y, spot.Approach.z));
            }
            return points;
        }

        private void OnDrawGizmos()
        {
            if (GameSession.Instance == null || !GameSession.Instance.DebugMode) return;
            DrawSpawnGizmos();
        }

        private void OnDrawGizmosSelected() => DrawSpawnGizmos();

        private void DrawSpawnGizmos()
        {
            Gizmos.color = new Color(.2f, .6f, 1f, .45f);
            Gizmos.DrawWireSphere(safeZoneCenter, safeZoneRadius);

            for (int i = 0; i < decisions.Count; i++)
            {
                ResourcePlacementDecision d = decisions[i];
                Vector3 pos = new Vector3(d.X, d.Y + .25f, d.Z);
                if (d.Accepted)
                {
                    Gizmos.color = d.Repaired ? new Color(1f, .78f, .18f) : new Color(.25f, .95f, .45f);
                    Gizmos.DrawSphere(pos, .22f);
                }
                else
                {
                    Gizmos.color = new Color(.95f, .22f, .18f, .85f);
                    Gizmos.DrawWireSphere(pos, .24f);
                }
#if UNITY_EDITOR
                UnityEditor.Handles.Label(pos + Vector3.up * .28f,
                    d.Accepted ? d.Kind + (d.Repaired ? " (repaired)" : "") : "X: " + d.Reason);
#endif
            }
        }
    }
}
