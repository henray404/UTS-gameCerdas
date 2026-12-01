using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SneakHouse.Pcg;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SneakHouse.EditorTools
{
    // Generates real Unity NavMesh metric reports for 27 layouts x 4 houses (P10.4),
    // 20 modular expedition seeds at Low vs High D (P10.4/10.5), and 100-seed weighted frequency tables (P9.3).
    public static class LevelMetricsReportBuilder
    {
        private const string ScenePath = "Assets/SneakHouse/Scenes/PrototypeHouse.unity";
        private const string ReportDir = "Tests/reports";

        [MenuItem("Sneak House/PCG/Export 27x4 and Modular Metrics")]
        public static void RunBatch()
        {
            Directory.CreateDirectory(ReportDir);
            ExportWeightedFrequency100Seeds();
            ExportModularMetrics();
            ExportCampaign27x4();
            Debug.Log("PCG_METRICS_REPORTS_DONE: exported CSV tables to " + ReportDir);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static void ExportWeightedFrequency100Seeds()
        {
            var roleCounts = new int[4];
            var lootCounts = new int[5];
            var monsterCounts = new int[5];
            float[] lootWeights = { 1.25f, 1.15f, 1.0f, .85f, .75f };
            float[] monsterWeights = { 1.4f, 1.2f, 1.0f, .9f, .7f };

            for (int seed = 0; seed < 100; seed++)
            {
                GridCell[] cells = ModularGrid.Generate(seed, 12);
                for (int i = 1; i < cells.Length; i++) roleCounts[(int)cells[i].Role]++;
                var lootRng = new System.Random(seed ^ 0x4C007);
                for (int k = 0; k < 5; k++) lootCounts[WeightedPicker.Select(lootWeights, lootRng)]++;
                var monRng = new System.Random(seed ^ 0x18CA1);
                for (int m = 0; m < 2; m++) monsterCounts[WeightedPicker.Select(monsterWeights, monRng)]++;
            }

            var sb = new StringBuilder();
            sb.AppendLine("category,item,weight,count_100_seeds");
            string[] roleNames = { "Standard", "LootCache", "ResourceCache", "EnemyNest" };
            for (int i = 0; i < 4; i++) sb.AppendLine($"RoomRole,{roleNames[i]},1.0,{roleCounts[i]}");
            string[] lootNames = { "Cursed Drive", "Grave Watch", "Ghost Console", "Mourning Mask", "Burial Vase" };
            for (int i = 0; i < 5; i++) sb.AppendLine($"LootKind,{lootNames[i]},{lootWeights[i].ToString("F2", CultureInfo.InvariantCulture)},{lootCounts[i]}");
            string[] monNames = { "The Warden", "The Hare", "The Glutton", "The Crawler", "The Hollow Man" };
            for (int i = 0; i < 5; i++) sb.AppendLine($"Monster,{monNames[i]},{monsterWeights[i].ToString("F2", CultureInfo.InvariantCulture)},{monsterCounts[i]}");
            File.WriteAllText(Path.Combine(ReportDir, "weighted-frequency-100seeds.csv"), sb.ToString());
        }

        private static void ExportModularMetrics()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);
            ModularHouseArt art = ModularHouseArt.Load();
            if (art == null) throw new InvalidOperationException("ModularHouseArt missing.");
            var host = new GameObject("Metrics Host");
            SceneManager.MoveGameObjectToScene(host, scene);

            var sb = new StringBuilder();
            sb.AppendLine("seed,target_d,selected_seed,topology,route_L,patrol_coverage_C,hiding_H,patrol_gap_T,soft_score,complexity_score");
            float[] targets = { .15f, .85f };
            for (int seed = 100; seed < 120; seed++)
            {
                for (int t = 0; t < targets.Length; t++)
                {
                    if (ModularLayout.TryGenerate(host.transform, art, seed, 12, targets[t], 96, null,
                        out ModularLayout layout, out _))
                    {
                        LevelMetrics m = layout.Metrics;
                        sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                            "{0},{1:F2},{2},{3},{4:F2},{5:F4},{6},{7:F2},{8:F4},{9:F4}",
                            seed, targets[t], layout.View.GeneratedSeed, layout.Topology.Replace(',', '|'),
                            m.RouteLength, m.PatrolCoverage, m.NearbyHidingSpots, m.ClosestPatrolDistance,
                            m.SoftConstraintScore, layout.Score));
                        layout.Dispose();
                    }
                }
            }
            Object.DestroyImmediate(host);
            File.WriteAllText(Path.Combine(ReportDir, "modular-seed-metrics.csv"), sb.ToString());
        }

        private static void ExportCampaign27x4()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameSession game = Object.FindFirstObjectByType<GameSession>();
            if (game == null) throw new InvalidOperationException("PrototypeHouse scene missing GameSession.");
            HouseShell shell = game.GetComponent<HouseShell>();
            InteriorLayout interior = game.GetComponent<InteriorLayout>();
            RuntimeNavigation nav = game.GetComponent<RuntimeNavigation>();
            GuardEncounter encounter = game.GetComponent<GuardEncounter>();
            ExtractionZone exitZone = Object.FindFirstObjectByType<ExtractionZone>();

            // Capture original geometry state just like HouseShell.Awake does.
            Transform geometry = nav.geometry;
            var originals = new List<(Transform node, Vector3 pos, Quaternion rot, Vector3 scale, bool active)>();
            foreach (Transform child in geometry)
            {
                if (child.name.StartsWith("Back /") || child.name == "Courtyard ground" || child.name == "Garden north" ||
                    child.name == "West border" || child.name == "East border")
                    originals.Add((child, child.position, child.rotation, child.localScale, child.gameObject.activeSelf));
                if (child.name == "EXTERIOR / Living garden")
                    foreach (Transform item in child)
                        originals.Add((item, item.position, item.rotation, item.localScale, item.gameObject.activeSelf));
            }
            var origRoutes = new Vector3[encounter.zones.Length][];
            for (int i = 0; i < origRoutes.Length; i++)
            {
                origRoutes[i] = new Vector3[encounter.zones[i].route.Length];
                for (int j = 0; j < origRoutes[i].Length; j++) origRoutes[i][j] = encounter.zones[i].route[j].position;
            }

            var sb = new StringBuilder();
            sb.AppendLine("shell_index,shell_name,v0,v1,v2,usable_area,route_L,patrol_coverage_C,hiding_H,patrol_gap_T,soft_score,complexity_score,valid");

            int[] levelPerShell = { 3, 4, 5, 6 };
            for (int sIdx = 0; sIdx < shell.variants.Length; sIdx++)
            {
                HouseShellVariant prefab = shell.variants[sIdx];
                foreach (var o in originals)
                {
                    o.node.SetPositionAndRotation(o.pos, o.rot);
                    o.node.localScale = o.scale;
                    o.node.gameObject.SetActive(o.active);
                }
                if (shell.Current != null) { Object.DestroyImmediate(shell.Current.gameObject); }
                HouseShellVariant currentShell = Object.Instantiate(prefab, geometry, false);
                currentShell.name = "HOUSE / " + currentShell.label;
                bool expanded = currentShell.officeWing;
                if (expanded)
                {
                    foreach (var o in originals)
                    {
                        if (o.node.name.StartsWith("Back /")) o.node.gameObject.SetActive(false);
                        else if (o.node.name == "Courtyard ground" || o.node.name == "Neighborhood verge" ||
                            o.node.name == "West border" || o.node.name == "East border")
                        { o.node.position += Vector3.forward * 6; o.node.localScale += Vector3.forward * 12; }
                        else if (o.node.name == "Garden north" || (o.pos.z > 6 && !(Mathf.Abs(o.pos.x) > 11 && o.pos.z < 7)))
                            o.node.position += Vector3.forward * 12;
                    }
                }
                typeof(HouseShell).GetProperty("Current")?.SetValue(shell, currentShell);
                typeof(HouseShell).GetProperty("VariantIndex")?.SetValue(shell, sIdx);
                nav.bounds = expanded
                    ? new Bounds(new Vector3(0, currentShell.upperHeight > 0 ? 3 : 1, 6), new Vector3(24, currentShell.upperHeight > 0 ? 14 : 7, 30))
                    : new Bounds(new Vector3(0, 1, 0), new Vector3(24, 7, 18));

                for (int i = 0; i < origRoutes.Length; i++)
                    for (int j = 0; j < origRoutes[i].Length; j++)
                        encounter.zones[i].route[j].position = shell.PlaceRoomPoint(i, origRoutes[i][j]);

                CampaignLevel lvl = CampaignLevels.Get(levelPerShell[sIdx]);
                for (int v0 = 0; v0 < 3; v0++)
                    for (int v1 = 0; v1 < 3; v1++)
                        for (int v2 = 0; v2 < 3; v2++)
                        {
                            ClearChildrenRooms(interior);
                            int[] combo = { v0, v1, v2 };
                            for (int r = 0; r < interior.rooms.Length; r++)
                            {
                                RoomLayoutVariant room = Object.Instantiate(interior.rooms[r].variants[combo[r]], geometry, false);
                                room.name = "INTERIOR_PROBE_" + r;
                                shell.PlaceRoom(r, room.transform);
                                interior.rooms[r].target.transform.SetPositionAndRotation(room.targetSocket.position, room.targetSocket.rotation);
                                if (room.hidingAnchor != null)
                                {
                                    interior.deskHiding.transform.SetPositionAndRotation(room.hidingAnchor.position, room.hidingAnchor.rotation);
                                    interior.deskHiding.anchor.position = room.hidingAnchor.position;
                                    interior.deskHiding.inspectionPoint.position = room.hidingApproach.position;
                                }
                                if (interior.CurrentRooms == null || interior.CurrentRooms.Length != interior.rooms.Length)
                                    typeof(InteriorLayout).GetProperty("CurrentRooms")?.SetValue(interior, new RoomLayoutVariant[interior.rooms.Length]);
                                interior.CurrentRooms[r] = room;
                            }
                            Physics.SyncTransforms();
                            NavMeshData data = BuildEditorNavMesh(geometry, nav.bounds);
                            NavMeshDataInstance handle = data != null ? NavMesh.AddNavMeshData(data) : default;
                            bool valid = false;
                            LevelMetrics metrics = default;
                            float complexity = 0f;
                            float area = MeasureArea(currentShell);
                            if (handle.valid)
                            {
                                var loot = new List<Vector3>();
                                foreach (int idx in lvl.TargetIndices)
                                {
                                    int roomIdx = Array.FindIndex(interior.rooms, cand => cand.target == game.targets[idx]);
                                    if (roomIdx >= 0 && NavMesh.SamplePosition(interior.CurrentRooms[roomIdx].targetApproach.position, out NavMeshHit hit, .6f, NavMesh.AllAreas))
                                        loot.Add(hit.position);
                                }
                                var patrols = new List<Vector3>();
                                for (int g = 0; g < lvl.Guards && g < encounter.zones.Length; g++)
                                    foreach (Transform pt in encounter.zones[g].route)
                                        if (pt != null && NavMesh.SamplePosition(pt.position, out NavMeshHit hit, .6f, NavMesh.AllAreas))
                                            patrols.Add(hit.position);
                                var hides = new List<Vector3>();
                                foreach (HidingSpot spot in Object.FindObjectsByType<HidingSpot>(FindObjectsSortMode.None))
                                    if (spot != null && NavMesh.SamplePosition(spot.Approach, out NavMeshHit hit, .6f, NavMesh.AllAreas))
                                        hides.Add(hit.position);
                                Vector3 exitPos = exitZone != null ? exitZone.transform.position : game.player.transform.position;
                                if (NavMesh.SamplePosition(exitPos, out NavMeshHit exitHit, 1f, NavMesh.AllAreas) &&
                                    LevelMetricsSampler.TryMeasure(3, 1 << 8, exitHit.position, loot, patrols, hides, out metrics, out _))
                                {
                                    valid = true;
                                    complexity = metrics.ComplexityScore(8f, 85f, 4, 12f);
                                }
                            }
                            if (handle.valid) handle.Remove();
                            if (data != null) Object.DestroyImmediate(data);
                            ClearChildrenRooms(interior);
                            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                                "{0},{1},{2},{3},{4},{5:F2},{6:F2},{7:F4},{8},{9:F2},{10:F4},{11:F4},{12}",
                                sIdx, currentShell.label, v0, v1, v2, area,
                                metrics.RouteLength, metrics.PatrolCoverage, metrics.NearbyHidingSpots,
                                metrics.ClosestPatrolDistance, metrics.SoftConstraintScore, complexity, valid));
                        }
                Object.DestroyImmediate(currentShell.gameObject);
            }
            File.WriteAllText(Path.Combine(ReportDir, "level-metrics-27x4.csv"), sb.ToString());
        }

        private static void ClearChildrenRooms(InteriorLayout interior)
        {
            if (interior.CurrentRooms == null) return;
            for (int i = 0; i < interior.CurrentRooms.Length; i++)
                if (interior.CurrentRooms[i] != null) Object.DestroyImmediate(interior.CurrentRooms[i].gameObject);
        }

        private static NavMeshData BuildEditorNavMesh(Transform geometry, Bounds bounds)
        {
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(geometry, 1 << 8, NavMeshCollectGeometry.PhysicsColliders, 0,
                new List<NavMeshBuildMarkup>(), sources);
            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = .42f; settings.agentHeight = 1.8f; settings.agentClimb = .24f;
            settings.overrideVoxelSize = true; settings.voxelSize = .09f;
            return NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        }

        private static float MeasureArea(HouseShellVariant shell)
        {
            NavMeshTriangulation mesh = NavMesh.CalculateTriangulation();
            float area = 0f;
            for (int i = 0; i < mesh.indices.Length; i += 3)
            {
                Vector3 a = mesh.vertices[mesh.indices[i]];
                Vector3 b = mesh.vertices[mesh.indices[i + 1]];
                Vector3 c = mesh.vertices[mesh.indices[i + 2]];
                area += Vector3.Cross(b - a, c - a).magnitude * .5f;
            }
            return area;
        }
    }
}
