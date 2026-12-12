using UnityEngine;

namespace SneakHouse.Pcg
{
    internal static class ModularAnnex
    {
        internal const float DoorWidth = 2.12f;
        internal const float StairStart = 1.2f, StairEnd = 6.5f, StairWidth = 2.24f;
        internal const float UpperFloor = 3.15f;
        internal const float BalconyEnd = 8.75f, BalconyWidth = 4.16f;
        internal const float CorridorEnd = 11f, CorridorWidth = 2.16f;
        internal const float RoomEnd = 15.5f, RoomWidth = 4.8f, WallHeight = 2.66f;
        internal const float WallThickness = .16f;
        internal const string DeckPiece = "Annex decking", WallPiece = "Annex wall", ParapetPiece = "Annex parapet";
        internal static Vector3 RoomCenter => new Vector3(0f, UpperFloor, (CorridorEnd + RoomEnd) * .5f);
        internal static Vector3 LootPoint => new Vector3(.92f, UpperFloor, RoomCenter.z);
        internal static readonly float StairAngle = Mathf.Atan2(UpperFloor, StairEnd - StairStart) * Mathf.Rad2Deg;
        internal static readonly float StairLength = new Vector2(StairEnd - StairStart, UpperFloor).magnitude;
        internal static Vector3 StairMid => new Vector3(0f, UpperFloor * .5f, (StairStart + StairEnd) * .5f);

        internal static Rect Project(Transform annex, Rect local)
        {
            Vector3 a = annex.localPosition + annex.localRotation * new Vector3(local.xMin, 0f, local.yMin);
            Vector3 b = annex.localPosition + annex.localRotation * new Vector3(local.xMax, 0f, local.yMax);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
        }

        internal static Transform Build(Transform parent, Vector3 entrance, int direction, int layer)
        {
            Transform annex = new GameObject("Upper archive annex").transform;
            annex.SetParent(parent, false);
            annex.localPosition = entrance;
            annex.localRotation = Quaternion.Euler(0f, direction * 90f, 0f);

            Deck(StairWidth + .16f, 0f, StairStart + .035f, 0f);
            Deck(BalconyWidth, StairEnd - .035f, BalconyEnd, UpperFloor);
            Deck(CorridorWidth, BalconyEnd, CorridorEnd, UpperFloor);
            Deck(RoomWidth, CorridorEnd, RoomEnd, UpperFloor);

            // The visible treads follow this continuous surface. Both the controller and the baked
            // NavMesh cross the same slope without climbing voxelized risers or using a link.
            float angle = StairAngle;
            Vector3 stairNormal = Quaternion.Euler(-angle, 0f, 0f) * Vector3.up;
            const float rampDepth = .24f;
            Part("Stair walking surface", StairMid - stairNormal * (rampDepth * .5f),
                new Vector3(StairWidth, rampDepth, StairLength), -angle, visible: false);

            for (int side = -1; side <= 1; side += 2)
            {
                float stairSide = side * (StairWidth * .5f - .065f);
                Part(ParapetPiece, new Vector3(stairSide, .5f, StairStart * .5f + .05f),
                    new Vector3(.13f, 1f, StairStart - .1f));
                Part(ParapetPiece, StairMid + new Vector3(stairSide, .45f, 0f),
                    new Vector3(.13f, 1.02f, StairLength), -angle);

                float balconySide = side * (BalconyWidth * .5f - .07f);
                float span = (BalconyWidth - StairWidth) * .5f;
                Part(ParapetPiece, new Vector3(balconySide, UpperFloor + .5f, (StairEnd + BalconyEnd) * .5f),
                    new Vector3(.14f, 1f, BalconyEnd - StairEnd));
                Part(ParapetPiece, new Vector3(side * (StairWidth * .5f + span * .5f - .035f), UpperFloor + .5f, StairEnd + .07f),
                    new Vector3(span + .07f, 1f, .14f));
                span = (BalconyWidth - CorridorWidth) * .5f;
                Part(ParapetPiece, new Vector3(side * (CorridorWidth * .5f + span * .5f), UpperFloor + .5f, BalconyEnd - .07f),
                    new Vector3(span, 1f, .14f));

                Wall(WallThickness, CorridorEnd - BalconyEnd, side * (CorridorWidth - WallThickness) * .5f,
                    (BalconyEnd + CorridorEnd) * .5f);
                Wall(WallThickness, RoomEnd - CorridorEnd, side * (RoomWidth - WallThickness) * .5f,
                    (CorridorEnd + RoomEnd) * .5f);
                float returnWidth = (RoomWidth - CorridorWidth) * .5f + WallThickness;
                Wall(returnWidth, WallThickness, side * (RoomWidth - returnWidth) * .5f, CorridorEnd + WallThickness * .5f);

                Post(balconySide - side * .15f, StairEnd + .2f);
                Post(side * (RoomWidth * .5f - .31f), CorridorEnd + .34f);
                Post(side * (RoomWidth * .5f - .31f), RoomEnd - .34f);
            }
            Wall(RoomWidth, WallThickness, 0f, RoomEnd - WallThickness * .5f);
            Roof(CorridorWidth, BalconyEnd, CorridorEnd);
            Roof(RoomWidth, CorridorEnd, RoomEnd);
            return annex;

            void Deck(float width, float from, float to, float y) =>
                Part(DeckPiece, new Vector3(0f, y - .12f, (from + to) * .5f), new Vector3(width, .24f, to - from));

            void Wall(float width, float depth, float x, float z) =>
                Part(WallPiece, new Vector3(x, UpperFloor + WallHeight * .5f, z), new Vector3(width, WallHeight, depth));

            void Roof(float width, float from, float to) =>
                Part("Annex roof", new Vector3(0f, UpperFloor + WallHeight + .09f, (from + to) * .5f),
                    new Vector3(width + .14f, .18f, to - from));

            void Post(float x, float z) => Part("Annex support", new Vector3(x, (UpperFloor - .28f) * .5f, z),
                new Vector3(.27f, UpperFloor - .20f, .27f));

            void Part(string name, Vector3 center, Vector3 size, float pitch = 0f, bool visible = true)
            {
                GameObject part = visible ? GameObject.CreatePrimitive(PrimitiveType.Cube) : new GameObject();
                if (!visible) part.AddComponent<BoxCollider>();
                part.name = name;
                part.layer = layer;
                part.transform.SetParent(annex, false);
                part.transform.localPosition = center;
                part.transform.localScale = size;
                if (pitch != 0f) part.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
        }
    }

