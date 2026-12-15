using System;
using System.Collections.Generic;

namespace SneakHouse.Pcg
{
    // What a piece of the estate is for. The checker reasons about kinds, Unity names them for dressing.
    public enum PlanPieceKind
    {
        Floor = 0,
        Wall = 1,
        DoorSide = 2,
        DoorLintel = 3,
        Porch = 4,
        CornerPost = 5,
        Roof = 6,
        Ground = 7,
        StoryProxy = 8,
        PorchRail = 9
    }

    // Axis-aligned box in grid-local metres (x right, y up, z forward). Y is the box centre.
    public readonly struct PlanBox
    {
        public readonly PlanPieceKind Kind;
        public readonly int Room;
        public readonly int Direction;
        public readonly float X, Y, Z;
        public readonly float SizeX, SizeY, SizeZ;

        public PlanBox(PlanPieceKind kind, int room, int direction, float x, float y, float z,
            float sizeX, float sizeY, float sizeZ)
        {
            Kind = kind;
            Room = room;
            Direction = direction;
            X = x; Y = y; Z = z;
            SizeX = sizeX; SizeY = sizeY; SizeZ = sizeZ;
        }

        public float MinX => X - SizeX * .5f;
        public float MaxX => X + SizeX * .5f;
        public float MinY => Y - SizeY * .5f;
        public float MaxY => Y + SizeY * .5f;
        public float MinZ => Z - SizeZ * .5f;
        public float MaxZ => Z + SizeZ * .5f;

        // Names Unity gives the primitive. ModularHouseArt.DressShell and EstateVisibility match on them.
        public string Label => Labels[(int)Kind];

        private static readonly string[] Labels =
        {
            "Floor", "Wall", "Door side", "Door lintel", "Entrance porch", "Wall corner", "Estate roof",
            "Estate grounds", "Story collision", "Porch rail collision"
        };
    }

    // Mirrors UnityEngine.Rect arithmetic (x, y=z, width, height) so plan and view agree to the bit.
    public readonly struct PlanRect
    {
        public readonly float X, Z, Width, Depth;

        public PlanRect(float x, float z, float width, float depth)
        {
            X = x; Z = z; Width = width; Depth = depth;
        }

        public static PlanRect MinMax(float xMin, float zMin, float xMax, float zMax) =>
            new PlanRect(xMin, zMin, xMax - xMin, zMax - zMin);

        public float XMax => Width + X;
        public float ZMax => Depth + Z;
        public float CenterX => X + Width / 2f;
        public float CenterZ => Z + Depth / 2f;
        public bool Contains(float x, float z) => x >= X && x < XMax && z >= Z && z < ZMax;
    }

    public readonly struct PlanDoor
    {
        public readonly float X, Z, Width;
        public readonly bool Continuous;

        public PlanDoor(float x, float z, float width, bool continuous)
        {
            X = x; Z = z; Width = width; Continuous = continuous;
        }

        public bool Exists => Width > 0f;
    }

    // A tableau placed by EstateStories: wall-local lateral offset and pocket (0 free wall, 1 squeezed, 2 low).
    public readonly struct StoryPlacement
    {
        public readonly int Story, Room, Wall, Pocket;
        public readonly float Lateral;

        public StoryPlacement(int story, int room, int wall, float lateral, int pocket)
        {
            Story = story; Room = room; Wall = wall; Lateral = lateral; Pocket = pocket;
        }

        public float ScaleX => Pocket != 0 ? .45f : 1f;
        public float ScaleY => Pocket == 2 ? .36f : 1f;
        public float ScaleZ => Pocket != 0 ? .52f : 1f;
    }

    // Footprint on one wall: Depth is measured from the wall centre line into the room, Lateral along the wall
    // (the ModularHouseArt wall-unit Z axis). Height is from the floor.
    public readonly struct WallFootprint
    {
        public readonly int Room, Wall;
        public readonly float DepthMin, DepthMax, LateralMin, LateralMax, Height;
        public readonly string Label;
        public readonly bool Collides;

        public WallFootprint(int room, int wall, float depthMin, float depthMax, float lateralMin, float lateralMax,
            float height, string label, bool collides)
        {
            Room = room; Wall = wall; DepthMin = depthMin; DepthMax = depthMax;
            LateralMin = lateralMin; LateralMax = lateralMax; Height = height; Label = label; Collides = collides;
        }
    }

    // The single source of the expedition house geometry. ModularGridView instantiates exactly these pieces,
    // and EstateCoverage checks them per seed without Unity.
    public sealed class EstatePlan
    {
        public const float CellSize = 6f;
        public const float WallHeight = 3f;
        public const float WallThickness = 0.2f;
        public const float DoorHeight = 2.3f;
        public const float PorchDoorWidth = 2.4f;
        public const float RoofThickness = .2f;
        public const float GroundMargin = 30f;
        public const float GroundTop = -.03f;
        public const float CeilingHeight = 2.99f;
        // Porch guard rails (ModularHouseArt.DressPorch draws them, FittingCollision gives them colliders).
        public const float PorchRailHeight = 1.06f, PorchRailThickness = .18f, PorchRailInset = .01f;

