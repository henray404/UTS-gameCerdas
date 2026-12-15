using UnityEngine;

namespace SneakHouse
{
    // Small, cached raster shapes; all screens share the same materials and cut corners.
    public static class LowPolyUI
    {
        public static readonly Color Cream = Hex("FFF4DE"), Ink = Hex("FFF9ED"), Muted = Hex("DCE7E3");
        public static readonly Color Green = Hex("A5E6CD"), Gold = Hex("FFDA98"), Red = Hex("FFAA96"), Blood = Hex("79292A");
        private static readonly Color Brass = Hex("987949"), Patina = Hex("495950");
        private static readonly GUIStyle[] buttons = new GUIStyle[2];
        private static GUIStyle board, shadow, plank, inset;
        private static Texture2D drive, watch, console;
        private static Texture2D[] ornaments;
        private static bool portraitsLoaded;

        private static Color Hex(string value) { ColorUtility.TryParseHtmlString("#" + value, out Color colour); return colour; }
        private static void Paint(Color[] pixels, int size, Color colour, params Vector2[] points)
        {
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                bool inside = false;
                for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
                {
                    Vector2 a = points[i], b = points[j];
                    if ((a.y > y) != (b.y > y) && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                }
                if (inside) pixels[(size - 1 - y) * size + x] = colour;
            }
        }
        private static void Cut(Color[] p, int s, int edge, int corner, Color colour)
        {
            Paint(p, s, colour, new Vector2(edge + corner, edge), new Vector2(s - edge - corner, edge),
                new Vector2(s - edge, edge + corner), new Vector2(s - edge, s - edge - corner),
                new Vector2(s - edge - corner, s - edge), new Vector2(edge + corner, s - edge),
                new Vector2(edge, s - edge - corner), new Vector2(edge, edge + corner));
        }
        private static Texture2D Texture(Color face, Color rim, bool engraved = false)
        {
            const int s = 128;
            Color[] p = new Color[s * s];
            Cut(p, s, 0, engraved ? 12 : 5, rim);
            Cut(p, s, 2, engraved ? 11 : 4, face);
            if (engraved)
            {
                Cut(p, s, 6, 9, Patina);
                Cut(p, s, 7, 9, face);
                // Mirror a split spear and a lozenge into the four corners of the frame.
                for (int y = 3; y <= 26; y++) for (int x = 3; x <= 26; x++)
                {
                    int d = Mathf.Abs(x - 14) + Mathf.Abs(y - 14);
                    if (d != 5 && !(x == y && (x < 11 || x > 17)) &&
                        !(x + y == 28 && d <= 10) && !(x == 10 && y >= 19) && !(y == 10 && x >= 19)) continue;
                    Color c = d == 5 ? Gold : Brass;
                    p[y * s + x] = p[y * s + s - 1 - x] =
                        p[(s - 1 - y) * s + x] = p[(s - 1 - y) * s + s - 1 - x] = c;
                }
            }
            Texture2D texture = new Texture2D(s, s, TextureFormat.RGBA32, false);
            texture.name = "Hollow House / estate frame"; texture.hideFlags = HideFlags.HideAndDontSave;
            texture.SetPixels(p); texture.Apply(false, true); texture.filterMode = FilterMode.Bilinear; texture.wrapMode = TextureWrapMode.Clamp;
            return texture;
        }
        private static GUIStyle Surface(Texture2D texture, int border)
        {
            return new GUIStyle { normal = { background = texture }, border = new RectOffset(border, border, border, border) };
        }
        private static void Initialize()
        {
            if (board != null) return;
            board = Surface(Texture(Hex("101E20"), Brass, true), 28);
            Color shade = new Color(0, 0, 0, .48f);
            shadow = Surface(Texture(shade, shade), 8);
            plank = Surface(Texture(Hex("081215"), Brass, true), 28);
            inset = Surface(Texture(Hex("091416"), Patina), 7);
        }
        public static void Fill(Rect rect, Color colour)
        {
            Color previous = GUI.color; GUI.color = colour;
            GUI.DrawTexture(rect, Texture2D.whiteTexture); GUI.color = previous;
        }
        private static void Draw(GUIStyle style, Rect rect) { if (Event.current.type == EventType.Repaint) style.Draw(rect, GUIContent.none, false, false, false, false); }
        public static void Board(Rect rect)
        {
            Initialize(); Draw(shadow, new Rect(rect.x + 5, rect.y + 9, rect.width, rect.height)); Draw(board, rect);
        }
        public static void Plank(Rect rect) { Initialize(); Draw(shadow, new Rect(rect.x + 3, rect.y + 6, rect.width, rect.height)); Draw(plank, rect); }
        public static void Inset(Rect rect) { Initialize(); Draw(inset, rect); }
        public static GUIStyle ButtonStyle(Font font, int size, bool primary)
        {
            int index = primary ? 1 : 0;
            if (buttons[index] == null)
            {
                Color face = primary ? Blood : Hex("192D30");
                GUIStyle skin = new GUIStyle(GUI.skin.button)
                {
                    alignment = TextAnchor.MiddleCenter,
                    border = new RectOffset(8, 8, 8, 8), padding = new RectOffset(12, 12, 3, 3)
                };
                skin.normal.background = Texture(face, primary ? Brass : Patina);
                skin.hover.background = Texture(primary ? Hex("963737") : Hex("294346"), Gold);
                skin.active.background = Texture(Hex("50191B"), Gold);
                skin.focused.background = Texture(face, Gold);
                skin.normal.textColor = skin.hover.textColor = skin.active.textColor = skin.focused.textColor = Cream;
                buttons[index] = skin;
            }
            return new GUIStyle(buttons[index]) { font = font, fontSize = Mathf.Max(25, size) };
        }
        public static bool Button(Rect rect, string label, GUIStyle style)
        {
            Initialize(); Draw(shadow, new Rect(rect.x + 2, rect.y + 5, rect.width, rect.height));
            return GUI.Button(rect, label, style);
        }
        public static void Title(Rect rect, string label, GUIStyle style, bool light = false)
        {
            Color saved = style.normal.textColor;
            style.normal.textColor = style.hover.textColor = light ? Cream : Gold;
            GUI.Label(rect, label, style);
            style.normal.textColor = style.hover.textColor = saved;
        }
        public static Texture2D LootPortrait(int index)
        {
            if (!portraitsLoaded)
            {
                drive = Resources.Load<Texture2D>("SneakHouseUI/drive"); watch = Resources.Load<Texture2D>("SneakHouseUI/watch");
                console = Resources.Load<Texture2D>("SneakHouseUI/console"); portraitsLoaded = true;
            }
            return index == 0 ? drive : index == 1 ? watch : console;
        }
        public static void Portrait(Rect rect, int index)
        {
            Inset(rect); Texture2D texture = LootPortrait(index);
            if (texture != null) GUI.DrawTexture(new Rect(rect.x + 5, rect.y + 5, rect.width - 10, rect.height - 10), texture, ScaleMode.ScaleToFit, true);
        }
        private static void Box(Color[] p, Color c, float x, float y, float w, float h)
        {
            Paint(p, 128, c, new Vector2(x, y), new Vector2(x + w, y), new Vector2(x + w, y + h), new Vector2(x, y + h));
        }
        private static void Disc(Color[] p, Color c, Vector2 center, float radius)
        {
            Vector2[] points = new Vector2[12];
            for (int i = 0; i < points.Length; i++)
            {
                float a = i * Mathf.PI * 2 / points.Length;
                points[i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
            }
            Paint(p, 128, c, points);
        }
        private static readonly Texture2D[] relics = new Texture2D[System.Enum.GetValues(typeof(EstatePickup)).Length];

        // Painting an icon walks 16k pixels. Do it while the expedition loads, not on the first pickup mid-chase.
        internal static void PrewarmRelicIcons()
        {
            foreach (EstatePickup kind in System.Enum.GetValues(typeof(EstatePickup))) RelicIcon(kind);
        }

        internal static Texture2D RelicIcon(EstatePickup kind)
        {
            int index = (int)kind;
            if (relics[index] != null) return relics[index];

            Color[] p = new Color[128 * 128];
            Color dark = Hex("262328"), brass = Hex("BD8449"), enamel = Hex("487577");
            switch (kind)
            {
                case EstatePickup.Drive:
                    Box(p, brass, 12, 23, 104, 84);
                    Box(p, dark, 12, 24, 104, 75);
                    Box(p, Gold, 12, 19, 104, 74);
                    Box(p, enamel, 17, 24, 94, 64);
                    Box(p, Cream, 42, 35, 56, 40);
                    for (int i = 0; i < 3; i++)
                    {
                        Box(p, dark, 50, 42 + i * 10, 39, 4);
                        Disc(p, Gold, new Vector2(29, 39 + i * 16), 4);
                    }
                    break;
                case EstatePickup.Watch:
                    Box(p, brass, 55, 6, 18, 20);
                    Box(p, Gold, 49, 5, 30, 10);
                    Vector2 center = new Vector2(64, 70);
                    Disc(p, Gold, center, 51);
                    Disc(p, dark, center, 44);
                    Disc(p, Cream, center, 39);
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * Mathf.PI / 6;
                        Disc(p, dark, center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 33, i % 3 == 0 ? 4 : 2);
                    }
                    Paint(p, 128, dark, new Vector2(40, 54), new Vector2(64, 65), new Vector2(86, 46),
                        new Vector2(69, 75), new Vector2(60, 75));
                    Disc(p, Blood, center, 5);
                    break;
                case EstatePickup.Console:
                    Box(p, Gold, 32, 14, 64, 24);
                    Box(p, dark, 39, 21, 50, 17);
                    Box(p, brass, 6, 33, 116, 74);
                    Box(p, dark, 11, 38, 106, 64);
                    Box(p, Green, 18, 45, 92, 14);
                    Box(p, Blood, 81, 45, 5, 14);
                    for (int i = 0; i < 4; i++) Box(p, Gold, 18, 66 + i * 8, 50, 4);
                    Disc(p, Gold, new Vector2(93, 81), 16);
                    Disc(p, enamel, new Vector2(93, 81), 10);
                    break;
                case EstatePickup.Mask:
                    Paint(p, 128, Cream, new Vector2(15, 27), new Vector2(40, 11), new Vector2(88, 11),
                        new Vector2(113, 27), new Vector2(105, 77), new Vector2(76, 116),
                        new Vector2(52, 116), new Vector2(23, 77));
                    Paint(p, 128, Gold, new Vector2(64, 11), new Vector2(88, 11), new Vector2(113, 27),
                        new Vector2(105, 77), new Vector2(76, 116), new Vector2(64, 116));
                    foreach (int x in new[] { 42, 86 })
                    {
                        Disc(p, dark, new Vector2(x, 52), 13);
                        Box(p, Blood, x - 3, 64, 6, 19);
                    }
                    Disc(p, dark, new Vector2(64, 94), 10);
                    break;
                case EstatePickup.Vase:
                    Box(p, enamel, 42, 15, 44, 45);
                    Disc(p, Gold, new Vector2(64, 73), 44);
                    Disc(p, enamel, new Vector2(64, 73), 39);
                    Box(p, Gold, 34, 8, 60, 12);
                    Box(p, Gold, 34, 108, 60, 11);
                    Box(p, brass, 22, 68, 84, 10);
                    Paint(p, 128, Cream, new Vector2(64, 49), new Vector2(82, 73),
                        new Vector2(64, 97), new Vector2(46, 73));
                    Disc(p, Blood, new Vector2(64, 73), 8);
                    break;
                default:
                    // Supplies (battery, pills, can) have no relic art: a token in their world signal colour.
                    Disc(p, brass, new Vector2(64, 64), 46);
                    Disc(p, EstateArt.PickupSignal(kind), new Vector2(64, 64), 40);
                    Disc(p, dark, new Vector2(64, 64), 12);
                    break;
            }
            var icon = new Texture2D(128, 128, TextureFormat.RGBA32, true)
            {
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp
            };
            icon.SetPixels(p);
            icon.Apply(true, true);
            relics[index] = icon;
            return icon;
        }

