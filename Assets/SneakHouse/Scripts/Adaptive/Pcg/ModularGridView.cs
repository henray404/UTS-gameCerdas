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

        public const float CellSize = EstatePlan.CellSize;
        private Rect[] rooms = Array.Empty<Rect>();
        private Passage[] passages = Array.Empty<Passage>();
        internal Rect RoomRect(int room) => rooms[room];
        internal Passage Door(int room, int direction) => passages[room * 4 + direction];
        internal Rect Footprint { get; private set; }
        internal EstatePlan Plan { get; private set; }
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
            Materialize(layoutSeed, ModularGrid.Generate(layoutSeed, count, weights, roomRoleWeights), layer);
        }

        internal void Materialize(int layoutSeed, GridCell[] cells, int layer)
        {
            int count = cells.Length;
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

            // Graph coordinates are addresses, not metres. EstatePlan sizes the strips, cuts the doors and lists
            // every shell piece; this view only instantiates them, so the pure coverage checker sees the same house.
            EstatePlan plan = Plan = EstatePlan.Build(cells, layoutSeed);
            rooms = new Rect[count];
            passages = new Passage[count * 4];
            for (int i = 0; i < count; i++)
            {
                PlanRect r = plan.Rooms[i];
                rooms[i] = new Rect(r.X, r.Z, r.Width, r.Depth);
                for (int dir = 0; dir < 4; dir++)
                {
                    PlanDoor door = plan.Door(i, dir);
                    passages[4 * i + dir] = new Passage(new Vector3(door.X, 0f, door.Z), door.Width, door.Continuous);
                }
            }
            Footprint = new Rect(plan.Footprint.X, plan.Footprint.Z, plan.Footprint.Width, plan.Footprint.Depth);
            AnnexRoom = plan.AnnexRoom;
            AnnexWall = plan.AnnexWall;
            foreach (PlanBox piece in plan.Shell)
                Box(piece.Label, new Vector3(piece.X, piece.Y, piece.Z), new Vector3(piece.SizeX, piece.SizeY, piece.SizeZ), layer);
            Annex = ModularAnnex.Build(generated, Door(AnnexRoom, AnnexWall).Center, AnnexWall, layer);
            Rect extension = ModularAnnex.Project(Annex, Rect.MinMaxRect(-ModularAnnex.RoomWidth * .5f, 0f,
                ModularAnnex.RoomWidth * .5f, ModularAnnex.RoomEnd));
            Footprint = Rect.MinMaxRect(Mathf.Min(Footprint.xMin, extension.xMin), Mathf.Min(Footprint.yMin, extension.yMin),
                Mathf.Max(Footprint.xMax, extension.xMax), Mathf.Max(Footprint.yMax, extension.yMax));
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
            Plan = null;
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
