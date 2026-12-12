using System;
using System.Collections.Generic;
using UnityEngine;

namespace SneakHouse.Pcg
{
    public sealed class ModularGridView : MonoBehaviour
    {
        [SerializeField] private int seed = 12345;
        [SerializeField, Min(1)] private int roomCount = 12;
        [SerializeField, Tooltip("Relative layout-growth preference in N, E, S, W order; falls back to any open direction when needed.")]
        private float[] directionWeights = { 1, 1, 1, 1 };
        [SerializeField, Tooltip("Relative room-role weights in Standard, LootCache, ResourceCache, EnemyNest order. Equal weights allow every role across seeds.")]
        private float[] roomRoleWeights = { 1, 1, 1, 1 };
        [SerializeField, Min(0), Tooltip("Enemy candidates require this many rooms of graph distance beyond the entrance.")]
        private int enemySafeZoneDepth = 1;
        private GridCell[] generatedCells = new GridCell[0];
        private GridSpawnPoint[] spawnPoints = new GridSpawnPoint[0];
        [SerializeField, Tooltip("Signature of generated room topology and roles.")]
        private string generatedSignature = string.Empty;

        public IReadOnlyList<GridCell> Cells => generatedCells;
        public IReadOnlyList<GridSpawnPoint> SpawnPoints => spawnPoints;
        public int GeneratedSeed => generatedSeed;
        public string GeneratedSignature => generatedSignature;
        public Vector3 EntranceExitPosition => transform.TransformPoint(Vector3.back * CellSize);

        public const float CellSize = 6f;
        private const float WallHeight = 3f;
        private const float WallThickness = 0.2f;
        private const float DoorHeight = 2.3f;
        private Rect[] rooms = Array.Empty<Rect>();
        private Passage[] passages = Array.Empty<Passage>();
        internal Rect RoomRect(int room) => rooms[room];
        internal Passage Door(int room, int direction) => passages[room * 4 + direction];
        internal Rect Footprint { get; private set; }
        internal Transform Annex { get; private set; }
        internal int AnnexRoom { get; private set; } = -1;
        internal int AnnexWall { get; private set; } = -1;
        internal bool IsAnnexEntrance(int room, int direction) => room == AnnexRoom && direction == AnnexWall;

        internal readonly struct Passage
        {
            internal readonly Vector3 Center;
            internal readonly float Width;
            internal readonly bool Continuous;

            internal Passage(Vector3 center, float width, bool continuous)
            {
                Center = center;
                Width = width;
                Continuous = continuous;
            }
        }
        [SerializeField, HideInInspector] private Transform generated;
        [SerializeField, Tooltip("Seed used for the currently generated grid.")]
        private int generatedSeed;
        [SerializeField, HideInInspector] private int generatedRoomCount;

        public void Generate(int layoutSeed, int count)
        {
            Generate(layoutSeed, count, directionWeights);
        }

