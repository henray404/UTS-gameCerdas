using UnityEngine;
using Gear = SneakHouse.HouseProgress.Gear;

namespace SneakHouse
{
    // The Workshop (spend marks on expedition gear) and the Field notes (one row per monster: what you notice, what to do).
    // Opened from the main menu and from the expedition results, so upgrades never cost the streak.
    internal static class HouseDesk
    {
        private static bool open, notes;
        private static GUIStyle heading, text, small, button, primary, name;
        private static readonly string[] equipment = { "Decoy bandolier", "Copper filament", "Felt insoles" };
        private static readonly string[] benefits = { "+1 distraction can per rank", "10% less battery drain per rank", "10% less sprint drain per rank" };

        // Without a domain reload (Enter Play Mode options) statics survive Play; a desk left open must not reappear.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { open = notes = false; }

        internal static bool IsOpen => open;
        internal static void Open() { open = true; notes = false; }

        internal static bool Draw(GameSession game)
        {
            if (!open) return false;
            if (heading == null || text.font != game.bodyFont)
            {
                heading = new GUIStyle(GUI.skin.label) { font = game.titleFont, fontSize = 42, normal = { textColor = LowPolyUI.Gold } };
                text = new GUIStyle(GUI.skin.label) { font = game.bodyFont, fontSize = 28, normal = { textColor = LowPolyUI.Ink } };
                name = new GUIStyle(text) { alignment = TextAnchor.MiddleLeft, wordWrap = true };
                small = new GUIStyle(text) { fontSize = 26, wordWrap = true, normal = { textColor = LowPolyUI.Muted } };
                button = LowPolyUI.ButtonStyle(game.titleFont, 26, false);
                primary = LowPolyUI.ButtonStyle(game.titleFont, 26, true);
            }
            LowPolyUI.Board(new Rect(154, 60, 1132, 780));
            GUI.Label(new Rect(214, 92, 560, 70), notes ? "Field notes" : "The workshop", heading);
            if (LowPolyUI.Button(new Rect(726, 98, 236, 58), notes ? "Workshop" : "Field notes", button)) notes = !notes;
            if (LowPolyUI.Button(new Rect(990, 98, 236, 58), "Back", button) ||
                (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape))
            {
                open = false;
                if (Event.current.type == EventType.KeyDown) Event.current.Use();
            }
            if (notes) Notes();
            else Workshop();
            return true;
        }

        private static void Notes()
        {
            GUI.Label(new Rect(214, 172, 1012, 34), "What you notice first, and what to do about it.", small);
            var rows = ExpeditionFieldNotes.All;
            float rowHeight = Mathf.Min(92, 540f / Mathf.Max(1, rows.Count));
            for (int i = 0; i < rows.Count; i++)
            {
                float top = 216 + i * (rowHeight + 4);
                LowPolyUI.Inset(new Rect(214, top, 1012, rowHeight));
                GUI.Label(new Rect(234, top, 250, rowHeight), rows[i].Name, name);
                GUI.Label(new Rect(494, top + 6, 716, rowHeight / 2 - 4), rows[i].Tell, small);
                GUI.Label(new Rect(494, top + rowHeight / 2, 716, rowHeight / 2 - 4), rows[i].Counter, text);
            }
            GUI.Label(new Rect(214, 776, 1012, 56), ExpeditionFieldNotes.LampRule, small);
        }

        private static void Workshop()
        {
            GUI.Label(new Rect(214, 176, 1012, 44), HouseProgress.Credits + " marks   ·   Best day cleared: " + HouseProgress.BestDay +
                "   ·   Gear only affects the Endless Expedition", text);
            for (int i = 0; i < equipment.Length; i++)
            {
                Gear gear = (Gear)i;
                int top = 240 + i * 140;
                int rank = HouseProgress.Rank(gear), cost = HouseProgress.Cost(gear);
                bool full = rank == HouseProgress.MaxRank;
                LowPolyUI.Inset(new Rect(214, top, 1012, 122));
                GUI.Label(new Rect(242, top + 16, 620, 46), equipment[i] + "     " + rank + " / " + HouseProgress.MaxRank, text);
                GUI.Label(new Rect(242, top + 62, 620, 42), benefits[i], small);
                Rect purchase = new Rect(932, top + 31, 264, 60);
                if (full || cost > HouseProgress.Credits)
                    GUI.Label(purchase, full ? "Fully fitted" : "Needs " + cost + " marks", text);
                else if (LowPolyUI.Button(purchase, "Fit  ·  " + cost + " marks", primary))
                    HouseProgress.Buy(gear);
            }
            GUI.Label(new Rect(214, 668, 1012, 120), "Extracting pays 3 marks, +1 per day survived (up to +3), +1 per 30 over quota (up to +3) " +
                "and +" + ExpeditionLoop.RiteBonus + " for the optional rite. Going home short or dying pays nothing.", small);
        }
    }
}