        private static readonly int[] Dx = { 0, 1, 0, -1 };
        private static readonly int[] Dz = { 1, 0, -1, 0 };

        public GridCell[] Cells { get; private set; }
        public int Seed { get; private set; }
        public float[] Xs { get; private set; }
        public float[] Zs { get; private set; }
        public int MinX { get; private set; }
        public int MinZ { get; private set; }
        public PlanRect[] Rooms { get; private set; }
        public PlanDoor[] Doors { get; private set; }
        public int[] Galleries { get; private set; }
        public int AnnexRoom { get; private set; }
        public int AnnexWall { get; private set; }
        // House footprint before the annex; ModularGridView extends it with the annex projection.
        public PlanRect Footprint { get; private set; }
        public PlanRect PorchRect => PlanRect.MinMax(-CellSize * .5f, -CellSize * 1.5f, CellSize * .5f, -CellSize * .5f);
        // Pieces ModularGridView creates in its geometry pass, in the legacy creation order.
        public List<PlanBox> Shell { get; } = new List<PlanBox>();
        // Pieces created only for the selected house after its NavMesh exists (roof, grounds).
        public List<PlanBox> Envelope { get; } = new List<PlanBox>();
        // Rails that close the porch's three outer edges. Collision proxies built before the NavMesh bake.
        public List<PlanBox> PorchRails { get; } = new List<PlanBox>();
        private readonly Dictionary<long, int> lookup = new Dictionary<long, int>();

        public PlanDoor Door(int room, int direction) => Doors[room * 4 + direction];
        public bool IsAnnexEntrance(int room, int direction) => room == AnnexRoom && direction == AnnexWall;

        public int RoomAt(int x, int z) => lookup.TryGetValue(Key(x, z), out int room) ? room : -1;

        private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public static EstatePlan Build(GridCell[] cells, int layoutSeed) => Build(cells, layoutSeed, true);

