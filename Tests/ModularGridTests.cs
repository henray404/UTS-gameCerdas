using System;
using System.Collections.Generic;
using System.Globalization;
using SneakHouse.Pcg;

public static class ModularGridTests
{
    private static int checks;
    private static readonly int[] Dx = { 0, 1, 0, -1 };
    private static readonly int[] Dz = { 1, 0, -1, 0 };
    private static readonly int[] Bits = { 1, 2, 4, 8 };

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    private static string Key(int x, int z)
    {
        return x.ToString(CultureInfo.InvariantCulture) + "," + z.ToString(CultureInfo.InvariantCulture);
    }


    private static void CheckGrid(int seed, int count)
    {
        GridCell[] cells = ModularGrid.Generate(seed, count);
        Check(cells.Length == count, "Grid must contain requested number of rooms");
        var positions = new Dictionary<string, GridCell>();
        foreach (GridCell cell in cells)
        {
            string key = Key(cell.X, cell.Z);
            Check(!positions.ContainsKey(key), "Grid cells must not overlap");
            positions.Add(key, cell);
            Check((cell.Openings & ~15) == 0, "Opening bits must be cardinal directions");
        }
        Check(positions.ContainsKey("0,0"), "Grid must contain entrance");
        foreach (GridCell cell in cells)
            Check(cell.X != 0 || cell.Z >= 0, "Entrance exit lane must stay open to the southern map edge");

        var reached = new HashSet<string>();
        var pending = new Queue<GridCell>();
        pending.Enqueue(positions["0,0"]);
        reached.Add("0,0");
        while (pending.Count > 0)
        {
            GridCell cell = pending.Dequeue();
            for (int direction = 0; direction < 4; direction++)
            {
                if ((cell.Openings & Bits[direction]) == 0) continue;
                string neighbourKey = Key(cell.X + Dx[direction], cell.Z + Dz[direction]);
                GridCell neighbour;
                Check(positions.TryGetValue(neighbourKey, out neighbour), "Opening must lead to a room");
                Check((neighbour.Openings & Bits[(direction + 2) % 4]) != 0, "Openings must be symmetric");
                if (reached.Add(neighbourKey)) pending.Enqueue(neighbour);
            }
        }
        Check(reached.Count == count, "All rooms must be reachable from entrance");
    }

