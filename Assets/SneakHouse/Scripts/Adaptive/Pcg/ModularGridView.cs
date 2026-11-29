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
        private const float DoorWidth = 2f;
        private const float ArchWidth = 3f;
        private const float DoorHeight = 2.3f;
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
            var occupied = new Dictionary<Vector2Int, GridCell>(cells.Length);
            foreach (GridCell cell in cells) occupied[new Vector2Int(cell.X, cell.Z)] = cell;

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

            foreach (GridCell cell in cells)
            {
                Vector3 center = new Vector3(cell.X * CellSize, 0f, cell.Z * CellSize);
                Box("Floor", center + Vector3.down * 0.1f, new Vector3(CellSize, 0.2f, CellSize), layer);
                if (cell.X == 0 && cell.Z == 0)
                    Box("Entrance porch", center + Vector3.back * CellSize + Vector3.down * 0.1f,
                        new Vector3(CellSize, 0.2f, CellSize), layer);
                bool wideNorth = cell.Role == GridRoomRole.Standard &&
                    occupied.TryGetValue(new Vector2Int(cell.X, cell.Z + 1), out GridCell north) &&
                    north.Role == GridRoomRole.Standard;
                bool wideEast = cell.Role == GridRoomRole.Standard &&
                    occupied.TryGetValue(new Vector2Int(cell.X + 1, cell.Z), out GridCell east) &&
                    east.Role == GridRoomRole.Standard;
                Edge(center, true, 1, (cell.Openings & 1) != 0, wideNorth ? ArchWidth : DoorWidth, layer);
                Edge(center, false, 1, (cell.Openings & 2) != 0, wideEast ? ArchWidth : DoorWidth, layer);
                if (!occupied.ContainsKey(new Vector2Int(cell.X, cell.Z - 1)))
                    Edge(center, true, -1, (cell.X == 0 && cell.Z == 0) || (cell.Openings & 4) != 0, DoorWidth, layer);
                if (!occupied.ContainsKey(new Vector2Int(cell.X - 1, cell.Z)))
                    Edge(center, false, -1, (cell.Openings & 8) != 0, DoorWidth, layer);
            }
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
            GridCell cell = generatedCells[index];
            return transform.TransformPoint(new Vector3(cell.X * CellSize, 0f, cell.Z * CellSize));
        }

        public Vector3 SpawnPosition(GridSpawnPoint point)
        {
            if (point.RoomIndex < 0 || point.RoomIndex >= generatedCells.Length)
                throw new ArgumentOutOfRangeException(nameof(point));
            GridCell cell = generatedCells[point.RoomIndex];
            Vector3 local = new Vector3((cell.X + point.LocalX) * CellSize, 0f,
                (cell.Z + point.LocalZ) * CellSize);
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
            generatedCells = new GridCell[0];
            spawnPoints = new GridSpawnPoint[0];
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

        private void Edge(Vector3 center, bool horizontal, int sign, bool open, float doorWidth, int layer)
        {
            Vector3 edge = center + (horizontal ? Vector3.forward : Vector3.right) * (sign * CellSize * 0.5f);
            if (!open)
            {
                Box("Wall", edge + Vector3.up * (WallHeight * 0.5f), horizontal
                    ? new Vector3(CellSize, WallHeight, WallThickness)
                    : new Vector3(WallThickness, WallHeight, CellSize), layer);
                return;
            }

            float sideWidth = (CellSize - doorWidth) * 0.5f;
            Vector3 along = horizontal ? Vector3.right : Vector3.forward;
            Vector3 sideSize = horizontal ? new Vector3(sideWidth, WallHeight, WallThickness)
                : new Vector3(WallThickness, WallHeight, sideWidth);
            Vector3 sideCenter = edge + Vector3.up * (WallHeight * 0.5f);
            float sideOffset = (doorWidth + sideWidth) * 0.5f;
            Box("Door side", sideCenter + along * sideOffset, sideSize, layer);
            Box("Door side", sideCenter - along * sideOffset, sideSize, layer);
            float lintelHeight = WallHeight - DoorHeight;
            Box("Door lintel", edge + Vector3.up * (DoorHeight + lintelHeight * 0.5f), horizontal
                ? new Vector3(doorWidth, lintelHeight, WallThickness)
                : new Vector3(WallThickness, lintelHeight, doorWidth), layer);
        }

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