        // fixes=false reproduces the shell exactly as ec4240b built it (no corner posts, roof or grounds),
        // so the checker can report the before state of any seed.
        public static EstatePlan Build(GridCell[] cells, int layoutSeed, bool fixes)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (cells.Length == 0) throw new ArgumentException("A house needs at least one room.", nameof(cells));
            int count = cells.Length;
            var plan = new EstatePlan { Cells = cells, Seed = layoutSeed };
            var random = new Random(layoutSeed ^ 0x425941);
            plan.Rooms = new PlanRect[count];
            plan.Doors = new PlanDoor[count * 4];
            int minX = 0, minZ = 0, maxX = 0, maxZ = 0;
            for (int i = 0; i < count; i++)
            {
                GridCell c = cells[i];
                plan.lookup.Add(Key(c.X, c.Z), i);
                minX = Math.Min(minX, c.X); maxX = Math.Max(maxX, c.X);
                minZ = Math.Min(minZ, c.Z); maxZ = Math.Max(maxZ, c.Z);
            }
            plan.MinX = minX;
            plan.MinZ = minZ;
            float[] xs = plan.Xs = Strips(minX, maxX, random, false);
            float[] zs = plan.Zs = Strips(minZ, maxZ, random, true);
            plan.Footprint = PlanRect.MinMax(xs[0], Math.Min(-CellSize * 1.5f, zs[0]), xs[xs.Length - 1], zs[zs.Length - 1]);
            var annexWall = EstateLayoutRules.SelectAnnexWall(cells, layoutSeed);
            plan.AnnexRoom = annexWall.Room;
            plan.AnnexWall = annexWall.Wall;
            int[] galleries = plan.Galleries = EstateLayoutRules.OpenGalleries(cells, random);
            for (int i = 0; i < count; i++)
            {
                GridCell cell = cells[i];
                int x = cell.X - minX, z = cell.Z - minZ;
                PlanRect room = plan.Rooms[i] = PlanRect.MinMax(xs[x], zs[z], xs[x + 1], zs[z + 1]);
                plan.Shell.Add(new PlanBox(PlanPieceKind.Floor, i, -1, room.CenterX, -.1f, room.CenterZ,
                    room.Width, .2f, room.Depth));
                for (int dir = 0; dir < 4; dir++)
                {
                    int neighbor = plan.RoomAt(cell.X + Dx[dir], cell.Z + Dz[dir]);
                    bool adjacent = neighbor >= 0;
                    if (dir >= 2 && adjacent) continue;
                    bool horizontal = (dir & 1) == 0;
                    float span = horizontal ? room.Width : room.Depth;
                    float edgeX = horizontal ? room.CenterX : dir == 1 ? room.XMax : room.X;
                    float edgeZ = horizontal ? (dir == 0 ? room.ZMax : room.Z) : room.CenterZ;
                    bool porch = i == 0 && dir == 2;
                    bool annex = plan.IsAnnexEntrance(i, dir);
                    if (!porch && !annex && (cell.Openings & (1 << dir)) == 0)
                    {
                        plan.Shell.Add(WallBox(PlanPieceKind.Wall, i, dir, edgeX, edgeZ, horizontal, span));
                        continue;
                    }
                    bool continuous = (galleries[i] & (1 << dir)) != 0;
                    float width = continuous ? span : porch ? PorchDoorWidth : annex ? AnnexPlan.DoorWidth :
                        random.Next(4) == 0 ? 3.1f : 1.95f;
                    float margin = (span - width) * .5f;
                    float shift = porch || annex || continuous ? 0f : random.Next(-1, 2) * Math.Min(1.15f, margin - .64f);
                    float alongX = horizontal ? 1f : 0f, alongZ = horizontal ? 0f : 1f;
                    var door = new PlanDoor(edgeX + alongX * shift, edgeZ + alongZ * shift, width, continuous);
                    plan.Doors[4 * i + dir] = door;
                    if (adjacent) plan.Doors[4 * neighbor + (dir ^ 2)] = door;
                    if (continuous) continue;
                    float left = (span - margin - shift) * .5f, right = (span - margin + shift) * .5f;
                    plan.Shell.Add(WallBox(PlanPieceKind.DoorSide, i, dir, edgeX - alongX * left, edgeZ - alongZ * left,
                        horizontal, margin + shift));
                    plan.Shell.Add(WallBox(PlanPieceKind.DoorSide, i, dir, edgeX + alongX * right, edgeZ + alongZ * right,
                        horizontal, margin - shift));
                    float lintel = WallHeight - DoorHeight;
                    plan.Shell.Add(new PlanBox(PlanPieceKind.DoorLintel, i, dir, door.X, DoorHeight + lintel * .5f, door.Z,
                        horizontal ? width : WallThickness, lintel, horizontal ? WallThickness : width));
                }
            }
            plan.Shell.Add(new PlanBox(PlanPieceKind.Porch, -1, -1, 0f, -.1f, -CellSize, CellSize, .2f, CellSize));
            // The rails predate the hole fixes, so the before plan keeps them too.
            plan.AddPorchRails();
            if (fixes)
            {
                plan.AddCornerPosts();
                plan.AddEnvelope();
            }
            return plan;
        }

        private static PlanBox WallBox(PlanPieceKind kind, int room, int dir, float x, float z, bool horizontal, float length) =>
            new PlanBox(kind, room, dir, x, WallHeight * .5f, z, horizontal ? length : WallThickness, WallHeight,
                horizontal ? WallThickness : length);

        private static float[] Strips(int min, int max, Random random, bool reservePorch)
        {
            float[] edges = new float[max - min + 2];
            edges[-min] = -CellSize * .5f;
            edges[1 - min] = CellSize * .5f;
            for (int i = -min - 1; i >= 0; i--)
                edges[i] = edges[i + 1] - (reservePorch && i + min == -1 ? CellSize : Span(random));
            for (int i = 2 - min; i < edges.Length; i++) edges[i] = edges[i - 1] + Span(random);
            return edges;
        }

        private static float Span(Random random)
        {
            int pick = random.Next(3);
            return pick == 0 ? 4.75f : pick == 1 ? 6.25f : 8.5f;
        }

        // Is the plan point inside a room, the porch, or neither (outside the house)?
        public bool Interior(float x, float z)
        {
            if (PorchRect.Contains(x, z)) return true;
            foreach (PlanRect room in Rooms)
                if (room.Contains(x, z)) return true;
            return false;
        }

        // A convex exterior corner leaves the outer quarter of the wall junction uncovered: a thin dark slot
        // from the floor to the wall top. Fill it with a post only where that slot opens to the outside.
        private void AddCornerPosts()
        {
            const float probe = WallThickness * .25f;
            var solid = new List<PlanBox>();
            foreach (PlanBox piece in Shell)
                if (piece.Kind == PlanPieceKind.Wall || piece.Kind == PlanPieceKind.DoorSide) solid.Add(piece);
            for (int xi = 0; xi < Xs.Length; xi++)
            for (int zi = 0; zi < Zs.Length; zi++)
            {
                float px = Xs[xi], pz = Zs[zi];
                for (int q = 0; q < 4; q++)
                {
                    float sx = (q & 1) == 0 ? -1f : 1f, sz = (q & 2) == 0 ? -1f : 1f;
                    float qx = px + sx * probe, qz = pz + sz * probe;
                    if (Interior(qx, qz) || Covered(solid, qx, qz)) continue;
                    if (!Covered(solid, px + sx * probe, pz - sz * probe) || !Covered(solid, px - sx * probe, pz + sz * probe))
                        continue;
                    Shell.Add(new PlanBox(PlanPieceKind.CornerPost, -1, -1, px, WallHeight * .5f, pz,
                        WallThickness, WallHeight, WallThickness));
                    break;
                }
            }
        }