    public sealed partial class ModularHouseArt
    {
        private HidingSpot AnnexStudy(Transform annex, int layer)
        {
            Vector3 room = ModularAnnex.RoomCenter;
            bool visual = layer < 0;
            Transform study = Child(annex, visual ? "Surveyor's study" : "Surveyor's study collision",
                room + Vector3.left * 1.59f);
            HidingSpot hiding = DressStudy(study, 0, layer);
            Vector3 bookcasePoint = new Vector3(.83f, ModularAnnex.UpperFloor, ModularAnnex.RoomEnd - .48f);
            Bounds bookcase = Place(bookcaseOpen, visual ? annex : null, bookcasePoint, new Vector3(1.36f, 1.77f, .58f), 180f);
            if (!visual) Solid(annex, "Archive cabinet collision", bookcase.center, bookcase.size, layer);
            return hiding;
        }

        internal void DressAnnex(ModularGridView view)
        {
            Transform annex = view.Annex;
            foreach (Transform part in annex)
            {
                if (!part.TryGetComponent(out MeshRenderer renderer)) continue;
                renderer.sharedMaterial = part.name switch
                {
                    ModularAnnex.DeckPiece => floor,
                    ModularAnnex.WallPiece => EstateArt.ServiceWall,
                    ModularAnnex.ParapetPiece => EstateArt.Panel,
                    _ => timber
                };
            }
            Transform trim = Child(annex, "Upper archive dressing", Vector3.zero);
            AnnexStudy(trim, -1);

            const int steps = 20;
            float going = (ModularAnnex.StairEnd - ModularAnnex.StairStart) / steps;
            for (int i = 0; i < steps; i++)
            {
                float y = (i + .5f) * ModularAnnex.UpperFloor / steps;
                float z = ModularAnnex.StairStart + (i + .5f) * going;
                Box(trim, "Walnut stair tread", new Vector3(0f, y - .08f, z),
                    new Vector3(ModularAnnex.StairWidth, .16f, going + .012f), floor);
                Box(trim, "Brass tread edge", new Vector3(0f, y - .018f, z - going * .5f),
                    new Vector3(ModularAnnex.StairWidth - .28f, .032f, .035f), i % 5 == 0 ? amber : warmWood);
            }

            float slope = ModularAnnex.StairAngle;
            float stairLength = ModularAnnex.StairLength;
            const float yUpper = ModularAnnex.UpperFloor;
            const float wall = ModularAnnex.WallThickness;
            for (int side = -1; side <= 1; side += 2)
            {
                float stairX = side * (ModularAnnex.StairWidth * .5f - .065f);
                Surface(trim, "Stair handrail", CubeMesh, ModularAnnex.StairMid + new Vector3(stairX, 1.02f, 0f),
                    new Vector3(.21f, .095f, stairLength), Quaternion.Euler(-slope, 0f, 0f), warmWood);
                Box(trim, "Balcony handrail", new Vector3(side * (ModularAnnex.BalconyWidth * .5f - .07f), yUpper + 1.02f,
                    (ModularAnnex.StairEnd + ModularAnnex.BalconyEnd) * .5f),
                    new Vector3(.22f, .095f, ModularAnnex.BalconyEnd - ModularAnnex.StairEnd), warmWood);
                Box(trim, "Archive wall panel", ModularAnnex.RoomCenter + new Vector3(side * (ModularAnnex.RoomWidth * .5f - wall), .52f, 0f),
                    new Vector3(.035f, .91f, ModularAnnex.RoomEnd - ModularAnnex.CorridorEnd - .20f), EstateArt.Panel);
                Box(trim, "Archive door jamb", new Vector3(side * (ModularAnnex.CorridorWidth * .5f - .07f), yUpper + 1.26f,
                    ModularAnnex.BalconyEnd + .04f), new Vector3(.15f, 2.52f, .24f), warmWood);
            }

            Box(trim, "Archive lintel", new Vector3(0f, yUpper + 2.52f, ModularAnnex.BalconyEnd + .045f),
                new Vector3(ModularAnnex.CorridorWidth + .16f, .17f, .26f), warmWood);
            Box(trim, "Exterior threshold plate", new Vector3(0f, .022f, .23f), new Vector3(1.15f, .04f, .20f), teal);
            Vector3 signal = new Vector3(-1.25f, 1.78f, .20f);
            EstateProp(trim, "Annex entrance beacon", "industrial_caged_sconce", signal, new Vector3(.25f, .39f, .25f), 0f);
            Lamp(trim, "Annex stair light", signal + new Vector3(.21f, .24f, .26f), MoonLight, 5.7f, 2.8f);
            Lamp(trim, "Threshold spill", new Vector3(-.63f, 2.05f, -.28f), MoonLight, 3.5f, 1.3f);

            Vector3 corridor = new Vector3(0f, yUpper, (ModularAnnex.BalconyEnd + ModularAnnex.CorridorEnd) * .5f);
            Runner(trim, corridor, .95f, 2.1f);
            Runner(trim, ModularAnnex.RoomCenter, 2.25f, 3.35f);
            WallSconce(trim, corridor + new Vector3(-.72f, 1.93f, -.28f), 0f);
            Vector3 display = new Vector3(0f, yUpper + 1.18f, ModularAnnex.RoomEnd - .20f);
            EstateProp(trim, "Surveyor memorial", "fancy_picture_frame_02", display, new Vector3(.83f, 1.04f, .11f), 180f, true);
            Box(trim, "Memorial rail", display + new Vector3(0f, -.065f, -.07f), new Vector3(1.13f, .12f, .24f), timber);
            Place(candleMultiple, trim, display + new Vector3(-.34f, 0f, -.12f), new Vector3(.22f, .27f, .24f));
            Lamp(trim, "Surveyor memorial candle", display + new Vector3(-.34f, .29f, -.32f), WarmLight, 3.5f, 1.35f);
        }
    }
}
