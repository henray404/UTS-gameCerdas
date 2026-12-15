using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SneakHouse.Pcg;

// Geometry coverage of the Endless Expedition house, per seed, without Unity.
// 1. Parity: EstatePlan (now the only source ModularGridView instantiates) reproduces the ec4240b shell piece for
//    piece, so "before" counts describe the shipped game.
// 2. Sweep: hundreds of seeds across every room count the run uses; before = ec4240b shell, after = this change.
// 3. Mutations: the checker catches holes, walled doors, missing lintels/roofs/posts, blocked doorways and
//    open annex sides, so a zero is evidence rather than a blind spot.
public static class EstateCoverageTests
{
    private static int checks;
    private static readonly int[] Dx = { 0, 1, 0, -1 };
    private static readonly int[] Dz = { 1, 0, -1, 0 };

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    // Seeds that failed before this change (first hit per category in the sweep); kept as regression repros.
    private static readonly int[] ReproSeeds = { 0, 1, 7, 9, 10, 42, 117, -3 };

    public static int Main()
    {
        CheckParity();
        CheckMutations();
        CheckSlitMutations();
        CheckReturnLoops();
        Sweep();
        Console.WriteLine($"PASS: {checks} estate coverage assertions");
        return 0;
    }

    private static bool[] LootRooms(GridCell[] cells, out GridSpawnPoint[] spawns)
    {
        spawns = GridSpawnPlan.Build(cells, 1);
        var loot = new bool[cells.Length];
        foreach (GridSpawnPoint p in spawns)
            if (p.Kind == GridSpawnKind.Loot) loot[p.RoomIndex] = true;
        return loot;
    }

    // ----- Parity with the ec4240b ModularGridView.Generate arithmetic -----

    private struct LegacyRect
    {
        public float X, Y, W, H;
        public float XMax => W + X;
        public float YMax => H + Y;
        public float CX => X + W / 2f;
        public float CY => Y + H / 2f;
    }