        internal static bool Covered(List<PlanBox> solid, float x, float z)
        {
            foreach (PlanBox box in solid)
                if (x >= box.MinX && x <= box.MaxX && z >= box.MinZ && z <= box.MaxZ) return true;
            return false;
        }

        // A roof slab over every room and the porch closes the house top for the annex view and for sight lines.
        // Slabs tile the room rects exactly (meeting on wall centre lines), so no two coplanar tops overlap; the
        // outer half of an exterior wall stays a solid 10 cm ledge under the slab edge.
        // The grounds sit just under the floor tops (never coplanar with them) and only render.
        private void AddEnvelope()
        {
            float half = WallThickness * .5f;
            for (int i = 0; i < Rooms.Length; i++)
            {
                PlanRect r = Rooms[i];
                Envelope.Add(new PlanBox(PlanPieceKind.Roof, i, -1, r.CenterX, WallHeight + RoofThickness * .5f,
                    r.CenterZ, r.Width, RoofThickness, r.Depth));
            }
            PlanRect porch = PorchRect;
            // The porch roof also covers the porter's back wall (z = -9.1 .. -9.0).
            Envelope.Add(new PlanBox(PlanPieceKind.Roof, -1, -1, porch.CenterX, WallHeight + RoofThickness * .5f,
                porch.CenterZ - half * .5f, porch.Width, RoofThickness, porch.Depth + half));
            PlanRect annex = AnnexFootprint();
            float gx0 = Math.Min(Footprint.X, annex.X) - GroundMargin, gz0 = Math.Min(Footprint.Z, annex.Z) - GroundMargin;
            float gx1 = Math.Max(Footprint.XMax, annex.XMax) + GroundMargin, gz1 = Math.Max(Footprint.ZMax, annex.ZMax) + GroundMargin;
            Envelope.Add(new PlanBox(PlanPieceKind.Ground, -1, -1, (gx0 + gx1) * .5f, GroundTop - .05f, (gz0 + gz1) * .5f,
                gx1 - gx0, .1f, gz1 - gz0));
        }

        // Front rail along the porch's far edge, then a rail down each side; 1 cm inside the porch rect.
        private void AddPorchRails()
        {
            PlanRect porch = PorchRect;
            float y = PorchRailHeight * .5f, offset = PorchRailInset + PorchRailThickness * .5f;
            PorchRails.Add(new PlanBox(PlanPieceKind.PorchRail, -1, 2, porch.CenterX, y, porch.Z + offset,
                porch.Width, PorchRailHeight, PorchRailThickness));
            for (int side = -1; side <= 1; side += 2)
                PorchRails.Add(new PlanBox(PlanPieceKind.PorchRail, -1, side < 0 ? 3 : 1,
                    side < 0 ? porch.X + offset : porch.XMax - offset, y, porch.CenterZ,
                    PorchRailThickness, PorchRailHeight, porch.Depth));
        }

        // Story tableau collision proxies (one axis-aligned box per solid part), as ModularHouseArt builds them.
        public List<PlanBox> StoryBoxes()
        {
            var boxes = new List<PlanBox>();
            foreach (StoryPlacement story in Stories())
                for (int part = 0; part < StorySolidCount(story.Story); part++)
                {
                    WallFootprint solid = StorySolid(story, part);
                    PlanRect rect = FootprintRect(solid);
                    boxes.Add(new PlanBox(PlanPieceKind.StoryProxy, story.Room, story.Wall, rect.CenterX, solid.Height * .5f,
                        rect.CenterZ, rect.Width, solid.Height, rect.Depth));
                }
            return boxes;
        }

        // Annex transform: origin on the annex door centre, local +Z pointing out of the house.
        public void AnnexToPlan(float localX, float localZ, out float x, out float z)
        {
            PlanDoor door = Door(AnnexRoom, AnnexWall);
            switch (AnnexWall)
            {
                case 0: x = door.X + localX; z = door.Z + localZ; break;
                case 1: x = door.X + localZ; z = door.Z - localX; break;
                case 2: x = door.X - localX; z = door.Z - localZ; break;
                default: x = door.X - localZ; z = door.Z + localX; break;
            }
        }

