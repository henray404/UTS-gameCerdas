using System;

namespace SneakHouse
{
    // A rectangle in virtual UI units. Pure C# twin of UnityEngine.Rect so layout math runs in Mono tests.
    internal struct UiBox
    {
        internal float X, Y, W, H;
        internal UiBox(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        internal float XMax => X + W;
        internal float YMax => Y + H;
        internal float Area => W <= 0 || H <= 0 ? 0 : W * H;
        internal bool IsEmpty => W <= 0 || H <= 0;
        internal bool Overlaps(UiBox other) => !IsEmpty && !other.IsEmpty &&
            X < other.XMax && other.X < XMax && Y < other.YMax && other.Y < YMax;
        internal bool Inside(float width, float height) => X >= 0 && Y >= 0 && XMax <= width + .01f && YMax <= height + .01f;
        public override string ToString() => $"({X:0},{Y:0} {W:0}x{H:0})";
    }

    internal static class UiLayout
    {
        // Height-bound virtual canvas: 900 units tall. Narrow screens (below 1150:900) are width-bound instead,
        // so the HUD always has at least 1150 x 900 units and every font scales with the real screen.
        internal const float ReferenceHeight = 900f, MinVirtualWidth = 1150f;
        // Smallest HUD/menu text, in virtual units: 26 * (540 / 900) = 15.6 px at 960x540.
        internal const int MinFont = 26;

        internal static float Scale(float screenWidth, float screenHeight)
        {
            if (screenWidth <= 0 || screenHeight <= 0) return 1f;
            return Math.Min(screenHeight / ReferenceHeight, screenWidth / MinVirtualWidth);
        }

        internal static float FontPixels(int virtualSize, float scale) => virtualSize * scale;

        // A box of the given content size centred on cx, clamped to the screen width minus margins.
        internal static UiBox Centered(float cx, float y, float width, float height, float screenWidth, float margin)
        {
            float w = Math.Min(width, screenWidth - 2 * margin);
            float x = Math.Max(margin, Math.Min(cx - w / 2, screenWidth - margin - w));
            return new UiBox(x, y, w, height);
        }
    }

    // Edge-anchored first-person HUD. Compute() is allocation-free and fills the public boxes.
    internal sealed class HudLayout
    {
        internal const float Margin = 22, Gap = 10, CanGap = 18;
        internal const float StatusWidth = 372, StatusHeight = 100, StaminaRow = 34;
        internal const float ObjectiveMaxWidth = 400;
        internal const float SlotSize = 84, SlotGrow = 14, SlotLift = 6, CompactSlot = 54, CompactGrow = 10;
        internal const float CrosshairHalf = 48;
        internal const float PromptMaxWidth = 960, NoticeMaxWidth = 900;

        internal readonly UiBox[] Slots = new UiBox[Pcg.ExpeditionRules.SlotCount];
        internal UiBox Status, Objective, Crosshair, Prompt, Notice, Caption, Cans, Strip;
        internal float Width, Height;
        internal bool Compact;

        // Content sizes are measured by the caller (GUIStyle.CalcSize/CalcHeight) in virtual units; 0 hides a box.
        internal void Compute(float width, float height, bool stamina, float objectiveHeight, bool anyItem,
            int selected, float promptW, float promptH, float noticeW, float noticeH, float captionW, float captionH)
        {
            Width = width; Height = height;
            Status = new UiBox(Margin, Margin, StatusWidth, StatusHeight + (stamina ? StaminaRow : 0));
            float objectiveWidth = ObjectiveWidthFor(width);
            Objective = objectiveHeight > 0
                ? new UiBox(width - Margin - objectiveWidth, Margin, objectiveWidth, Math.Min(160, objectiveHeight))
                : default;
            Crosshair = new UiBox(width / 2 - CrosshairHalf, height / 2 - CrosshairHalf, 2 * CrosshairHalf, 2 * CrosshairHalf);

            Compact = !anyItem;
            float size = Compact ? CompactSlot : SlotSize, grow = Compact ? CompactGrow : SlotGrow;
            float canWidth = size;
            float total = Slots.Length * size + grow + (Slots.Length - 1) * Gap + CanGap + canWidth;
            float x = (width - total) / 2, bottom = height - Margin;
            float top = bottom;
            for (int i = 0; i < Slots.Length; i++)
            {
                bool active = i == selected;
                float s = active ? size + grow : size;
                float y = bottom - s - (active ? SlotLift : 0);
                Slots[i] = new UiBox(x, y, s, s);
                top = Math.Min(top, y);
                x += s + Gap;
            }
            Cans = new UiBox(x - Gap + CanGap, bottom - size, canWidth, size);
            Strip = new UiBox(Slots[0].X, top, Cans.XMax - Slots[0].X, bottom - top);

            Notice = noticeH > 0
                ? UiLayout.Centered(width / 2, top - 14 - noticeH, Math.Min(NoticeMaxWidth, noticeW), noticeH, width, Margin)
                : default;
            float promptTop = Crosshair.YMax + 16;
            if (noticeH > 0 && promptTop + promptH > Notice.Y - 8) promptTop = Math.Max(Crosshair.YMax + 4, Notice.Y - 8 - promptH);
            Prompt = promptH > 0
                ? UiLayout.Centered(width / 2, promptTop, Math.Min(PromptMaxWidth, promptW), promptH, width, Margin)
                : default;
            float captionMax = Math.Max(160, Strip.X - 2 * Margin);
            Caption = captionH > 0 ? new UiBox(Margin, bottom - captionH, Math.Min(captionW, captionMax), captionH) : default;
        }

        // Lets the caller measure the wrapped rite text before Compute.
        internal static float ObjectiveWidthFor(float width) => Math.Min(ObjectiveMaxWidth, width - 3 * Margin - StatusWidth);

        // Share of the screen the persistent HUD covers (status, objective, slot strip). Prompts are transient.
        internal float Coverage
        {
            get
            {
                float area = Status.Area + Objective.Area + Cans.Area;
                for (int i = 0; i < Slots.Length; i++) area += Slots[i].Area;
                return area / Math.Max(1f, Width * Height);
            }
        }
    }

    // Keyboard focus for a vertical list of menu actions. Index 0 is the primary action.
    internal sealed class MenuFocus
    {
        internal int Count { get; private set; }
        internal int Index { get; private set; }

        internal void Reset(int count, int start = 0)
        {
            Count = Math.Max(0, count);
            Index = Count == 0 ? 0 : Math.Max(0, Math.Min(Count - 1, start));
        }

        internal void Move(int delta)
        {
            if (Count == 0) return;
            Index = ((Index + delta) % Count + Count) % Count;
        }
    }

    // Direction words for audio captions, relative to where the player looks. Returns cached literals.
    internal static class CaptionRules
    {
        internal const float NearDistance = 1.8f, FloorHeight = 2.2f;

        internal static string Direction(float yawDegrees, float dx, float dy, float dz)
        {
            if (dy > FloorHeight) return "upstairs";
            if (dy < -FloorHeight) return "downstairs";
            if (dx * dx + dz * dz < NearDistance * NearDistance) return "nearby";
            double angle = Math.Atan2(dx, dz) * 180.0 / Math.PI - yawDegrees;
            angle = ((angle % 360) + 540) % 360 - 180;
            if (angle >= -45 && angle <= 45) return "ahead";
            if (angle > 45 && angle < 135) return "right";
            if (angle < -45 && angle > -135) return "left";
            return "behind";
        }
    }
}
