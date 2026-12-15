using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SneakHouse.Pcg
{
    public enum GridRoomRole
    {
        Standard = 0,
        LootCache = 1,
        ResourceCache = 2,
        EnemyNest = 3,
        Entrance = 4
    }

    public readonly struct GridCell
    {
        public readonly int X;
        public readonly int Z;
        public readonly int Openings;
        public readonly GridRoomRole Role;

        public GridCell(int x, int z, int openings) : this(x, z, openings, GridRoomRole.Standard) { }

        public GridCell(int x, int z, int openings, GridRoomRole role)
        {
            X = x;
            Z = z;
            Openings = openings;
            Role = role;
        }
    }

    public static class ModularGrid
    {
        private static readonly int[] Dx = { 0, 1, 0, -1 };
        private static readonly int[] Dz = { 1, 0, -1, 0 };

        private readonly struct Edge
        {
            public readonly int Cell;
            public readonly int Direction;

            public Edge(int cell, int direction)
            {
                Cell = cell;
                Direction = direction;
            }
        }

        private static readonly float[] UniformDirectionWeights = { 1, 1, 1, 1 };
        private static readonly float[] UniformRoomRoleWeights = { 1, 1, 1, 1 };

        public static GridCell[] Generate(int seed, int roomCount)
        {
            return Generate(seed, roomCount, UniformDirectionWeights, UniformRoomRoleWeights);
        }

        public static GridCell[] Generate(int seed, int roomCount, IReadOnlyList<float> directionWeights)
        {
            return Generate(seed, roomCount, directionWeights, UniformRoomRoleWeights);
        }

        public static GridCell[] Generate(int seed, int roomCount, IReadOnlyList<float> directionWeights,
            IReadOnlyList<float> roomRoleWeights)
        {
            if (roomCount <= 0) throw new ArgumentOutOfRangeException(nameof(roomCount));
            if (directionWeights == null) throw new ArgumentNullException(nameof(directionWeights));
            if (directionWeights.Count != 4) throw new ArgumentException("Provide N, E, S, W weights.", nameof(directionWeights));
            ValidateWeights(directionWeights, nameof(directionWeights));
            ValidateWeights(roomRoleWeights, nameof(roomRoleWeights));

            float maxWeight = 0;
            for (int i = 0; i < 4; i++)
                if (directionWeights[i] > maxWeight) maxWeight = directionWeights[i];

            var normalizedWeights = new float[4];
            for (int i = 0; i < 4; i++) normalizedWeights[i] = directionWeights[i] / maxWeight;
            var cells = new GridCell[roomCount];
            var positions = new HashSet<(int, int)> { (0, 0) };
            var frontier = new List<Edge>();
            var directionCounts = new int[4];
            var selectionWeights = new float[4];
            // System.Random takes the absolute value; signed daily seeds must not mirror each other.
            var random = new Random(seed < 0 ? unchecked(seed ^ 0x53454E54) : seed);
            cells[0] = new GridCell(0, 0, 0, GridRoomRole.Entrance);
            AddEdges(frontier, 0);

            int count = 1;
            while (count < roomCount)
            {
                Array.Clear(directionCounts, 0, directionCounts.Length);
                for (int i = 0; i < frontier.Count; i++)
                {
                    Edge edge = frontier[i];
                    GridCell parent = cells[edge.Cell];
                    int x = parent.X + Dx[edge.Direction];
                    int z = parent.Z + Dz[edge.Direction];
                    if ((x == 0 && z < 0) || positions.Contains((x, z))) continue;
                    directionCounts[edge.Direction]++;
                }

                float totalWeight = 0;
                for (int i = 0; i < 4; i++)
                {
                    selectionWeights[i] = directionCounts[i] * normalizedWeights[i];
                    totalWeight += selectionWeights[i];
                }
                if (totalWeight <= 0)
                {
                    for (int i = 0; i < 4; i++) selectionWeights[i] = directionCounts[i];
                }

                int direction = WeightedPicker.Select(selectionWeights, random);
                // Continue the current wing when possible instead of spraying short spokes off the foyer.
                int ordinal = random.Next(directionCounts[direction]);
                bool extend = count > 1 && random.Next(100) < 58;
                int selected = -1;
                for (int i = 0; i < frontier.Count; i++)
                {
                    Edge edge = frontier[i];
                    if (edge.Direction != direction) continue;
                    GridCell parent = cells[edge.Cell];
                    int x = parent.X + Dx[direction];
                    int z = parent.Z + Dz[direction];
                    if ((x == 0 && z < 0) || positions.Contains((x, z))) continue;
                    if (extend && edge.Cell == count - 1) { selected = i; break; }
                    if (ordinal-- == 0)
                    {
                        selected = i;
                        if (!extend) break;
                    }
                }
                if (selected < 0) throw new InvalidOperationException("Grid frontier lost a valid edge.");

                Edge selectedEdge = frontier[selected];
                int last = frontier.Count - 1;
                frontier[selected] = frontier[last];
                frontier.RemoveAt(last);
                GridCell parentCell = cells[selectedEdge.Cell];
                int nextX = parentCell.X + Dx[direction];
                int nextZ = parentCell.Z + Dz[direction];
                positions.Add((nextX, nextZ));
                cells[selectedEdge.Cell] = new GridCell(parentCell.X, parentCell.Z,
                    parentCell.Openings | (1 << direction), parentCell.Role);
                cells[count] = new GridCell(nextX, nextZ, 1 << ((direction + 2) % 4));
                AddEdges(frontier, count);
                count++;
            }

            AddLoopConnections(cells, directionWeights, random);

            var roleRandom = new Random(unchecked(seed ^ (int)0x6D2B79F5));
            int nestCandidate = -1;
            bool hasNest = false;
            for (int i = 1; i < cells.Length; i++)
            {
                GridCell cell = cells[i];
                int doors = CountOpenings(cell.Openings);
                bool nearEntry = (cell.X == 0 && cell.Z == 1 && (cell.Openings & 4) != 0) ||
                    (cell.Z == 0 && ((cell.X == 1 && (cell.Openings & 8) != 0) ||
                                      (cell.X == -1 && (cell.Openings & 2) != 0)));
                // Bias junctions toward circulation, short branches toward stores and deeper wings toward nests.
                selectionWeights[0] = roomRoleWeights[0] * (doors >= 3 ? 1f : .45f);
                selectionWeights[1] = roomRoleWeights[1] * (doors == 1 ? 1f : .38f);
                selectionWeights[2] = roomRoleWeights[2] * (nearEntry ? 1f : .45f);
                selectionWeights[3] = roomRoleWeights[3] * (nearEntry ? .08f : doors == 1 ? .32f : .7f);
                if (selectionWeights[0] + selectionWeights[1] + selectionWeights[2] + selectionWeights[3] == 0f)
                    for (int j = 0; j < 4; j++) selectionWeights[j] = roomRoleWeights[j];
                GridRoomRole role = (GridRoomRole)WeightedPicker.Select(selectionWeights, roleRandom);
                cells[i] = new GridCell(cell.X, cell.Z, cell.Openings, role);
                if (!nearEntry)
                {
                    hasNest |= role == GridRoomRole.EnemyNest;
                    if (nestCandidate < 0 || role == GridRoomRole.Standard) nestCandidate = i;
                }
            }
            // Include a viable home for the first wave even when every nest roll landed near the foyer.
            if (!hasNest && nestCandidate >= 0 && roomCount >= 8 && roomRoleWeights[3] > 0)
            {
                GridCell c = cells[nestCandidate];
                cells[nestCandidate] = new GridCell(c.X, c.Z, c.Openings, GridRoomRole.EnemyNest);
            }
            return cells;
        }

        private static void ValidateWeights(IReadOnlyList<float> weights, string parameterName)
        {
            if (weights == null) throw new ArgumentNullException(parameterName);
            if (weights.Count != 4)
                throw new ArgumentException("Provide exactly four weights in Standard, LootCache, ResourceCache, EnemyNest order.", parameterName);
            bool positive = false;
            for (int i = 0; i < 4; i++)
            {
                float weight = weights[i];
                if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0)
                    throw new ArgumentOutOfRangeException(parameterName, "Weights must be finite and nonnegative.");
                if (weight > 0) positive = true;
            }
            if (!positive) throw new ArgumentOutOfRangeException(parameterName, "At least one weight must be positive.");
        }
        private static void AddEdges(List<Edge> frontier, int cell)
        {
            for (int direction = 0; direction < 4; direction++)
                frontier.Add(new Edge(cell, direction));
        }

        private static void AddLoopConnections(GridCell[] cells, IReadOnlyList<float> directionWeights, Random random)
        {
            if (cells.Length < 8) return;
            int positiveDirections = 0;
            for (int i = 0; i < 4; i++)
                if (directionWeights[i] > 0f) positiveDirections++;
            if (positiveDirections <= 1) return;

            var lookup = new Dictionary<(int, int), int>(cells.Length);
            for (int i = 0; i < cells.Length; i++)
                lookup[(cells[i].X, cells[i].Z)] = i;

            var candidates = new List<Edge>();
            int leaves = 0;
            for (int i = 1; i < cells.Length; i++)
            {
                if (CountOpenings(cells[i].Openings) == 1) leaves++;
                for (int dir = 0; dir < 2; dir++)
                {
                    if ((cells[i].Openings & (1 << dir)) != 0) continue;
                    int nx = cells[i].X + Dx[dir];
                    int nz = cells[i].Z + Dz[dir];
                    if (!lookup.TryGetValue((nx, nz), out int neighbor) || neighbor == 0) continue;
                    candidates.Add(new Edge(i, dir));
                }
            }

            int targetLoops = Math.Max(1, Math.Min(3, cells.Length / 6));
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }

            int added = 0;
            foreach (Edge edge in candidates)
            {
                if (added >= targetLoops) break;
                GridCell a = cells[edge.Cell];
                int nx = a.X + Dx[edge.Direction];
                int nz = a.Z + Dz[edge.Direction];
                int neighbor = lookup[(nx, nz)];
                GridCell b = cells[neighbor];
                // A dead end is a useful return shortcut, but keep a secluded vault on the map.
                int consumed = (CountOpenings(a.Openings) == 1 ? 1 : 0) +
                    (CountOpenings(b.Openings) == 1 ? 1 : 0);
                if (leaves <= consumed) continue;
                leaves -= consumed;
                int opposite = (edge.Direction + 2) % 4;
                cells[edge.Cell] = new GridCell(a.X, a.Z, a.Openings | (1 << edge.Direction), a.Role);
                cells[neighbor] = new GridCell(b.X, b.Z, b.Openings | (1 << opposite), b.Role);
                added++;
            }
        }

        // Independent cycles in the room graph (edges - rooms + 1): zero means a pure tree with one way back.
        public static int LoopCount(GridCell[] cells)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            int doors = 0;
            foreach (GridCell cell in cells) doors += CountOpenings(cell.Openings);
            return cells.Length == 0 ? 0 : doors / 2 - cells.Length + 1;
        }

        private static int CountOpenings(int openings)
        {
            int count = 0;
            for (int bit = 0; bit < 4; bit++)
                if ((openings & (1 << bit)) != 0) count++;
            return count;
        }

        public static string Signature(GridCell[] cells)
        {
            return BuildSignature(cells, true);
        }

        public static string TopologySignature(GridCell[] cells)
        {
            return BuildSignature(cells, false);
        }

        private static string BuildSignature(GridCell[] cells, bool includeRoles)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            var sorted = (GridCell[])cells.Clone();
            Array.Sort(sorted, CompareCells);
            var signature = new StringBuilder();
            foreach (GridCell cell in sorted)
            {
                signature.Append(cell.X.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(cell.Z.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(cell.Openings.ToString(CultureInfo.InvariantCulture));
                if (includeRoles)
                    signature.Append(',').Append(((int)cell.Role).ToString(CultureInfo.InvariantCulture));
                signature.Append(';');
            }
            return signature.ToString();
        }

        private static int CompareCells(GridCell a, GridCell b)
        {
            int comparison = a.X.CompareTo(b.X);
            if (comparison != 0) return comparison;
            comparison = a.Z.CompareTo(b.Z);
            if (comparison != 0) return comparison;
            comparison = a.Openings.CompareTo(b.Openings);
            return comparison != 0 ? comparison : a.Role.CompareTo(b.Role);
        }
    }
}