        public PlanRect AnnexFootprint()
        {
            float half = AnnexPlan.RoomWidth * .5f;
            AnnexToPlan(-half, 0f, out float ax, out float az);
            AnnexToPlan(half, AnnexPlan.RoomEnd, out float bx, out float bz);
            return PlanRect.MinMax(Math.Min(ax, bx), Math.Min(az, bz), Math.Max(ax, bx), Math.Max(az, bz));
        }

        // Walls of a room that carry furniture: closed, not the porch, not the annex door. West first, then N/E/S.
        public static void CollectClosedWalls(GridCell cell, int room, int annexRoom, int annexWall, List<int> closed)
        {
            closed.Clear();
            for (int step = 3; step < 7; step++)
            {
                int dir = step & 3;
                if ((room == 0 && dir == 2) || (room == annexRoom && dir == annexWall)) continue;
                if ((cell.Openings & (1 << dir)) == 0) closed.Add(dir);
            }
        }

        public void CollectClosedWalls(int room, List<int> closed) =>
            CollectClosedWalls(Cells[room], room, AnnexRoom, AnnexWall, closed);

        public static float LateralOffset(GridCell cell, int wall, int hash)
        {
            int leftDir = (wall + 3) % 4;
            int rightDir = (wall + 1) % 4;
            bool leftOpen = (cell.Openings & (1 << leftDir)) != 0;
            bool rightOpen = (cell.Openings & (1 << rightDir)) != 0;
            if (leftOpen && !rightOpen) return .75f;
            if (rightOpen && !leftOpen) return -.75f;
            if (leftOpen && rightOpen) return 0f;
            return (hash & 1) == 0 ? .55f : -.55f;
        }

        public static int RoomHash(int seed, int room) => unchecked(seed * 397 ^ room * 0x45D9F3B);

        // Distance from the wall centre line to a furniture unit origin (ModularHouseArt.WallUnit).
        public const float UnitInset = .54f;

        // ModularHouseArt.Furnish, as footprints: primary nook or study desk, then the secondary wall.
        // Sizes are the Place() limits, which bound the fitted model in every axis.
        public void Furniture(bool[] lootRooms, List<WallFootprint> result, List<(int Room, float X, float Z)> studyApproaches)
        {
            result.Clear();
            studyApproaches?.Clear();
            var closed = new List<int>(4);
            for (int i = 0; i < Cells.Length; i++)
            {
                GridCell cell = Cells[i];
                int roomHash = RoomHash(Seed, i);
                CollectClosedWalls(i, closed);
                if (closed.Count == 0) continue;
                int primaryIdx = (int)(Math.Abs((long)roomHash) % closed.Count);
                int primaryWall = closed[primaryIdx];
                float lateral = LateralOffset(cell, primaryWall, roomHash);
                if (lootRooms != null && lootRooms[i])
                {
                    result.Add(Unit(i, primaryWall, lateral, .64f, 1.48f, .96f, "study desk", true));
                    if (studyApproaches != null)
                    {
                        WallToPlan(i, primaryWall, UnitInset + 1.10f, lateral, out float ax, out float az);
                        studyApproaches.Add((i, ax, az));
                    }
                }
                else
                {
                    int variant = Math.Abs(roomHash >> 2) % 4;
                    float lx, lz, h;
                    string label;
                    if (cell.Role == GridRoomRole.Entrance) { lx = .60f; lz = .66f; h = 1.83f; label = "clock"; }
                    else if (cell.Role == GridRoomRole.ResourceCache) { lx = .62f; lz = 1.18f; h = 1.48f; label = "cabinet"; }
                    else if (cell.Role == GridRoomRole.EnemyNest) { lx = .69f; lz = 1.67f; h = .91f; label = "coffin"; }
                    else
                    {
                        switch (variant)
                        {
                            case 0: lx = .69f; lz = 1.67f; h = .91f; label = "sofa"; break;
                            case 1: lx = .62f; lz = 1.32f; h = 1.68f; label = "bookcase"; break;
                            case 2: lx = .62f; lz = 1.32f; h = 1.45f; label = "cabinet"; break;
                            default: lx = .62f; lz = .76f; h = 1.08f; label = "plinth"; break;
                        }
                    }
                    // The coffin is placed without a quarter turn; its Place() limit is still unit-axis aligned.
                    result.Add(Unit(i, primaryWall, lateral, lx, lz, h, label, true));
                }
                if (closed.Count > 1)
                {
                    int secondaryWall = closed[(primaryIdx + 1) % closed.Count];
                    float secondaryLateral = LateralOffset(cell, secondaryWall, roomHash >> 3);
                    float lx, lz, h;
                    string label;
                    if (lootRooms != null && lootRooms[i])
                    {
                        bool safe = (roomHash & 16) == 0;
                        lx = safe ? .62f : .58f; lz = safe ? .76f : 1.18f; h = safe ? 1.05f : 1.56f;
                        label = safe ? "safe" : "bookcase";
                    }
                    else if (cell.Role == GridRoomRole.EnemyNest) { lx = .56f; lz = .56f; h = .92f; label = "chair"; }
                    else if (cell.Role == GridRoomRole.Entrance) { lx = .52f; lz = .52f; h = 1.15f; label = "plant"; }
                    else
                    {
                        int pick = Math.Abs(roomHash >> 4) % 3;
                        lx = pick == 0 ? .64f : pick == 1 ? .56f : .52f;
                        lz = pick == 0 ? .76f : pick == 1 ? .94f : .52f;
                        h = pick == 0 ? .92f : pick == 1 ? .50f : 1.12f;
                        label = pick == 0 ? "lounge chair" : pick == 1 ? "coffee table" : "plant";
                    }
                    result.Add(Unit(i, secondaryWall, secondaryLateral, lx, lz, h, label, true));
                }
            }
        }