    public static int Main()
    {
        int[] seeds = { int.MinValue, -1, 0, 1, 42, int.MaxValue };
        int[] counts = { 1, 2, 8, 64 };
        foreach (int seed in seeds)
        {
            foreach (int count in counts)
            {
                CheckGrid(seed, count);
                string first = ModularGrid.Signature(ModularGrid.Generate(seed, count));
                string repeated = ModularGrid.Signature(ModularGrid.Generate(seed, count));
                Check(first == repeated, "Same seed and room count must reproduce signature");
            }
        }

        for (int seed = -100; seed < 150; seed++)
        {
            CheckGrid(seed, 12);
            CheckGrid(seed, 16);
            CheckGrid(seed, 24);
        }

        int loopsObserved = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            GridCell[] cells12 = ModularGrid.Generate(seed, 12);
            int openingEdges = 0;
            foreach (GridCell c in cells12)
                for (int bit = 0; bit < Bits.Length; bit++)
                    if ((c.Openings & Bits[bit]) != 0) openingEdges++;
            if (openingEdges / 2 > cells12.Length - 1) loopsObserved++;
        }
        Check(loopsObserved >= 20, "Most houses need an alternative return route");
        Check(ModularGrid.TopologySignature(ModularGrid.Generate(42, 16)) !=
            ModularGrid.TopologySignature(ModularGrid.Generate(-42, 16)), "Signed seeds must not alias by absolute value");
        // No circulation room beyond the safe zone: a remote vault has to double as a patrol stop.
        var vault = new[] { new GridCell(0, 0, 1, GridRoomRole.Entrance),
            new GridCell(0, 1, 5), new GridCell(0, 2, 4, GridRoomRole.LootCache) };
        var shared = GridSpawnPlan.Build(vault, 1);
        Check(Array.Exists(shared, p => p.Kind == GridSpawnKind.Patrol && p.RoomIndex == 2) &&
            Array.Exists(shared, p => p.Kind == GridSpawnKind.Loot && p.RoomIndex == 2),
            "Single eligible vault must provide both loot and a patrol candidate");
        float[] eastOnly = { 0, 1, 0, 0 };
        GridCell[] eastBiased = ModularGrid.Generate(42, 16, eastOnly);
        foreach (GridCell cell in eastBiased)
            Check(cell.X >= 0 && cell.Z == 0, "An east-only weight must generate an eastern corridor");
        Check(ModularGrid.Signature(eastBiased) ==
            ModularGrid.Signature(ModularGrid.Generate(42, 16, eastOnly)),
            "Seed and directional weights must reproduce the same layout");
        float[] unbiasedDirections = { 1, 1, 1, 1 };
        // Role order: Standard, LootCache, ResourceCache, EnemyNest.
        float[] lootOnlyRoles = { 0, 1, 0, 0 };
        float[] resourceOnlyRoles = { 0, 0, 1, 0 };
        GridCell[] lootOnly = ModularGrid.Generate(42, 24, unbiasedDirections, lootOnlyRoles);
        GridCell[] resourceOnly = ModularGrid.Generate(42, 24, unbiasedDirections, resourceOnlyRoles);
        Check(lootOnly[0].Role == GridRoomRole.Entrance, "The entrance must keep its dedicated role");
        for (int i = 1; i < lootOnly.Length; i++)
        {
            Check(lootOnly[i].Role == GridRoomRole.LootCache,
                "Loot-only weights must assign every non-entrance room to loot");
            Check(resourceOnly[i].Role == GridRoomRole.ResourceCache,
                "Resource-only weights must assign every non-entrance room to resources");
            Check(lootOnly[i].X == resourceOnly[i].X && lootOnly[i].Z == resourceOnly[i].Z &&
                lootOnly[i].Openings == resourceOnly[i].Openings,
                "Changing room-role weights must not perturb generated topology");
        }
        Check(ModularGrid.Signature(lootOnly) != ModularGrid.Signature(resourceOnly),
            "Canonical signature must include room roles");
        Check(ModularGrid.TopologySignature(lootOnly) ==
            ModularGrid.TopologySignature(resourceOnly),
            "Room-role changes alone must not change topology signature");