    private static List<PlanBox> Legacy(GridCell[] cells, int layoutSeed, out float[] doors)
    {
        const float CellSize = 6f, WallHeight = 3f, WallThickness = .2f, DoorHeight = 2.3f;
        int count = cells.Length;
        var boxes = new List<PlanBox>();
        var random = new Random(layoutSeed ^ 0x425941);
        var rooms = new LegacyRect[count];
        doors = new float[count * 4 * 3];
        var indices = new Dictionary<string, int>();
        int minX = 0, minZ = 0, maxX = 0, maxZ = 0;
        for (int i = 0; i < count; i++)
        {
            indices.Add(cells[i].X + "," + cells[i].Z, i);
            minX = Math.Min(minX, cells[i].X); maxX = Math.Max(maxX, cells[i].X);
            minZ = Math.Min(minZ, cells[i].Z); maxZ = Math.Max(maxZ, cells[i].Z);
        }
        float[] xs = LegacyStrips(minX, maxX, random, false);
        float[] zs = LegacyStrips(minZ, maxZ, random, true);
        var annexWall = EstateLayoutRules.SelectAnnexWall(cells, layoutSeed);
        int[] galleries = EstateLayoutRules.OpenGalleries(cells, random);
        for (int i = 0; i < count; i++)
        {
            GridCell cell = cells[i];
            int x = cell.X - minX, z = cell.Z - minZ;
            LegacyRect room = rooms[i] = new LegacyRect { X = xs[x], Y = zs[z], W = xs[x + 1] - xs[x], H = zs[z + 1] - zs[z] };
            boxes.Add(new PlanBox(PlanPieceKind.Floor, i, -1, room.CX, -.1f, room.CY, room.W, .2f, room.H));
            for (int dir = 0; dir < 4; dir++)
            {
                bool adjacent = indices.TryGetValue((cell.X + Dx[dir]) + "," + (cell.Z + Dz[dir]), out int neighbor);
                if (dir >= 2 && adjacent) continue;
                bool horizontal = (dir & 1) == 0;
                float span = horizontal ? room.W : room.H;
                float ex = horizontal ? room.CX : dir == 1 ? room.XMax : room.X;
                float ez = horizontal ? (dir == 0 ? room.YMax : room.Y) : room.CY;
                bool porch = i == 0 && dir == 2;
                bool annex = i == annexWall.Room && dir == annexWall.Wall;
                if (!porch && !annex && (cell.Openings & (1 << dir)) == 0)
                {
                    boxes.Add(new PlanBox(PlanPieceKind.Wall, i, dir, ex, WallHeight * .5f, ez,
                        horizontal ? span : WallThickness, WallHeight, horizontal ? WallThickness : span));
                    continue;
                }
                bool continuous = (galleries[i] & (1 << dir)) != 0;
                float width = continuous ? span : porch ? 2.4f : annex ? 2.12f : random.Next(4) == 0 ? 3.1f : 1.95f;
                float margin = (span - width) * .5f;
                float shift = porch || annex || continuous ? 0f : random.Next(-1, 2) * Math.Min(1.15f, margin - .64f);
                float ax = horizontal ? 1f : 0f, az = horizontal ? 0f : 1f;
                float dx = ex + ax * shift, dz = ez + az * shift;
                foreach (int r in adjacent ? new[] { 4 * i + dir, 4 * neighbor + (dir ^ 2) } : new[] { 4 * i + dir })
                {
                    doors[r * 3] = dx; doors[r * 3 + 1] = dz; doors[r * 3 + 2] = width;
                }
                if (continuous) continue;
                float l = (span - margin - shift) * .5f, rr = (span - margin + shift) * .5f;
                boxes.Add(new PlanBox(PlanPieceKind.DoorSide, i, dir, ex - ax * l, WallHeight * .5f, ez - az * l,
                    horizontal ? margin + shift : WallThickness, WallHeight, horizontal ? WallThickness : margin + shift));
                boxes.Add(new PlanBox(PlanPieceKind.DoorSide, i, dir, ex + ax * rr, WallHeight * .5f, ez + az * rr,
                    horizontal ? margin - shift : WallThickness, WallHeight, horizontal ? WallThickness : margin - shift));
                float lintel = WallHeight - DoorHeight;
                boxes.Add(new PlanBox(PlanPieceKind.DoorLintel, i, dir, dx, DoorHeight + lintel * .5f, dz,
                    horizontal ? width : WallThickness, lintel, horizontal ? WallThickness : width));
            }
        }
        boxes.Add(new PlanBox(PlanPieceKind.Porch, -1, -1, 0f, -.1f, -CellSize, CellSize, .2f, CellSize));
        return boxes;
    }

    private static float[] LegacyStrips(int min, int max, Random random, bool reservePorch)
    {
        float[] edges = new float[max - min + 2];
        edges[-min] = -3f;
        edges[1 - min] = 3f;
        for (int i = -min - 1; i >= 0; i--)
            edges[i] = edges[i + 1] - (reservePorch && i + min == -1 ? 6f : LegacySpan(random));
        for (int i = 2 - min; i < edges.Length; i++) edges[i] = edges[i - 1] + LegacySpan(random);
        return edges;
    }

