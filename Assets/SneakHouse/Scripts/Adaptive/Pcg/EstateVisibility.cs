using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace SneakHouse.Pcg
{
    [DisallowMultipleComponent]
    public sealed class EstateVisibility : MonoBehaviour
    {
        private const float EdgeMargin = .02f;
        private const float DetailPixels = 8f;
        private static readonly ProfilerMarker CullMarker = new ProfilerMarker("EstateVisibility.PreCull");

        [Header("Installed (eligible trims only)")]
        [SerializeField] private int originalTrimRenderers, batchedTrimRenderers;
        [SerializeField] private int managedRooms, managedDecorRenderers;
        [Header("Last first-person gameplay render")]
        [SerializeField] private int lastOccludedRooms, lastOccludedRenderers, lastLodRenderers;

        private Room[] rooms;
        private Transform grid;
        private readonly List<Wall> activeWalls = new List<Wall>(4);
        private readonly List<HiddenRenderer> hidden = new List<HiddenRenderer>();
        private readonly List<Mesh> combinedMeshes = new List<Mesh>();

        private sealed class Room
        {
            internal Rect Rect;
            internal Bounds ArtBounds;
            internal readonly List<Wall> Walls = new List<Wall>(4);
            internal readonly List<Fixture> Fixtures = new List<Fixture>();
        }

        private readonly struct Wall
        {
            internal readonly MeshRenderer Renderer;
            internal readonly Bounds Bounds;
            internal readonly int Axis;

            internal Wall(MeshRenderer renderer, Bounds bounds, int axis)
            {
                Renderer = renderer;
                Bounds = bounds;
                Axis = axis;
            }
        }

        private readonly struct Fixture
        {
            internal readonly MeshRenderer[] Renderers;
            internal readonly Bounds Bounds;
            internal readonly bool TinyDetail;

            internal Fixture(MeshRenderer[] renderers, Bounds bounds, bool tinyDetail)
            {
                Renderers = renderers;
                Bounds = bounds;
                TinyDetail = tinyDetail;
            }
        }

        private readonly struct HiddenRenderer
        {
            internal readonly MeshRenderer Renderer;
            internal readonly bool ShadowOnly;

            internal HiddenRenderer(MeshRenderer renderer, bool shadowOnly)
            {
                Renderer = renderer;
                ShadowOnly = shadowOnly;
            }
        }

        public static void Install(ModularGridView view)
        {
            Transform geometry = LatestChild(view.transform, "Generated Modular Grid");
            Transform dressing = geometry != null ? LatestChild(geometry, "Hollow House dressing") : null;
            if (dressing == null || geometry.TryGetComponent<EstateVisibility>(out _)) return;

            var visibility = geometry.gameObject.AddComponent<EstateVisibility>();
            visibility.Build(view, dressing, LatestChild(view.transform, "Estate collections"));
        }

        private static Transform LatestChild(Transform parent, string name)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child.name == name && child.gameObject.activeSelf) return child;
            }
            return null;
        }

        private void Build(ModularGridView view, Transform dressing, Transform collections)
        {
            grid = view.transform;
            rooms = new Room[view.Cells.Count];
            for (int i = 0; i < rooms.Length; i++) rooms[i] = new Room { Rect = view.RoomRect(i) };
            Matrix4x4 toGrid = grid.worldToLocalMatrix;

            // Only intact, opaque, generated wall cubes are occluders; never infer walls from graph links.
            Mesh cube = transform.Find("Floor").GetComponent<MeshFilter>().sharedMesh;
            foreach (Transform child in transform)
            {
                if (child.name != "Wall" || child.localRotation != Quaternion.identity ||
                    !child.TryGetComponent(out MeshFilter filter) || filter.sharedMesh != cube ||
                    !child.TryGetComponent(out MeshRenderer renderer) || !Opaque(renderer.sharedMaterial)) continue;
                var bounds = EstateArt.TransformBounds(cube.bounds, toGrid * child.localToWorldMatrix);
                int axis = bounds.size.x < bounds.size.z ? 0 : 2;
                var wall = new Wall(renderer, bounds, axis);
                foreach (Room room in rooms)
                {
                    Vector3 offset = Vector3.zero;
                    offset[axis] = bounds.extents[axis] + EdgeMargin;
                    if (Contains(room.Rect, bounds.center - offset) || Contains(room.Rect, bounds.center + offset))
                        room.Walls.Add(wall);
                }
            }

            var batches = new Dictionary<(int room, Material material), List<MeshRenderer>>();
            var components = new List<Component>();
            var renderers = new List<MeshRenderer>();
            foreach (Transform child in dressing)
            {
                if (child.name == "Wall nook")
                {
                    foreach (Transform prop in child) Register(prop);
                }
                else if (Trim(child.name) || child.name == "potted_plant_04" || child.name == "brass_diya_lantern")
                    Register(child);
            }
            if (collections != null)
            {
                foreach (Transform nook in collections)
                {
                    if (nook.name != "Wall nook") continue;
                    foreach (Transform child in nook)
                    {
                        if (child.name == "Estate wall collection")
                        {
                            foreach (Transform prop in child) Register(prop);
                        }
                        else if (Trim(child.name)) Register(child);
                    }
                }
            }
            foreach (var entry in batches) Batch(entry.Key.room, entry.Key.material, entry.Value);
            foreach (Room room in rooms)
                if (room.Fixtures.Count > 0) managedRooms++;
            hidden.Capacity = managedDecorRenderers;
            Debug.Log($"Estate visibility: trim renderers {originalTrimRenderers} → {batchedTrimRenderers}; " +
                $"{managedDecorRenderers} decorative renderers in {managedRooms} rooms eligible for culling.", this);

            void Register(Transform prop)
            {
                // Dread moves these shelf props directly without attaching a component.
                if (prop.name == "Ancestor bust" || prop.name == "Mourning shrine") return;
                if (Trim(prop.name))
                {
                    if (!prop.TryGetComponent(out MeshRenderer trim) || !prop.TryGetComponent(out MeshFilter filter) ||
                        filter.sharedMesh == null || !filter.sharedMesh.isReadable || !Opaque(trim.sharedMaterial)) return;
                    int room = RoomAt(toGrid.MultiplyPoint3x4(trim.bounds.center), EdgeMargin);
                    if (room < 0) return;
                    var key = (room, trim.sharedMaterial);
                    if (!batches.TryGetValue(key, out List<MeshRenderer> parts))
                        batches.Add(key, parts = new List<MeshRenderer>());
                    parts.Add(trim);
                    return;
                }

                // Allow only self-contained static mesh hierarchies. Any gameplay/animation component opts out.
                prop.GetComponentsInChildren(true, components);
                renderers.Clear();
                Bounds bounds = default;
                foreach (Component component in components)
                {
                    if (component is Transform || component is MeshFilter) continue;
                    if (!(component is MeshRenderer renderer) || !renderer.enabled || renderer.forceRenderingOff ||
                        !renderer.gameObject.activeInHierarchy || renderer.shadowCastingMode == ShadowCastingMode.TwoSided ||
                        renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly) return;
                    Bounds part = EstateArt.TransformBounds(renderer.localBounds, toGrid * renderer.localToWorldMatrix);
                    if (renderers.Count == 0) bounds = part;
                    else bounds.Encapsulate(part);
                    renderers.Add(renderer);
                }
                if (renderers.Count == 0) return;
                int index = RoomAt(bounds.center);
                if (index < 0) return;
                Room roomArt = rooms[index];
                if (!Contains(roomArt.Rect, bounds.min) || !Contains(roomArt.Rect, bounds.max) ||
                    bounds.min.y < -EdgeMargin || bounds.max.y > 3f) return;
                if (roomArt.Fixtures.Count == 0) roomArt.ArtBounds = bounds;
                else roomArt.ArtBounds.Encapsulate(bounds);
                roomArt.Fixtures.Add(new Fixture(renderers.ToArray(), bounds, Detail(prop.name)));
                managedDecorRenderers += renderers.Count;
            }
        }

        private static bool Opaque(Material material) => material != null &&
            material.renderQueue <= (int)RenderQueue.GeometryLast && material.GetTag("RenderType", false) == "Opaque";

        private static bool Trim(string name) => name switch
        {
            "Timber skirting" or "Timber dado rail" or "Panel return" or "Timber header" or "Timber jamb" or
            "Haunched arch" or "Estate lintel seal" or "Corner timber post" or "Ceiling timber beam" or
            "Gallery girder" or "Estate wainscot" or "Boiler-room plaster" or "Collection sill" or "Lantern shelf" => true,
            _ => false
        };

        private static bool Detail(string name) => name switch
        {
            "brass_candleholders" or "book_encyclopedia_set_01" or "Brass votive candles" or
            "Survey binoculars" or "Catalogue volumes" => true,
            _ => false
        };

        private int RoomAt(Vector3 position, float margin = 0f)
        {
            for (int i = 0; i < rooms.Length; i++)
                if (Contains(rooms[i].Rect, position, margin)) return i;
            return -1;
        }

        private static bool Contains(Rect room, Vector3 point, float margin = 0f) =>
            point.x >= room.xMin - margin && point.x <= room.xMax + margin &&
            point.z >= room.yMin - margin && point.z <= room.yMax + margin;

        private void Batch(int room, Material material, List<MeshRenderer> sources)
        {
            originalTrimRenderers += sources.Count;
            batchedTrimRenderers++;
            if (sources.Count < 2) return;

            var instances = new CombineInstance[sources.Count];
            Matrix4x4 toBatch = transform.worldToLocalMatrix;
            for (int i = 0; i < sources.Count; i++)
            {
                MeshRenderer part = sources[i];
                instances[i] = new CombineInstance
                {
                    mesh = part.GetComponent<MeshFilter>().sharedMesh,
                    transform = toBatch * part.localToWorldMatrix
                };
            }
            var mesh = new Mesh { name = $"Room {room} trim / {material.name}" };
            mesh.CombineMeshes(instances);
            mesh.UploadMeshData(true);
            combinedMeshes.Add(mesh);
            var batch = new GameObject(mesh.name);
            batch.transform.SetParent(transform, false);
            batch.AddComponent<MeshFilter>().sharedMesh = mesh;
            batch.AddComponent<MeshRenderer>().sharedMaterial = material;
            foreach (MeshRenderer part in sources) part.enabled = false;
        }

        private void OnEnable()
        {
            Camera.onPreCull += PreCull;
            Camera.onPostRender += PostRender;
        }

        private void OnDisable()
        {
            Camera.onPreCull -= PreCull;
            Camera.onPostRender -= PostRender;
            Restore();
        }

        private void OnDestroy()
        {
            foreach (Mesh mesh in combinedMeshes)
            {
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
        }

        private void PreCull(Camera camera)
        {
            // Built-in pipeline callback sees the pose actually being rendered, including Camera.Render().
            // Fail open for capture, scene, secondary and transition cameras, including nested renders.
            Restore();
            if (rooms == null || camera.targetTexture != null || camera.cameraType != CameraType.Game ||
                camera.orthographic || camera.stereoEnabled || !camera.TryGetComponent(out ChaseCamera chase) ||
                chase.ViewBlend < 1f) return;

            using (CullMarker.Auto())
            {
                Matrix4x4 toCamera = camera.worldToCameraMatrix * grid.localToWorldMatrix;
                Vector3 eye = toCamera.inverse.MultiplyPoint3x4(Vector3.zero);
                int current = eye.y > EdgeMargin && eye.y < 3f - EdgeMargin ? RoomAt(eye) : -1;
                lastOccludedRooms = lastOccludedRenderers = lastLodRenderers = 0;
                if (current < 0) return;
                Matrix4x4 projection = camera.projectionMatrix;
                // Oblique or blended projections do not have the expected eye and near planes.
                if (projection.m30 != 0f || projection.m31 != 0f || projection.m32 != -1f || projection.m33 != 0f ||
                    projection.m20 != 0f || projection.m21 != 0f) return;
                Matrix4x4 toClip = projection * toCamera;
                float near = camera.nearClipPlane;
                float xLimit = 2f * DetailPixels / camera.pixelWidth, yLimit = 2f * DetailPixels / camera.pixelHeight;
                int mask = camera.cullingMask;
                activeWalls.Clear();
                foreach (Wall wall in rooms[current].Walls)
                {
                    MeshRenderer renderer = wall.Renderer;
                    if (renderer != null && renderer.enabled && !renderer.forceRenderingOff &&
                        renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly && renderer.gameObject.activeInHierarchy &&
                        (mask & (1 << renderer.gameObject.layer)) != 0)
                        activeWalls.Add(wall);
                }

                for (int i = 0; i < rooms.Length; i++)
                {
                    Room room = rooms[i];
                    if (room.Fixtures.Count == 0) continue;
                    bool occluded = false;
                    if (i != current)
                    {
                        foreach (Wall wall in activeWalls)
                        {
                            if (!BehindWall(room.ArtBounds, eye, wall, toCamera, near)) continue;
                            occluded = true;
                            lastOccludedRooms++;
                            break;
                        }
                    }
                    foreach (Fixture fixture in room.Fixtures)
                    {
                        if (occluded) lastOccludedRenderers += Hide(fixture);
                        else if (i != current && fixture.TinyDetail &&
                            BelowDetailSize(fixture.Bounds, toClip, near, xLimit, yLimit))
                            lastLodRenderers += Hide(fixture);
                    }
                }
            }
        }

        private static bool BehindWall(Bounds target, Vector3 eye, Wall wall, Matrix4x4 toCamera, float near)
        {
            int axis = wall.Axis, tangent = 2 - axis;
            Vector3 min = wall.Bounds.min, max = wall.Bounds.max;
            Vector3 targetMin = target.min, targetMax = target.max;
            float face;
            if (eye[axis] < min[axis] - EdgeMargin && targetMin[axis] > max[axis]) face = min[axis];
            else if (eye[axis] > max[axis] + EdgeMargin && targetMax[axis] < min[axis]) face = max[axis];
            else return false;

            // Perspective projection of a box entirely behind the wall is the hull of its projected corners.
            // Test the front face, inset edges, and near clip so a clipped wall never hides visible art.
            for (int i = 0; i < 8; i++)
            {
                Vector3 ray = Corner(targetMin, targetMax, i) - eye;
                Vector3 hit = eye + ray * ((face - eye[axis]) / ray[axis]);
                if (hit[tangent] <= min[tangent] + EdgeMargin || hit[tangent] >= max[tangent] - EdgeMargin ||
                    hit.y <= min.y + EdgeMargin || hit.y >= max.y - EdgeMargin ||
                    toCamera.MultiplyPoint3x4(hit).z >= -near - EdgeMargin) return false;
            }
            return true;
        }

        private static bool BelowDetailSize(Bounds bounds, Matrix4x4 toClip, float near, float xLimit, float yLimit)
        {
            Vector3 min = bounds.min, max = bounds.max;
            Vector2 lowest = Vector2.positiveInfinity, highest = Vector2.negativeInfinity;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = Corner(min, max, i);
                Vector4 clip = toClip * new Vector4(corner.x, corner.y, corner.z, 1f);
                if (clip.w <= near) return false;
                var point = new Vector2(clip.x, clip.y) / clip.w;
                lowest = Vector2.Min(lowest, point);
                highest = Vector2.Max(highest, point);
                if (highest.x - lowest.x > xLimit || highest.y - lowest.y > yLimit) return false;
            }
            return true;
        }

        private static Vector3 Corner(Vector3 min, Vector3 max, int i) =>
            new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);

        private int Hide(Fixture fixture)
        {
            int count = 0;
            foreach (MeshRenderer renderer in fixture.Renderers)
            {
                if (renderer == null || !renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy) continue;
                if (renderer.shadowCastingMode == ShadowCastingMode.On)
                {
                    renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                    hidden.Add(new HiddenRenderer(renderer, true));
                }
                else if (renderer.shadowCastingMode == ShadowCastingMode.Off)
                {
                    renderer.forceRenderingOff = true;
                    hidden.Add(new HiddenRenderer(renderer, false));
                }
                else continue;
                count++;
            }
            return count;
        }

        private void PostRender(Camera _) => Restore();

        private void Restore()
        {
            foreach (HiddenRenderer item in hidden)
            {
                if (item.Renderer == null) continue;
                if (item.ShadowOnly) item.Renderer.shadowCastingMode = ShadowCastingMode.On;
                else item.Renderer.forceRenderingOff = false;
            }
            hidden.Clear();
        }
    }
}