        GridCell[] spawnGrid = ModularGrid.Generate(10, 24);
        GridSpawnPoint[] spawnPlan = GridSpawnPlan.Build(spawnGrid, 1);
        var spawnRooms = new HashSet<string>();
        int lootPoints = 0, resourcePoints = 0, patrolPoints = 0, enemyPoints = 0;
        foreach (GridSpawnPoint point in spawnPlan)
        {
            Check(point.RoomIndex > 0, "Spawn candidates must not use the entrance room");
            Check(point.LocalX >= -.5f && point.LocalX <= .5f &&
                point.LocalZ >= -.5f && point.LocalZ <= .5f,
                "Spawn candidates must stay inside their room");
            Check(spawnRooms.Add(point.Kind + ":" + point.RoomIndex),
                "A room must have at most one candidate of each kind");
            GridCell room = spawnGrid[point.RoomIndex];
            int degree = 0;
            for (int bit = 0; bit < Bits.Length; bit++)
                if ((room.Openings & Bits[bit]) != 0) degree++;
            if (point.Kind == GridSpawnKind.Loot)
            {
                Check(room.Role == GridRoomRole.LootCache || degree == 1,
                    "Loot candidates must use weighted loot rooms or dead ends");
                lootPoints++;
            }
            else if (point.Kind == GridSpawnKind.Resource)
            {
                Check(room.Role == GridRoomRole.ResourceCache,
                    "Resource candidates must use weighted resource rooms");
                resourcePoints++;
            }
            else if (point.Kind == GridSpawnKind.Patrol)
            {
                Check(point.RoomDepth > 1, "Patrol candidates must stay outside the entrance safe zone");
                patrolPoints++;
            }
            else if (point.Kind == GridSpawnKind.Enemy)
            {
                Check(room.Role == GridRoomRole.EnemyNest,
                    "Enemy candidates must use weighted enemy rooms");
                Check(point.RoomDepth > 1, "Enemy candidates must stay outside the entrance safe zone");
                enemyPoints++;
            }
        }
        foreach (GridSpawnPoint point in spawnPlan)
            if (point.Kind == GridSpawnKind.Patrol)
            {
                Check(!spawnRooms.Contains(GridSpawnKind.Loot + ":" + point.RoomIndex),
                    "Patrol waypoints must not share a candidate room with loot");
                Check(!spawnRooms.Contains(GridSpawnKind.Resource + ":" + point.RoomIndex),
                    "Patrol waypoints must not share a candidate room with resources");
            }
        for (int roomIndex = 1; roomIndex < spawnGrid.Length; roomIndex++)
        {
            GridCell room = spawnGrid[roomIndex];
            int degree = 0;
            for (int bit = 0; bit < Bits.Length; bit++)
                if ((room.Openings & Bits[bit]) != 0) degree++;
            if (degree == 1)
                Check(spawnRooms.Contains(GridSpawnKind.Loot + ":" + roomIndex),
                    "Every dead-end room must offer a loot candidate");
        }
        Check(lootPoints > 0, "Dead ends or weighted loot rooms must offer loot candidates");
        Check(resourcePoints > 0, "Weighted resource rooms must offer resource candidates");
        Check(patrolPoints > 0 && patrolPoints < spawnGrid.Length - 1,
            "Patrol candidates must be sparse but present");
        Check(enemyPoints > 0, "A larger grid must offer enemy candidates beyond the safe zone");

        for (int seed = 0; seed < 200; seed++)
        {
            int count = seed % 2 == 0 ? 12 : 16;
            GridCell[] candidateGrid = ModularGrid.Generate(seed, count);
            GridSpawnPoint[] candidatePlan = GridSpawnPlan.Build(candidateGrid, 1);
            int candidatePatrols = 0;
            int candidateLoot = 0;
            int candidateResources = 0;
            foreach (GridSpawnPoint point in candidatePlan)
            {
                if (point.Kind == GridSpawnKind.Loot) candidateLoot++;
                if (point.Kind == GridSpawnKind.Resource) candidateResources++;
                if (point.Kind != GridSpawnKind.Patrol) continue;
                candidatePatrols++;
                GridCell patrolRoom = candidateGrid[point.RoomIndex];
                foreach (GridSpawnPoint item in candidatePlan)
                {
                    if (item.Kind != GridSpawnKind.Loot && item.Kind != GridSpawnKind.Resource) continue;
                    GridCell itemRoom = candidateGrid[item.RoomIndex];
                    float dx = (patrolRoom.X + point.LocalX - itemRoom.X - item.LocalX) * 6f;
                    float dz = (patrolRoom.Z + point.LocalZ - itemRoom.Z - item.LocalZ) * 6f;
                    Check(dx * dx + dz * dz >= 16f,
                        "Patrol candidates retain at least 4 m clearance from every item candidate");
                }
            }
            Check(candidateLoot > 0, "Every multi-room seed offers loot candidates");
            Check(candidatePatrols > 0, "Every 12/16-room candidate has at least one patrol point beyond the safe zone");
        }

        int distinctRetryChains = 0;
        for (int baseSeed = 1000; baseSeed < 1050; baseSeed++)
        {
            string firstTopo = ModularGrid.TopologySignature(ModularGrid.Generate(baseSeed, 12));
            for (int step = 1; step <= 16; step++)
            {
                if (ModularGrid.TopologySignature(ModularGrid.Generate(baseSeed + step, 12)) != firstTopo)
                {
                    distinctRetryChains++;
                    break;
                }
            }
        }
        Check(distinctRetryChains == 50, "Every retry seed chain must find a distinct topology");

