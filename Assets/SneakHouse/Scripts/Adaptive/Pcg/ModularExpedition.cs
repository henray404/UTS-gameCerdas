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
        // Shown instead of Prompt when the satchel is full: E swaps it with the active slot.
        internal string SwapPrompt { get; }

        internal ModularPickup(EstatePickup kind, int value, Transform parent, Vector3 position, ModularHouseArt art)
        {
            Kind = kind;
            Value = value;
            ValueText = "+" + value;
            Prompt = value > 0 ? $"[E] Take {Label}  +{value}" : $"[E] Use {Label}";
            SwapPrompt = value > 0 ? $"[E] Swap active slot for {Label}  +{value}" : Prompt;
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
        private float spawnDistance = 8f;   // per run, from DDA (EndlessDifficulty.SpawnDistance)
        // Arrival gate: SpawnRules.Allows (floor-aware, scales with spawnDistance). The player's position is snapped
        // to the NavMesh within this radius so a hidden or mid-air player still gets a walking route.
        private const float PlayerRouteSnap = 2f;
        private readonly float[] cornerXyz = new float[64 * 3];
        private static readonly float[] LootWeights = { 1.25f, 1.15f, 1.0f, .85f, .75f };
        private readonly GameSession game;
        private readonly ModularPickup[] slots = new ModularPickup[ExpeditionRules.SlotCount];
        private readonly List<ModularPickup> pickups = new List<ModularPickup>();
        private readonly List<Vector3> enemyPoints = new List<Vector3>();
        private readonly int guardLimit;
        private readonly float spawnInterval;
        private readonly NavMeshPath spawnPath = new NavMeshPath();
        private readonly Vector3[] pathCorners = new Vector3[64];
        private int spawnCursor;
        private int spawned;
        private Transform[] patrolNodes;
        private string[] threats = Array.Empty<string>();
        private ModularPickup nearest;
        private bool quotaAnnounced;
        private static readonly string[] EmptySlotNotes = { "Slot 1 is empty.", "Slot 2 is empty.", "Slot 3 is empty.", "Slot 4 is empty." };

        internal ModularLayout Layout { get; }
        internal int Day { get; }
        internal int Seed { get; }
        // Slot of the built house in Seed's candidate pool (ExpeditionLoop.HouseSlot); a replay passes it back so
        // the same house is built whatever D or the previous day's house is now. 0 when no layout was built.
        internal int HouseSlot => Layout != null ? ExpeditionLoop.HouseSlot(Seed, Layout.View.GeneratedSeed) : 0;
        internal int Quota { get; }
        // Display names of tonight's monsters in arrival order, for the briefing and field notes.
        internal IReadOnlyList<string> Threats => threats;
        private readonly ArchiveRite rite;
        internal string ObjectiveTitle => rite?.Title;
        internal string ObjectiveHint => rite?.Hint;
        internal string ActionPrompt => rite?.Prompt;
        internal bool ObjectiveComplete => rite == null || rite.Complete;
        internal bool HasRite => rite != null;
        internal bool RiteDone => rite != null && rite.Complete;
        // The rite is an optional risk for bonus marks; only the quota gates extraction.
        internal bool CanExtract => CarriedValue >= Quota;
        internal bool SatchelFull => Array.IndexOf(slots, null) < 0;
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
        internal RunOutcome Outcome { get; private set; }
        internal bool AtExit => Layout != null && !game.player.IsHidden && IsExitPosition(game.player.transform.position);
        // Refreshed once per Tick: the HUD reads it on every OnGUI pass without repeating the linecasts.
        internal ModularPickup NearestPickup => game.Phase == GameSession.ScreenState.Playing && !game.player.IsHidden
            ? nearest : null;
        internal string PromptFor(ModularPickup item) => item.Value > 0 && SatchelFull ? item.SwapPrompt : item.Prompt;

        internal ModularExpedition(GameSession game, int day, int seed, int houseSlot, string previousTopology)
        {
            this.game = game;
            Day = day;
            Seed = seed;
            Quota = ExpeditionRules.Quota(day);
            DifficultyProfile profile = AdaptiveDdaController.EffectiveProfile;
            // The designed day curve offset by D (D 0.50 = the curve); without DDA it is the curve itself.
            TargetDifficulty = AdaptiveDdaController.EndlessLayoutTarget(day);
            spawnDistance = AdaptiveDdaController.EndlessSpawnDistance;
            HideAuthoredScene(game);

            ModularHouseArt art = ModularHouseArt.Load();
            if (art == null)
            {
                Report = "The modular art catalog is missing. In Edit Mode, choose Sneak House > Expedition > Build Modular House Art.";
                return;
            }
            if (!ModularLayout.TryGenerate(game.transform, art, seed, ExpeditionRules.RoomCount(day), TargetDifficulty,
                Quota, previousTopology, out ModularLayout layout, out string report, houseSlot))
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
                // Day 1 introduces one monster; combinations start on Day 2 (ExpeditionRules.MonsterCount).
                int desired = ExpeditionRules.MonsterCount(day, profile.MonsterDelta, game.guards.Length);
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
                NextSpawnAt = ExpeditionRules.FirstArrival(day, TargetDifficulty);
                spawnInterval = ExpeditionRules.ArrivalInterval(day, TargetDifficulty);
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
            CampaignLevel tuning = CampaignLevels.Get(ExpeditionRules.TuningLevel(Day));
            threats = new string[count];
            for (int i = 0; i < count; i++)
            {
                int character = -1;
                // Day 1 teaches one readable monster before any combination.
                if (Day <= 1 && i == 0)
                    for (int r = 0; r < roster.Length; r++)
                        if (weights[r] > 0f && roster[r].id == ExpeditionRules.IntroMonsterId) character = r;
                if (character < 0) character = WeightedPicker.Select(weights, random);
                weights[character] = 0f;
                GuardBrain guard = game.guards[i];
                GameSession.ConfigureGuard(guard, tuning, profile);
                // Days escalate through count, quota and pacing; the chase stays in one band above walking pace.
                if (!HunterDecision.Looping) guard.chaseSpeed = ExpeditionRules.ChaseSpeed(guard.chaseSpeed);
                GuardEncounter.SetCharacter(guard, roster[character]);
                threats[i] = guard.characterName;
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
            game.Tip(LoopTip.Enter, Day <= 1
                ? "Find relics worth " + Quota + ". E takes them. Come back to this lantern to leave."
                : "Quota " + Quota + ". The lantern on the porch is your way out.");
            if (rite != null) game.Tip(LoopTip.Rite, "Optional rite upstairs: +" + ExpeditionLoop.RiteBonus + " marks, but it draws attention.");
        }

        internal void Tick(float seconds, bool torchRequested)
        {
            rite?.Tick(seconds, torchRequested && Charge > 0f);
            nearest = game.player.IsHidden ? null : FindPickup();
            if (nearest != null && nearest.Value > 0)
                game.Tip(LoopTip.Loot, "Relic in reach. Its value counts toward the quota. Four slots: choose what you carry.");
            if (!AtExit && game.PerformanceTracker == null)
            {
                if (torchRequested) fallbackCharge = Mathf.Max(0f, fallbackCharge - seconds * .006f * HouseProgress.DrainMultiplier);
                bool chased = false;
                for (int i = 0; i < spawned; i++) chased |= game.guards[i].IsThreat;
                fallbackSanity = Mathf.Max(0f, fallbackSanity - seconds * (chased ? .013f : .0028f));
            }
            if (!AtExit && PlayerPerformanceTracker.SanityDepleted(Sanity))
            {
                game.EndExpedition(RunOutcome.Died, "You lost your nerve inside the house.");
                return;
            }
            if (NextSpawnAt.HasValue && game.Elapsed >= NextSpawnAt.Value) AdvanceThreat();
        }

        private void AdvanceThreat()
        {
            Vector3 player = game.player.transform.position;
            Vector3 routeTarget = NavMesh.SamplePosition(player, out NavMeshHit playerHit, PlayerRouteSnap, NavMesh.AllAreas)
                ? playerHit.position : player;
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
                Vector3 offset = position - player;
                if (offset.sqrMagnitude < spawnDistance * spawnDistance) { rejDist++; continue; }
                // Walls can hide a point that is only a few steps away by NavMesh, and a slab can hide a short
                // straight line: the gate also weighs the walk and, off the player's floor, the foot of the climb.
                float walk = -1f, walkToClimb = -1f;
                if (NavMesh.CalculatePath(position, routeTarget, NavMesh.AllAreas, spawnPath) &&
                    spawnPath.status == NavMeshPathStatus.PathComplete)
                {
                    int corners = CopyCorners(spawnPath);
                    walk = SpawnRules.Length(cornerXyz, corners);
                    walkToClimb = SpawnRules.WalkToClimb(cornerXyz, corners);
                }
                if (!SpawnRules.Allows(spawnDistance, offset.magnitude, new Vector2(offset.x, offset.z).magnitude, offset.y,
                        walk, walkToClimb, out _)) { rejDist++; continue; }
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
                game.Notify("Footsteps deeper in the house. " + spawned + " inside.", NoticeLevel.Warning);
                game.Tip(LoopTip.Threat, "Something is inside. Sneak (C) to stay quiet, break its line of sight, hide with F.");
                NextSpawnAt = spawned == guardLimit ? (float?)null : game.Elapsed + spawnInterval;
                return;
            }
            SpawnStatus = "Arrival delayed: all spawn points blocked, near, or in line of sight.";
            SpawnLog = $"Delayed @ {game.Elapsed:F1}s (rej nav={rejNav} dist={rejDist} los={rejLos} block={rejCap} path={rejPath})";
            NextSpawnAt = game.Elapsed + 3f;
        }

        // Path corners (spawn first) into cornerXyz for the pure SpawnRules; returns the corner count.
        private int CopyCorners(NavMeshPath path)
        {
            int count = path.GetCornersNonAlloc(pathCorners);
            for (int i = 0; i < count; i++)
            {
                cornerXyz[3 * i] = pathCorners[i].x;
                cornerXyz[3 * i + 1] = pathCorners[i].y;
                cornerXyz[3 * i + 2] = pathCorners[i].z;
            }
            return count;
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
            else if (CarriedValue > 0)
                game.Tip(LoopTip.Exit, "At the porch E leaves. Below quota you go home alive, but repeat this day for no marks.");
            for (int i = 0; i < slots.Length; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) SelectSlot(i);
            float wheel = Input.mouseScrollDelta.y;
            if (wheel > .1f) SelectSlot((SelectedSlot + slots.Length - 1) % slots.Length);
            else if (wheel < -.1f) SelectSlot((SelectedSlot + 1) % slots.Length);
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
                // Meeting quota extracts on one press; going home short needs a second press within four seconds.
                if (CanExtract)
                {
                    game.EndExpedition(RunOutcome.Extracted, RiteDone ? "Quota met and the rite fulfilled. You made it out."
                        : "Quota met. You made it out alive.");
                    return true;
                }
                if (!ConfirmingExit) { confirmUntil = game.Elapsed + 4f; return true; }
                game.EndExpedition(RunOutcome.Retreated, "You went home " + (Quota - CarriedValue) + " short of the quota.");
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
            Vector3 spot = pickup.Root.transform.position;
            bool didSwap = slot < 0;
            if (didSwap)
            {
                // Full satchel: the active slot's relic takes the new one's place on the floor (always a valid spot).
                ModularPickup swapped = slots[SelectedSlot];
                swapped.Root.transform.position = spot;
                swapped.Root.SetActive(true);
                CarriedValue -= swapped.Value;
                slot = SelectedSlot;
                game.Telemetry?.LogEvent("LootDropped", spot, swapped.Label + ":" + swapped.Value);
                game.Notify("Swapped " + swapped.Label + " for " + pickup.Label + " (" + pickup.Value + ").");
            }
            slots[slot] = pickup;
            CarriedValue += pickup.Value;
            // A swap can trade the haul back below quota; meeting it again is announced again (as after a drop).
            if (CarriedValue < Quota) quotaAnnounced = false;
            pickup.Root.SetActive(false);
            nearest = null;
            game.Telemetry?.LogEvent("LootTaken", spot, pickup.Label + ":" + pickup.Value);
            float wake = ExpeditionRules.LootArrivalDelay(Day);
            if (spawned == 0 && NextSpawnAt > game.Elapsed + wake)
            {
                NextSpawnAt = game.Elapsed + wake;
                game.Notify("Packed " + pickup.Label + ". Something stirs inside the house.", NoticeLevel.Warning);
            }
            else if (!didSwap) game.Notify("Packed " + pickup.Label + " (" + pickup.Value + ").");
            if (SatchelFull) game.Tip(LoopTip.Satchel, "Satchel full. E on another relic swaps it with the active slot (1-4, wheel). G drops.");
            if (!quotaAnnounced && CarriedValue >= Quota)
            {
                quotaAnnounced = true;
                game.Notify("Quota met. Follow the lantern back to the porch, or push on for surplus.", NoticeLevel.Warning);
            }
            return true;
        }

        internal bool DropSelected()
        {
            if (game.Phase != GameSession.ScreenState.Playing || game.player.IsHidden) return false;
            ModularPickup pickup = slots[SelectedSlot];
            if (pickup == null) { game.Notify(EmptySlotNotes[SelectedSlot]); return false; }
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
            if (CarriedValue < Quota) quotaAnnounced = false;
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

        internal void RecordResult(string reason, RunOutcome outcome)
        {
            ResultReason = reason;
            Outcome = outcome;
            WasCaught = outcome == RunOutcome.Died && game.LastAttacker != null;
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
