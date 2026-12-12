using System;
using System.Collections.Generic;
using UnityEngine;

namespace SneakHouse.Pcg
{
    internal static class EstateStories
    {
        private static readonly string[] Names =
        {
            "Abandoned Library", "Ritual Dining", "Child's Bedroom", "Basement Storage", "Storeroom"
        };

        private static readonly Color[] LightTones =
        {
            new Color(1f, .78f, .53f), new Color(1f, .55f, .31f), new Color(.81f, .87f, 1f),
            new Color(.47f, .73f, .89f), new Color(1f, .83f, .62f)
        };

        private static readonly Color Walnut = new Color(.36f, .24f, .18f);
        private static readonly Color Endgrain = new Color(.51f, .35f, .24f);
        private static readonly Color Brass = new Color(.67f, .49f, .28f);
        private static readonly Color Petrol = new Color(.24f, .42f, .41f);
        private static readonly Color Wine = new Color(.49f, .21f, .22f);
        private static readonly Color Linen = new Color(.76f, .68f, .54f);
        private static readonly Color Ink = new Color(.19f, .20f, .20f);
        private static readonly Color[] Textiles = { Petrol, Wine, Linen, Endgrain };
        private static readonly Mesh[] Meshes = new Mesh[Names.Length];
        private static Material painted;