        private static WallFootprint Unit(int room, int wall, float lateral, float depth, float width, float height,
            string label, bool collides) =>
            new WallFootprint(room, wall, UnitInset - depth * .5f, UnitInset + depth * .5f,
                lateral - width * .5f, lateral + width * .5f, height, label, collides);

        // Wall-local (depth from wall centre into the room, lateral along the wall-unit Z axis) to plan x/z.
        public void WallToPlan(int room, int wall, float depth, float lateral, out float x, out float z)
        {
            PlanRect r = Rooms[room];
            switch (wall)
            {
                case 0: x = r.CenterX + lateral; z = r.ZMax - depth; break;
                case 1: x = r.XMax - depth; z = r.CenterZ - lateral; break;
                case 2: x = r.CenterX - lateral; z = r.Z + depth; break;
                default: x = r.X + depth; z = r.CenterZ + lateral; break;
            }
        }

        public PlanRect FootprintRect(WallFootprint f)
        {
            WallToPlan(f.Room, f.Wall, f.DepthMin, f.LateralMin, out float ax, out float az);
            WallToPlan(f.Room, f.Wall, f.DepthMax, f.LateralMax, out float bx, out float bz);
            return PlanRect.MinMax(Math.Min(ax, bx), Math.Min(az, bz), Math.Max(ax, bx), Math.Max(az, bz));
        }

        // EstateStories story selection, unchanged: five tableaux, best free wall first, then a pocket beside
        // the furniture of a furnished wall.
        public List<StoryPlacement> Stories()
        {
            var placed = new List<StoryPlacement>(StoryCount);
            var used = new bool[Cells.Length];
            var closed = new List<int>(4);
            for (int story = 0; story < StoryCount; story++)
            {
                int bestScore = -1, bestRoom = -1, bestWall = -1, bestPocket = 0;
                float bestLateral = 0f;
                for (int room = 1; room < used.Length; room++)
                {
                    if (used[room]) continue;
                    CollectClosedWalls(room, closed);
                    if (closed.Count == 0) continue;
                    GridCell cell = Cells[room];
                    int hash = RoomHash(Seed, room);
                    int primary = (int)(Math.Abs((long)hash) % closed.Count);
                    int secondary = (primary + 1) % closed.Count;
                    for (int w = 0; w < closed.Count; w++)
                    {
                        int wall = closed[w];
                        int pocket = 0;
                        float lateral = 0f;
                        if (w == primary || w == secondary)
                        {
                            float furniture = LateralOffset(cell, wall, w == primary ? hash : hash >> 3);
                            // House art's lateral axis points opposite ours. Leave the furniture on its own side.
                            float side = furniture == 0f ? ((hash & 8) == 0 ? -1f : 1f) : Math.Sign(furniture);
                            lateral = side * 1.49f;
                            pocket = w == primary && furniture != 0f ? 2 : 1;
                        }
                        GridRoomRole preferred = story == 1 ? GridRoomRole.EnemyNest : story == 3 || story == 4
                            ? GridRoomRole.ResourceCache : GridRoomRole.Standard;
                        int score = (pocket == 0 ? 48 : w != primary ? 24 : pocket == 1 ? 12 : 0) +
                            (cell.Role == preferred ? 8 : 0) +
                            ((hash >> ((wall + story) * 4)) & 7);
                        if (score <= bestScore) continue;
                        bestScore = score;
                        bestRoom = room;
                        bestWall = wall;
                        bestLateral = lateral;
                        bestPocket = pocket;
                    }
                }
                if (bestRoom < 0) break;
                used[bestRoom] = true;
                placed.Add(new StoryPlacement(story, bestRoom, bestWall, bestLateral, bestPocket));
            }
            return placed;
        }

