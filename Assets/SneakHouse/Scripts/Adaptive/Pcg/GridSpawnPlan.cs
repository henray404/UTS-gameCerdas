using System;
using System.Collections.Generic;

namespace SneakHouse.Pcg
{
    public enum GridSpawnKind
    {
        Loot,
        Resource,
        Patrol,
        Enemy
    }

    public readonly struct GridSpawnPoint
    {
        public readonly GridSpawnKind Kind;
        public readonly int RoomIndex;
        public readonly int RoomDepth;
        public readonly float LocalX;
        public readonly float LocalZ;

        public GridSpawnPoint(GridSpawnKind kind, int roomIndex, int roomDepth, float localX, float localZ)
        {
            Kind = kind;
            RoomIndex = roomIndex;
            RoomDepth = roomDepth;
            LocalX = localX;
            LocalZ = localZ;
        }
    }

    public static class GridSpawnPlan
    {
        private static readonly int[] Dx = { 0, 1, 0, -1 };
        private static readonly int[] Dz = { 1, 0, -1, 0 };
        private static readonly int[] OpeningBits = { 1, 2, 4, 8 };
        private const float PointOffset = 0.22f;

        public static GridSpawnPoint[] Build(GridCell[] cells, int safeZoneDepth)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (cells.Length == 0) throw new ArgumentException("At least one room is required.", nameof(cells));
            if (safeZoneDepth < 0) throw new ArgumentOutOfRangeException(nameof(safeZoneDepth));

            var indices = new Dictionary<(int, int), int>(cells.Length);
            int entrance = -1;
            for (int i = 0; i < cells.Length; i++)
            {
                if (!indices.TryAdd((cells[i].X, cells[i].Z), i))
                    throw new ArgumentException("Grid rooms must not overlap.", nameof(cells));
                if (cells[i].X == 0 && cells[i].Z == 0) entrance = i;
            }
            if (entrance < 0) throw new ArgumentException("Grid must contain an entrance at (0, 0).", nameof(cells));

            var depths = new int[cells.Length];
            for (int i = 0; i < depths.Length; i++) depths[i] = -1;
            var queue = new int[cells.Length];
            int head = 0, tail = 0;
            depths[entrance] = 0;
            queue[tail++] = entrance;
            while (head < tail)
            {
                int current = queue[head++];
                GridCell cell = cells[current];
                for (int direction = 0; direction < 4; direction++)
                {
                    if ((cell.Openings & OpeningBits[direction]) == 0) continue;
                    int x = cell.X + Dx[direction];
                    int z = cell.Z + Dz[direction];
                    if (!indices.TryGetValue((x, z), out int neighbor))
                        throw new ArgumentException("A room opening has no matching neighbor.", nameof(cells));
                    int opposite = (direction + 2) % 4;
                    if ((cells[neighbor].Openings & OpeningBits[opposite]) == 0)
                        throw new ArgumentException("Connected rooms must have matching openings.", nameof(cells));
                    if (depths[neighbor] >= 0) continue;
                    depths[neighbor] = depths[current] + 1;
                    queue[tail++] = neighbor;
                }
            }
            if (tail != cells.Length) throw new ArgumentException("Every room must be reachable from the entrance.", nameof(cells));

            var points = new List<GridSpawnPoint>((cells.Length - 1) * 4);
            int normalPatrolCount = 0;
            int preferredFallbackRoom = -1, preferredFallbackDepth = -1;
            int emergencyFallbackRoom = -1, emergencyFallbackDepth = -1;

            for (int i = 0; i < cells.Length; i++)
            {
                if (i == entrance || depths[i] <= safeZoneDepth) continue;
                GridCell cell = cells[i];
                int degree = 0;
                for (int direction = 0; direction < 4; direction++)
                    if ((cell.Openings & OpeningBits[direction]) != 0) degree++;
                bool itemRoom = cell.Role == GridRoomRole.LootCache ||
                    cell.Role == GridRoomRole.ResourceCache || degree == 1;
                if (!itemRoom)
                {
                    if (degree >= 3 || depths[i] % 3 == 0) normalPatrolCount++;
                    if (depths[i] > preferredFallbackDepth)
                    {
                        preferredFallbackRoom = i;
                        preferredFallbackDepth = depths[i];
                    }
                }
                if (depths[i] > emergencyFallbackDepth)
                {
                    emergencyFallbackRoom = i;
                    emergencyFallbackDepth = depths[i];
                }
            }

            int fallbackPatrolRoom = normalPatrolCount > 0 ? -1 :
                preferredFallbackRoom >= 0 ? preferredFallbackRoom : emergencyFallbackRoom;
            int patrolCount = 0;
            for (int i = 0; i < cells.Length; i++)
            {
                if (i == entrance) continue;
                GridCell cell = cells[i];
                int depth = depths[i];
                int degree = 0;
                for (int direction = 0; direction < 4; direction++)
                    if ((cell.Openings & OpeningBits[direction]) != 0) degree++;

                bool fallbackItemRoom = i == fallbackPatrolRoom &&
                    (cell.Role == GridRoomRole.LootCache || cell.Role == GridRoomRole.ResourceCache || degree == 1);
                if (cell.Role == GridRoomRole.LootCache || degree == 1)
                    points.Add(new GridSpawnPoint(GridSpawnKind.Loot, i, depth,
                        fallbackItemRoom ? 0.36f : 0f, fallbackItemRoom ? -0.36f : -PointOffset));
                if (cell.Role == GridRoomRole.ResourceCache)
                    points.Add(new GridSpawnPoint(GridSpawnKind.Resource, i, depth,
                        fallbackItemRoom ? 0.36f : 0f, fallbackItemRoom ? 0.36f : PointOffset));
                bool itemRoom = cell.Role == GridRoomRole.LootCache ||
                    cell.Role == GridRoomRole.ResourceCache || degree == 1;
                if (!itemRoom && depth > safeZoneDepth && (degree >= 3 || depth % 3 == 0))
                {
                    points.Add(new GridSpawnPoint(GridSpawnKind.Patrol, i, depth, -PointOffset, 0f));
                    patrolCount++;
                }
                if (cell.Role == GridRoomRole.EnemyNest && depth > safeZoneDepth)
                    points.Add(new GridSpawnPoint(GridSpawnKind.Enemy, i, depth, PointOffset, 0f));
            }
            if (patrolCount == 0 && fallbackPatrolRoom >= 0)
                points.Add(new GridSpawnPoint(GridSpawnKind.Patrol, fallbackPatrolRoom,
                    depths[fallbackPatrolRoom], -PointOffset, 0f));
            return points.ToArray();
        }
    }
}
