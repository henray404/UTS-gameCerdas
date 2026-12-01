using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace SneakHouse
{
    [DefaultExecutionOrder(-300)]
    public class RuntimeNavigation : MonoBehaviour
    {
        public Transform geometry;
        public Bounds bounds = new Bounds(new Vector3(0, 1, 0), new Vector3(24, 7, 18));
        private NavMeshData data;
        private NavMeshDataInstance handle;

        public LevelMetrics LastMetrics { get; private set; }
        public float LastComplexityScore { get; private set; }
        public string ValidationReport { get; private set; } = string.Empty;

        private void Awake()
        {
            if (!GameSession.LoadingCampaign) return;
            RebuildValidated();
            foreach (NavMeshAgent agent in FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
            {
                agent.enabled = false;
                if (NavMesh.SamplePosition(agent.transform.position, out NavMeshHit hit, 1, NavMesh.AllAreas)) agent.transform.position = hit.position;
                agent.enabled = true;
            }
        }
        public bool RebuildValidated()
        {
            Rebuild();
            InteriorLayout interior = GetComponent<InteriorLayout>();
            GameSession game = GetComponent<GameSession>();
            var report = new StringBuilder();
            int baseSeed = GameSession.LayoutSeed;
            int selectedSeed = baseSeed;

            if (interior != null)
            {
                bool adaptivePool = game != null && !HunterDecision.Looping && GameSession.SeedOffset == 0 &&
                    (AdaptiveDdaController.DdaEnabled || AdaptiveDdaController.OverrideMode != DdaOverrideMode.Auto);

                if (adaptivePool)
                {
                    GuardEncounter encounter = GetComponent<GuardEncounter>();
                    var candidates = new List<LayoutCandidate>();
                    var candidateSeeds = new List<int>();
                    var seenVariants = new HashSet<string>();
                    int rejected = 0;

                    for (int k = 0; k < 6; k++)
                    {
                        int candSeed = baseSeed + k;
                        int[] choices = interior.ChoicesForSeed(candSeed);
                        string variantKey = string.Join("-", choices);
                        if (!seenVariants.Add(variantKey)) continue;
                        if (k > 0)
                        {
                            if (!interior.Generate(candSeed))
                            {
                                rejected++;
                                report.AppendLine($"Seed {candSeed}: invalid room catalogue");
                                continue;
                            }
                            Rebuild();
                        }
                        if (!interior.ValidatePaths())
                        {
                            rejected++;
                            report.AppendLine($"Seed {candSeed}: {interior.ValidationMessage}");
                            continue;
                        }
                        if (k > 0 && encounter != null && !encounter.BeatsCompatibleOnCurrentNavMesh(game))
                        {
                            rejected++;
                            report.AppendLine($"Seed {candSeed}: patrol beats incompatible");
                            continue;
                        }
                        if (TryMeasureCampaign(game, interior, out LevelMetrics m))
                        {
                            candidates.Add(new LayoutCandidate(variantKey, m, true));
                            candidateSeeds.Add(candSeed);
                            float comp = m.ComplexityScore(8f, 85f, 4, 12f);
                            report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                                "Seed {0} [{1}]: valid score={2:F3} soft={3:F2} L={4:F1} C={5:P0} H={6} T={7:F1}",
                                candSeed, variantKey, comp, m.SoftConstraintScore, m.RouteLength,
                                m.PatrolCoverage, m.NearbyHidingSpots, m.ClosestPatrolDistance));
                        }
                    }

                    if (candidates.Count > 0)
                    {
                        float targetD = AdaptiveDdaController.EffectiveProfile.D;
                        int pick = AdaptiveLayoutPicker.Select(candidates, targetD, 8f, 85f, 4, 12f);
                        if (pick >= 0)
                        {
                            selectedSeed = candidateSeeds[pick];
                            if (interior.CurrentSeed != selectedSeed)
                            {
                                interior.Generate(selectedSeed);
                                Rebuild();
                                interior.ValidatePaths();
                            }
                            report.Insert(0, string.Format(CultureInfo.InvariantCulture,
                                "Campaign PCG pool={0} valid, {1} rejected | Selected seed {2} for D={3:F2}\n",
                                candidates.Count, rejected, selectedSeed, targetD));
                        }
                    }
                    else if (interior.CurrentSeed != baseSeed)
                    {
                        interior.Generate(baseSeed);
                        Rebuild();
                        interior.ValidatePaths();
                    }
                }
                else
                {
                    interior.ValidatePaths();
                }

                if (!interior.Validated)
                {
                    string reason = interior.ValidationMessage;
                    report.AppendLine($"Seed {selectedSeed} invalid: {reason}");
                    // Repair first: reduce active guard count if patrol validation failed.
                    if (game != null && game.activeGuardCount > 1 && reason != null && reason.Contains("patrol"))
                    {
                        int beforeGuards = game.activeGuardCount;
                        game.activeGuardCount = beforeGuards - 1;
                        for (int i = 0; i < game.guards.Length; i++)
                            game.guards[i].gameObject.SetActive(i < game.activeGuardCount);
                        if (interior.ValidatePaths())
                            report.AppendLine($"repaired: reduced guards {beforeGuards}->{game.activeGuardCount} ({reason})");
                    }

                    int seed = GameSession.LayoutSeed;
                    for (int attempt = 1; attempt <= 32 && !interior.Validated; attempt++)
                    {
                        if (!interior.Generate(seed + attempt)) { report.AppendLine($"Seed {seed + attempt}: catalogue invalid"); continue; }
                        Rebuild();
                        if (!interior.ValidatePaths()) report.AppendLine($"Seed {seed + attempt}: {interior.ValidationMessage}");
                        else report.AppendLine($"repaired: fallback interior seed {seed + attempt}");
                    }
                    if (!interior.Validated) Debug.LogError("Mission blocked: " + reason, this);
                }

                if (interior.Validated && game != null && TryMeasureCampaign(game, interior, out LevelMetrics finalMetrics))
                {
                    LastMetrics = finalMetrics;
                    LastComplexityScore = finalMetrics.ComplexityScore(8f, 85f, 4, 12f);
                }
            }
            ValidationReport = report.ToString().TrimEnd();
            return interior == null || interior.Validated;
        }

        public static bool TryMeasureCampaign(GameSession game, InteriorLayout interior, out LevelMetrics metrics)
        {
            metrics = default;
            if (game == null || interior == null) return false;
            ExtractionZone exitZone = FindFirstObjectByType<ExtractionZone>();
            Vector3 exitPos = exitZone != null ? exitZone.transform.position :
                (game.player != null ? game.player.transform.position : Vector3.zero);
            if (!NavMesh.SamplePosition(exitPos, out NavMeshHit exitHit, 1f, NavMesh.AllAreas)) return false;

            var loot = new List<Vector3>();
            foreach (int idx in game.Level.TargetIndices)
            {
                if (idx < 0 || idx >= game.targets.Length) continue;
                int room = Array.FindIndex(interior.rooms, r => r.target == game.targets[idx]);
                if (room >= 0 && NavMesh.SamplePosition(interior.Approach(room), out NavMeshHit hit, .6f, NavMesh.AllAreas))
                    loot.Add(hit.position);
            }
            if (loot.Count == 0) return false;

            var patrols = new List<Vector3>();
            GuardEncounter encounter = game.GetComponent<GuardEncounter>();
            if (encounter != null)
            {
                for (int i = 0; i < game.ActiveGuards && i < encounter.zones.Length; i++)
                {
                    if (encounter.zones[i].route == null) continue;
                    foreach (Transform t in encounter.zones[i].route)
                        if (t != null && NavMesh.SamplePosition(t.position, out NavMeshHit hit, .6f, NavMesh.AllAreas))
                            patrols.Add(hit.position);
                }
            }
            if (patrols.Count == 0) return false;

            var hiding = new List<Vector3>();
            if (game.player != null && game.player.GetComponent<PlayerHiding>() != null)
            {
                foreach (HidingSpot spot in game.player.GetComponent<PlayerHiding>().spots)
                    if (spot != null && spot.isActiveAndEnabled &&
                        NavMesh.SamplePosition(spot.Approach, out NavMeshHit hit, .6f, NavMesh.AllAreas))
                        hiding.Add(hit.position);
            }
            return Pcg.LevelMetricsSampler.TryMeasure(3, 1 << 8, exitHit.position, loot, patrols, hiding, out metrics, out _);
        }
        public void Rebuild()
        {
            if (handle.valid) handle.Remove();
            if (data != null) Destroy(data);
            List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(geometry, 1 << 8, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = .42f; settings.agentHeight = 1.8f; settings.agentClimb = .24f;
            settings.overrideVoxelSize = true; settings.voxelSize = .09f;
            data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null) { Debug.LogError("NavMesh could not be built."); return; }
            handle = NavMesh.AddNavMeshData(data);
            GetComponent<HouseShell>()?.MeasureNavigation();
        }
        private void OnDestroy() { if (handle.valid) handle.Remove(); if (data != null) Destroy(data); }
    }
}
