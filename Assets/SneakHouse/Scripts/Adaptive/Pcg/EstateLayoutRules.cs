using System;
using System.Collections.Generic;

namespace SneakHouse.Pcg
{
    // The layout choices ModularGridView makes before it builds any geometry: which bounding wall carries the
    // annex, and which adjacent rooms open into a gallery. Pure C#, so the Mono test runner can check them per seed.
    public static class EstateLayoutRules
    {
        // Direction order shared with ModularGrid: N, E, S, W.
        private static readonly int[] Dx = { 0, 1, 0, -1 };
        private static readonly int[] Dz = { 1, 0, -1, 0 };

        // Reserve a blank wall on the bounding edge so annex clearance never depends on individual bays.
        // South is never used: the entrance porch sits there. Returns (-1, -1) only for an empty grid.
        public static (int Room, int Wall) SelectAnnexWall(IReadOnlyList<GridCell> cells, int layoutSeed)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            int minX = 0, maxX = 0, maxZ = 0;
            for (int i = 0; i < cells.Count; i++)
            {
                minX = Math.Min(minX, cells[i].X); maxX = Math.Max(maxX, cells[i].X);
                maxZ = Math.Max(maxZ, cells[i].Z);
            }
            int room = -1, wall = -1;
            var random = new Random(layoutSeed ^ 0x4C4F4654);
            int choices = 0;
            for (int i = cells.Count > 1 ? 1 : 0; i < cells.Count; i++)
            {
                GridCell cell = cells[i];
                if (cell.Z == maxZ && random.Next(++choices) == 0) { room = i; wall = 0; }
                if (cell.X == maxX && random.Next(++choices) == 0) { room = i; wall = 1; }
                if (cell.X == minX && random.Next(++choices) == 0) { room = i; wall = 3; }
            }
            return (room, wall);
        }

        // Remove two internal partitions at a bend for a walk-through L, then one for a long salon.
        // Never punch through a closed graph edge, share a bay, or absorb the safe foyer.
        // Each entry is a bit mask of the walls left without a door.
        // Consumes exactly one random.Next, so callers that share the generator keep their sequence.
        public static int[] OpenGalleries(IReadOnlyList<GridCell> cells, Random random)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (random == null) throw new ArgumentNullException(nameof(random));
            var merged = new int[cells.Count];
            if (cells.Count < 5) return merged;
            var indices = new Dictionary<(int, int), int>(cells.Count);
            for (int i = 0; i < cells.Count; i++) indices.Add((cells[i].X, cells[i].Z), i);
            int start = random.Next(cells.Count - 1);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int n = 0; n < cells.Count - 1; n++)
                {
                    int i = 1 + (start + n) % (cells.Count - 1);
                    if (merged[i] != 0) continue;
                    GridCell c = cells[i];
                    for (int a = 0; a < 4; a++)
                    {
                        int b = (a + 1) % 4;
                        int mask = (1 << a) | (pass == 0 ? 1 << b : 0);
                        if ((c.Openings & mask) != mask) continue;
                        int left = indices[(c.X + Dx[a], c.Z + Dz[a])];
                        if (left == 0 || merged[left] != 0) continue;
                        if (pass == 0)
                        {
                            int right = indices[(c.X + Dx[b], c.Z + Dz[b])];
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
    }
}
