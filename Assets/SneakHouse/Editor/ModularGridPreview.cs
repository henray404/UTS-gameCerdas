using System;
using System.Collections.Generic;
using System.IO;
using SneakHouse.Pcg;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace SneakHouse.EditorTools
{
    public static class ModularGridPreview
    {
        private const float AgentRadius = .42f;
        private const float AgentHeight = 1.8f;
        private const float SpawnSampleTolerance = .12f;

        // Unity -batchmode -executeMethod SneakHouse.EditorTools.ModularGridPreview.CheckCoverage
        // Runs the pure EstateCoverage sweep, then instantiates a few houses and proves what Unity builds is exactly
        // what the pure checker reasons about: shell cubes, roof and ground slabs (EstateEnvelope), annex parts
        // (AnnexPlan, incl. pitch and the annex frame), porch-rail and story collision proxies (EstatePlan), each
        // with position, size, rotation, collider and Architecture layer.
        [MenuItem("Sneak House/PCG/Check Estate Coverage")]
        public static void CheckCoverage()
        {
            int defects = 0, houses = 0;
            foreach (int rooms in new[] { 12, 14, 16 })
                for (int seed = 0; seed < 200; seed++)
                {
                    GridCell[] cells = ModularGrid.Generate(seed, rooms);
                    GridSpawnPoint[] spawns = GridSpawnPlan.Build(cells, 1);
                    var loot = new bool[cells.Length];
                    foreach (GridSpawnPoint p in spawns)
                        if (p.Kind == GridSpawnKind.Loot) loot[p.RoomIndex] = true;
                    CoverageReport report = EstateCoverage.Check(EstatePlan.Build(cells, seed), loot, true);
                    houses++;
                    if (report.Total == 0) continue;
                    defects += report.Total;
                    Debug.LogError($"Estate coverage seed {seed}/{rooms}: {string.Join(" | ", report.Issues)}");
                }

            Scene previousScene = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            int compared = 0;
            try
            {
                SceneManager.SetActiveScene(scene);
                foreach (int seed in new[] { 0, 7, 42, 117 })
                {
                    ModularGridView view = CreateGrid(scene, seed, 14);
                    EstatePlan plan = view.Plan;
                    int architecture = LayerMask.NameToLayer("Architecture");
                    Transform generated = view.transform.Find("Generated Modular Grid");
                    List<PlanBox> shell = plan.Shell;
                    for (int i = 0; i < shell.Count; i++)
                    {
                        Transform piece = generated.GetChild(i);
                        PlanBox box = shell[i];
                        bool same = piece.name == box.Label &&
                            (piece.localPosition - new Vector3(box.X, box.Y, box.Z)).sqrMagnitude < 1e-8f &&
                            (piece.localScale - new Vector3(box.SizeX, box.SizeY, box.SizeZ)).sqrMagnitude < 1e-8f &&
                            Quaternion.Angle(piece.localRotation, Quaternion.identity) < .01f &&
                            piece.TryGetComponent(out BoxCollider _) && piece.gameObject.layer == architecture;
                        if (!same)
                        {
                            defects++;
                            Debug.LogError($"Seed {seed}: generated piece {i} '{piece.name}' differs from EstatePlan '{box.Label}'.");
                        }
                        compared++;
                    }

                    // Annex: the frame (door centre, quarter turns) and every AnnexPlan part, pitch included.
                    Transform annex = view.Annex;
                    PlanDoor annexDoor = plan.Door(plan.AnnexRoom, plan.AnnexWall);
                    if ((annex.localPosition - new Vector3(annexDoor.X, 0f, annexDoor.Z)).sqrMagnitude > 1e-8f ||
                        Quaternion.Angle(annex.localRotation, Quaternion.Euler(0f, plan.AnnexWall * 90f, 0f)) > .01f)
                    {
                        defects++;
                        Debug.LogError($"Seed {seed}: annex frame differs from EstatePlan (door {plan.AnnexRoom}/{plan.AnnexWall}).");
                    }
                    List<AnnexPlan.Part> parts = AnnexPlan.Parts();
                    for (int i = 0; i < parts.Count; i++)
                    {
                        AnnexPlan.Part part = parts[i];
                        Transform piece = i < annex.childCount ? annex.GetChild(i) : null;
                        plan.AnnexToPlan(part.X, part.Z, out float px, out float pz);
                        bool same = piece != null && piece.name == part.Name &&
                            (piece.localPosition - new Vector3(part.X, part.Y, part.Z)).sqrMagnitude < 1e-8f &&
                            (piece.localScale - new Vector3(part.SizeX, part.SizeY, part.SizeZ)).sqrMagnitude < 1e-8f &&
                            Quaternion.Angle(piece.localRotation, Quaternion.Euler(part.Pitch, 0f, 0f)) < .01f &&
                            piece.TryGetComponent(out BoxCollider _) && piece.gameObject.layer == architecture &&
                            piece.TryGetComponent(out MeshRenderer _) == part.Visible;
                        Vector3 inGrid = view.transform.InverseTransformPoint(piece != null ? piece.position : Vector3.zero);
                        same &= Mathf.Abs(inGrid.x - px) < 1e-3f && Mathf.Abs(inGrid.z - pz) < 1e-3f;
                        if (!same)
                        {
                            defects++;
                            Debug.LogError($"Seed {seed}: annex part {i} '{(piece != null ? piece.name : "missing")}' differs from AnnexPlan '{part.Name}'.");
                        }
                        compared++;
                    }

                    // Collision proxies built before the bake, then the envelope built after it.
                    ModularHouseArt.FittingCollision(view, architecture);
                    EstateEnvelope.Install(view, null, null);
                    compared += CompareProxies(seed, view, generated.Find("Story collision"), plan.StoryBoxes(), ref defects);
                    compared += CompareProxies(seed, view, generated.Find("Porch rail collision"), plan.PorchRails, ref defects);
                    Transform envelope = view.transform.Find("Estate envelope");
                    for (int i = 0; i < plan.Envelope.Count; i++)
                    {
                        PlanBox box = plan.Envelope[i];
                        Transform piece = envelope != null && i < envelope.childCount ? envelope.GetChild(i) : null;
                        bool same = piece != null && piece.name == box.Label &&
                            (piece.localPosition - new Vector3(box.X, box.Y, box.Z)).sqrMagnitude < 1e-8f &&
                            (piece.localScale - new Vector3(box.SizeX, box.SizeY, box.SizeZ)).sqrMagnitude < 1e-8f &&
                            Quaternion.Angle(piece.localRotation, Quaternion.identity) < .01f &&
                            piece.TryGetComponent(out BoxCollider _) && piece.gameObject.layer == architecture &&
                            piece.TryGetComponent(out MeshRenderer renderer) &&
                            (box.Kind != PlanPieceKind.Roof || renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On);
                        if (!same)
                        {
                            defects++;
                            Debug.LogError($"Seed {seed}: envelope piece {i} '{(piece != null ? piece.name : "missing")}' differs from EstatePlan '{box.Label}'.");
                        }
                        compared++;
                    }
                    UnityEngine.Object.DestroyImmediate(view.gameObject);
                }
            }
            finally
            {
                if (previousScene.IsValid()) SceneManager.SetActiveScene(previousScene);
                EditorSceneManager.CloseScene(scene, true);
            }
            string summary = $"Estate coverage: {houses} pure houses, {compared} instantiated pieces compared, {defects} defects.";
            if (defects == 0) Debug.Log(summary);
            else throw new InvalidOperationException(summary);
        }

        // Collider boxes (proxies carry a BoxCollider sized in local space on an unscaled, unrotated transform).
        private static int CompareProxies(int seed, ModularGridView view, Transform root, List<PlanBox> boxes, ref int defects)
        {
            int architecture = LayerMask.NameToLayer("Architecture");
            for (int i = 0; i < boxes.Count; i++)
            {
                PlanBox box = boxes[i];
                Transform piece = root != null && i < root.childCount ? root.GetChild(i) : null;
                bool same = piece != null && piece.TryGetComponent(out BoxCollider collider) &&
                    piece.gameObject.layer == architecture &&
                    Quaternion.Angle(Quaternion.Inverse(view.transform.rotation) * piece.rotation, Quaternion.identity) < .01f &&
                    (view.transform.InverseTransformPoint(piece.TransformPoint(collider.center)) - new Vector3(box.X, box.Y, box.Z)).sqrMagnitude < 1e-6f &&
                    (Vector3.Scale(collider.size, piece.lossyScale) - new Vector3(box.SizeX, box.SizeY, box.SizeZ)).sqrMagnitude < 1e-6f;
                if (!same)
                {
                    defects++;
                    Debug.LogError($"Seed {seed}: {box.Label} {i} '{(piece != null ? piece.name : "missing")}' differs from EstatePlan.");
                }
            }
            if (root == null || root.childCount != boxes.Count)
            {
                defects++;
                Debug.LogError($"Seed {seed}: {(root != null ? root.name : "proxy root")} has {(root != null ? root.childCount : 0)} boxes, EstatePlan {boxes.Count}.");
            }
            return boxes.Count;
        }

        [MenuItem("Sneak House/PCG/Open Modular Grid Preview")]
        public static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("Open the modular grid preview outside Play Mode.");
                return;
            }

            Scene previousScene = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                ModularGridView view = CreateGrid(scene, 12345, 12);
                Selection.activeGameObject = view.gameObject;
                if (SceneView.lastActiveSceneView != null)
                    SceneView.lastActiveSceneView.Frame(BoundsFor(view), false);
            }
            catch
            {
                EditorSceneManager.CloseScene(scene, true);
                throw;
            }
            finally
            {
                if (previousScene.IsValid() && previousScene.isLoaded)
                    SceneManager.SetActiveScene(previousScene);
            }
        }

        // Unity -batchmode -executeMethod SneakHouse.EditorTools.ModularGridPreview.RenderBatch
        // -pcgPreviewOutput <new PNG path> [-pcgPreviewSeed <int>] [-pcgPreviewRooms <int>]
        public static void RenderBatch()
        {
            string output = Argument("-pcgPreviewOutput", null);
            if (string.IsNullOrEmpty(output)) throw new ArgumentException("-pcgPreviewOutput is required.");
            int seed = int.Parse(Argument("-pcgPreviewSeed", "12345"));
            int count = int.Parse(Argument("-pcgPreviewRooms", "12"));
            Scene scene = EditorSceneManager.NewPreviewScene();
            RenderTexture target = null;
            Texture2D image = null;
            Camera camera = null;
            Material floorMaterial = null, wallMaterial = null;
            Material lootMaterial = null, resourceMaterial = null, patrolMaterial = null, enemyMaterial = null;
            Material exitMaterial = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                ModularGridView view = CreateGrid(scene, seed, count);
                Shader shader = Shader.Find("Unlit/Color");
                if (shader == null) throw new InvalidOperationException("Unlit/Color shader is unavailable.");
                floorMaterial = new Material(shader) { color = new Color(.31f, .30f, .27f) };
                wallMaterial = new Material(shader) { color = new Color(.075f, .08f, .075f) };
                foreach (Renderer renderer in view.GetComponentsInChildren<Renderer>())
                {
                    renderer.sharedMaterial = renderer.name == "Floor" || renderer.name == "Entrance porch"
                        ? floorMaterial : wallMaterial;
                    if (renderer.name == "Door lintel") renderer.enabled = false;
                }
                lootMaterial = new Material(shader) { color = new Color(.12f, .82f, .75f) };
                resourceMaterial = new Material(shader) { color = new Color(1f, .63f, .18f) };
                patrolMaterial = new Material(shader) { color = new Color(.28f, .54f, .96f) };
                enemyMaterial = new Material(shader) { color = new Color(.93f, .19f, .15f) };
                exitMaterial = new Material(shader) { color = new Color(.94f, .84f, .62f) };
                AddSpawnMarkers(view, lootMaterial, resourceMaterial, patrolMaterial, enemyMaterial, exitMaterial);

                Bounds bounds = BoundsFor(view);

                GameObject cameraObject = new GameObject("Preview Camera");
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
                camera = cameraObject.AddComponent<Camera>();
                camera.scene = scene;
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(bounds.size.x, bounds.size.z) * 0.6f + 2f;
                camera.transform.position = bounds.center + Vector3.up * (bounds.size.magnitude + 20f);
                camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.025f, .03f, .03f);
                camera.farClipPlane = bounds.size.magnitude + 100f;
                target = new RenderTexture(1024, 1024, 24);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                {
                    byte[] png = image.EncodeToPNG();
                    file.Write(png, 0, png.Length);
                }
                Debug.Log($"Modular grid preview: seed={seed}, rooms={count}, output={output}");
            }
            finally
            {
                RenderTexture.active = previous;
                if (camera != null) camera.targetTexture = null;
                if (image != null) UnityEngine.Object.DestroyImmediate(image);
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                if (floorMaterial != null) UnityEngine.Object.DestroyImmediate(floorMaterial);
                if (wallMaterial != null) UnityEngine.Object.DestroyImmediate(wallMaterial);
                if (lootMaterial != null) UnityEngine.Object.DestroyImmediate(lootMaterial);
                if (resourceMaterial != null) UnityEngine.Object.DestroyImmediate(resourceMaterial);
                if (patrolMaterial != null) UnityEngine.Object.DestroyImmediate(patrolMaterial);
                if (enemyMaterial != null) UnityEngine.Object.DestroyImmediate(enemyMaterial);
                if (exitMaterial != null) UnityEngine.Object.DestroyImmediate(exitMaterial);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
        private static void AddSpawnMarkers(ModularGridView view, Material lootMaterial,
            Material resourceMaterial, Material patrolMaterial, Material enemyMaterial, Material exitMaterial)
        {
            foreach (GridSpawnPoint point in view.SpawnPoints)
            {
                PrimitiveType shape;
                Vector3 scale;
                float verticalExtent;
                Material material;
                switch (point.Kind)
                {
                    case GridSpawnKind.Loot:
                        shape = PrimitiveType.Cube; scale = new Vector3(.38f, .38f, .38f);
                        verticalExtent = scale.y * .5f; material = lootMaterial; break;
                    case GridSpawnKind.Resource:
                        shape = PrimitiveType.Sphere; scale = Vector3.one * .42f;
                        verticalExtent = scale.y * .5f; material = resourceMaterial; break;
                    case GridSpawnKind.Patrol:
                        shape = PrimitiveType.Cylinder; scale = new Vector3(.44f, .1f, .44f);
                        verticalExtent = scale.y; material = patrolMaterial; break;
                    case GridSpawnKind.Enemy:
                        shape = PrimitiveType.Capsule; scale = new Vector3(.68f, .7f, .68f);
                        verticalExtent = scale.y; material = enemyMaterial; break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(point.Kind), point.Kind, "Unknown spawn kind.");
                }
                GameObject marker = GameObject.CreatePrimitive(shape);
                marker.name = "Render Candidate / " + point.Kind;
                marker.transform.SetParent(view.transform, false);
                marker.transform.position = view.SpawnPosition(point) + Vector3.up * (verticalExtent + .02f);
                marker.transform.localScale = scale;
                marker.GetComponent<Renderer>().sharedMaterial = material;
                UnityEngine.Object.DestroyImmediate(marker.GetComponent<Collider>());
            }
            GameObject exitMarker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            exitMarker.name = "Render Marker / Exit";
            exitMarker.transform.SetParent(view.transform, false);
            exitMarker.transform.position = view.EntranceExitPosition + Vector3.up * .12f;
            exitMarker.transform.localScale = new Vector3(.72f, .1f, .72f);
            exitMarker.GetComponent<Renderer>().sharedMaterial = exitMaterial;
            UnityEngine.Object.DestroyImmediate(exitMarker.GetComponent<Collider>());

        }


        [MenuItem("Sneak House/PCG/Validate Selected Grid Navigation")]
        public static void ValidateSelected()
        {
            ModularGridView view = Selection.activeGameObject == null
                ? null : Selection.activeGameObject.GetComponent<ModularGridView>();
            if (view == null) throw new InvalidOperationException("Select a Modular Grid Preview object.");
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Validate the preview outside Play Mode.");
            string reason;
            if (ValidateNavigation(view, out reason, true)) Debug.Log("MODULAR NAVIGATION PASS: " + reason, view);
            else Debug.LogError("MODULAR NAVIGATION REJECTED: " + reason, view);
        }

        public static void ValidateBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch validation requires Unity batch mode.");
            var savedScenePaths = new List<string>();
            int unsavedSceneCount = 0;
            string activeScenePath = string.Empty;
            bool activeSceneWasUnsaved = false;
            Scene originalActiveScene = SceneManager.GetActiveScene();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene openScene = SceneManager.GetSceneAt(i);
                if (!openScene.IsValid() || !openScene.isLoaded) continue;
                if (openScene.isDirty || openScene.GetRootGameObjects().Length > 0)
                    throw new InvalidOperationException(
                        "Batch validation requires clean, empty scenes so it can restore the original scene state.");
                if (string.IsNullOrEmpty(openScene.path)) unsavedSceneCount++;
                else savedScenePaths.Add(openScene.path);
                if (openScene == originalActiveScene)
                {
                    activeScenePath = openScene.path;
                    activeSceneWasUnsaved = string.IsNullOrEmpty(openScene.path);
                }
            }
            if (savedScenePaths.Count > 0 && unsavedSceneCount > 0)
                throw new InvalidOperationException("Batch validation cannot preserve mixed saved and unsaved scene order.");
            if (unsavedSceneCount > 1)
                throw new InvalidOperationException("Cannot restore multiple unsaved empty scenes safely.");
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                if (!scene.IsValid() || !scene.isLoaded)
                    throw new InvalidOperationException("Could not create the temporary validation scene.");
                for (int seed = 0; seed < 10; seed++)
                {
                    ModularGridView view = CreateGrid(scene, seed, 12);
                    string reason;
                    if (!ValidateNavigation(view, out reason, true, seed == 0))
                        throw new InvalidOperationException("Seed " + seed + " rejected: " + reason);
                    Debug.Log("MODULAR PCG metrics seed=" + seed + ": " + reason, view);
                    UnityEngine.Object.DestroyImmediate(view.gameObject);
                }
                ModularGridView blocked = CreateGrid(scene, 42, 2);
                string baseline;
                if (!ValidateNavigation(blocked, out baseline))
                    throw new InvalidOperationException("Unblocked two-room candidate rejected: " + baseline);
                GridSpawnPoint spawn = blocked.SpawnPoints[0];
                Vector3 candidatePosition = blocked.SpawnPosition(spawn);
                GameObject candidateBlocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                candidateBlocker.name = "Validation spawn blocker";
                candidateBlocker.layer = LayerMask.NameToLayer("Architecture");
                SceneManager.MoveGameObjectToScene(candidateBlocker, scene);
                candidateBlocker.transform.position = candidatePosition + Vector3.right * .35f +
                    Vector3.up * (AgentHeight * .5f);
                candidateBlocker.transform.localScale = new Vector3(.08f, AgentHeight, .08f);
                string blockedSpawn;
                bool rejectedBlockedSpawn = !ValidateNavigation(blocked, out blockedSpawn) &&
                    blockedSpawn.Contains("obstructed");
                UnityEngine.Object.DestroyImmediate(candidateBlocker);
                if (!rejectedBlockedSpawn)
                    throw new InvalidOperationException("Blocked spawn candidate was not rejected: " + blockedSpawn);
                Renderer[] floors = blocked.GetComponentsInChildren<Renderer>();
                int direction = 0;
                while ((blocked.Cells[0].Openings & (1 << direction)) == 0) direction++;
                var opening = blocked.Door(0, direction);
                GameObject barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
                barrier.name = "Validation barrier";
                barrier.layer = LayerMask.NameToLayer("Architecture");
                barrier.transform.SetParent(blocked.transform, false);
                barrier.transform.localPosition = opening.Center + Vector3.up * 1.5f;
                barrier.transform.localScale = (direction & 1) == 0
                    ? new Vector3(opening.Width, 3f, .2f) : new Vector3(.2f, 3f, opening.Width);
                string rejection;
                if (ValidateNavigation(blocked, out rejection) || !rejection.Contains("unreachable"))
                    throw new InvalidOperationException("Blocked candidate was not rejected for an unreachable room: " + rejection);
                barrier.SetActive(false);
                int found = 0;
                foreach (Renderer floor in floors)
                {
                    if (floor.name != "Floor" || ++found != 2) continue;
                    floor.gameObject.SetActive(false);
                    break;
                }
                string missingFloor;
                if (ValidateNavigation(blocked, out missingFloor) || !missingFloor.Contains("floors, found"))
                    throw new InvalidOperationException("Missing floor was not rejected: " + missingFloor);
                foreach (Renderer floor in floors)
                {
                    if (floor.name == "Floor") floor.gameObject.SetActive(true);
                    if (floor.name == "Entrance porch") floor.gameObject.SetActive(false);
                }
                string missingEntrance;
                if (ValidateNavigation(blocked, out missingEntrance) || !missingEntrance.Contains("Entrance porch"))
                    throw new InvalidOperationException("Missing entrance was not rejected: " + missingEntrance);
                Renderer porch = null;
                foreach (Renderer floor in floors)
                    if (floor.name == "Entrance porch") porch = floor;
                if (porch == null) throw new InvalidOperationException("Test porch was not generated.");
                porch.gameObject.SetActive(true);
                GameObject exteriorBarrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
                exteriorBarrier.name = "Validation exterior barrier";
                exteriorBarrier.layer = LayerMask.NameToLayer("Architecture");
                exteriorBarrier.transform.SetParent(blocked.transform, false);
                exteriorBarrier.transform.position = porch.bounds.center + Vector3.forward * 3f + Vector3.up * 1.5f;
                exteriorBarrier.transform.localScale = new Vector3(6f, 3f, .2f);
                string blockedExit;
                if (ValidateNavigation(blocked, out blockedExit) || !blockedExit.Contains("unreachable"))
                    throw new InvalidOperationException("Blocked exterior exit was not rejected: " + blockedExit);
                Debug.Log("MODULAR NAVIGATION PASS: 10 seeds; blocked spawn, doorway, missing floor, missing porch, and blocked exit rejected.");
            }
            finally
            {
                RestoreEmptyScenes(savedScenePaths, unsavedSceneCount, activeScenePath,
                    activeSceneWasUnsaved);
            }
        }
        private static void RestoreEmptyScenes(List<string> savedScenePaths, int unsavedSceneCount,
            string activeScenePath, bool activeSceneWasUnsaved)
        {
            Scene firstRestored = default;
            Scene activeRestored = default;
            bool hasRestoredScene = false;
            foreach (string path in savedScenePaths)
            {
                Scene restored = EditorSceneManager.OpenScene(path,
                    hasRestoredScene ? OpenSceneMode.Additive : OpenSceneMode.Single);
                if (!firstRestored.IsValid()) firstRestored = restored;
                if (path == activeScenePath) activeRestored = restored;
                hasRestoredScene = true;
            }
            for (int i = 0; i < unsavedSceneCount; i++)
            {
                Scene restored = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                    hasRestoredScene ? NewSceneMode.Additive : NewSceneMode.Single);
                if (!firstRestored.IsValid()) firstRestored = restored;
                if (activeSceneWasUnsaved && !activeRestored.IsValid()) activeRestored = restored;
                hasRestoredScene = true;
            }
            if (!hasRestoredScene)
                firstRestored = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!activeRestored.IsValid()) activeRestored = firstRestored;
            if (activeRestored.IsValid() && activeRestored.isLoaded)
                SceneManager.SetActiveScene(activeRestored);
        }


        private static bool ValidateNavigation(ModularGridView view, out string reason,
            bool requireEnemyCandidate = false, bool verifyMetricHidingInputs = false)
        {
            if (NavMesh.CalculateTriangulation().vertices.Length != 0)
                throw new InvalidOperationException("Other NavMesh data is active. Close it before validating the preview.");
            foreach (OffMeshLink link in UnityEngine.Object.FindObjectsByType<OffMeshLink>(FindObjectsSortMode.None))
                if (link.isActiveAndEnabled)
                    throw new InvalidOperationException("An OffMeshLink is active; validate in an isolated scene.");
            foreach (Unity.AI.Navigation.NavMeshLink link in UnityEngine.Object.FindObjectsByType<Unity.AI.Navigation.NavMeshLink>(FindObjectsSortMode.None))
                if (link.isActiveAndEnabled)
                    throw new InvalidOperationException("A NavMeshLink is active; validate in an isolated scene.");
            int layer = LayerMask.NameToLayer("Architecture");
            if (layer < 0) throw new InvalidOperationException("Architecture layer is missing.");
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(view.transform, 1 << layer, NavMeshCollectGeometry.PhysicsColliders,
                0, new List<NavMeshBuildMarkup>(), sources);
            if (sources.Count == 0) { reason = "No navigation geometry found."; return false; }
            Bounds bounds = BoundsFor(view);
            bounds.Expand(new Vector3(2f, 4f, 2f));
            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = AgentRadius; settings.agentHeight = AgentHeight; settings.agentClimb = .24f;
            settings.overrideVoxelSize = true; settings.voxelSize = .09f;
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null) { reason = "NavMesh could not be built."; return false; }
            NavMeshDataInstance instance = default;
            try
            {
                instance = NavMesh.AddNavMeshData(data);
                Debug.Log("MODULAR NAVIGATION diagnostics: sources=" + sources.Count +
                    ", vertices=" + NavMesh.CalculateTriangulation().vertices.Length + ", bounds=" + bounds);
                Renderer[] renderers = view.GetComponentsInChildren<Renderer>();
                var floors = new List<Vector3>();
                Renderer porch = null;
                foreach (Renderer renderer in renderers)
                {
                    if (renderer.name == "Floor") floors.Add(renderer.bounds.center + Vector3.up * .1f);
                    else if (renderer.name == "Entrance porch") porch = renderer;
                }
                if (porch == null) { reason = "Entrance porch is missing."; return false; }
                int expectedFloors = new SerializedObject(view).FindProperty("generatedRoomCount").intValue;
                if (floors.Count != expectedFloors || expectedFloors == 0)
                { reason = "Expected " + expectedFloors + " floors, found " + floors.Count + "."; return false; }
                NavMeshHit start;
                Vector3 exterior = porch.bounds.center +
                    Vector3.back * (porch.bounds.extents.z - .6f) + Vector3.up * .1f;
                if (!NavMesh.SamplePosition(exterior, out start, .5f, NavMesh.AllAreas))
                { reason = "Outside entrance approach is off NavMesh."; return false; }
                var path = new NavMeshPath();
                for (int i = 0; i < floors.Count; i++)
                {
                    NavMeshHit end;
                    if (!NavMesh.SamplePosition(floors[i], out end, .5f, NavMesh.AllAreas))
                    { reason = "Floor " + i + " is off NavMesh."; return false; }
                    if (!NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path) ||
                        path.status != NavMeshPathStatus.PathComplete)
                    { reason = "Floor " + i + " is unreachable from outside entrance."; return false; }
                }
                Physics.SyncTransforms();

                int enemyCandidates = 0;
                foreach (GridSpawnPoint point in view.SpawnPoints)
                {
                    Vector3 candidate = view.SpawnPosition(point);
                    if (!NavMesh.SamplePosition(candidate, out NavMeshHit candidateHit,
                        SpawnSampleTolerance, NavMesh.AllAreas))
                    { reason = point.Kind + " candidate in room " + point.RoomIndex + " is off NavMesh."; return false; }
                    if ((candidateHit.position - candidate).sqrMagnitude >
                        SpawnSampleTolerance * SpawnSampleTolerance)
                    { reason = point.Kind + " candidate in room " + point.RoomIndex + " is too far from NavMesh."; return false; }
                    Vector3 capsuleBottom = candidateHit.position + Vector3.up * AgentRadius;
                    Vector3 capsuleTop = candidateHit.position + Vector3.up * (AgentHeight - AgentRadius);
                    if (Physics.CheckCapsule(capsuleBottom, capsuleTop, AgentRadius, 1 << layer,
                        QueryTriggerInteraction.Ignore))
                    { reason = point.Kind + " candidate in room " + point.RoomIndex + " is obstructed."; return false; }
                    if (point.Kind == GridSpawnKind.Enemy) enemyCandidates++;
                }
                if (requireEnemyCandidate && enemyCandidates == 0)
                { reason = "No enemy spawn candidates exist outside the safe zone."; return false; }
                reason = floors.Count + " floors reachable; " + view.SpawnPoints.Count +
                    " candidates valid; " + enemyCandidates + " enemy candidates.";
                if (requireEnemyCandidate)
                {
                    if (!LevelMetricsSampler.TryMeasure(view, Array.Empty<Vector3>(),
                        out LevelMetrics metrics, out string metricsFailure))
                    { reason = "Layout metrics failed: " + metricsFailure; return false; }
                    if (metrics.RouteLength <= 0f || metrics.PatrolCoverage < 0f ||
                        metrics.PatrolCoverage > 1f || metrics.NearbyHidingSpots < 0 ||
                        metrics.ClosestPatrolDistance <= 0f)
                    { reason = "Layout metrics are outside expected ranges."; return false; }
                    reason += string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        " L={0:F1} C-Los={1:P0} H={2} T={3:F1} soft-hide={4}/{5} route-los-gap={6}",
                        metrics.RouteLength, metrics.PatrolCoverage, metrics.NearbyHidingSpots,
                        metrics.ClosestPatrolDistance, metrics.LootCandidatesWithNearbyHidingSpotCount,
                        metrics.LootCandidateCount, metrics.HasRouteSampleOutsidePatrolLineOfSight);
                }
                if (verifyMetricHidingInputs) ValidateMetricHidingInputs(view);
                return true;
            }
            finally
            {
                if (instance.valid) instance.Remove();
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        private static void ValidateMetricHidingInputs(ModularGridView view)
        {
            Vector3 hiding = Vector3.zero;
            bool foundLoot = false;
            foreach (GridSpawnPoint point in view.SpawnPoints)
            {
                if (point.Kind != GridSpawnKind.Loot) continue;
                hiding = view.SpawnPosition(point);
                foundLoot = true;
                break;
            }
            if (!foundLoot) throw new InvalidOperationException("Metric fixture has no loot candidate.");
            Vector3[] duplicateHiding = { hiding, hiding };
            int withinFiveMetres = 0;
            foreach (GridSpawnPoint point in view.SpawnPoints)
                if (point.Kind == GridSpawnKind.Loot && (view.SpawnPosition(point) - hiding).sqrMagnitude <= 25f)
                    withinFiveMetres++;
            if (!LevelMetricsSampler.TryMeasure(view, duplicateHiding,
                out LevelMetrics duplicateMetrics, out string duplicateFailure) ||
                duplicateMetrics.NearbyHidingSpots != 1 ||
                duplicateMetrics.LootCandidatesWithNearbyHidingSpotCount != withinFiveMetres ||
                duplicateMetrics.LootCandidateCount == 0)
                throw new InvalidOperationException("Duplicate hiding approaches were not deduplicated: " + duplicateFailure);

            var hidingAtEveryLoot = new List<Vector3>();
            foreach (GridSpawnPoint point in view.SpawnPoints)
                if (point.Kind == GridSpawnKind.Loot) hidingAtEveryLoot.Add(view.SpawnPosition(point));
            if (!LevelMetricsSampler.TryMeasure(view, hidingAtEveryLoot,
                out LevelMetrics fullHidingMetrics, out string fullHidingFailure) ||
                fullHidingMetrics.LootCandidateCount != hidingAtEveryLoot.Count ||
                !fullHidingMetrics.EveryLootCandidateHasNearbyHidingSpot)
                throw new InvalidOperationException("Hiding within 5 m of every loot candidate was not measured: " +
                    fullHidingFailure);

            Vector3[] offNavMeshHiding = { view.EntranceExitPosition + Vector3.up * 50f };
            bool invalidAccepted = LevelMetricsSampler.TryMeasure(view, offNavMeshHiding,
                out _, out string invalidFailure);
            if (invalidAccepted ||
                invalidFailure.IndexOf("hiding", System.StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidOperationException(
                    "Off-NavMesh hiding input did not fail for the expected reason: " + invalidFailure);
        }

        private static ModularGridView CreateGrid(Scene scene, int seed, int count)
        {
            GameObject root = new GameObject("Modular Grid Preview");
            SceneManager.MoveGameObjectToScene(root, scene);
            ModularGridView view = root.AddComponent<ModularGridView>();
            view.Generate(seed, count);
            return view;
        }

        private static Bounds BoundsFor(ModularGridView view)
        {
            Renderer[] renderers = view.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) throw new InvalidOperationException("Grid has no geometry.");
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static string Argument(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] != name) continue;
                if (i + 1 >= args.Length || args[i + 1].StartsWith("-pcgPreview", StringComparison.Ordinal))
                    throw new ArgumentException(name + " requires a value.");
                return args[i + 1];
            }
            return fallback;
        }
    }
}
