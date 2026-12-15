using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace SneakHouse.Pcg
{

    internal sealed class ModularPickup
    {
        // One label per EstatePickup, in enum order. A kind added without a label falls back to its enum name.
        private static readonly string[] Labels =
        {
            "Cursed Drive", "Grave Watch", "Ghost Console", "Mourning Mask", "Burial Vase", "Spare Battery", "Sanity Pills",
            "Distraction Can"
        };
        internal readonly EstatePickup Kind;
        internal readonly GameObject Root;
        internal string Label => (uint)Kind < (uint)Labels.Length ? Labels[(int)Kind] : Kind.ToString();
        internal int Value { get; }
        // Built once: the HUD shows these every frame while the pickup is in reach or in a slot.
        internal string ValueText { get; }
        internal string Prompt { get; }

        internal ModularPickup(EstatePickup kind, int value, Transform parent, Vector3 position, ModularHouseArt art)
        {
            Kind = kind;
            Value = value;
            ValueText = "+" + value;
            Prompt = value > 0 ? $"[E] Take {Label}  +{value}" : $"[E] Use {Label}";
            Root = new GameObject(Label);
            Root.transform.SetParent(parent, false);
            Root.transform.position = position;
            art.DressPickup(kind, Root.transform);
        }
    }

    internal sealed class ModularExpedition : IDisposable
    {
        private const int ArchitectureMask = 1 << 8;
        private const float ExitRadius = 1.45f;
        private const float PickupRadius = 1.35f;
        private const float SpawnDistance = 8f;
        private static readonly float[] LootWeights = { 1.25f, 1.15f, 1.0f, .85f, .75f };
        private readonly GameSession game;
        private readonly ModularPickup[] slots = new ModularPickup[ExpeditionRules.SlotCount];
        private readonly List<ModularPickup> pickups = new List<ModularPickup>();
        private readonly List<Vector3> enemyPoints = new List<Vector3>();
        private readonly int guardLimit;
        private readonly float spawnInterval;
        private readonly NavMeshPath spawnPath = new NavMeshPath();
        private int spawnCursor;
        private int spawned;
        private Transform[] patrolNodes;

        internal ModularLayout Layout { get; }
        internal int Day { get; }
        internal int Quota { get; }
        private readonly ArchiveRite rite;
        internal string ObjectiveTitle => rite?.Title;
        internal string ObjectiveHint => rite?.Hint;
        internal string ActionPrompt => rite?.Prompt;
        internal bool ObjectiveComplete => rite == null || rite.Complete;
        internal bool CanExtract => ObjectiveComplete && CarriedValue >= Quota;
        internal float TargetDifficulty { get; }
        internal string Report { get; }
        private float fallbackCharge = .80f;
        private float fallbackSanity = 1f;
        internal float Charge => game.PerformanceTracker != null ? game.PerformanceTracker.FlashlightCharge : fallbackCharge;
        internal float Sanity => game.PerformanceTracker != null ? game.PerformanceTracker.Sanity : fallbackSanity;
        internal int CarriedValue { get; private set; }
        internal IReadOnlyList<ModularPickup> Slots => slots;
        internal int SelectedSlot { get; private set; }
        internal int ActiveEnemies => spawned;
        internal float? NextSpawnAt { get; private set; }
        internal string SpawnStatus { get; private set; }
        internal string SpawnLog { get; private set; } = string.Empty;
        internal bool DebugVisible { get; private set; }
        private float confirmUntil;
        internal bool ConfirmingExit => game.Elapsed < confirmUntil && AtExit;
        internal string ResultReason { get; private set; }
        internal bool WasCaught { get; private set; }
        internal bool AtExit => Layout != null && !game.player.IsHidden && IsExitPosition(game.player.transform.position);
        internal ModularPickup NearestPickup => game.Phase == GameSession.ScreenState.Playing && !game.player.IsHidden
            ? FindPickup() : null;

        internal ModularExpedition(GameSession game, int day, int seed, string previousTopology)
        {
            this.game = game;
            Day = day;
            Quota = ExpeditionRules.Quota(day);
            DifficultyProfile profile = AdaptiveDdaController.EffectiveProfile;
            TargetDifficulty = (AdaptiveDdaController.DdaEnabled || AdaptiveDdaController.OverrideMode != DdaOverrideMode.Auto)
                ? profile.D : ExpeditionRules.Difficulty(day);
            HideAuthoredScene(game);

            ModularHouseArt art = ModularHouseArt.Load();
            if (art == null)
            {
                Report = "The modular art catalog is missing. In Edit Mode, choose Sneak House > Expedition > Build Modular House Art.";
                return;
            }
            if (!ModularLayout.TryGenerate(game.transform, art, seed, ExpeditionRules.RoomCount(day), TargetDifficulty,
                Quota, previousTopology, out ModularLayout layout, out string report))
            {
                Report = report;
                return;
            }
            Layout = layout;
            Report = report;

            try
            {
                Transform root = Layout.View.transform;
                art.ActivateWing(Layout.View);
                if (day > 1) rite = new ArchiveRite(game, Layout.View.Annex, day);
                int resourceIndex = 0;
                var lootRandom = new System.Random(Layout.View.GeneratedSeed ^ 0x4C007);
                var patrol = new List<Transform>();
                foreach (ModularPlacement point in Layout.Placements)
                {
                    switch (point.Kind)
                    {
                        case GridSpawnKind.Loot:
                            int lootKind = WeightedPicker.Select(LootWeights, lootRandom);
                            pickups.Add(new ModularPickup((EstatePickup)lootKind,
                                ExpeditionRules.LootValue(point.RoomDepth), root, point.Position, art));
                            break;
                        case GridSpawnKind.Resource:
                            pickups.Add(new ModularPickup(resourceIndex++ % 2 == 0 ? EstatePickup.Battery :
                                EstatePickup.Pills, 0, root, point.Position, art));
                            break;
                        case GridSpawnKind.Patrol:
                            patrol.Add(Node(root, "Patrol waypoint", point.Position));
                            break;
                        case GridSpawnKind.Enemy:
                            enemyPoints.Add(point.Position);
                            break;
                    }
                }
                ResourceSpawner spawner = game.ResourcesSpawner ?? game.GetComponent<ResourceSpawner>();
                if (spawner != null)
                {
                    spawner.RecordExpeditionPlacements(Layout, profile, pickups, art, root);
                    if (spawner.RepairLogs.Count > 0)
                        Report += "\n" + spawner.FormatReport();
                }
                patrolNodes = patrol.ToArray();
                int desired = Math.Min(game.guards.Length, Math.Max(1, 2 + (day - 1) / 2 + profile.MonsterDelta));
                guardLimit = PrepareGuards(Math.Min(desired, enemyPoints.Count), profile);
                if (guardLimit == 0)
                {
                    Layout = null;
                    Report += "\nNo usable monster roster or spawn points.";
                    layout.Dispose();
                    return;
                }
                if (guardLimit < desired)
                    Report += $"\nrepaired: reduced monsters {desired}->{guardLimit} due to spawn points/roster.";
                int pressure = Math.Min(day - 1, 5);
                float spawnScale = Mathf.Lerp(1.25f, .80f, TargetDifficulty);
                NextSpawnAt = (16f - pressure * 2f) * spawnScale;
                spawnInterval = (30f - pressure * 2f) * spawnScale;
                SpawnStatus = guardLimit < desired ? "Spawn cap reduced: only " + guardLimit + " viable homes and roster entries."
                    : "House quiet. First arrival pending.";

                game.player.GetComponent<PlayerHiding>().spots = Layout.Hiding;
                PlayerDistraction distraction = game.player.GetComponent<PlayerDistraction>();
                if (distraction != null) distraction.SetStartingCans(Math.Max(1, Math.Max(2, 4 - pressure / 2) + profile.ExtraCans)
                    + HouseProgress.Rank(HouseProgress.Gear.Pack));
                FrameHouse(Layout.View);
            }
            catch
            {
                layout.Dispose();
                throw;
            }
        }

        internal static GameObject CreateMenuShowcase(GameSession game, int seed)
        {
            HideAuthoredScene(game);
            if (game.player != null) game.player.gameObject.SetActive(false);
            var root = new GameObject("Menu PCG Showcase");
            root.transform.SetParent(game.transform, false);
            ModularGridView view = root.AddComponent<ModularGridView>();
            view.Generate(seed, ExpeditionRules.RoomCount(1));
            ModularHouseArt art = ModularHouseArt.Load();
            if (art != null)
            {
                art.DressSelected(view);
            }
            FrameHouse(view);
            return root;
        }

        internal static void HideAuthoredScene(GameSession game)
        {
            RuntimeNavigation nav = game.GetComponent<RuntimeNavigation>();
            if (nav != null && nav.geometry != null) nav.geometry.gameObject.SetActive(false);
            foreach (LootTarget target in game.targets)
                if (target != null) target.gameObject.SetActive(false);
            foreach (GuardBrain guard in game.guards)
                if (guard != null) guard.gameObject.SetActive(false);
            foreach (ExtractionZone exit in Object.FindObjectsByType<ExtractionZone>(FindObjectsSortMode.None))
                if (exit.gameObject.scene == game.gameObject.scene) exit.gameObject.SetActive(false);
            if (Camera.main != null && Camera.main.TryGetComponent(out ChaseCamera chase)) chase.roomShell = null;
        }

        private static void FrameHouse(ModularGridView view)
        {
            Camera camera = Camera.main;
            if (camera == null || view == null) return;
            Rect bounds = view.Footprint;
            Vector3 center = view.transform.TransformPoint(new Vector3(bounds.center.x, 0f, bounds.center.y));
            float span = Mathf.Max(bounds.width / camera.aspect, bounds.height);
            camera.orthographic = true;
            camera.orthographicSize = span * .58f;
            camera.farClipPlane = Mathf.Max(camera.farClipPlane, 3f * span);
            camera.transform.SetPositionAndRotation(center + new Vector3(0f, span, -span * .40f),
                Quaternion.Euler(68f, 0f, 0f));
            if (camera.TryGetComponent(out ChaseCamera chase)) chase.missionEnterDuration = .65f;
        }

        private int PrepareGuards(int limit, DifficultyProfile profile)
        {
            GuardEncounter.Character[] roster = game.GetComponent<GuardEncounter>().roster;
            float[] weights = new float[roster.Length];
            int available = 0;
            for (int i = 0; i < roster.Length; i++)
            {
                GuardEncounter.Character character = roster[i];
                if (character?.visualPrefab == null || !float.IsFinite(character.spawnWeight) || character.spawnWeight <= 0f)
                    continue;
                Animator animator = character.visualPrefab.GetComponent<Animator>();
                if (animator == null || animator.runtimeAnimatorController == null) continue;
                weights[i] = character.spawnWeight;
                available++;
            }
            int count = Math.Min(available, limit);
            var random = new System.Random(Layout.View.GeneratedSeed ^ 0x18CA1);
            spawnCursor = random.Next(enemyPoints.Count);
            CampaignLevel tuning = CampaignLevels.Get(Math.Min(CampaignLevels.Count, Day + (Day < CampaignLevels.Count ? 1 : 0)));
            for (int i = 0; i < count; i++)
            {
                int character = WeightedPicker.Select(weights, random);
                weights[character] = 0f;
                GuardBrain guard = game.guards[i];
                GameSession.ConfigureGuard(guard, tuning, profile);
                GuardEncounter.SetCharacter(guard, roster[character]);
                guard.patrolZone = "Modular House";
                guard.peek = null;
                guard.peekEvery = 0;
            }
            return count;
        }

        internal void EnterHouse()
        {
            // The CharacterController is ready after the briefing, not during layout generation.
            game.player.transform.rotation = Layout.View.transform.rotation;
            game.player.Teleport(Layout.Exit + Vector3.up * .03f);
        }

        internal void Tick(float seconds, bool torchRequested)
        {
            rite?.Tick(seconds, torchRequested && Charge > 0f);
            if (!AtExit && game.PerformanceTracker == null)
            {
                if (torchRequested) fallbackCharge = Mathf.Max(0f, fallbackCharge - seconds * .006f * HouseProgress.DrainMultiplier);
                bool chased = false;
                for (int i = 0; i < spawned; i++) chased |= game.guards[i].IsThreat;
                fallbackSanity = Mathf.Max(0f, fallbackSanity - seconds * (chased ? .013f : .0028f));
            }
            if (!AtExit && Sanity <= 0f)
            {
                game.EndExpedition(false, "You lost your nerve inside the house.");
                return;
            }
            if (NextSpawnAt.HasValue && game.Elapsed >= NextSpawnAt.Value) AdvanceThreat();
        }

        private void AdvanceThreat()
        {
            Vector3 player = game.player.transform.position;
            GuardBrain guard = game.guards[spawned];
            NavMeshAgent agent = guard.GetComponent<NavMeshAgent>();
            int rejNav = 0, rejDist = 0, rejLos = 0, rejCap = 0, rejPath = 0;
            for (int checkedPoints = 0; checkedPoints < enemyPoints.Count; checkedPoints++)
            {
                int current = spawnCursor;
                spawnCursor = (spawnCursor + 1) % enemyPoints.Count;
                Vector3 position = enemyPoints[current];
                if (!NavMesh.SamplePosition(position, out NavMeshHit hit, .15f, NavMesh.AllAreas)) { rejNav++; continue; }
                position = hit.position;
                if ((position - player).sqrMagnitude < SpawnDistance * SpawnDistance) { rejDist++; continue; }
                if (!Physics.Linecast(player + Vector3.up * 1.45f, position + Vector3.up * 1.2f,
                        ArchitectureMask, QueryTriggerInteraction.Ignore)) { rejLos++; continue; }
                float r = agent.radius;
                if (Physics.CheckCapsule(position + Vector3.up * (r + .04f),
                    position + Vector3.up * Mathf.Max(r + .04f, agent.height - r), r,
                    ArchitectureMask | (1 << 9), QueryTriggerInteraction.Ignore)) { rejCap++; continue; }
                bool adjacent = false;
                for (int i = 0; i < spawned; i++)
                    adjacent |= (game.guards[i].transform.position - position).sqrMagnitude < 4f;
                if (adjacent) { rejCap++; continue; }
                int first = 0;
                for (int i = 1; i < patrolNodes.Length; i++)
                    if ((patrolNodes[i].position - position).sqrMagnitude < (patrolNodes[first].position - position).sqrMagnitude)
                        first = i;
                if (!NavMesh.CalculatePath(position, patrolNodes[first].position, NavMesh.AllAreas, spawnPath) ||
                    spawnPath.status != NavMeshPathStatus.PathComplete) { rejPath++; continue; }

                var route = new Transform[patrolNodes.Length + 1];
                for (int i = 0; i < patrolNodes.Length; i++) route[i] = patrolNodes[(i + first) % patrolNodes.Length];
                route[route.Length - 1] = Node(Layout.View.transform, "Monster home", position);
                Vector3 facing = Vector3.ProjectOnPlane(route[0].position - position, Vector3.up);
                guard.transform.SetPositionAndRotation(position, facing.sqrMagnitude > .01f
                    ? Quaternion.LookRotation(facing) : Quaternion.identity);
                guard.patrol = route;
                guard.gameObject.SetActive(true);
                if (!agent.isOnNavMesh && !agent.Warp(position))
                {
                    guard.gameObject.SetActive(false);
                    Object.Destroy(route[route.Length - 1].gameObject);
                    rejNav++;
                    continue;
                }
                spawned++;
                SpawnStatus = guard.characterName + " entered the house.";
                SpawnLog = $"Accepted pt#{current} @ {game.Elapsed:F1}s (rej nav={rejNav} dist={rejDist} los={rejLos} block={rejCap} path={rejPath})";
                game.Notify("Footsteps deeper in the house. " + spawned + " inside.");
                NextSpawnAt = spawned == guardLimit ? (float?)null : game.Elapsed + spawnInterval;
                return;
            }
            SpawnStatus = "Arrival delayed: all spawn points blocked, near, or in line of sight.";
            SpawnLog = $"Delayed @ {game.Elapsed:F1}s (rej nav={rejNav} dist={rejDist} los={rejLos} block={rejCap} path={rejPath})";
            NextSpawnAt = game.Elapsed + 3f;
        }

        private static Transform Node(Transform parent, string label, Vector3 position)
        {
            Transform node = new GameObject(label).transform;
            node.SetParent(parent, false);
            node.position = position;
            return node;
        }

        internal void ReadInput()
        {
            if (Input.GetKeyDown(KeyCode.F2)) DebugVisible = !DebugVisible;
            if (game.Phase != GameSession.ScreenState.Playing) return;
            if (!AtExit) confirmUntil = 0;
            for (int i = 0; i < slots.Length; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) SelectSlot(i);
            if (Input.GetKeyDown(KeyCode.G)) DropSelected();
        }

        internal void SelectSlot(int index)
        {
            if ((uint)index < slots.Length) SelectedSlot = index;
        }

        internal bool TryInteract()
        {
            if (game.Phase != GameSession.ScreenState.Playing || game.player.IsHidden) return false;
            if (AtExit)
            {
                if (!ConfirmingExit) { confirmUntil = game.Elapsed + 4f; return true; }
                game.EndExpedition(CanExtract, CanExtract ? "Contract fulfilled. You made it out alive."
                    : CarriedValue < Quota ? "You left without enough relic value." : "You left the archive rite unfinished.");
                return true;
            }
            confirmUntil = 0;
            if (rite != null && rite.Interact()) return true;
            ModularPickup pickup = FindPickup();
            if (pickup == null) return false;
            if (pickup.Kind == EstatePickup.Battery || pickup.Kind == EstatePickup.Pills)
            {
                bool battery = pickup.Kind == EstatePickup.Battery;
                float level = battery ? Charge : Sanity;
                if (level >= .995f) { game.Notify(battery ? "Battery already full." : "Sanity already full."); return false; }
                if (game.PerformanceTracker != null)
                {
                    if (battery) game.PerformanceTracker.RestoreBattery(.60f);
                    else game.PerformanceTracker.RestoreSanity(.45f);
                }
                else
                {
                    if (battery) fallbackCharge = Mathf.Min(1f, fallbackCharge + .60f);
                    else fallbackSanity = Mathf.Min(1f, fallbackSanity + .45f);
                }
                pickup.Root.SetActive(false);
                game.Telemetry?.LogEvent(battery ? "BatteryUsed" : "PillsUsed", pickup.Root.transform.position, pickup.Label);
                game.Notify(battery ? "Flashlight recharged." : "Sanity restored.");
                return true;
            }
            int slot = slots[SelectedSlot] == null ? SelectedSlot : Array.IndexOf(slots, null);
            if (slot < 0) { game.Notify("Satchel full. Choose a slot (1–4), then press G to drop."); return false; }
            slots[slot] = pickup;
            CarriedValue += pickup.Value;
            pickup.Root.SetActive(false);
            game.Telemetry?.LogEvent("LootTaken", pickup.Root.transform.position, pickup.Label + ":" + pickup.Value);
            if (spawned == 0 && NextSpawnAt > game.Elapsed + 6f)
            {
                NextSpawnAt = game.Elapsed + 6f;
                game.Notify("Packed " + pickup.Label + ". Something stirs inside the house.");
            }
            else game.Notify("Packed " + pickup.Label + " (" + pickup.Value + ").");
            return true;
        }

        internal bool DropSelected()
        {
            if (game.Phase != GameSession.ScreenState.Playing || game.player.IsHidden) return false;
            ModularPickup pickup = slots[SelectedSlot];
            if (pickup == null) return false;
            Transform player = game.player.transform;
            Vector3 requested = player.position + player.forward * .93f;
            if (!NavMesh.SamplePosition(requested, out NavMeshHit hit, .25f, NavMesh.AllAreas) ||
                IsExitPosition(hit.position) || Physics.Linecast(player.position + Vector3.up * .45f,
                    hit.position + Vector3.up * .45f, ArchitectureMask, QueryTriggerInteraction.Ignore) ||
                Physics.CheckSphere(hit.position + Vector3.up * .30f, .26f, ArchitectureMask, QueryTriggerInteraction.Ignore))
            { game.Notify("Too cramped to drop here. Step into a clear part of the house."); return false; }
            foreach (ModularPickup other in pickups)
                if (other.Root.activeSelf && (other.Root.transform.position - hit.position).sqrMagnitude < .6f * .6f)
                { game.Notify("Leave some space between relics."); return false; }
            pickup.Root.transform.position = hit.position;
            pickup.Root.SetActive(true);
            slots[SelectedSlot] = null;
            CarriedValue -= pickup.Value;
            game.Telemetry?.LogEvent("LootDropped", hit.position, pickup.Label + ":" + pickup.Value);
            game.Notify("Dropped " + pickup.Label + ".");
            return true;
        }

        internal bool TryAmbushPoint(Vector3 from, out Vector3 point)
        {
            point = default;
            float best = float.PositiveInfinity;
            foreach (ModularPickup item in pickups)
            {
                if (item.Value <= 0 || !item.Root.activeInHierarchy) continue;
                Vector3 position = item.Root.transform.position;
                float distance = (position - from).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                point = position;
            }
            return best < float.PositiveInfinity;
        }

        private ModularPickup FindPickup()
        {
            Vector3 player = game.player.transform.position;
            float best = PickupRadius * PickupRadius;
            ModularPickup nearest = null;
            foreach (ModularPickup item in pickups)
            {
                if (!item.Root.activeSelf) continue;
                Vector3 position = item.Root.transform.position;
                float distance = (position - player).sqrMagnitude;
                if (distance >= best || Physics.Linecast(player + Vector3.up * .9f, position + Vector3.up * .28f,
                    ArchitectureMask, QueryTriggerInteraction.Ignore)) continue;
                nearest = item;
                best = distance;
            }
            return nearest;
        }

        private bool IsExitPosition(Vector3 position) => (position - Layout.Exit).sqrMagnitude <= ExitRadius * ExitRadius;

        internal void RecordResult(string reason, bool caught)
        {
            ResultReason = reason;
            WasCaught = caught;
            confirmUntil = 0;
        }

        public void Dispose()
        {
            if (Layout == null) return;
            for (int i = 0; i < spawned; i++)
                if (game.guards[i] != null) game.guards[i].gameObject.SetActive(false);
            Layout.Dispose();
        }
    }
}