        public static readonly string[] StoryNames =
        {
            "Abandoned Library", "Ritual Dining", "Child's Bedroom", "Basement Storage", "Storeroom"
        };
        public const int StoryCount = 5;
        // Set-local origin sits this far from the wall centre line (EstateStories.Mount).
        public const float StoryInset = .15f;

        // Solid parts of each tableau in set-local metres: x along the set, z into the room, from the floor.
        // Derived from the EstateStories mesh recipes plus a 3 cm margin; wall-flush art (mirrors, frames) is left out.
        // EstateStories checks the baked mesh against these at runtime.
        private static readonly float[][][] StorySolids =
        {
            new[] { new[] { -1.32f, .53f, 0f, .47f, 2.46f }, new[] { .44f, 1.25f, 0f, .82f, .95f } },        // library
            new[] { new[] { -1.23f, 1.23f, 0f, .91f, .95f } },                                                  // dining
            new[] { new[] { -1.20f, 1.28f, 0f, .87f, .62f } },                                                  // bedroom
            new[] { new[] { -1.17f, .52f, 0f, .38f, 2.46f }, new[] { -1.17f, .95f, .10f, .90f, .90f } },      // basement
            new[] { new[] { -1.18f, 1.18f, 0f, .50f, 2.06f }, new[] { .18f, 1.12f, .30f, .84f, .60f } }       // storeroom
        };

        // Overall set-local extent (x min/max, z max, height) used to validate the runtime mesh.
        public static void StoryExtent(int story, out float xMin, out float xMax, out float zMax, out float height)
        {
            xMin = float.MaxValue; xMax = float.MinValue; zMax = 0f; height = 0f;
            foreach (float[] s in StorySolids[story])
            {
                xMin = Math.Min(xMin, s[0]); xMax = Math.Max(xMax, s[1]);
                zMax = Math.Max(zMax, s[3]); height = Math.Max(height, s[4]);
            }
        }

        public static int StorySolidCount(int story) => StorySolids[story].Length;

        // Set-local solid part, scaled by the pocket, as a wall footprint. Set x maps to wall lateral -x.
        public static WallFootprint StorySolid(StoryPlacement s, int part)
        {
            float[] v = StorySolids[s.Story][part];
            float l0 = -(s.Lateral + v[1] * s.ScaleX), l1 = -(s.Lateral + v[0] * s.ScaleX);
            return new WallFootprint(s.Room, s.Wall, StoryInset + v[2] * s.ScaleZ, StoryInset + v[3] * s.ScaleZ,
                l0, l1, v[4] * s.ScaleY, "story " + s.Story, true);
        }