        public void Generate(int layoutSeed, int count, float[] weights)
        {
            if (weights == null) throw new ArgumentNullException(nameof(weights));
            int layer = LayerMask.NameToLayer("Architecture");
            if (layer < 0) throw new InvalidOperationException("Architecture layer is missing.");
            GridCell[] cells = ModularGrid.Generate(layoutSeed, count, weights, roomRoleWeights);
            GridSpawnPoint[] plannedSpawnPoints = GridSpawnPlan.Build(cells, enemySafeZoneDepth);

            Clear();
            seed = layoutSeed;
            roomCount = count;
            generatedSeed = layoutSeed;
            generatedRoomCount = count;
            generatedCells = cells;
            spawnPoints = plannedSpawnPoints;
            generatedSignature = ModularGrid.Signature(cells);
            Debug.Log($"Generated modular grid seed={generatedSeed} signature={generatedSignature}", this);
            var root = new GameObject("Generated Modular Grid");
            root.transform.SetParent(transform, false);
            generated = root.transform;

            // Graph coordinates are addresses, not metres. Each strip shares its span so seams line up.
            var random = new System.Random(layoutSeed ^ 0x425941);
            rooms = new Rect[count];
            passages = new Passage[count * 4];
            var indices = new Dictionary<Vector2Int, int>(count);
            int minX = 0, minZ = 0, maxX = 0, maxZ = 0;
            for (int i = 0; i < count; i++)
            {
                var c = cells[i];
                indices.Add(new Vector2Int(c.X, c.Z), i);
                minX = Math.Min(minX, c.X); maxX = Math.Max(maxX, c.X);
                minZ = Math.Min(minZ, c.Z); maxZ = Math.Max(maxZ, c.Z);
            }
            float[] xs = Strips(minX, maxX, random, false);
            float[] zs = Strips(minZ, maxZ, random, true);
            Footprint = Rect.MinMaxRect(xs[0], Mathf.Min(-CellSize * 1.5f, zs[0]),
                xs[xs.Length - 1], zs[zs.Length - 1]);
            SelectAnnexWall(cells, minX, maxX, maxZ, layoutSeed);
            int[] galleries = OpenGalleries(cells, indices, random);
            for (int i = 0; i < count; i++)
            {
                GridCell cell = cells[i];
                int x = cell.X - minX, z = cell.Z - minZ;
                Rect room = rooms[i] = Rect.MinMaxRect(xs[x], zs[z], xs[x + 1], zs[z + 1]);
                Box("Floor", new Vector3(room.center.x, -.1f, room.center.y),
                    new Vector3(room.width, .2f, room.height), layer);
                var address = new Vector2Int(cell.X, cell.Z);
                for (int dir = 0; dir < 4; dir++)
                {
                    bool adjacent = indices.TryGetValue(address + Steps[dir], out int neighbor);
                    if (dir >= 2 && adjacent) continue;
                    bool horizontal = (dir & 1) == 0;
                    float span = horizontal ? room.width : room.height;
                    Vector3 edge = new Vector3(horizontal ? room.center.x : dir == 1 ? room.xMax : room.xMin,
                        0f, horizontal ? (dir == 0 ? room.yMax : room.yMin) : room.center.y);
                    bool porch = i == 0 && dir == 2;
                    bool annex = IsAnnexEntrance(i, dir);
                    if (!porch && !annex && (cell.Openings & (1 << dir)) == 0)
                    {
                        Wall(edge, horizontal, span, layer, "Wall");
                        continue;
                    }
                    bool continuous = (galleries[i] & (1 << dir)) != 0;
                    float width = continuous ? span : porch ? 2.4f : annex ? ModularAnnex.DoorWidth :
                        random.Next(4) == 0 ? 3.1f : 1.95f;
                    float margin = (span - width) * .5f;
                    float shift = porch || annex || continuous ? 0f : random.Next(-1, 2) * Mathf.Min(1.15f, margin - .64f);
                    Vector3 along = horizontal ? Vector3.right : Vector3.forward;
                    var door = new Passage(edge + along * shift, width, continuous);
                    passages[4 * i + dir] = door;
                    if (adjacent) passages[4 * neighbor + (dir ^ 2)] = door;
                    if (continuous) continue;
                    Wall(edge - along * ((span - margin - shift) * .5f), horizontal, margin + shift, layer, "Door side");
                    Wall(edge + along * ((span - margin + shift) * .5f), horizontal, margin - shift, layer, "Door side");
                    float lintel = WallHeight - DoorHeight;
                    Box("Door lintel", door.Center + Vector3.up * (DoorHeight + lintel * .5f), horizontal
                        ? new Vector3(width, lintel, WallThickness) : new Vector3(WallThickness, lintel, width), layer);
                }
            }
            Box("Entrance porch", new Vector3(0f, -.1f, -CellSize), new Vector3(CellSize, .2f, CellSize), layer);
            Annex = ModularAnnex.Build(generated, Door(AnnexRoom, AnnexWall).Center, AnnexWall, layer);
            Rect extension = ModularAnnex.Project(Annex, Rect.MinMaxRect(-ModularAnnex.RoomWidth * .5f, 0f,
                ModularAnnex.RoomWidth * .5f, ModularAnnex.RoomEnd));
            Footprint = Rect.MinMaxRect(Mathf.Min(Footprint.xMin, extension.xMin), Mathf.Min(Footprint.yMin, extension.yMin),
                Mathf.Max(Footprint.xMax, extension.xMax), Mathf.Max(Footprint.yMax, extension.yMax));
        }

        private void SelectAnnexWall(GridCell[] cells, int minX, int maxX, int maxZ, int layoutSeed)
        {
            // Reserve a blank wall on the bounding edge so annex clearance never depends on individual bays.
            var random = new System.Random(layoutSeed ^ 0x4C4F4654);
            int choices = 0;
            for (int i = cells.Length > 1 ? 1 : 0; i < cells.Length; i++)
            {
                GridCell cell = cells[i];
                if (cell.Z == maxZ && random.Next(++choices) == 0) { AnnexRoom = i; AnnexWall = 0; }
                if (cell.X == maxX && random.Next(++choices) == 0) { AnnexRoom = i; AnnexWall = 1; }
                if (cell.X == minX && random.Next(++choices) == 0) { AnnexRoom = i; AnnexWall = 3; }
            }
        }