    private static float LegacySpan(Random random)
    {
        int pick = random.Next(3);
        return pick == 0 ? 4.75f : pick == 1 ? 6.25f : 8.5f;
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-4f;

    private static void CheckParity()
    {
        int compared = 0;
        foreach (int rooms in new[] { 12, 14, 16, 24 })
            for (int seed = -50; seed < 250; seed++)
            {
                GridCell[] cells = ModularGrid.Generate(seed, rooms);
                List<PlanBox> legacy = Legacy(cells, seed, out float[] doors);
                EstatePlan before = EstatePlan.Build(cells, seed, false);
                EstatePlan after = EstatePlan.Build(cells, seed, true);
                Check(before.Shell.Count == legacy.Count, $"Seed {seed}/{rooms}: shell piece count must match ec4240b");
                for (int i = 0; i < legacy.Count; i++)
                {
                    PlanBox a = legacy[i], b = before.Shell[i], c = after.Shell[i];
                    Check(a.Kind == b.Kind && a.Room == b.Room && a.Direction == b.Direction &&
                        Near(a.X, b.X) && Near(a.Y, b.Y) && Near(a.Z, b.Z) &&
                        Near(a.SizeX, b.SizeX) && Near(a.SizeY, b.SizeY) && Near(a.SizeZ, b.SizeZ),
                        $"Seed {seed}/{rooms}: piece {i} ({a.Label}) differs from ec4240b");
                    // The fixed plan only appends pieces; it never moves the shipped ones.
                    Check(c.Kind == b.Kind && Near(c.X, b.X) && Near(c.Z, b.Z) && Near(c.SizeX, b.SizeX),
                        $"Seed {seed}/{rooms}: fixes must not move piece {i}");
                    compared++;
                }
                for (int i = legacy.Count; i < after.Shell.Count; i++)
                    Check(after.Shell[i].Kind == PlanPieceKind.CornerPost, "Only corner posts are appended to the shell");
                for (int r = 0; r < cells.Length * 4; r++)
                {
                    PlanDoor d = before.Door(r / 4, r % 4);
                    Check(Near(d.X, doors[r * 3]) && Near(d.Z, doors[r * 3 + 1]) && Near(d.Width, doors[r * 3 + 2]),
                        $"Seed {seed}/{rooms}: passage {r} differs from ec4240b");
                }
            }
        Console.WriteLine($"PARITY: {compared} shell pieces identical to ec4240b over 1200 houses");
    }

    // ----- The checker must catch each defect class -----

    private static CoverageReport Fresh(int seed, int rooms, out EstatePlan plan, out bool[] loot)
    {
        GridCell[] cells = ModularGrid.Generate(seed, rooms);
        loot = LootRooms(cells, out _);
        plan = EstatePlan.Build(cells, seed, true);
        return EstateCoverage.Check(plan, loot, true);
    }

    private static void CheckMutations()
    {
        CoverageReport clean = Fresh(42, 14, out EstatePlan plan, out bool[] loot);
        Check(clean.Total == 0, "Seed 42 must be clean after the fix: " + EstateCoverage.Describe(clean));

        int wall = plan.Shell.FindIndex(p => p.Kind == PlanPieceKind.Wall);
        PlanBox removed = plan.Shell[wall];
        plan.Shell.RemoveAt(wall);
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.EdgeHole) > 0, "A missing wall must be an edge hole");
        plan.Shell.Insert(wall, removed);