        private static Texture2D OrnamentTexture(int index)
        {
            Color[] p = new Color[128 * 128];
            Color outline = Hex("493324"), brass = Hex("C49A4D"), light = Hex("E8CD8C");
            if (index == 0)
            {
                // Faceted magnifier: opaque blue glass keeps it readable over the scene.
                Paint(p, 128, outline, new Vector2(65, 70), new Vector2(79, 60), new Vector2(119, 103), new Vector2(105, 119));
                Paint(p, 128, Hex("775033"), new Vector2(72, 74), new Vector2(80, 69), new Vector2(112, 104), new Vector2(106, 111));
                Disc(p, outline, new Vector2(48, 46), 36);
                Disc(p, brass, new Vector2(48, 44), 33);
                Disc(p, Hex("526D70"), new Vector2(48, 44), 26);
                Disc(p, Hex("91ADB0"), new Vector2(47, 41), 22);
                Paint(p, 128, Hex("DAE5D6"), new Vector2(29, 33), new Vector2(38, 24), new Vector2(59, 24), new Vector2(40, 43));
            }
            else if (index == 1)
            {
                Box(p, outline, 15, 25, 100, 91);
                Box(p, Hex("A77B45"), 18, 28, 94, 84);
                Box(p, brass, 21, 20, 39, 13);
                Box(p, outline, 28, 12, 71, 83);
                Box(p, Cream, 31, 15, 65, 77);
                Box(p, Muted, 42, 28, 31, 5);
                Box(p, Hex("B6A982"), 42, 42, 43, 3);
                Box(p, Hex("B6A982"), 42, 52, 34, 3);
                Box(p, Hex("B6A982"), 42, 62, 40, 3);
                Paint(p, 128, Hex("D1AF73"), new Vector2(18, 65), new Vector2(110, 65), new Vector2(105, 111), new Vector2(23, 111));
                Box(p, Red, 42, 78, 43, 18);
                Box(p, light, 49, 84, 29, 3);
            }
            else if (index == 2)
            {
                // Two shoe prints, staggered like a quiet approach.
                for (int i = 0; i < 2; i++)
                {
                    Vector2 o = new Vector2(i * 49, -i * 31);
                    Paint(p, 128, Green, o + new Vector2(18, 56), o + new Vector2(24, 43), o + new Vector2(38, 42),
                        o + new Vector2(45, 53), o + new Vector2(43, 82), o + new Vector2(19, 82));
                    Paint(p, 128, Green, o + new Vector2(20, 89), o + new Vector2(42, 89), o + new Vector2(40, 105), o + new Vector2(23, 108));
                    Box(p, Hex("687C4A"), 23 + o.x, 58 + o.y, 5, 18);
                }
            }
            else
            {
                Disc(p, outline, new Vector2(45, 39), 29);
                Disc(p, brass, new Vector2(45, 37), 26);
                Disc(p, Color.clear, new Vector2(45, 37), 17);
                Paint(p, 128, outline, new Vector2(49, 57), new Vector2(63, 49), new Vector2(104, 99), new Vector2(91, 111));
                Paint(p, 128, brass, new Vector2(54, 60), new Vector2(61, 56), new Vector2(99, 101), new Vector2(92, 105));
                Paint(p, 128, brass, new Vector2(78, 80), new Vector2(94, 67), new Vector2(101, 76), new Vector2(86, 88));
                Paint(p, 128, brass, new Vector2(89, 94), new Vector2(105, 81), new Vector2(112, 90), new Vector2(98, 103));
                Paint(p, 128, light, new Vector2(24, 24), new Vector2(36, 14), new Vector2(53, 13), new Vector2(48, 19), new Vector2(32, 22));
            }
            Texture2D texture = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            texture.name = "Sneak House / stealth ornament"; texture.hideFlags = HideFlags.HideAndDontSave;
            texture.SetPixels(p); texture.Apply(); texture.filterMode = FilterMode.Bilinear; texture.wrapMode = TextureWrapMode.Clamp;
            return texture;
        }
        public static void Ornament(Rect rect, int index, float angle)
        {
            if (ornaments == null) ornaments = new[] { OrnamentTexture(0), OrnamentTexture(1), OrnamentTexture(2), OrnamentTexture(3) };
            Matrix4x4 previous = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, rect.center);
            Color previousColour = GUI.color;
            GUI.color = new Color(0.15f, 0.12f, 0.07f, .3f);
            GUI.DrawTexture(new Rect(rect.x + 4, rect.y + 7, rect.width, rect.height), ornaments[index]);
            GUI.color = previousColour;
            GUI.DrawTexture(rect, ornaments[index]);
            GUI.matrix = previous;
        }
    }
}