        // Story proxies in set-local space for the Unity collision pass: centre (x, y, z) and size.
        public static void StorySolidLocal(StoryPlacement s, int part, out float cx, out float cy, out float cz,
            out float sx, out float sy, out float sz)
        {
            float[] v = StorySolids[s.Story][part];
            cx = (v[0] + v[1]) * .5f; cz = (v[2] + v[3]) * .5f; cy = v[4] * .5f;
            sx = v[1] - v[0]; sz = v[3] - v[2]; sy = v[4];
        }
    }

    // The upstairs archive annex in its own frame: origin on the annex door centre at floor height,
    // +Z out of the house. ModularAnnex builds exactly these parts.
    public static class AnnexPlan
    {
        public const float DoorWidth = 2.12f;
        public const float StairStart = 1.2f, StairEnd = 6.5f, StairWidth = 2.24f;
        public const float UpperFloor = 3.15f;
        public const float BalconyEnd = 8.75f, BalconyWidth = 4.16f;
        public const float CorridorEnd = 11f, CorridorWidth = 2.16f;
        public const float RoomEnd = 15.5f, RoomWidth = 4.8f, WallHeight = 2.66f;
        public const float WallThickness = .16f;
        public const string DeckPiece = "Annex decking", WallPiece = "Annex wall", ParapetPiece = "Annex parapet";
        public const string RoofPiece = "Annex roof", SupportPiece = "Annex support", RampPiece = "Stair walking surface";
        public static readonly float StairAngle = (float)(Math.Atan2(UpperFloor, StairEnd - StairStart) * 180.0 / Math.PI);
        public static readonly float StairLength = (float)Math.Sqrt((StairEnd - StairStart) * (StairEnd - StairStart) + UpperFloor * UpperFloor);

        public readonly struct Part
        {
            public readonly string Name;
            public readonly float X, Y, Z, SizeX, SizeY, SizeZ, Pitch;
            public readonly bool Visible;

            public Part(string name, float x, float y, float z, float sizeX, float sizeY, float sizeZ, float pitch, bool visible)
            {
                Name = name; X = x; Y = y; Z = z; SizeX = sizeX; SizeY = sizeY; SizeZ = sizeZ; Pitch = pitch; Visible = visible;
            }
        }

        // Pitch is Euler X in degrees (negative tilts +Z upward), applied about the part centre.
        public static List<Part> Parts()
        {
            var parts = new List<Part>(32);
            Deck(parts, StairWidth + .16f, 0f, StairStart + .035f, 0f);
            Deck(parts, BalconyWidth, StairEnd - .035f, BalconyEnd, UpperFloor);
            Deck(parts, CorridorWidth, BalconyEnd, CorridorEnd, UpperFloor);
            Deck(parts, RoomWidth, CorridorEnd, RoomEnd, UpperFloor);

            // The visible treads follow this continuous surface. Both the controller and the baked
            // NavMesh cross the same slope without climbing voxelized risers or using a link.
            double radians = StairAngle * Math.PI / 180.0;
            const float rampDepth = .24f;
            float midY = UpperFloor * .5f, midZ = (StairStart + StairEnd) * .5f;
            // Unity's Euler(-angle, 0, 0) turns +Y into the slope normal (0, cos, -sin); the slab hangs below it.
            float ny = (float)Math.Cos(radians), nz = -(float)Math.Sin(radians);
            Add(parts, RampPiece, 0f, midY - ny * (rampDepth * .5f), midZ - nz * (rampDepth * .5f),
                StairWidth, rampDepth, StairLength, -StairAngle, false);

            for (int side = -1; side <= 1; side += 2)
            {
                float stairSide = side * (StairWidth * .5f - .065f);
                Add(parts, ParapetPiece, stairSide, .5f, StairStart * .5f + .05f, .13f, 1f, StairStart - .1f);
                Add(parts, ParapetPiece, stairSide, midY + .45f, midZ, .13f, 1.02f, StairLength, -StairAngle);

                float balconySide = side * (BalconyWidth * .5f - .07f);
                float span = (BalconyWidth - StairWidth) * .5f;
                Add(parts, ParapetPiece, balconySide, UpperFloor + .5f, (StairEnd + BalconyEnd) * .5f, .14f, 1f, BalconyEnd - StairEnd);
                Add(parts, ParapetPiece, side * (StairWidth * .5f + span * .5f - .035f), UpperFloor + .5f, StairEnd + .07f,
                    span + .07f, 1f, .14f);
                span = (BalconyWidth - CorridorWidth) * .5f;
                Add(parts, ParapetPiece, side * (CorridorWidth * .5f + span * .5f), UpperFloor + .5f, BalconyEnd - .07f, span, 1f, .14f);

                Wall(parts, WallThickness, CorridorEnd - BalconyEnd, side * (CorridorWidth - WallThickness) * .5f,
                    (BalconyEnd + CorridorEnd) * .5f);
                Wall(parts, WallThickness, RoomEnd - CorridorEnd, side * (RoomWidth - WallThickness) * .5f,
                    (CorridorEnd + RoomEnd) * .5f);
                float returnWidth = (RoomWidth - CorridorWidth) * .5f + WallThickness;
                Wall(parts, returnWidth, WallThickness, side * (RoomWidth - returnWidth) * .5f, CorridorEnd + WallThickness * .5f);

                Post(parts, balconySide - side * .15f, StairEnd + .2f);
                Post(parts, side * (RoomWidth * .5f - .31f), CorridorEnd + .34f);
                Post(parts, side * (RoomWidth * .5f - .31f), RoomEnd - .34f);
            }
            Wall(parts, RoomWidth, WallThickness, 0f, RoomEnd - WallThickness * .5f);
            Roof(parts, CorridorWidth, BalconyEnd, CorridorEnd);
            Roof(parts, RoomWidth, CorridorEnd, RoomEnd);
            return parts;
        }

        private static void Add(List<Part> parts, string name, float x, float y, float z, float sx, float sy, float sz,
            float pitch = 0f, bool visible = true) =>
            parts.Add(new Part(name, x, y, z, sx, sy, sz, pitch, visible));

        private static void Deck(List<Part> parts, float width, float from, float to, float y) =>
            Add(parts, DeckPiece, 0f, y - .12f, (from + to) * .5f, width, .24f, to - from);

        private static void Wall(List<Part> parts, float width, float depth, float x, float z) =>
            Add(parts, WallPiece, x, UpperFloor + WallHeight * .5f, z, width, WallHeight, depth);

        private static void Roof(List<Part> parts, float width, float from, float to) =>
            Add(parts, RoofPiece, 0f, UpperFloor + WallHeight + .09f, (from + to) * .5f, width + .14f, .18f, to - from);

        private static void Post(List<Part> parts, float x, float z) =>
            Add(parts, SupportPiece, x, (UpperFloor - .28f) * .5f, z, .27f, UpperFloor - .20f, .27f);
    }
}