        private static readonly Vector2Int[] Steps =
            { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        private static float[] Strips(int min, int max, System.Random random, bool reservePorch)
        {
            float Span() => random.Next(3) switch { 0 => 4.75f, 1 => 6.25f, _ => 8.5f };
            float[] edges = new float[max - min + 2];
            edges[-min] = -CellSize * .5f;
            edges[1 - min] = CellSize * .5f;
            for (int i = -min - 1; i >= 0; i--)
                edges[i] = edges[i + 1] - (reservePorch && i + min == -1 ? CellSize : Span());
            for (int i = 2 - min; i < edges.Length; i++) edges[i] = edges[i - 1] + Span();
            return edges;
        }

        // Remove two internal partitions at a bend for a walk-through L, then one for a long salon.
        // Never punch through a closed graph edge, share a bay, or absorb the safe foyer.
        private static int[] OpenGalleries(GridCell[] cells, Dictionary<Vector2Int, int> indices, System.Random random)
        {
            var merged = new int[cells.Length];
            if (cells.Length < 5) return merged;
            int start = random.Next(cells.Length - 1);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int n = 0; n < cells.Length - 1; n++)
                {
                    int i = 1 + (start + n) % (cells.Length - 1);
                    if (merged[i] != 0) continue;
                    GridCell c = cells[i];
                    var address = new Vector2Int(c.X, c.Z);
                    for (int a = 0; a < 4; a++)
                    {
                        int b = (a + 1) % 4;
                        int mask = (1 << a) | (pass == 0 ? 1 << b : 0);
                        if ((c.Openings & mask) != mask) continue;
                        int left = indices[address + Steps[a]];
                        if (left == 0 || merged[left] != 0) continue;
                        if (pass == 0)
                        {
                            int right = indices[address + Steps[b]];
                            if (right == 0 || merged[right] != 0) continue;
                            merged[right] = 1 << (b ^ 2);
                        }
                        merged[left] = 1 << (a ^ 2);
                        merged[i] = mask;
                        break;
                    }
                    if (merged[i] != 0) break;
                }
            }
            return merged;
        }

        [ContextMenu("Generate Grid")]
        private void GenerateFromInspector()
        {
            var previousScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            bool changed = UnityEngine.SceneManagement.SceneManager.SetActiveScene(gameObject.scene);
            try { Generate(seed, roomCount); }
            finally
            {
                if (changed && previousScene.IsValid() && previousScene.isLoaded)
                    UnityEngine.SceneManagement.SceneManager.SetActiveScene(previousScene);
            }
        }

        [ContextMenu("Generate Different Grid")]
        private void GenerateDifferentGrid()
        {
            string current = generated == null ? null : ModularGrid.TopologySignature(generatedCells);
            int candidate = seed;
            for (int attempt = 0; attempt < 32; attempt++)
            {
                candidate = unchecked(candidate + 1);
                if (ModularGrid.TopologySignature(ModularGrid.Generate(candidate, roomCount,
                    directionWeights, roomRoleWeights)) == current) continue;
                int previous = seed;
                seed = candidate;
                try { GenerateFromInspector(); }
                catch { seed = previous; throw; }
                return;
            }
            Debug.LogWarning("No different grid found within 32 seeds.", this);
        }
        public Vector3 RoomCenter(int index)
        {
            Vector2 center = rooms[index].center;
            return transform.TransformPoint(new Vector3(center.x, 0f, center.y));
        }

        public Vector3 SpawnPosition(GridSpawnPoint point)
        {
            if (point.RoomIndex < 0 || point.RoomIndex >= generatedCells.Length)
                throw new ArgumentOutOfRangeException(nameof(point));
            Rect room = rooms[point.RoomIndex];
            Vector3 local = new Vector3(room.center.x + point.LocalX * room.width, 0f,
                room.center.y + point.LocalZ * room.height);
            return transform.TransformPoint(local);
        }


        [ContextMenu("Clear Grid")]
        public void Clear()
        {
            if (generated != null)
            {
                generated.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(generated.gameObject);
                else DestroyImmediate(generated.gameObject);
                generated = null;
            }
            rooms = Array.Empty<Rect>();
            passages = Array.Empty<Passage>();
            Footprint = default;
            Annex = null;
            AnnexRoom = AnnexWall = -1;
            generatedCells = Array.Empty<GridCell>();
            spawnPoints = Array.Empty<GridSpawnPoint>();
            generatedSeed = 0;
            generatedRoomCount = 0;
            generatedSignature = string.Empty;
        }

        private void OnDrawGizmosSelected()
        {
            for (int i = 0; i < spawnPoints.Length; i++)
            {
                GridSpawnPoint point = spawnPoints[i];
                Vector3 position = SpawnPosition(point) + Vector3.up * 0.12f;
                Gizmos.color = point.Kind == GridSpawnKind.Enemy ? new Color(1f, .18f, .16f)
                    : point.Kind == GridSpawnKind.Patrol ? new Color(.35f, .65f, 1f)
                    : point.Kind == GridSpawnKind.Resource ? new Color(1f, .72f, .2f)
                    : new Color(.25f, .9f, .85f);
                if (point.Kind == GridSpawnKind.Enemy) Gizmos.DrawWireSphere(position, .35f);
                else Gizmos.DrawSphere(position, .15f);
            }
        }

        private void Wall(Vector3 center, bool horizontal, float length, int layer, string label) =>
            Box(label, center + Vector3.up * (WallHeight * .5f), horizontal
                ? new Vector3(length, WallHeight, WallThickness)
                : new Vector3(WallThickness, WallHeight, length), layer);

        private void Box(string label, Vector3 position, Vector3 size, int layer)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = label;
            box.layer = layer;
            box.transform.SetParent(generated, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
        }
    }
}