        internal static void Dress(ModularGridView view)
        {
            // Clear() can leave an inactive generated root until the end of this frame.
            Transform geometry = null;
            for (int i = view.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = view.transform.GetChild(i);
                if (child.name != "Generated Modular Grid" || !child.gameObject.activeSelf) continue;
                geometry = child;
                break;
            }
            if (geometry == null) throw new InvalidOperationException("Generate the grid before dressing its estate stories.");

            Transform stories = Child(geometry, "Estate Stories", Vector3.zero);
            var used = new bool[view.Cells.Count];
            var closed = new List<int>(4);
            for (int story = 0; story < Names.Length; story++)
            {
                int bestScore = -1, bestRoom = -1, bestWall = -1, bestPocket = 0;
                float bestLateral = 0f;
                for (int room = 1; room < used.Length; room++)
                {
                    if (used[room]) continue;
                    ModularHouseArt.CollectClosedWalls(view, room, closed);
                    if (closed.Count == 0) continue;
                    GridCell cell = view.Cells[room];
                    int hash = unchecked(view.GeneratedSeed * 397 ^ room * 0x45D9F3B);
                    int primary = (int)(Math.Abs((long)hash) % closed.Count);
                    int secondary = (primary + 1) % closed.Count;

                    for (int w = 0; w < closed.Count; w++)
                    {
                        int wall = closed[w];
                        // Prefer a free wall, then an unused side of a furnished wall. A side pocket
                        // keeps a five-story map possible even when closed walls are split by loops.
                        int pocket = 0;
                        float lateral = 0f;
                        if (w == primary || w == secondary)
                        {
                            float furniture = ModularHouseArt.LateralOffset(cell, wall, w == primary ? hash : hash >> 3);
                            // House art's lateral axis points opposite ours. Leave the furniture on its own side.
                            float side = furniture == 0f ? ((hash & 8) == 0 ? -1f : 1f) : Mathf.Sign(furniture);
                            lateral = side * 1.49f;
                            // When furniture was shifted, the primary wall has a collection over the free side.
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
                Mount(stories, view.RoomRect(bestRoom), story, bestWall, bestLateral, bestPocket);
            }
        }

        private static void Mount(Transform parent, Rect room, int story, int wall, float lateral, int pocket)
        {
            Vector3 edge = wall switch
            {
                0 => new Vector3(room.center.x, 0f, room.yMax),
                1 => new Vector3(room.xMax, 0f, room.center.y),
                2 => new Vector3(room.center.x, 0f, room.yMin),
                _ => new Vector3(room.xMin, 0f, room.center.y)
            };
            Quaternion inward = Quaternion.Euler(0f, 180f + wall * 90f, 0f);
            Transform root = Child(parent, Names[story], edge + inward * new Vector3(lateral, 0f, .15f));
            root.localRotation = inward;

            Transform set = Child(root, "Set", Vector3.zero);
            if (pocket != 0) set.localScale = new Vector3(.45f, pocket == 2 ? .36f : 1f, .52f);
            if (painted == null)
            {
                painted = new Material(Shader.Find("SneakHouse/EstateProp")) { name = "Estate story patina" };
                painted.EnableKeyword("ESTATE_PAINTED");
                painted.SetFloat("_PaintedGlow", .13f);
            }
            if (Meshes[story] == null)
            {
                var mesh = new EstateMesh();
                switch (story)
                {
                    case 0: Library(mesh); break;
                    case 1: Dining(mesh); break;
                    case 2: Bedroom(mesh); break;
                    case 3: Basement(mesh); break;
                    default: Storeroom(mesh); break;
                }
                Meshes[story] = mesh.Bake(Names[story] + " details");
            }
            EstateMesh.Attach(set, Meshes[story], painted, Vector3.zero);
            switch (story)
            {
                case 0: Prop(set, "fancy_picture_frame_02", .77f, 1.27f, .095f, .56f, .74f, .11f); break;
                case 1: Prop(set, "brass_candleholders", .03f, .915f, .25f, .55f, .48f, .35f); break;
                case 2: Prop(set, "brass_diya_lantern", .98f, .60f, .22f, .26f, .28f, .24f); break;
                case 3: Prop(set, "industrial_caged_sconce", .83f, 1.96f, .145f, .34f, .42f, .21f); break;
                default: Prop(set, "antique_ceramic_vase_01", -.63f, 1.04f, .22f, .36f, .46f, .31f); break;
            }

            float focalHeight = pocket == 2 ? .47f : 1.26f;
            Transform lamp = Child(root, "Tableau wash", new Vector3(.08f, focalHeight + .65f, 1.38f));
            lamp.localRotation = Quaternion.LookRotation(new Vector3(-.08f, -.65f, -1.19f));
            Light light = lamp.gameObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.range = 2.35f;
            light.spotAngle = 95f;
            light.innerSpotAngle = 64f;
            light.color = LightTones[story];
            light.intensity = 1.65f;
            light.shadows = LightShadows.None;
        }

        private static void Library(EstateMesh m)
        {
            B(m, -.39f, 1.19f, .055f, 1.69f, 2.34f, .065f, Ink);
            for (int i = 0; i < 3; i++)
            {
                float x = -1.18f + i * .79f;
                B(m, x, 1.19f, .215f, .095f, 2.32f, .36f, Walnut);
                B(m, x, 1.22f, .40f, .032f, 2.10f, .027f, Endgrain);
            }
            B(m, -.39f, 2.38f, .22f, 1.80f, .13f, .43f, Endgrain);
            B(m, -.39f, 2.27f, .22f, 1.72f, .10f, .40f, Walnut);
            B(m, -.39f, .09f, .24f, 1.73f, .18f, .43f, Walnut);
            for (int row = 0; row < 4; row++)
            {
                float top = .26f + row * .49f;
                B(m, -.39f, top - .036f, .23f, 1.62f, .072f, .40f, Endgrain);
                for (int slot = 0; slot < 14; slot++)
                {
                    int mark = row * 19 + slot * 7;
                    if ((mark % 11) < 3) continue;
                    float x = -1.09f + slot * .105f + (slot >= 7 ? .055f : 0f);
                    float height = .24f + (mark % 6) * .032f;
                    float width = .063f + (mark % 4) * .011f;
                    B(m, x, top + height * .5f, .256f, width, height, .23f, Textiles[(mark >> 1) & 3]);
                    if ((mark & 3) != 0)
                        B(m, x, top + height - .063f, .375f, width * .72f, .017f, .008f, Brass, .6f);
                }
            }
            B(m, .83f, .84f, .27f, .77f, .09f, .50f, Walnut);
            B(m, .83f, .60f, .17f, .12f, .47f, .27f, Endgrain);
            B(m, .70f, .905f, .33f, .26f, .04f, .28f, Linen, yaw: -13f);
            B(m, .94f, .905f, .38f, .26f, .04f, .28f, Linen, yaw: -13f);
            B(m, .82f, .927f, .354f, .014f, .012f, .27f, Walnut, yaw: -13f);
            for (int i = 0; i < 3; i++)
                B(m, .77f, .035f + i * .064f, .58f, .47f - i * .04f, .068f, .32f, Textiles[i], yaw: 11f - i * 14f);
        }

        private static void Dining(EstateMesh m)
        {
            B(m, 0f, .865f, .419f, 2.35f, .10f, .84f, Endgrain);
            B(m, 0f, .76f, .43f, 2.18f, .17f, .67f, Walnut);
            for (int side = -1; side <= 1; side += 2)
            {
                B(m, side * .98f, .39f, .68f, .13f, .77f, .13f, Walnut);
                B(m, side * .98f, .41f, .68f, .19f, .31f, .19f, Endgrain);
                B(m, side * .98f, .39f, .14f, .13f, .77f, .13f, Walnut);
                float plateX = side * .68f;
                float plateZ = side < 0 ? .56f : .52f;
                m.Round(.929f, .174f, .026f, Brass, .68f, plateX, plateZ);
                m.Round(.946f, .130f, .018f, Ink, .3f, plateX, plateZ);
                m.Round(.936f, .071f, .021f, Brass, .68f, plateX + side * .16f, .26f);
                m.Round(.992f, .028f, .106f, Brass, .68f, plateX + side * .16f, .26f);
                m.Round(1.06f, .062f, .073f, Brass, .68f, plateX + side * .16f, .26f);
                B(m, plateX + side * .26f, .926f, .57f, .024f, .017f, .24f, Brass, .6f, side * 8f);
            }
            B(m, .01f, .924f, .43f, .43f, .032f, .81f, Wine, yaw: -7f);
            B(m, .07f, .65f, .855f, .43f, .55f, .031f, Wine);
            B(m, .24f, .65f, .874f, .019f, .52f, .012f, Brass, .4f);
            B(m, 0f, 1.76f, .076f, 1.10f, 1.04f, .13f, Walnut);
            B(m, 0f, 1.76f, .147f, .96f, .90f, .04f, Ink);
            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI / 6f;
                float x = Mathf.Sin(angle) * .337f;
                float y = 1.76f + Mathf.Cos(angle) * .337f;
                B(m, x, y, .176f, .043f, .043f, .027f, Brass, .72f);
            }
            B(m, 0f, 1.76f, .178f, .029f, .53f, .025f, Wine);
            B(m, 0f, 1.86f, .178f, .49f, .029f, .025f, Wine);
            B(m, 0f, 1.69f, .178f, .34f, .029f, .025f, Brass, .7f);
            B(m, -.94f, .938f, .73f, .31f, .03f, .15f, Linen, yaw: 13f);
        }

        private static void Bedroom(EstateMesh m)
        {
            B(m, -.24f, .32f, .451f, 1.78f, .21f, .76f, Walnut);
            B(m, -.25f, .462f, .45f, 1.70f, .22f, .74f, Linen);
            for (int i = 0; i < 4; i++)
            {
                float z = .15f + i * .198f;
                float y = .83f + (i == 1 || i == 2 ? .14f : 0f);
                m.Round(y * .5f, .043f, y, Brass, .75f, -1.12f, z);
                m.Round(y, .058f, .09f, Brass, .75f, -1.12f, z);
                m.Round(.33f, .042f, .66f, Brass, .75f, .61f, z);
            }
            B(m, -1.12f, .67f, .455f, .058f, .06f, .64f, Brass, .7f);
            B(m, -.86f, .61f, .46f, .35f, .11f, .54f, Linen * .89f, yaw: -9f);
            for (int x = 0; x < 6; x++)
                for (int z = 0; z < 4; z++)
                {
                    Color patch = Textiles[(x * 3 + z + x / 2) & 3];
                    B(m, -.55f + x * .186f, .586f + (x % 3) * .006f, .17f + z * .186f,
                        .18f, .034f, .18f, patch);
                    if (z == 3)
                        B(m, -.55f + x * .186f, .449f, .823f, .18f, .266f, .027f, patch * .89f);
                }
            B(m, .98f, .287f, .243f, .47f, .57f, .43f, Petrol);
            B(m, .98f, .57f, .24f, .54f, .06f, .48f, Endgrain);
            for (int y = 0; y < 2; y++)
            {
                B(m, .98f, .19f + y * .19f, .47f, .40f, .146f, .031f, Petrol * 1.12f);
                B(m, .98f, .19f + y * .19f, .497f, .10f, .026f, .025f, Brass, .75f);
            }
            // Wooden toy engine and wagon left under their painted night sky.
            B(m, .88f, .09f, .66f, .28f, .13f, .19f, Wine);
            B(m, .97f, .184f, .66f, .11f, .12f, .16f, Wine);
            m.Round(.189f, .023f, .094f, Ink, 0f, .79f, .66f);
            B(m, 1.145f, .079f, .66f, .19f, .11f, .18f, Petrol);
            for (int i = 0; i < 8; i++)
            {
                float x = -.79f + (i % 4) * .45f + (i / 4) * .14f;
                float y = 1.26f + (i / 4) * .42f + (i % 3) * .093f;
                B(m, x, y, .036f, .094f, .016f, .015f, Linen * .74f);
                B(m, x, y, .037f, .017f, .12f, .015f, Linen * .74f);
            }
        }

        private static void Basement(EstateMesh m)
        {
            Color iron = Petrol * .73f;
            B(m, -.29f, 1.49f, .047f, 1.56f, 1.85f, .079f, Ink);
            B(m, -.94f, 1.28f, .17f, .115f, 2.31f, .13f, iron, .53f);
            B(m, .27f, 1.48f, .17f, .13f, 1.91f, .15f, iron, .53f);
            B(m, -.329f, 2.36f, .17f, 1.22f, .13f, .14f, iron, .53f);
            B(m, -.329f, 1.24f, .17f, 1.22f, .11f, .115f, Brass * .77f, .48f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = -.33f + side * .605f;
                B(m, x, 2.36f, .177f, .20f, .20f, .19f, iron, .6f);
                B(m, x, 1.24f, .177f, .18f, .18f, .19f, iron, .6f);
            }
            B(m, -.32f, 1.74f, .177f, .57f, .51f, .18f, iron, .5f);
            B(m, -.32f, 1.74f, .279f, .47f, .40f, .033f, Linen);
            for (int i = 0; i < 6; i++)
                B(m, -.50f + i * .071f, 1.86f - Mathf.Abs(i - 2.5f) * .017f, .305f, .013f, .042f, .014f, Ink);
            B(m, -.28f, 1.734f, .31f, .17f, .025f, .015f, Wine);
            B(m, -.34f, 1.24f, .275f, .33f, .30f, .11f, Wine, .45f);
            B(m, -.34f, 1.24f, .334f, .21f, .18f, .021f, Ink);
            B(m, -.34f, 1.24f, .358f, .23f, .045f, .026f, Wine, .5f);
            Barrel(m, -.80f, .47f, .69f, .33f);
            Barrel(m, -.095f, .52f, .85f, .34f);
            Barrel(m, .61f, .42f, .61f, .30f);
        }

        private static void Barrel(EstateMesh m, float x, float z, float height, float width)
        {
            m.Round(height * .15f, width * .92f, height * .28f, Walnut, 0f, x, z);
            m.Round(height * .50f, width, height * .54f, Endgrain, 0f, x, z);
            m.Round(height * .86f, width * .94f, height * .28f, Walnut, 0f, x, z);
            m.Round(height * .27f, width * 1.025f, .055f, Ink, .67f, x, z);
            m.Round(height * .75f, width * 1.025f, .055f, Ink, .67f, x, z);
            m.Round(height * 1.012f, width * .84f, .018f, Endgrain * .80f, 0f, x, z);
        }

        private static void Storeroom(EstateMesh m)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                B(m, side * 1.09f, 1.02f, .13f, .11f, 2.03f, .16f, Walnut);
                B(m, side * 1.09f, 1.02f, .392f, .10f, 2.03f, .10f, Endgrain);
            }
            for (int i = 0; i < 3; i++)
                B(m, 0f, .365f + i * .639f, .245f, 2.26f, .071f, .46f, Walnut);
            Crate(m, -.71f, .410f, .234f, .60f);
            Crate(m, -.02f, .410f, .237f, .56f);
            Crate(m, .65f, .018f, .585f, .87f);
            for (int i = 0; i < 3; i++)
                B(m, .64f, .40f + i * .064f, .592f, .61f - i * .036f, .069f, .31f, i == 1 ? Petrol : Linen * .88f, yaw: 4f - i * 6f);
            for (int i = 0; i < 6; i++)
            {
                float x = -1.02f + i * .35f;
                float y = i == 0 || i == 3 ? 1.04f : 1.68f;
                float z = i % 2 == 0 ? .236f : .278f;
                float radius = .098f + (i % 3) * .02f;
                float h = .17f + (i % 4) * .034f;
                m.Round(y + h * .46f, radius, h * .92f, Textiles[(i + 1) & 3], 0f, x, z);
                m.Round(y + h, radius * .72f, .044f, Brass * .85f, .4f, x, z);
                B(m, x, y + h * .46f, z + radius * .93f, .095f, .060f, .014f, Linen);
            }
            B(m, .68f, 1.28f, .112f, .55f, .34f, .085f, Endgrain);
            B(m, .68f, 1.28f, .160f, .44f, .23f, .014f, Linen);
            for (int i = 0; i < 3; i++)
                B(m, .62f, 1.33f - i * .055f, .173f, .22f + (i % 2) * .08f, .011f, .008f, Walnut);
        }

