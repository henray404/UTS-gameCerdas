using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SneakHouse.Pcg
{
    public sealed partial class ModularHouseArt : ScriptableObject
    {
        public const string ResourcePath = "SneakHouseGameplay/ModularHouseArt";

        [SerializeField] private Material plaster, floor, timber, warmWood, teal, amber;
        [SerializeField, Tooltip("Exterior grounds under the expedition house. Optional: falls back to the floor material.")]
        private Material grounds;
        [SerializeField] private GameObject desk, sofa, cabinet, clock, tableLamp, lantern, cross, coffin;
        [SerializeField] private GameObject candleMultiple, bookcaseOpen, books, chairDesk, loungeChair, coffeeTable;
        [SerializeField] private GameObject filingCabinet, pottedPlant, gramophone, radio, displayPlinth, vaultSafe;

        private static Mesh cubeMesh, quadMesh;
        private readonly Dictionary<string, Bounds> modelBounds = new Dictionary<string, Bounds>(StringComparer.Ordinal);
        private static readonly Color WarmLight = new Color(1f, .64f, .34f);
        private static readonly Color MoonLight = new Color(.60f, .69f, .86f);

        public static ModularHouseArt Load()
        {
            var art = Resources.Load<ModularHouseArt>(ResourcePath);
            return art != null && art.plaster != null && art.floor != null && art.timber != null &&
                art.warmWood != null && art.teal != null && art.amber != null &&
                art.desk != null && art.sofa != null && art.cabinet != null && art.clock != null &&
                art.tableLamp != null && art.lantern != null && art.cross != null &&
                art.coffin != null && art.candleMultiple != null && art.bookcaseOpen != null &&
                art.books != null && art.chairDesk != null && art.loungeChair != null &&
                art.coffeeTable != null && art.filingCabinet != null && art.pottedPlant != null &&
                art.gramophone != null && art.radio != null && art.displayPlinth != null &&
                art.vaultSafe != null ? art : null;
        }

        internal HidingSpot[] PrepareCollision(ModularGridView view)
        {
            var hides = new List<HidingSpot>();
            Furnish(view, hides);
            int layer = LayerMask.NameToLayer("Architecture");
            hides.Add(AnnexStudy(view.Annex, layer));
            FittingCollision(view, layer);
            return hides.ToArray();
        }

        // Replay the same wall choices for the winner. Rejected houses never instantiate art or lights.
        private void Furnish(ModularGridView view, List<HidingSpot> hides)
        {
            bool visual = hides == null;
            Transform geometry = GeneratedGeometry(view);
            Transform art = Child(geometry, visual ? "Hollow House dressing" : "Navigation fittings", Vector3.zero);
            if (visual) DressShell(geometry, art);

            var lootRooms = new bool[view.Cells.Count];
            foreach (GridSpawnPoint spawn in view.SpawnPoints)
                if (spawn.Kind == GridSpawnKind.Loot) lootRooms[spawn.RoomIndex] = true;

            int layer = visual ? -1 : LayerMask.NameToLayer("Architecture");
            int seed = view.GeneratedSeed;
            var closed = new List<int>(4);
            for (int i = 0; i < view.Cells.Count; i++)
            {
                GridCell cell = view.Cells[i];
                Vector3 center = art.InverseTransformPoint(view.RoomCenter(i));
                Rect room = view.RoomRect(i);
                if (visual)
                {
                    Ceiling(art, center, room.width, room.height);
                    DressRoomStructure(art, center, room, view, i);
                }

                int roomHash = unchecked(seed * 397 ^ i * 0x45D9F3B);
                CollectClosedWalls(view, i, closed);
                if (closed.Count > 0)
                {
                    int primaryIdx = (int)(Math.Abs((long)roomHash) % closed.Count);
                    int primaryWall = closed[primaryIdx];
                    Transform primary = WallUnit(art, center, room, primaryWall,
                        LateralOffset(cell, primaryWall, roomHash));
                    if (lootRooms[i])
                    {
                        HidingSpot spot = DressStudy(primary, roomHash, layer);
                        if (!visual) hides.Add(spot);
                    }
                    else
                        DressNook(primary, cell.Role, roomHash, layer);

                    if (closed.Count > 1)
                    {
                        int secondaryWall = closed[(primaryIdx + 1) % closed.Count];
                        Transform secondary = WallUnit(art, center, room, secondaryWall,
                            LateralOffset(cell, secondaryWall, roomHash >> 3));
                        DressSecondaryWall(secondary, cell.Role, lootRooms[i], roomHash, layer);
                    }
                }
                else if (visual)
                {
                    Vector3 corner = center + new Vector3(room.width * .5f - .48f, 0f, room.height * .5f - .48f);
                    Place(pottedPlant, art, corner, new Vector3(.56f, 1.05f, .56f));
                    WallSconce(art, center + new Vector3(-room.width * .5f + .34f, 1.98f, -room.height * .5f + .34f), 45f);
                }

                if (!visual) continue;
                if (cell.Role == GridRoomRole.Entrance)
                    Runner(art, center, 1.76f, room.height - .86f);
                else if (lootRooms[i] || (cell.Role == GridRoomRole.Standard && (roomHash & 3) == 0))
                {
                    bool across = room.width > room.height;
                    Runner(art, center, across ? room.width * .66f : 2.12f, across ? 2.12f : room.height * .66f);
                }
            }

            if (visual) DressPorch(art, art.InverseTransformPoint(view.EntranceExitPosition), view);
        }

        // Candidate fittings and proxies stay untouched until the winner is chosen.
        internal void DressSelected(ModularGridView view)
        {
            Furnish(view, null);
            Transform gallery = Child(view.transform, "Estate collections", Vector3.zero);
            var closed = new List<int>(4);
            float span = ModularGridView.CellSize;
            for (int i = 0; i < view.Cells.Count; i++)
            {
                GridCell cell = view.Cells[i];
                CollectClosedWalls(view, i, closed);
                if (closed.Count == 0) continue;
                int hash = unchecked(view.GeneratedSeed * 397 ^ i * 0x45D9F3B);
                int primary = (int)(Math.Abs((long)hash) % closed.Count);
                Vector3 center = gallery.InverseTransformPoint(view.RoomCenter(i));
                for (int w = 0; w < closed.Count; w++)
                {
                    int wall = closed[w];
                    Rect room = view.RoomRect(i);
                    float length = (wall & 1) == 0 ? room.width : room.height;
                    Transform unit = WallUnit(gallery, center, room, wall, 0f);
                    Box(unit, "Estate wainscot", new Vector3(-.425f, .60f, 0f),
                        new Vector3(.03f, .72f, length - .32f), EstateArt.Panel);
                    if (cell.Role == GridRoomRole.ResourceCache)
                        Box(unit, "Boiler-room plaster", new Vector3(-.432f, 1.96f, 0f),
                            new Vector3(.016f, 1.92f, length - .32f), EstateArt.ServiceWall);
                    if (w != primary) continue;

                    float furniture = LateralOffset(cell, wall, hash);
                    float side = furniture == 0f ? ((hash & 8) == 0 ? -1f : 1f) : -Mathf.Sign(furniture);
                    float offset = Mathf.Min(1.84f, length * .5f - .91f);
                    Transform mount = Child(unit, "Estate wall collection", new Vector3(-.407f, 1.55f, side * offset));
                    switch (cell.Role)
                    {
                        case GridRoomRole.Entrance: EstatePortrait(mount, hash); break;
                        case GridRoomRole.ResourceCache: PressureStation(mount); break;
                        case GridRoomRole.EnemyNest: MourningShrine(mount); break;
                        case GridRoomRole.LootCache: MeridianCase(mount); break;
                        default:
                            if ((hash & 32) == 0) FolioRack(mount);
                            else EstatePortrait(mount, hash);
                            break;
                    }
                }
            }

            Vector3 porch = gallery.InverseTransformPoint(view.EntranceExitPosition);
            Transform gate = Child(gallery, "Carriage extraction station",
                porch + Vector3.back * (span * .5f - .12f));
            EstateProp(gate, "Carriage dispatch chest", "treasure_chest",
                new Vector3(0f, .015f, .47f), new Vector3(1.14f, .77f, .62f), 0f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 1.08f;
                Box(gate, "Carriage lantern post", new Vector3(x, 1.36f, 0f),
                    new Vector3(.19f, 2.72f, .19f), timber);
                Box(gate, "Post capital", new Vector3(x, 2.53f, 0f),
                    new Vector3(.31f, .14f, .31f), warmWood);
                Box(gate, "Station pilaster", new Vector3(x, .31f, .05f),
                    new Vector3(.29f, .62f, .24f), warmWood);
                EstateProp(gate, "Caged carriage lantern", "industrial_caged_sconce",
                    new Vector3(x, 1.78f, .24f), new Vector3(.34f, .48f, .29f), 0f, stretch: true);
                Lamp(gate, "Carriage signal light", new Vector3(x, 1.94f, .48f),
                    new Color(.47f, .78f, .73f), 3.6f, 2.05f);
            }
            Box(gate, "Portico lintel", new Vector3(0f, 2.69f, 0f), new Vector3(2.86f, .22f, .29f), timber);
            Box(gate, "Portico cornice", new Vector3(0f, 2.83f, 0f), new Vector3(3.08f, .09f, .44f), warmWood);
            Box(gate, "Dispatch recess", new Vector3(0f, 1.67f, -.05f), new Vector3(2.02f, 1.91f, .07f), EstateArt.Panel);
            EstateProp(gate, "Departure clock", "mantel_clock_01", new Vector3(0f, 1.10f, .19f),
                new Vector3(1.06f, .74f, .35f), 0f);
            Box(gate, "Dispatch shelf", new Vector3(0f, 1.05f, .21f), new Vector3(1.91f, .10f, .48f), warmWood);
            EstateStories.Dress(view);
            DressAnnex(view);
        }

        internal void ActivateWing(ModularGridView view)
        {
            // Roof and grounds come after the NavMesh bake: they close the view, never the walkable floor.
            EstateEnvelope.Install(view, timber, grounds != null ? grounds : floor);
            RelicPassage.Install(view, amber);
            ExpeditionHauntings.Dress(view);
            EstateVisibility.Install(view);
        }

        private static Transform GeneratedGeometry(ModularGridView view)
        {
            for (int i = view.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = view.transform.GetChild(i);
                if (child.name == "Generated Modular Grid" && child.gameObject.activeSelf) return child;
            }
            throw new InvalidOperationException("Generate the modular grid before dressing it.");
        }

        private void EstatePortrait(Transform p, int hash)
        {
            EstateProp(p, "Estate portrait", (hash & 16) == 0 ? "fancy_picture_frame_01" : "fancy_picture_frame_02",
                new Vector3(.025f, -.33f, .07f), new Vector3(.11f, 1.08f, .91f), stretch: true);
            Shelf(p, -.58f);
            EstateProp(p, "Ancestor bust", "marble_bust_01", new Vector3(.235f, -.58f, -.31f),
                new Vector3(.36f, .44f, .39f));
            Lamp(p, "Portrait light", new Vector3(.74f, .29f, -.28f), new Color(1f, .79f, .57f), 3f, 1.95f);
        }

        private void FolioRack(Transform p)
        {
            EstateProp(p, "Estate folios", "book_encyclopedia_set_01", new Vector3(.22f, .03f, .03f),
                new Vector3(.34f, .45f, .98f));
            Shelf(p, .03f);
            Shelf(p, -.51f);
            EstateProp(p, "Reading lantern", "brass_diya_lantern", new Vector3(.22f, -.51f, -.35f),
                new Vector3(.28f, .25f, .30f));
            EstateProp(p, "Catalogue volumes", "book_encyclopedia_set_01", new Vector3(.22f, -.51f, .20f),
                new Vector3(.32f, .32f, .65f));
            Lamp(p, "Archive light", new Vector3(.69f, .18f, .40f), new Color(1f, .79f, .57f), 2.9f, 1.8f);
        }

        private void MeridianCase(Transform p)
        {
            EstateProp(p, "Meridian instruments", "mantel_clock_01", new Vector3(.20f, -.36f, -.30f),
                new Vector3(.32f, .55f, .49f));
            Shelf(p, -.36f);
            EstateProp(p, "Survey binoculars", "vintage_binocular", new Vector3(.23f, -.36f, .28f),
                new Vector3(.39f, .36f, .47f), 105f);
            EstateProp(p, "Surveyor's frame", "fancy_picture_frame_02",
                new Vector3(.016f, .02f, .19f), new Vector3(.09f, .74f, .68f), stretch: true);
            Lamp(p, "Meridian light", new Vector3(.73f, .37f, .36f), new Color(1f, .83f, .62f), 3.1f, 1.95f);
        }

        private void MourningShrine(Transform p)
        {
            EstateProp(p, "Mourning shrine", "marble_bust_01", new Vector3(.23f, -.47f, .02f),
                new Vector3(.40f, .68f, .48f));
            Shelf(p, -.47f);
            EstateProp(p, "Mourning frame", "fancy_picture_frame_01",
                new Vector3(.022f, -.06f, .02f), new Vector3(.105f, .91f, .80f), stretch: true);
            EstateProp(p, "Brass votive candles", "brass_candleholders", new Vector3(.24f, -.47f, -.41f),
                new Vector3(.33f, .32f, .32f));
            Lamp(p, "Votive flame", new Vector3(.59f, -.10f, -.39f), new Color(1f, .52f, .29f), 2.8f, 2.4f);
        }

        private void PressureStation(Transform p)
        {
            EstateProp(p, "Boiler instruments", "retro_multimeter", new Vector3(.23f, -.44f, -.28f),
                new Vector3(.38f, .42f, .52f));
            Shelf(p, -.44f);
            EstateProp(p, "Service-room receiver", "vintage_radio_transceiver", new Vector3(.22f, -.44f, .28f),
                new Vector3(.36f, .42f, .49f));
            EstateProp(p, "Boiler cage light", "industrial_caged_sconce",
                new Vector3(.118f, .26f, -.15f), new Vector3(.27f, .45f, .31f), stretch: true);
            Lamp(p, "Boiler work light", new Vector3(.52f, .38f, -.17f), new Color(.75f, .86f, 1f), 3.2f, 2.4f);
        }

        private void Shelf(Transform p, float top) =>
            Box(p, "Collection sill", new Vector3(.22f, top - .038f, 0f), new Vector3(.46f, .076f, 1.18f), warmWood);

        // Imported estate models face +Z; wall units face +X, the room side.
        private static void EstateProp(Transform parent, string name, string id, Vector3 bottom, Vector3 size,
            float yaw = 90f, bool stretch = false) =>
            EstateArt.Fit(EstateArt.Model(id), parent, bottom, size, yaw, stretch).name = name;

        // The built-in plane has a tiny non-zero Y extent. Scaling that to room height buckles the roof.
        private void Ceiling(Transform art, Vector3 center, float width, float depth) =>
            Surface(art, "Ceiling underside", QuadMesh, center + Vector3.up * 2.99f,
                new Vector3(width, depth, 1f), Quaternion.Euler(-90f, 0f, 0f), plaster, false);

        private static void Runner(Transform art, Vector3 center, float width, float depth) =>
            Surface(art, "Estate runner", QuadMesh, center + Vector3.up * .012f,
                new Vector3(width, depth, 1f), Quaternion.Euler(90f, 0f, 0f), EstateArt.Runner, false);

        private void DressRoomStructure(Transform art, Vector3 center, Rect room, ModularGridView view, int index)
        {
            for (int d = 0; d < 4; d++)
            {
                if (view.Door(index, d).Continuous)
                {
                    // Bridge both sets of joists once at an open bay, without a post in the walking line.
                    if (d == 0 || d == 1)
                        Box(art, "Gallery girder", view.Door(index, d).Center + Vector3.up * 2.87f,
                            d == 0 ? new Vector3(room.width, .24f, .25f) : new Vector3(.25f, .24f, room.height), timber);
                    continue;
                }
                if (view.Door(index, (d + 1) % 4).Continuous) continue;
                float x = (d < 2 ? 1 : -1) * (room.width * .5f - .16f);
                float z = (d == 0 || d == 3 ? 1 : -1) * (room.height * .5f - .16f);
                Box(art, "Corner timber post", center + new Vector3(x, 1.5f, z),
                    new Vector3(.18f, 3f, .18f), timber);
            }
            bool alongZ = room.width > room.height;
            for (int b = -1; b <= 1; b += 2)
            {
                Vector3 offset = alongZ ? new Vector3(b * room.width * .24f, 2.90f, 0f) :
                    new Vector3(0f, 2.90f, b * room.height * .24f);
                Vector3 size = alongZ ? new Vector3(.16f, .16f, room.height) : new Vector3(room.width, .16f, .16f);
                Box(art, "Ceiling timber beam", center + offset, size, timber);
            }
        }

        // Prefer West first when closed to match familiar study composition, then N/E/S (EstatePlan owns the rule).
        internal static void CollectClosedWalls(ModularGridView view, int room, List<int> closed) =>
            EstatePlan.CollectClosedWalls(view.Cells[room], room, view.AnnexRoom, view.AnnexWall, closed);

        internal static float LateralOffset(GridCell cell, int wall, int hash) => EstatePlan.LateralOffset(cell, wall, hash);

        // Story tableaux are solid furniture and the porch rails keep the player on the porch: give both proxies
        // before the NavMesh bake so placement, hiding approaches, doors and guard sight account for them.
        // Every box comes from EstatePlan (StoryBoxes, PorchRails), so EstateCoverage checks exactly these;
        // ModularGridPreview.CheckCoverage compares the built colliders with the plan.
        internal static void FittingCollision(ModularGridView view, int layer)
        {
            EstatePlan plan = view.Plan;
            if (plan == null) return;
            Transform geometry = GeneratedGeometry(view);
            Transform proxies = Child(geometry, "Story collision", Vector3.zero);
            List<PlanBox> boxes = plan.StoryBoxes();
            int next = 0;
            foreach (StoryPlacement story in plan.Stories())
                for (int part = 0; part < EstatePlan.StorySolidCount(story.Story); part++, next++)
                {
                    PlanBox box = boxes[next];
                    Solid(proxies, EstatePlan.StoryNames[story.Story] + " collision",
                        new Vector3(box.X, box.Y, box.Z), new Vector3(box.SizeX, box.SizeY, box.SizeZ), layer);
                }
            Transform rails = Child(geometry, "Porch rail collision", Vector3.zero);
            foreach (PlanBox rail in plan.PorchRails)
                Solid(rails, rail.Label, new Vector3(rail.X, rail.Y, rail.Z), new Vector3(rail.SizeX, rail.SizeY, rail.SizeZ), layer);
        }

        private static Transform WallUnit(Transform art, Vector3 center, Rect room, int wall, float lateral)
        {
            float inset = ((wall & 1) == 0 ? room.height : room.width) * .5f - .54f;
            Vector3 offset;
            float yawOffset;
            switch (wall)
            {
                case 0: offset = new Vector3(lateral, 0f, inset); yawOffset = 90f; break;
                case 1: offset = new Vector3(inset, 0f, -lateral); yawOffset = 180f; break;
                case 2: offset = new Vector3(-lateral, 0f, -inset); yawOffset = 270f; break;
                default: offset = new Vector3(-inset, 0f, lateral); yawOffset = 0f; break;
            }
            Transform unit = Child(art, "Wall nook", center + offset);
            unit.localRotation = Quaternion.Euler(0f, yawOffset, 0f);
            return unit;
        }

        private void DressShell(Transform geometry, Transform art)
        {
            int count = geometry.childCount - 1;
            for (int i = 0; i < count; i++)
            {
                Transform piece = geometry.GetChild(i);
                if (!piece.TryGetComponent(out MeshRenderer renderer)) continue;
                switch (piece.name)
                {
                    case "Floor": renderer.sharedMaterial = floor; break;
                    case "Wall corner": renderer.sharedMaterial = plaster; break;
                    case "Entrance porch": renderer.sharedMaterial = floor; break;
                    case "Wall":
                    case "Door side":
                        renderer.sharedMaterial = plaster;
                        Vector3 foot = piece.localPosition;
                        foot.y -= piece.localScale.y * .5f - .12f;
                        Vector3 plinth = piece.localScale;
                        plinth.y = .24f;
                        if (plinth.x < plinth.z) plinth.x += .05f;
                        else plinth.z += .05f;
                        Box(art, "Timber skirting", foot, plinth, timber);
                        Vector3 rail = piece.localPosition;
                        rail.y = .96f;
                        Vector3 trim = plinth;
                        trim.y = .09f;
                        Box(art, "Timber dado rail", rail, trim, warmWood);
                        if (piece.name == "Door side")
                        {
                            rail.y = .595f;
                            trim.y = .72f;
                            if (trim.x < trim.z) trim.x -= .025f;
                            else trim.z -= .025f;
                            Box(art, "Panel return", rail, trim, EstateArt.Panel);
                        }
                        break;
                    case "Door lintel":
                        renderer.sharedMaterial = plaster;
                        DoorTrim(art, piece.localPosition, piece.localScale);
                        break;
                }
            }
        }

        private void DoorTrim(Transform art, Vector3 lintel, Vector3 size)
        {
            bool alongX = size.x > size.z;
            Vector3 along = alongX ? Vector3.right : Vector3.forward;
            float width = alongX ? size.x : size.z;
            float sill = lintel.y - size.y * .5f;
            Vector3 head = alongX ? new Vector3(width + .22f, .19f, .32f) : new Vector3(.32f, .19f, width + .22f);
            Vector3 post = alongX ? new Vector3(.16f, sill, .32f) : new Vector3(.32f, sill, .16f);
            lintel.y = sill + .095f;
            Box(art, "Timber header", lintel, head, warmWood);
            Box(art, "Estate lintel seal", lintel, alongX ? new Vector3(.21f, .11f, .34f) :
                new Vector3(.34f, .11f, .21f), amber);
            lintel.y = sill * .5f;
            Vector3 jamb = along * (width * .5f + .05f);
            Box(art, "Timber jamb", lintel + jamb, post, warmWood);
            Box(art, "Timber jamb", lintel - jamb, post, warmWood);
            if (width < 2.3f) return;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 spring = lintel + Vector3.up * (sill * .5f - .17f) + along * (side * (width * .5f - .16f));
                Quaternion slope = Quaternion.AngleAxis(-side * 45f, alongX ? Vector3.forward : Vector3.left);
                Surface(art, "Haunched arch", CubeMesh, spring,
                    alongX ? new Vector3(.56f, .12f, .29f) : new Vector3(.29f, .12f, .56f), slope, warmWood);
            }
        }

        private HidingSpot DressStudy(Transform unit, int roomHash, int layer)
        {
            Vector3 deskSize = new Vector3(.64f, .96f, 1.48f);
            if (layer < 0)
            {
                Place(desk, unit, Vector3.zero, deskSize, 90f, fit: true);
                Vector3 lampBase = new Vector3(0f, deskSize.y + .006f, .43f);
                Place(tableLamp, unit, lampBase, new Vector3(.30f, .37f, .30f));
                Lamp(unit, "Study lamp", lampBase + new Vector3(.16f, .35f, 0f), WarmLight, 4.3f, 2.0f);
                if ((roomHash & 2) == 0)
                    Place(books, unit, new Vector3(0f, deskSize.y + .005f, -.38f), new Vector3(.32f, .22f, .38f), 75f);
                return null;
            }
            // Only the top and legs occlude. A solid proxy would surround the first-person hiding eye.
            Solid(unit, "Desk top collision", Vector3.up * (deskSize.y - .046f),
                new Vector3(deskSize.x, .092f, deskSize.z), layer);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    Solid(unit, "Desk leg collision", new Vector3(x * .245f, .44f, z * .63f),
                        new Vector3(.14f, .88f, .15f), layer);

            Transform fixture = Child(unit, "Hide / under desk", Vector3.zero);
            var spot = fixture.gameObject.AddComponent<HidingSpot>();
            spot.displayName = "under desk";
            spot.anchor = Child(fixture, "Hidden anchor", new Vector3(.06f, .03f, 0f));
            spot.inspectionPoint = Child(fixture, "Approach and inspection", new Vector3(1.10f, .03f, 0f));
            return spot;
        }

        private void DressNook(Transform unit, GridRoomRole role, int roomHash, int layer)
        {
            int variant = Math.Abs(roomHash >> 2) % 4;
            GameObject model;
            Vector3 limit;
            if (role == GridRoomRole.Entrance)
            {
                model = clock;
                limit = new Vector3(.60f, 1.83f, .66f);
            }
            else if (role == GridRoomRole.ResourceCache)
            {
                model = (variant & 1) == 0 ? filingCabinet : bookcaseOpen;
                limit = new Vector3(.62f, 1.48f, 1.18f);
            }
            else if (role == GridRoomRole.EnemyNest)
            {
                model = coffin;
                limit = new Vector3(.69f, .91f, 1.67f);
            }
            else
            {
                switch (variant)
                {
                    case 0: model = sofa; limit = new Vector3(.69f, .91f, 1.67f); break;
                    case 1: model = bookcaseOpen; limit = new Vector3(.62f, 1.68f, 1.32f); break;
                    case 2: model = cabinet; limit = new Vector3(.62f, 1.45f, 1.32f); break;
                    default: model = displayPlinth; limit = new Vector3(.62f, 1.08f, .76f); break;
                }
            }

            bool haunted = model == coffin;
            Bounds bounds = Place(model, layer < 0 ? unit : null, Vector3.zero, limit, haunted ? 0f : 90f);
            if (layer >= 0)
            {
                Solid(unit, "Furniture collision", bounds.center, bounds.size, layer);
                return;
            }

            if (role == GridRoomRole.EnemyNest)
            {
                Place(cross, unit, new Vector3(-.39f, 1.12f, 0f), new Vector3(.12f, .76f, .76f), 90f);
                Vector3 candlePos = new Vector3(.02f, bounds.max.y + .004f, .38f);
                Place(candleMultiple, unit, candlePos, new Vector3(.26f, .24f, .26f));
                Lamp(unit, "Nest candle", candlePos + new Vector3(.12f, .24f, 0f), new Color(1f, .45f, .22f), 3.6f, .95f);
            }
            else if (role == GridRoomRole.ResourceCache || model == displayPlinth)
            {
                Vector3 top = new Vector3(0f, bounds.max.y + .006f, 0f);
                if (model == displayPlinth)
                {
                    GameObject centerpiece = (roomHash & 8) == 0 ? gramophone : radio;
                    Place(centerpiece, unit, top, new Vector3(.42f, .52f, .42f), 90f);
                }
                else
                {
                    Place(lantern, unit, top, new Vector3(.27f, .37f, .27f));
                    Lamp(unit, "Cabinet lantern", top + new Vector3(.32f, .31f, 0f), MoonLight, 5.2f, 2.15f);
                    if ((roomHash & 8) == 0)
                        Place(radio, unit, new Vector3(0f, bounds.max.y + .006f, .34f), new Vector3(.30f, .26f, .30f), 95f);
                }
                if (model == displayPlinth) WallSconce(unit, new Vector3(-.23f, 2.01f, 0f), 0f);
            }
            else
            {
                if (model == bookcaseOpen || model == cabinet)
                    Place(books, unit, new Vector3(0f, bounds.max.y + .004f, -.25f), new Vector3(.30f, .22f, .36f), 90f);
                WallSconce(unit, new Vector3(-.23f, 2.01f, 0f), 0f);
            }
        }

        private void DressSecondaryWall(Transform unit, GridRoomRole role, bool hasStudy, int roomHash, int layer)
        {
            GameObject model;
            Vector3 limit;
            if (hasStudy)
            {
                bool safe = (roomHash & 16) == 0;
                model = safe ? vaultSafe : bookcaseOpen;
                limit = safe ? new Vector3(.62f, 1.05f, .76f) : new Vector3(.58f, 1.56f, 1.18f);
            }
            else if (role == GridRoomRole.EnemyNest)
            {
                model = chairDesk;
                limit = new Vector3(.56f, .92f, .56f);
            }
            else if (role == GridRoomRole.Entrance)
            {
                model = pottedPlant;
                limit = new Vector3(.52f, 1.15f, .52f);
            }
            else
            {
                int pick = Math.Abs(roomHash >> 4) % 3;
                model = pick == 0 ? loungeChair : pick == 1 ? coffeeTable : pottedPlant;
                limit = pick == 0 ? new Vector3(.64f, .92f, .76f) :
                    pick == 1 ? new Vector3(.56f, .50f, .94f) : new Vector3(.52f, 1.12f, .52f);
            }
            Bounds bounds = Place(model, layer < 0 ? unit : null, Vector3.zero, limit, 90f);
            if (layer >= 0)
            {
                Solid(unit, "Secondary furniture collision", bounds.center, bounds.size, layer);
                return;
            }
            if (model == coffeeTable || model == vaultSafe)
                Place(candleMultiple, unit, new Vector3(0f, bounds.max.y + .004f, 0f), new Vector3(.24f, .22f, .24f));
        }

        private void WallSconce(Transform parent, Vector3 ledge, float yaw)
        {
            Box(parent, "Lantern shelf", ledge - Vector3.up * .05f, new Vector3(.44f, .10f, .42f), timber);
            Place(lantern, parent, ledge, new Vector3(.29f, .39f, .29f), yaw);
            Lamp(parent, "Wall lantern", ledge + Quaternion.Euler(0f, yaw, 0f) * new Vector3(.42f, .25f, 0f),
                WarmLight, 5.4f, 2.05f);
        }

        // Visual porch only; the rail colliders come from FittingCollision. Rails are drawn from EstatePlan.PorchRails
        // (grid-local), so the visible rail, its collider and the coverage checker are the same box.
        private void DressPorch(Transform art, Vector3 porch, ModularGridView view)
        {
            float edge = ModularGridView.CellSize * .5f - .10f;
            foreach (PlanBox rail in view.Plan.PorchRails)
                Box(art, "Porch rail", art.InverseTransformPoint(view.transform.TransformPoint(new Vector3(rail.X, rail.Y, rail.Z))),
                    new Vector3(rail.SizeX, rail.SizeY, rail.SizeZ), timber);
            FloorRing(art, "Extraction ring", porch, 1.42f, .035f, teal, Color.white);
            Ceiling(art, porch, ModularGridView.CellSize, ModularGridView.CellSize);
            Box(art, "Porter's back wall", porch + new Vector3(0f, 2f, -edge - .15f),
                new Vector3(6.12f, 2.1f, .09f), EstateArt.ServiceWall);
            Box(art, "Porch tie beam", porch + Vector3.up * 2.88f, new Vector3(6f, .23f, .22f), timber);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * edge;
                Box(art, "Porch window sill", porch + new Vector3(x, 1.06f, 0f), new Vector3(.3f, .09f, 6f), warmWood);
                Box(art, "Porch window head", porch + new Vector3(x, 2.80f, 0f), new Vector3(.27f, .39f, 6f), timber);
                for (int n = -1; n <= 1; n++)
                    Box(art, "Veranda support", porch + new Vector3(x, 2f, n * edge),
                        new Vector3(.23f, 1.94f, .23f), timber);
                Vector3 bracket = porch + new Vector3(side * 1.65f, 1.74f, ModularGridView.CellSize * .5f - .24f);
                EstateProp(art, "Gatehouse sconce", "industrial_caged_sconce", bracket,
                    new Vector3(.32f, .50f, .28f), 180f, stretch: true);
                Lamp(art, "Porch lantern", bracket + new Vector3(0f, .27f, -.23f), WarmLight, 5.6f, 2.65f);
            }
        }

        internal static LineRenderer FloorRing(Transform parent, string label, Vector3 position,
            float radius, float width, Material material, Color tint)
        {
            Transform mark = Child(parent, label, position + Vector3.up * .035f);
            mark.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var ring = mark.gameObject.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.alignment = LineAlignment.TransformZ;
            ring.loop = true;
            ring.positionCount = 24;
            ring.widthMultiplier = width;
            ring.sharedMaterial = material;
            ring.startColor = ring.endColor = tint;
            for (int i = 0; i < ring.positionCount; i++)
            {
                float angle = i * (2f * Mathf.PI / ring.positionCount);
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
            }
            return ring;
        }

        internal void DressPickup(EstatePickup kind, Transform pickup)
        {
            EstateArt.DressPickup(pickup, kind);
            Color signal = EstateArt.PickupSignal(kind);
            signal.a = .68f;
            FloorRing(pickup, "Pickup ring", Vector3.zero, .38f, .024f, EstateArt.SignalMaterial, signal);
        }

        private Bounds Place(GameObject model, Transform parent, Vector3 floorPoint, Vector3 limit, float yaw = 0f,
            bool fit = false)
        {
            if (!modelBounds.TryGetValue(model.name, out Bounds source))
            {
                MeshFilter[] filters = model.GetComponentsInChildren<MeshFilter>(true);
                bool hasBounds = false;
                Transform root = model.transform;
                Matrix4x4 worldToRoot = root.worldToLocalMatrix;
                foreach (MeshFilter filter in filters)
                {
                    if (filter.sharedMesh == null) continue;
                    Bounds bounds = EstateArt.TransformBounds(filter.sharedMesh.bounds,
                        worldToRoot * filter.transform.localToWorldMatrix);
                    if (hasBounds) source.Encapsulate(bounds);
                    else { source = bounds; hasBounds = true; }
                }
                if (!hasBounds) throw new InvalidOperationException($"Art model '{model.name}' has no static mesh.");
                modelBounds.Add(model.name, source);
            }

            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 scale = model.transform.localScale;
            Bounds rotated = EstateArt.TransformBounds(source, Matrix4x4.TRS(Vector3.zero, rotation, scale));
            Vector3 ratio = new Vector3(limit.x / Mathf.Max(.001f, rotated.size.x),
                limit.y / Mathf.Max(.001f, rotated.size.y), limit.z / Mathf.Max(.001f, rotated.size.z));
            float uniform = Mathf.Min(ratio.x, Mathf.Min(ratio.y, ratio.z));
            bool quarterTurn = Mathf.Approximately(Mathf.Repeat(yaw, 180f), 90f);
            scale = fit ? Vector3.Scale(scale, quarterTurn ? new Vector3(ratio.z, ratio.y, ratio.x) : ratio)
                : scale * uniform;
            Bounds placed = EstateArt.TransformBounds(source, Matrix4x4.TRS(Vector3.zero, rotation, scale));
            Vector3 origin = floorPoint - new Vector3(placed.center.x, placed.min.y, placed.center.z);
            placed.center += origin;
            if (parent == null) return placed;
            if (model == candleMultiple)
                EstateArt.Fit(EstateArt.Model("brass_candleholders"), parent, floorPoint, placed.size, yaw, true);
            else if (EstateArt.TryUpgrade(model.name, out GameObject replacement))
                EstateArt.Fit(replacement, parent, floorPoint, placed.size, yaw, true);
            else
            {
                Transform visual = Instantiate(model, parent, false).transform;
                visual.name = model.name;
                visual.localRotation = rotation;
                visual.localScale = scale;
                visual.localPosition = origin;
            }
            return placed;
        }

        private static Transform Child(Transform parent, string label, Vector3 position)
        {
            var child = new GameObject(label).transform;
            child.SetParent(parent, false);
            child.localPosition = position;
            return child;
        }

        private static void Solid(Transform art, string label, Vector3 position, Vector3 size, int layer)
        {
            var proxy = Child(art, label, position).gameObject;
            proxy.layer = layer;
            proxy.AddComponent<BoxCollider>().size = size;
        }

        private static void Lamp(Transform parent, string name, Vector3 position, Color color, float range, float intensity)
        {
            var light = Child(parent, name, position).gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }

        private static void Box(Transform parent, string label, Vector3 position, Vector3 size, Material material) =>
            Surface(parent, label, CubeMesh, position, size, Quaternion.identity, material);


        private static void Surface(Transform parent, string label, Mesh mesh, Vector3 position, Vector3 size,
            Quaternion rotation, Material material, bool castShadow = true)
        {
            Transform part = Child(parent, label, position);
            part.localScale = size;
            part.localRotation = rotation;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (!castShadow) renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Mesh CubeMesh => GetPrimitiveMesh(ref cubeMesh, PrimitiveType.Cube);
        private static Mesh QuadMesh => GetPrimitiveMesh(ref quadMesh, PrimitiveType.Quad);

        private static Mesh GetPrimitiveMesh(ref Mesh mesh, PrimitiveType type)
        {
            if (mesh != null) return mesh;
            GameObject primitive = GameObject.CreatePrimitive(type);
            primitive.SetActive(false);
            mesh = primitive.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Destroy(primitive);
            else DestroyImmediate(primitive);
            return mesh;
        }
    }
}
