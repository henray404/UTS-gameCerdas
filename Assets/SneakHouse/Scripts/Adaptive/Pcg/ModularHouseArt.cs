using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SneakHouse.Pcg
{
    public sealed class ModularHouseArt : ScriptableObject
    {
        public const string ResourcePath = "SneakHouseGameplay/ModularHouseArt";

        [SerializeField] private Material plaster, floor, timber, warmWood, stone, teal, amber;
        [SerializeField] private GameObject desk, sofa, cabinet, clock, rug, tableLamp, lantern, cross, coffin;
        [SerializeField] private GameObject candleMultiple, bookcaseOpen, books, chairDesk, loungeChair, coffeeTable;
        [SerializeField] private GameObject filingCabinet, pottedPlant, gramophone, radio, displayPlinth, vaultSafe;
        [SerializeField] private GameObject drive, watch, console, mask, vase;

        private static Mesh cubeMesh, ceilingMesh, cylinderMesh;
        private readonly Dictionary<GameObject, Bounds> modelBounds = new Dictionary<GameObject, Bounds>();
        private static readonly Color WarmLight = new Color(1f, .64f, .34f);
        private static readonly Color MoonLight = new Color(.60f, .69f, .86f);
        private static readonly Color RelicLight = new Color(.27f, .96f, .80f);
        private static readonly Color BatteryLight = new Color(.31f, .82f, 1f);

        public static ModularHouseArt Load()
        {
            var art = Resources.Load<ModularHouseArt>(ResourcePath);
            return art != null && art.plaster != null && art.floor != null && art.timber != null &&
                art.warmWood != null && art.stone != null && art.teal != null && art.amber != null &&
                art.desk != null && art.sofa != null && art.cabinet != null && art.clock != null &&
                art.rug != null && art.tableLamp != null && art.lantern != null && art.cross != null &&
                art.coffin != null && art.candleMultiple != null && art.bookcaseOpen != null &&
                art.books != null && art.chairDesk != null && art.loungeChair != null &&
                art.coffeeTable != null && art.filingCabinet != null && art.pottedPlant != null &&
                art.gramophone != null && art.radio != null && art.displayPlinth != null &&
                art.vaultSafe != null && art.drive != null && art.watch != null && art.console != null &&
                art.mask != null && art.vase != null ? art : null;
        }

        internal HidingSpot[] Dress(ModularGridView view)
        {
            Transform geometry = null;
            for (int i = view.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = view.transform.GetChild(i);
                if (child.name != "Generated Modular Grid" || !child.gameObject.activeSelf) continue;
                geometry = child;
                break;
            }
            if (geometry == null) throw new InvalidOperationException("Generate the modular grid before dressing it.");
            Transform art = Child(geometry, "Hollow House dressing", Vector3.zero);
            DressShell(geometry, art);

            var lootRooms = new bool[view.Cells.Count];
            foreach (GridSpawnPoint spawn in view.SpawnPoints)
                if (spawn.Kind == GridSpawnKind.Loot) lootRooms[spawn.RoomIndex] = true;

            var hides = new List<HidingSpot>();
            int layer = LayerMask.NameToLayer("Architecture");
            int seed = view.GeneratedSeed;
            var closed = new List<int>(4);
            for (int i = 0; i < view.Cells.Count; i++)
            {
                GridCell cell = view.Cells[i];
                Vector3 center = art.InverseTransformPoint(view.RoomCenter(i));
                float span = ModularGridView.CellSize;
                // The underside is front-facing in the room, back-facing from the briefing camera.
                Surface(art, "Ceiling underside", CeilingMesh, center + Vector3.up * 2.99f,
                    new Vector3(span, 1f, span), Quaternion.Euler(180f, 0f, 0f), plaster, false);
                DressRoomStructure(art, center, span, i);

                int roomHash = unchecked(seed * 397 ^ i * 0x45D9F3B);
                CollectClosedWalls(cell, i == 0, closed);
                if (closed.Count > 0)
                {
                    int primaryIdx = (int)(Math.Abs((long)roomHash) % closed.Count);
                    int primaryWall = closed[primaryIdx];
                    Transform primary = WallUnit(art, center, span, primaryWall,
                        LateralOffset(cell, primaryWall, roomHash));
                    if (lootRooms[i])
                        hides.Add(DressStudy(primary, roomHash, layer));
                    else
                        DressNook(primary, cell.Role, roomHash, layer);

                    if (closed.Count > 1)
                    {
                        int secondaryWall = closed[(primaryIdx + 1) % closed.Count];
                        Transform secondary = WallUnit(art, center, span, secondaryWall,
                            LateralOffset(cell, secondaryWall, roomHash >> 3));
                        DressSecondaryWall(secondary, cell.Role, lootRooms[i], roomHash, layer);
                    }
                }
                else
                {
                    // Four-way crossroads: keep every door lane open and anchor lighting at corners.
                    Vector3 corner = center + new Vector3(span * .5f - .48f, 0f, span * .5f - .48f);
                    Place(pottedPlant, art, corner, new Vector3(.56f, 1.05f, .56f));
                    WallSconce(art, center + new Vector3(-span * .5f + .34f, 1.98f, -span * .5f + .34f), 45f);
                }

                if (cell.Role == GridRoomRole.Entrance)
                    Place(rug, art, center + new Vector3(0f, .016f, -.90f), new Vector3(1.7f, .018f, 2.65f));
                else if (lootRooms[i] || (cell.Role == GridRoomRole.Standard && (roomHash & 3) == 0))
                    Place(rug, art, center + new Vector3(0f, .014f, 0f), new Vector3(2.2f, .016f, 1.55f),
                        (roomHash & 4) == 0 ? 0f : 90f);
            }

            DressPorch(art, art.InverseTransformPoint(view.EntranceExitPosition));
            return hides.ToArray();
        }

        // Called after candidate selection. All mounts face +X and sit against a closed wall.
        internal void DressSelected(ModularGridView view)
        {
            Transform gallery = Child(view.transform, "Estate collections", Vector3.zero);
            var closed = new List<int>(4);
            for (int i = 0; i < view.Cells.Count; i++)
            {
                GridCell cell = view.Cells[i];
                CollectClosedWalls(cell, i == 0, closed);
                if (closed.Count == 0) continue;
                int hash = unchecked(view.GeneratedSeed * 397 ^ i * 0x45D9F3B);
                int wall = closed[(int)(Math.Abs((long)hash) % closed.Count)];
                float furniture = LateralOffset(cell, wall, hash);
                float side = furniture == 0f ? ((hash & 8) == 0 ? -1f : 1f) : -Mathf.Sign(furniture);
                Transform unit = WallUnit(gallery, gallery.InverseTransformPoint(view.RoomCenter(i)),
                    ModularGridView.CellSize, wall, side * 1.50f);
                Transform mount = Child(unit, "Estate wall collection", new Vector3(-.36f, 1.68f, 0f));
                switch (cell.Role)
                {
                    case GridRoomRole.Entrance: EstatePortrait(mount, hash); break;
                    case GridRoomRole.ResourceCache: PressureStation(mount, hash); break;
                    case GridRoomRole.EnemyNest: MourningShrine(mount, hash); break;
                    case GridRoomRole.LootCache: MeridianCase(mount, hash); break;
                    default:
                        if ((hash & 32) == 0) FolioRack(mount, hash);
                        else EstatePortrait(mount, hash);
                        break;
                }
            }

            Vector3 porch = gallery.InverseTransformPoint(view.EntranceExitPosition);
            Transform gate = Child(gallery, "Carriage bell pavilion", porch +
                new Vector3(0f, 0f, -ModularGridView.CellSize * .5f + .12f));
            for (int side = -1; side <= 1; side += 2)
            {
                Box(gate, "Bell post", new Vector3(side * 1.05f, 1.25f, 0f), new Vector3(.18f, 2.5f, .18f), timber);
                Box(gate, "Signal collar", new Vector3(side * 1.05f, 1.70f, 0f), new Vector3(.20f, .06f, .20f), teal);
            }
            Box(gate, "Bell yoke", Vector3.up * 2.44f, new Vector3(2.46f, .18f, .24f), warmWood);
            Cylinder(gate, "Bell crown", 2.24f, .21f, .24f, stone);
            Cylinder(gate, "Bell shoulder", 2.09f, .35f, .18f, stone);
            Cylinder(gate, "Flared bell mouth", 1.97f, .49f, .10f, warmWood);
            Cylinder(gate, "Signal clapper", 1.86f, .12f, .14f, teal);
        }

        private void EstatePortrait(Transform p, int hash)
        {
            Box(p, "Portrait moulding", Vector3.zero, new Vector3(.08f, 1.22f, .90f), warmWood);
            Box(p, "Stone cameo ground", Vector3.right * .055f, new Vector3(.05f, 1.08f, .76f), stone);
            float facing = (hash & 16) == 0 ? 1f : -1f;
            Medallion(p, "Ancestor in profile", .10f, .16f, facing * .05f, .35f, plaster);
            Box(p, "Profile nose", new Vector3(.11f, .15f, facing * .22f), new Vector3(.05f, .07f, .09f), plaster);
            Medallion(p, "Shoulder relief", .10f, -.16f, 0f, .40f, plaster);
            Box(p, "Accession plate", new Vector3(.10f, -.46f, 0f), new Vector3(.03f, .045f, .26f), amber);
        }

        private void FolioRack(Transform p, int hash)
        {
            Box(p, "Archive cabinet back", Vector3.zero, new Vector3(.065f, 1.06f, 1.13f), timber);
            for (int row = 0; row < 2; row++)
            {
                float y = -.47f + row * .51f;
                Box(p, "Catalogue shelf", new Vector3(.11f, y, 0f), new Vector3(.29f, .07f, 1.22f), warmWood);
                for (int file = 0; file < 4; file++)
                {
                    float h = .24f + .035f * ((hash >> (file + row * 4)) & 3);
                    float z = -.39f + file * .25f;
                    Box(p, "Bound estate ledger", new Vector3(.13f, y + .035f + h * .5f, z),
                        new Vector3(.20f, h, .20f), ((file + row) & 1) == 0 ? warmWood : stone);
                    Box(p, "Paper spine label", new Vector3(.238f, y + .15f, z),
                        new Vector3(.012f, .085f, .12f), plaster);
                }
            }
        }

        private void MeridianCase(Transform p, int hash)
        {
            Box(p, "Meridian shadow box", Vector3.zero, new Vector3(.08f, 1.19f, 1.11f), timber);
            Medallion(p, "Instrument bezel", .065f, .04f, 0f, .90f, warmWood);
            Medallion(p, "Slate instrument dial", .12f, .04f, 0f, .79f, stone);
            for (int i = 0; i < 2; i++)
                Surface(p, "Engraved meridian", CubeMesh, new Vector3(.16f, .04f, 0f),
                    new Vector3(.02f, .74f, .022f), Quaternion.Euler(45f + i * 90f, 0f, 0f), plaster);
            Surface(p, "Alidade", CubeMesh, new Vector3(.18f, .04f, 0f), new Vector3(.04f, .86f, .05f),
                Quaternion.Euler(15f + ((hash >> 3) & 7) * 18f, 0f, 0f), amber);
            Medallion(p, "Pivot boss", .21f, .04f, 0f, .12f, warmWood);
        }

        private void MourningShrine(Transform p, int hash)
        {
            Surface(p, "Funerary lozenge", CubeMesh, Vector3.zero, new Vector3(.08f, .74f, .74f),
                Quaternion.Euler(45f, 0f, 0f), timber);
            Medallion(p, "Eclipse disc", .07f, .04f, 0f, .49f, plaster);
            Medallion(p, "Eclipse shadow", .12f, .075f, (hash & 16) == 0 ? .07f : -.07f, .43f, stone);
            for (int i = -1; i <= 1; i++)
            {
                float drop = i == 0 ? .53f : .32f;
                Box(p, "Votive chain", new Vector3(.065f, -.26f - drop * .5f, i * .23f),
                    new Vector3(.024f, drop, .025f), warmWood);
                Medallion(p, "Votive token", .075f, -.26f - drop, i * .23f, .10f, amber);
            }
        }

        private void PressureStation(Transform p, int hash)
        {
            Box(p, "Boiler plate", Vector3.zero, new Vector3(.08f, .74f, 1.02f), stone);
            for (int i = 0; i < 2; i++)
            {
                float z = i == 0 ? -.24f : .24f;
                Box(p, "Steam riser", new Vector3(.07f, -.40f, z), new Vector3(.08f, .94f, .09f), warmWood);
                Medallion(p, "Gauge rim", .12f, .10f, z, .36f, timber);
                Medallion(p, "Porcelain gauge", .17f, .10f, z, .29f, plaster);
                Surface(p, "Gauge needle", CubeMesh, new Vector3(.21f, .10f, z),
                    new Vector3(.02f, .22f, .027f), Quaternion.Euler((hash >> (i * 4) & 7) * 19f, 0f, 0f), timber);
            }
        }

        private static void Medallion(Transform p, string name, float x, float y, float z, float diameter,
            Material material) => Surface(p, name, CylinderMesh, new Vector3(x, y, z),
            new Vector3(diameter, .046f, diameter), Quaternion.Euler(0f, 0f, 90f), material);

        private void DressRoomStructure(Transform art, Vector3 center, float span, int roomIndex)
        {
            float corner = span * .5f - .16f;
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    Box(art, "Corner timber post", center + new Vector3(x * corner, 1.5f, z * corner),
                        new Vector3(.18f, 3f, .18f), timber);
            bool alongZ = (roomIndex & 1) == 0;
            for (int b = -1; b <= 1; b += 2)
            {
                Vector3 offset = alongZ ? new Vector3(b * 1.45f, 2.90f, 0f) : new Vector3(0f, 2.90f, b * 1.45f);
                Vector3 size = alongZ ? new Vector3(.16f, .16f, span - .2f) : new Vector3(span - .2f, .16f, .16f);
                Box(art, "Ceiling timber beam", center + offset, size, timber);
            }
        }

        private static void CollectClosedWalls(GridCell cell, bool entrance, List<int> closed)
        {
            closed.Clear();
            // Prefer West first when closed to match familiar study composition, then N/E/S.
            int[] order = { 3, 0, 1, 2 };
            foreach (int dir in order)
            {
                if (entrance && dir == 2) continue;
                if ((cell.Openings & (1 << dir)) == 0) closed.Add(dir);
            }
        }

        private static float LateralOffset(GridCell cell, int wall, int hash)
        {
            int leftDir = (wall + 3) % 4;
            int rightDir = (wall + 1) % 4;
            bool leftOpen = (cell.Openings & (1 << leftDir)) != 0;
            bool rightOpen = (cell.Openings & (1 << rightDir)) != 0;
            if (leftOpen && !rightOpen) return .75f;
            if (rightOpen && !leftOpen) return -.75f;
            if (leftOpen && rightOpen) return 0f;
            return ((hash & 1) == 0 ? .55f : -.55f);
        }

        private static Transform WallUnit(Transform art, Vector3 center, float span, int wall, float lateral)
        {
            float inset = span * .5f - .54f;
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
                    case "Entrance porch": renderer.sharedMaterial = stone; break;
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
                        if (piece.name == "Wall")
                        {
                            Vector3 rail = piece.localPosition;
                            rail.y = .96f;
                            Vector3 trim = plinth;
                            trim.y = .09f;
                            Box(art, "Timber dado rail", rail, trim, warmWood);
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
        }

        private HidingSpot DressStudy(Transform unit, int roomHash, int layer)
        {
            Vector3 deskSize = new Vector3(.64f, .96f, 1.48f);
            Bounds bounds = Place(desk, unit, Vector3.zero, deskSize, 90f, fit: true);
            // Only the top and legs occlude. A solid proxy would surround the first-person hiding eye.
            Solid(unit, "Desk top collision", Vector3.up * (deskSize.y - .046f),
                new Vector3(deskSize.x, .092f, deskSize.z), layer);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    Solid(unit, "Desk leg collision", new Vector3(x * .245f, .44f, z * .63f),
                        new Vector3(.14f, .88f, .15f), layer);

            Vector3 lampBase = new Vector3(0f, bounds.max.y + .006f, .43f);
            Place(tableLamp, unit, lampBase, new Vector3(.30f, .37f, .30f));
            Lamp(unit, "Study lamp", lampBase + new Vector3(.16f, .35f, 0f), WarmLight, 4.3f, 2.0f);
            if ((roomHash & 2) == 0)
                Place(books, unit, new Vector3(0f, bounds.max.y + .005f, -.38f), new Vector3(.32f, .22f, .38f), 75f);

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
            Bounds bounds = Place(model, unit, Vector3.zero, limit, haunted ? 0f : 90f);
            Solid(unit, "Furniture collision", bounds.center, bounds.size, layer);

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
            Bounds bounds = Place(model, unit, Vector3.zero, limit, 90f);
            Solid(unit, "Secondary furniture collision", bounds.center, bounds.size, layer);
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

        private void DressPorch(Transform art, Vector3 porch)
        {
            int layer = LayerMask.NameToLayer("Architecture");
            float edge = ModularGridView.CellSize * .5f - .10f;
            PorchRail(art, porch + new Vector3(0f, .53f, -edge),
                new Vector3(ModularGridView.CellSize, 1.06f, .18f), layer);
            FloorRing(art, "Extraction ring", porch, 1.42f, .035f, teal, Color.white);
            for (int side = -1; side <= 1; side += 2)
            {
                PorchRail(art, porch + new Vector3(side * edge, .53f, 0f),
                    new Vector3(.18f, 1.06f, ModularGridView.CellSize), layer);
                Vector3 bracket = porch + new Vector3(side * 1.48f, 1.84f, ModularGridView.CellSize * .5f - .28f);
                Box(art, "Porch lantern shelf", bracket - Vector3.up * .065f,
                    new Vector3(.46f, .13f, .44f), warmWood);
                Place(lantern, art, bracket, new Vector3(.36f, .47f, .36f));
                Lamp(art, "Porch lantern", bracket + new Vector3(0f, .27f, -.23f), WarmLight, 5.6f, 2.65f);
            }
        }

        private void PorchRail(Transform art, Vector3 center, Vector3 size, int layer)
        {
            Box(art, "Porch rail", center, size, timber);
            Solid(art, "Porch rail collision", center, size, layer);
        }

        private static void FloorRing(Transform parent, string label, Vector3 position,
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
        }

        internal void DressPickup(ExpeditionItemKind kind, Transform pickup)
        {
            Color light = RelicLight;
            switch (kind)
            {
                case ExpeditionItemKind.Drive:
                    Place(drive, pickup, Vector3.zero, new Vector3(.42f, .22f, .35f), 18f);
                    break;
                case ExpeditionItemKind.Watch:
                    Place(watch, pickup, Vector3.zero, new Vector3(.31f, .24f, .32f), -24f);
                    break;
                case ExpeditionItemKind.Console:
                    Place(console, pickup, Vector3.zero, new Vector3(.58f, .37f, .44f), 22f);
                    break;
                case ExpeditionItemKind.Mask:
                    Place(mask, pickup, Vector3.zero, new Vector3(.38f, .47f, .27f), 180f);
                    break;
                case ExpeditionItemKind.Vase:
                    Place(vase, pickup, Vector3.zero, new Vector3(.38f, .50f, .38f));
                    break;
                case ExpeditionItemKind.Battery:
                    light = BatteryLight;
                    Cylinder(pickup, "Battery jacket", .14f, .19f, .22f, stone);
                    Cylinder(pickup, "Battery sleeve", .165f, .193f, .08f, teal);
                    Cylinder(pickup, "Battery base", .029f, .20f, .058f, stone);
                    Cylinder(pickup, "Battery shoulder", .252f, .19f, .031f, stone);
                    Cylinder(pickup, "Battery terminal", .283f, .09f, .035f, plaster);
                    break;
                case ExpeditionItemKind.Pills:
                    light = WarmLight;
                    Cylinder(pickup, "Amber medicine bottle", .096f, .19f, .192f, amber);
                    Cylinder(pickup, "Paper label", .109f, .193f, .055f, plaster);
                    Cylinder(pickup, "Medicine bottle cap", .221f, .20f, .063f, plaster);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
            Lamp(pickup, "Objective glow", new Vector3(.22f, .39f, -.24f), light, 1.35f, 1.65f);
            FloorRing(pickup, "Pickup ring", Vector3.zero, .38f, .024f,
                kind == ExpeditionItemKind.Pills ? amber : teal, new Color(1f, 1f, 1f, .64f));
        }

        private Bounds Place(GameObject model, Transform parent, Vector3 floorPoint, Vector3 limit, float yaw = 0f,
            bool fit = false)
        {
            if (!modelBounds.TryGetValue(model, out Bounds source))
            {
                MeshFilter[] filters = model.GetComponentsInChildren<MeshFilter>(true);
                bool hasBounds = false;
                Transform root = model.transform;
                Matrix4x4 worldToRoot = root.worldToLocalMatrix;
                foreach (MeshFilter filter in filters)
                {
                    if (filter.sharedMesh == null) continue;
                    Bounds bounds = TransformBounds(filter.sharedMesh.bounds,
                        worldToRoot * filter.transform.localToWorldMatrix);
                    if (hasBounds) source.Encapsulate(bounds);
                    else { source = bounds; hasBounds = true; }
                }
                if (!hasBounds) throw new InvalidOperationException($"Art model '{model.name}' has no static mesh.");
                modelBounds.Add(model, source);
            }

            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 scale = model.transform.localScale;
            Bounds rotated = TransformBounds(source, Matrix4x4.TRS(Vector3.zero, rotation, scale));
            Vector3 ratio = new Vector3(limit.x / Mathf.Max(.001f, rotated.size.x),
                limit.y / Mathf.Max(.001f, rotated.size.y), limit.z / Mathf.Max(.001f, rotated.size.z));
            Transform visual = Instantiate(model, parent, false).transform;
            visual.name = model.name;
            visual.localRotation = rotation;
            float uniform = Mathf.Min(ratio.x, Mathf.Min(ratio.y, ratio.z));
            bool quarterTurn = Mathf.Approximately(Mathf.Repeat(yaw, 180f), 90f);
            visual.localScale = fit ? Vector3.Scale(scale, quarterTurn ? new Vector3(ratio.z, ratio.y, ratio.x) : ratio)
                : scale * uniform;
            Bounds placed = TransformBounds(source, Matrix4x4.TRS(Vector3.zero, rotation, visual.localScale));
            visual.localPosition = floorPoint - new Vector3(placed.center.x, placed.min.y, placed.center.z);
            placed.center += visual.localPosition;
            return placed;
        }

        private static Bounds TransformBounds(Bounds bounds, Matrix4x4 matrix)
        {
            Vector3 e = bounds.extents;
            return new Bounds(matrix.MultiplyPoint3x4(bounds.center), 2f * new Vector3(
                Mathf.Abs(matrix.m00) * e.x + Mathf.Abs(matrix.m01) * e.y + Mathf.Abs(matrix.m02) * e.z,
                Mathf.Abs(matrix.m10) * e.x + Mathf.Abs(matrix.m11) * e.y + Mathf.Abs(matrix.m12) * e.z,
                Mathf.Abs(matrix.m20) * e.x + Mathf.Abs(matrix.m21) * e.y + Mathf.Abs(matrix.m22) * e.z));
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

        private static void Cylinder(Transform parent, string label, float y, float diameter, float height, Material material) =>
            Surface(parent, label, CylinderMesh, Vector3.up * y, new Vector3(diameter, height, diameter),
                Quaternion.identity, material);

        private static void Surface(Transform parent, string label, Mesh mesh, Vector3 position, Vector3 size,
            Quaternion rotation, Material material, bool castShadow = true)
        {
            Transform part = Child(parent, label, position);
            Vector3 extents = mesh.bounds.size;
            part.localScale = new Vector3(size.x / extents.x, extents.y > 0 ? size.y / extents.y : 1f, size.z / extents.z);
            part.localRotation = rotation;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (!castShadow) renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Mesh CubeMesh => GetPrimitiveMesh(ref cubeMesh, PrimitiveType.Cube);
        private static Mesh CeilingMesh => GetPrimitiveMesh(ref ceilingMesh, PrimitiveType.Plane);
        private static Mesh CylinderMesh => GetPrimitiveMesh(ref cylinderMesh, PrimitiveType.Cylinder);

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