        int lintel = plan.Shell.FindIndex(p => p.Kind == PlanPieceKind.DoorLintel);
        removed = plan.Shell[lintel];
        plan.Shell.RemoveAt(lintel);
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.LintelGap) > 0, "A missing lintel must be reported");
        plan.Shell.Insert(lintel, removed);

        // Wall a doorway shut: a full-height box over the first door.
        PlanBox side = plan.Shell[lintel - 1];
        plan.Shell.Add(new PlanBox(PlanPieceKind.Wall, side.Room, side.Direction, removed.X, 1.5f, removed.Z,
            Math.Max(removed.SizeX, .2f), 3f, Math.Max(removed.SizeZ, .2f)));
        CoverageReport walled = EstateCoverage.Check(plan, loot, true);
        Check(walled.Count(EstateCoverage.BlockedOpening) > 0, "A walled doorway must be a blocked opening");
        plan.Shell.RemoveAt(plan.Shell.Count - 1);

        // Furniture parked in a doorway: the raster walk must lose the door (player and guard).
        var blocker = new List<PlanRect> { PlanRect.MinMax(removed.X - 1.6f, removed.Z - 1.6f, removed.X + 1.6f, removed.Z + 1.6f) };
        CoverageReport parked = EstateCoverage.Check(plan, loot, true, blocker);
        Check(parked.Count(EstateCoverage.DoorUnreachable) > 0, "A doorway blocked by furniture must fail traversal");

        int post = plan.Shell.FindIndex(p => p.Kind == PlanPieceKind.CornerPost);
        Check(post >= 0, "Seed 42 has convex exterior corners");
        removed = plan.Shell[post];
        plan.Shell.RemoveAt(post);
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.ExteriorNotch) > 0, "A missing corner post must be a notch");
        plan.Shell.Insert(post, removed);

        PlanBox roof = plan.Envelope[0];
        plan.Envelope.RemoveAt(0);
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.RoofGap) > 0, "A missing roof slab must be a roof gap");
        plan.Envelope.Insert(0, new PlanBox(PlanPieceKind.Roof, roof.Room, -1, roof.X + .3f, roof.Y, roof.Z, roof.SizeX, roof.SizeY, roof.SizeZ));
        CoverageReport shifted = EstateCoverage.Check(plan, loot, true);
        Check(shifted.Count(EstateCoverage.RoofOverlap) > 0 || shifted.Count(EstateCoverage.RoofGap) > 0,
            "A shifted roof slab must overlap its neighbour or leave a gap");
        plan.Envelope[0] = roof;

        int ground = plan.Envelope.FindIndex(p => p.Kind == PlanPieceKind.Ground);
        removed = plan.Envelope[ground];
        plan.Envelope[ground] = new PlanBox(PlanPieceKind.Ground, -1, -1, removed.X, 0f, removed.Z, removed.SizeX, .2f, removed.SizeZ);
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.GroundMissing) > 0, "Grounds coplanar with the floors must be rejected");
        plan.Envelope[ground] = removed;
        Check(EstateCoverage.Check(plan, loot, true).Total == 0, "Restored plan must be clean again");

        // A graph opening into an empty slot is a void opening.
        GridCell[] cells = (GridCell[])plan.Cells.Clone();
        for (int i = 1; i < cells.Length; i++)
            for (int dir = 0; dir < 4; dir++)
                if (plan.RoomAt(cells[i].X + Dx[dir], cells[i].Z + Dz[dir]) < 0 && !(cells[i].X + Dx[dir] == 0 && cells[i].Z + Dz[dir] == -1))
                {
                    cells[i] = new GridCell(cells[i].X, cells[i].Z, cells[i].Openings | (1 << dir), cells[i].Role);
                    Check(EstateCoverage.Check(EstatePlan.Build(cells, 42, true), loot, true).Count(EstateCoverage.VoidOpening) > 0,
                        "An opening to nowhere must be a void opening");
                    i = cells.Length;
                    break;
                }

        // Annex: drop the balcony side parapets and the open side must be found.
        List<AnnexPlan.Part> parts = AnnexPlan.Parts();
        Check(EstateCoverage.InspectAnnex(parts).Count == 0, "The annex must be enclosed and continuous");
        parts.RemoveAll(p => p.Name == AnnexPlan.ParapetPiece && Math.Abs(p.SizeZ - (AnnexPlan.BalconyEnd - AnnexPlan.StairEnd)) < .01f);
        Check(EstateCoverage.InspectAnnex(parts).Exists(f => f.Category == EstateCoverage.AnnexOpenSide), "A balcony without rails must be open");

        // Story tableaux without collision are reported as walk-through furniture.
        Check(EstateCoverage.Check(plan, loot, false).Count(EstateCoverage.FurnitureClipThrough) > 0,
            "Collision-free story sets must be reported");
    }

    // Holes the old 5 cm lattice and the roof "bottom >= 3 m" test let through (review R2, Probe.cs, seed 0/12),
    // plus porch rails taken from the plan. Each must now be reported.
    private static void CheckSlitMutations()
    {
        CoverageReport clean = Fresh(0, 12, out EstatePlan plan, out bool[] loot);
        Check(clean.Total == 0, "Seed 0/12 must be clean: " + EstateCoverage.Describe(clean));
        int gi = -1, gd = -1;
        for (int i = 0; i < plan.Cells.Length && gi < 0; i++)
            for (int d = 0; d < 2; d++)
                if (plan.Door(i, d).Continuous) { gi = i; gd = d; break; }
        Check(gi >= 0, "Seed 0/12 has a gallery");
        var envelope = new List<PlanBox>(plan.Envelope);
        var shell = new List<PlanBox>(plan.Shell);

        // M1: every roof slab lifted 0.6 m leaves an open band between the wall tops and the roof.
        for (int i = 0; i < plan.Envelope.Count; i++)
        {
            PlanBox b = plan.Envelope[i];
            if (b.Kind == PlanPieceKind.Roof) plan.Envelope[i] = Moved(b, 0f, .6f, 0f);
        }
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.RoofGap) > 0, "Roofs lifted 0.6 m must be a roof gap");
        Restore(plan.Envelope, envelope);
        // A roof sunk into the walls is just as wrong (it would clip the wall tops and the ceiling dressing).
        plan.Envelope[0] = Moved(plan.Envelope[0], 0f, -.05f, 0f);
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.RoofGap) > 0, "A roof slab sunk 5 cm must be reported");
        Restore(plan.Envelope, envelope);

        // M2: the gallery room's roof slab 2 cm short on its gallery side (no wall under that seam).
        int roof = plan.Envelope.FindIndex(b => b.Kind == PlanPieceKind.Roof && b.Room == gi);
        plan.Envelope[roof] = Trimmed(plan.Envelope[roof], gd, .02f);
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.RoofGap) > 0, "A 2 cm roof slit over a gallery must be a roof gap");
        Restore(plan.Envelope, envelope);

        // M3: the same 2 cm cut on the floor slab.
        int floor = plan.Shell.FindIndex(b => b.Kind == PlanPieceKind.Floor && b.Room == gi);
        plan.Shell[floor] = Trimmed(plan.Shell[floor], gd, .02f);
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.FloorGap) > 0, "A 2 cm floor slit at a gallery must be a floor gap");
        Restore(plan.Shell, shell);

        // M3b: a 4.4 cm slit through the middle of the floor slab, placed between two old lattice columns.
        PlanBox f = plan.Shell[floor];
        float g0 = f.MinX + 1.028f, g1 = f.MinX + 1.072f;
        plan.Shell[floor] = new PlanBox(f.Kind, f.Room, f.Direction, (f.MinX + g0) * .5f, f.Y, f.Z, g0 - f.MinX, f.SizeY, f.SizeZ);
        plan.Shell.Add(new PlanBox(f.Kind, f.Room, f.Direction, (g1 + f.MaxX) * .5f, f.Y, f.Z, f.MaxX - g1, f.SizeY, f.SizeZ));
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.FloorGap) > 0, "A 4.4 cm mid-floor slit must be a floor gap");
        Restore(plan.Shell, shell);
        // The same split with the halves touching is still one floor (no false positive at a seam).
        plan.Shell[floor] = new PlanBox(f.Kind, f.Room, f.Direction, (f.MinX + g0) * .5f, f.Y, f.Z, g0 - f.MinX, f.SizeY, f.SizeZ);
        plan.Shell.Add(new PlanBox(f.Kind, f.Room, f.Direction, (g0 + f.MaxX) * .5f, f.Y, f.Z, f.MaxX - g0, f.SizeY, f.SizeZ));
        Check(EstateCoverage.Check(plan, loot, true).Total == 0, "A floor split into two touching slabs is still closed");
        Restore(plan.Shell, shell);

        // Porch rails come from the plan: a lost or short rail opens the porch to the grounds.
        var rails = new List<PlanBox>(plan.PorchRails);
        Check(rails.Count == 3, "Front rail plus two side rails");
        for (int r = 0; r < rails.Count; r++)
        {
            plan.PorchRails.RemoveAt(r);
            Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.PorchOpenSide) > 0, "A missing porch rail " + r + " must open the porch");
            Restore(plan.PorchRails, rails);
        }
        PlanBox low = rails[0];
        plan.PorchRails[0] = new PlanBox(low.Kind, low.Room, low.Direction, low.X, .3f, low.Z, low.SizeX, .6f, low.SizeZ);
        Check(EstateCoverage.Check(plan, loot, true).Count(EstateCoverage.PorchOpenSide) > 0, "A 0.6 m porch rail can be stepped over");
        Restore(plan.PorchRails, rails);
        // Runtime values (ModularHouseArt.DressPorch before this change): edge = 2.9, 0.18 thick, 1.06 high.
        Check(Near(rails[0].Z, -8.9f) && Near(rails[0].SizeX, 6f) && Near(rails[1].X, -2.9f) && Near(rails[2].X, 2.9f) &&
            Near(rails[1].SizeZ, 6f) && Near(rails[0].Y, .53f) && Near(rails[0].SizeY, 1.06f) && Near(rails[1].SizeX, .18f),
            "Plan porch rails keep the shipped rail geometry");
        Check(EstateCoverage.Check(plan, loot, true).Total == 0, "Seed 0/12 restored is clean");
    }

    private static PlanBox Moved(PlanBox b, float dx, float dy, float dz) =>
        new PlanBox(b.Kind, b.Room, b.Direction, b.X + dx, b.Y + dy, b.Z + dz, b.SizeX, b.SizeY, b.SizeZ);

    // Shorten a box by `cut` on its +Z (dir 0) or +X (dir 1) side.
    private static PlanBox Trimmed(PlanBox b, int dir, float cut) => dir == 0
        ? new PlanBox(b.Kind, b.Room, b.Direction, b.X, b.Y, b.Z - cut * .5f, b.SizeX, b.SizeY, b.SizeZ - cut)
        : new PlanBox(b.Kind, b.Room, b.Direction, b.X - cut * .5f, b.Y, b.Z, b.SizeX - cut, b.SizeY, b.SizeZ);

    private static void Restore(List<PlanBox> target, List<PlanBox> saved)
    {
        target.Clear();
        target.AddRange(saved);
    }

    // ModularLayout defers loop-free candidates. Every 12-seed candidate pool the run can draw must still hold
    // enough looped houses to fill its four-candidate shortlist, so the deferral never empties the pool.
    private static void CheckReturnLoops()
    {
        Check(ModularGrid.LoopCount(new[] { new GridCell(0, 0, 2), new GridCell(1, 0, 8) }) == 0, "A corridor has no loop");
        Check(ModularGrid.LoopCount(new[] { new GridCell(0, 0, 3), new GridCell(1, 0, 9), new GridCell(0, 1, 6),
            new GridCell(1, 1, 12) }) == 1, "A ring of four rooms has one loop");
        int pools = 0, shortPools = 0, minLooped = int.MaxValue;
        foreach (int rooms in new[] { 12, 14, 16 })
            for (int seed = -200; seed < 800; seed++)
            {
                int looped = 0;
                for (int tried = 0; tried < 12; tried++)
                    if (ModularGrid.LoopCount(ModularGrid.Generate(unchecked(seed + tried), rooms)) > 0) looped++;
                pools++;
                if (looped < 4) shortPools++;
                minLooped = Math.Min(minLooped, looped);
                Check(looped >= 1, $"Pool from seed {seed}, {rooms} rooms has no looped house");
            }
        Console.WriteLine($"RETURN LOOPS: {pools} candidate pools, min looped per pool {minLooped}/12, pools under four looped {shortPools}");
    }

    // ----- Sweep -----

    private static void Sweep()
    {
        var before = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var after = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var firstFailure = new SortedDictionary<string, string>(StringComparer.Ordinal);
        int houses = 0, failingBefore = 0;
        var csv = new StringBuilder("rooms,seed,before_total,after_total,before,topology_hash,loops,dead_ends,junctions," +
            "max_depth,annex_depth,annex_route_m,farthest_route_m,galleries,narrow_rooms,large_rooms,distinct_shapes," +
            "rooms_on_cycles,annex_on_cycle,nests,nests_next_to_foyer,loot_rooms,planned_loot,best_four,quota_day,resources," +
            "patrols,enemies,min_enemy_depth,hide_spots,spawns_under_stories\n");
        var topologies = new Dictionary<int, HashSet<string>>();
        var surveys = new List<(int Rooms, EstateCoverage.Survey S)>();
        int[] roomCounts = { 12, 14, 16 };
        var seeds = new List<int>();
        for (int s = -40; s < 160; s++) seeds.Add(s);
        seeds.AddRange(new[] { int.MinValue, int.MaxValue, 20261215, -20261215 });
        foreach (int seed in ReproSeeds) if (!seeds.Contains(seed)) seeds.Add(seed);
        foreach (int rooms in roomCounts)
        {
            topologies[rooms] = new HashSet<string>(StringComparer.Ordinal);
            foreach (int seed in seeds)
            {
                GridCell[] cells = ModularGrid.Generate(seed, rooms);
                bool[] loot = LootRooms(cells, out GridSpawnPoint[] spawns);
                CoverageReport old = EstateCoverage.Check(EstatePlan.Build(cells, seed, false), loot, false);
                EstatePlan plan = EstatePlan.Build(cells, seed, true);
                CoverageReport now = EstateCoverage.Check(plan, loot, true);
                houses++;
                if (old.Total > 0) failingBefore++;
                foreach (var entry in old.Counts)
                {
                    before[entry.Key] = (before.TryGetValue(entry.Key, out int n) ? n : 0) + entry.Value;
                    if (!firstFailure.ContainsKey(entry.Key)) firstFailure[entry.Key] = $"seed {seed} ({rooms} rooms)";
                }
                foreach (var entry in now.Counts) after[entry.Key] = (after.TryGetValue(entry.Key, out int n) ? n : 0) + entry.Value;
                Check(now.Total == 0, $"Seed {seed}, {rooms} rooms: geometry defects after the fix: " +
                    string.Join(" | ", now.Issues));
                EstateCoverage.Survey s = EstateCoverage.Measure(plan, spawns);
                surveys.Add((rooms, s));
                topologies[rooms].Add(s.Topology);
                // Day for this room count (RoomCount: 12 on days 1-2, 14 on 3-4, 16 from 5).
                int day = rooms == 12 ? 1 : rooms == 14 ? 3 : 5;
                Check(s.AnnexDepth >= 1 && s.MaxDepth >= 3, $"Seed {seed}: the annex sits off the foyer and the house has depth");
                Check(s.MinEnemyDepth != 0, $"Seed {seed}: no enemy spawn in the foyer");
                Check(s.HideSpots >= 2, $"Seed {seed}: at least the annex study and one desk hide");
                csv.Append(rooms).Append(',').Append(seed).Append(',').Append(old.Total).Append(',').Append(now.Total).Append(",\"")
                    .Append(EstateCoverage.Describe(old)).Append("\",").Append(s.Topology.GetHashCode().ToString("x8"))
                    .Append(',').Append(s.Loops).Append(',').Append(s.DeadEnds).Append(',').Append(s.Junctions)
                    .Append(',').Append(s.MaxDepth).Append(',').Append(s.AnnexDepth).Append(',')
                    .Append(s.AnnexRouteMetres.ToString("F1", CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.FarthestRouteMetres.ToString("F1", CultureInfo.InvariantCulture)).Append(',')
                    .Append(s.Galleries).Append(',').Append(s.NarrowRooms).Append(',').Append(s.LargeRooms).Append(',')
                    .Append(s.DistinctProportions).Append(',').Append(s.RoomsOnCycles).Append(',').Append(s.AnnexOnCycle ? 1 : 0)
                    .Append(',').Append(s.NestRooms).Append(',').Append(s.NestsNextToFoyer).Append(',').Append(s.LootRooms)
                    .Append(',').Append(s.PlannedLoot).Append(',').Append(s.BestFourLoot).Append(',').Append(ExpeditionRules.Quota(day))
                    .Append(',').Append(s.PlannedResources).Append(',').Append(s.PlannedPatrols).Append(',').Append(s.PlannedEnemies)
                    .Append(',').Append(s.MinEnemyDepth).Append(',').Append(s.HideSpots).Append(',').Append(s.SpawnsUnderStories).Append('\n');
            }
        }
        foreach (int seed in ReproSeeds)
        {
            GridCell[] cells = ModularGrid.Generate(seed, 12);
            bool[] loot = LootRooms(cells, out _);
            Check(EstateCoverage.Check(EstatePlan.Build(cells, seed, false), loot, false).Total > 0, $"Repro seed {seed} failed before");
            Check(EstateCoverage.Check(EstatePlan.Build(cells, seed, true), loot, true).Total == 0, $"Repro seed {seed} is clean now");
        }

        Console.WriteLine($"COVERAGE: {houses} houses (rooms 12/14/16, {seeds.Count} seeds each); failing before {failingBefore}, after 0");
        Console.WriteLine("  before: " + Join(before) + "  |  after: " + (after.Count == 0 ? "none" : Join(after)));
        foreach (var entry in firstFailure) Console.WriteLine($"  first {entry.Key}: {entry.Value}");
        PrintSurvey(surveys, topologies, seeds.Count);

        string dir = Environment.GetEnvironmentVariable("PCG_EVIDENCE_DIR");
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
        {
            File.WriteAllText(Path.Combine(dir, "coverage-sweep.csv"), csv.ToString());
            Console.WriteLine("  wrote " + Path.Combine(dir, "coverage-sweep.csv"));
        }
    }

    private static string Join(SortedDictionary<string, int> counts)
    {
        var parts = new List<string>();
        foreach (var entry in counts) parts.Add(entry.Key + "=" + entry.Value);
        return string.Join(" ", parts);
    }

    private static void PrintSurvey(List<(int Rooms, EstateCoverage.Survey S)> surveys, Dictionary<int, HashSet<string>> topologies, int seeds)
    {
        foreach (int rooms in new[] { 12, 14, 16 })
        {
            int n = 0, underStories = 0, plannedPoints = 0, loopless = 0, annexCycle = 0, nestFoyer = 0, quotaShort = 0, withGallery = 0, withNarrow = 0, withLarge = 0;
            double loops = 0, dead = 0, junctions = 0, depth = 0, annexDepth = 0, annexRoute = 0, farthest = 0, cyclic = 0, shapes = 0;
            int maxRoute = 0;
            var loopHistogram = new SortedDictionary<int, int>();
            foreach (var entry in surveys)
            {
                if (entry.Rooms != rooms) continue;
                EstateCoverage.Survey s = entry.S;
                n++;
                underStories += s.SpawnsUnderStories;
                plannedPoints += s.PlannedLoot + s.PlannedResources + s.PlannedPatrols + s.PlannedEnemies;
                loops += s.Loops; dead += s.DeadEnds; junctions += s.Junctions; depth += s.MaxDepth;
                annexDepth += s.AnnexDepth; annexRoute += s.AnnexRouteMetres; farthest += s.FarthestRouteMetres;
                cyclic += s.RoomsOnCycles / (double)s.Rooms; shapes += s.DistinctProportions;
                maxRoute = Math.Max(maxRoute, (int)s.FarthestRouteMetres);
                if (s.Loops == 0) loopless++;
                if (s.AnnexOnCycle) annexCycle++;
                if (s.NestsNextToFoyer > 0) nestFoyer++;
                if (s.Galleries > 0) withGallery++;
                if (s.NarrowRooms > 0) withNarrow++;
                if (s.LargeRooms > 0) withLarge++;
                int day = rooms == 12 ? 1 : rooms == 14 ? 3 : 5;
                if (s.BestFourLoot < ExpeditionRules.Quota(day)) quotaShort++;
                loopHistogram[s.Loops] = (loopHistogram.TryGetValue(s.Loops, out int c) ? c : 0) + 1;
            }
            var hist = new List<string>();
            foreach (var h in loopHistogram) hist.Add(h.Key + ":" + h.Value);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "SURVEY {0} rooms ({1} houses, {2} distinct topologies): loops avg {3:F2} [{4}], dead ends {5:F2}, " +
                "junctions {6:F2}, depth {7:F2}, rooms on cycles {8:P0}, annex depth {9:F2} route {10:F1} m (on cycle {11}), " +
                "farthest {12:F1} m (max {13}), shapes {14:F1}, galleries {15}, narrow {16}, large {17}, nest by foyer {18}, " +
                "planned best-four below quota {19} (layout fallback adds loot), planned points under story proxies {20}/{21} (relocated)",
                rooms, n, topologies[rooms].Count, loops / n, string.Join(" ", hist), dead / n, junctions / n, depth / n,
                cyclic / n, annexDepth / n, annexRoute / n, annexCycle, farthest / n, maxRoute, shapes / n, withGallery,
                withNarrow, withLarge, nestFoyer, quotaShort, underStories, plannedPoints));
        }
    }
}
