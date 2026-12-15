using UnityEngine;

namespace SneakHouse.Pcg
{
    internal static class ModularAnnex
    {
        // Dimensions live in the pure AnnexPlan so the geometry checker sees the same annex Unity builds.
        internal const float DoorWidth = AnnexPlan.DoorWidth;
        internal const float StairStart = AnnexPlan.StairStart, StairEnd = AnnexPlan.StairEnd, StairWidth = AnnexPlan.StairWidth;
        internal const float UpperFloor = AnnexPlan.UpperFloor;
        internal const float BalconyEnd = AnnexPlan.BalconyEnd, BalconyWidth = AnnexPlan.BalconyWidth;
        internal const float CorridorEnd = AnnexPlan.CorridorEnd, CorridorWidth = AnnexPlan.CorridorWidth;
        internal const float RoomEnd = AnnexPlan.RoomEnd, RoomWidth = AnnexPlan.RoomWidth, WallHeight = AnnexPlan.WallHeight;
        internal const float WallThickness = AnnexPlan.WallThickness;
        internal const string DeckPiece = AnnexPlan.DeckPiece, WallPiece = AnnexPlan.WallPiece, ParapetPiece = AnnexPlan.ParapetPiece;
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
            foreach (AnnexPlan.Part plan in AnnexPlan.Parts())
            {
                GameObject part = plan.Visible ? GameObject.CreatePrimitive(PrimitiveType.Cube) : new GameObject();
                if (!plan.Visible) part.AddComponent<BoxCollider>();
                part.name = plan.Name;
                part.layer = layer;
                part.transform.SetParent(annex, false);
                part.transform.localPosition = new Vector3(plan.X, plan.Y, plan.Z);
                part.transform.localScale = new Vector3(plan.SizeX, plan.SizeY, plan.SizeZ);
                if (plan.Pitch != 0f) part.transform.localRotation = Quaternion.Euler(plan.Pitch, 0f, 0f);
            }
            return annex;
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