        int[] roleCounts = new int[4];
        for (int seed = 0; seed < 100; seed++)
            foreach (GridCell cell in ModularGrid.Generate(seed, 24))
                if (cell.Role != GridRoomRole.Entrance) roleCounts[(int)cell.Role]++;
        Check(roleCounts[(int)GridRoomRole.Standard] > 0 &&
            roleCounts[(int)GridRoomRole.LootCache] > 0 &&
            roleCounts[(int)GridRoomRole.ResourceCache] > 0 &&
            roleCounts[(int)GridRoomRole.EnemyNest] > 0,
            "Default room weights must produce every role across the seed sample");
        Console.WriteLine("ROOM ROLE FREQUENCY (100 seeds): Standard=" +
            roleCounts[(int)GridRoomRole.Standard] + ", LootCache=" +
            roleCounts[(int)GridRoomRole.LootCache] + ", ResourceCache=" +
            roleCounts[(int)GridRoomRole.ResourceCache] + ", EnemyNest=" +
            roleCounts[(int)GridRoomRole.EnemyNest]);


        GridCell[] ordered = { new GridCell(-1, 0, 2), new GridCell(0, 0, 8) };
        GridCell[] reversed = { ordered[1], ordered[0] };
        string signature = ModularGrid.Signature(ordered);
        Check(signature == ModularGrid.Signature(reversed), "Signature must ignore cell ordering");
        Check(ordered[0].X == -1 && reversed[0].X == 0, "Signature must not mutate input");
        Check(signature != ModularGrid.Signature(new[] { new GridCell(-1, 0, 0), ordered[1] }),
            "Signature must include openings");
        Check(signature != ModularGrid.Signature(new[] { new GridCell(-2, 0, 2), ordered[1] }),
            "Signature must include positions");
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            Check(signature == ModularGrid.Signature(reversed), "Signature must be culture independent");
        }
        finally { CultureInfo.CurrentCulture = previousCulture; }

        string previous = ModularGrid.TopologySignature(ModularGrid.Generate(0, 16));
        var candidates = new HashSet<string>();
        for (int seed = 1; seed <= 16; seed++)
        {
            string candidate = ModularGrid.TopologySignature(ModularGrid.Generate(seed, 16));
            if (candidate != previous) candidates.Add(candidate);
        }
        Check(candidates.Count > 1,
            "Retries must offer multiple topologies distinct from the prior run");
        Check(ModularGrid.Signature(ModularGrid.Generate(1, 1)) == ModularGrid.Signature(ModularGrid.Generate(2, 1)),
            "Different seeds can produce the same structure and must not imply a successful retry");

        bool rejected = false;
        try { ModularGrid.Generate(0, 0); } catch (ArgumentOutOfRangeException) { rejected = true; }
        Check(rejected, "Zero rooms must be rejected");
        rejected = false;
        try { ModularGrid.Generate(0, -1); } catch (ArgumentOutOfRangeException) { rejected = true; }
        Check(rejected, "Negative room count must be rejected");
        rejected = false;
        try { ModularGrid.Generate(0, 3, unbiasedDirections, new float[] { 1, 2, 3 }); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "Room role weights must define exactly four roles");
        rejected = false;
        try { ModularGrid.Generate(0, 3, unbiasedDirections, new float[] { 0, 0, 0, 0 }); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "At least one room role weight must be positive");
        rejected = false;
        try { ModularGrid.Generate(0, 3, unbiasedDirections, new float[] { float.NaN, 1, 0, 0 }); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "Room role weights must be finite");
        rejected = false;
        try { ModularGrid.Signature(null); } catch (ArgumentNullException) { rejected = true; }
        Check(rejected, "Null signature input must be rejected");
        Console.WriteLine("PASS: " + checks + " modular grid assertions");
        return 0;
    }
}