        private static void Crate(EstateMesh m, float x, float y, float z, float width)
        {
            float h = width * .41f;
            B(m, x, y + h * .5f, z, width, h, .38f, Endgrain);
            for (int i = 1; i < 4; i++)
                B(m, x, y + i * h / 4f, z + .191f, width * .98f, .009f, .012f, Ink);
            for (int side = -1; side <= 1; side += 2)
                B(m, x + side * width * .39f, y + h * .50f, z + .205f, .057f, h, .032f, Walnut);
            B(m, x, y + h * .66f, z + .206f, .16f, .065f, .017f, Linen * .79f);
        }

        private static void B(EstateMesh mesh, float x, float y, float z, float w, float h, float d,
            Color color, float metal = 0f, float yaw = 0f) =>
            mesh.Box(new Vector3(x, y, z), new Vector3(w, h, d), color, metal, yaw);

        private static void Prop(Transform parent, string asset, float x, float y, float z, float w, float h, float d) =>
            EstateArt.Fit(EstateArt.Model(asset), parent, new Vector3(x, y, z), new Vector3(w, h, d), stretch: true);

        private static Transform Child(Transform parent, string label, Vector3 local)
        {
            var child = new GameObject(label).transform;
            child.SetParent(parent, false);
            child.localPosition = local;
            return child;
        }
    }
}
