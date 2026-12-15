using UnityEngine;
using Gear = SneakHouse.HouseProgress.Gear;

namespace SneakHouse
{
    // The Workshop (spend marks on expedition gear) and the Field notes (one row per monster: what you notice, what to do).
    // Opened from the main menu and from the expedition results, so upgrades never cost the streak.
    internal static class HouseDesk
    {
        private static bool open, notes;
        private static GUIStyle heading, text, small, button, primary, detail;
        private static readonly MenuFocus page = new MenuFocus();
        private static readonly string[] equipment = { "Decoy bandolier", "Copper filament", "Felt insoles" };
        private static readonly string[] benefits = { "+1 distraction can per rank", "10% less battery drain per rank", "10% less sprint drain per rank" };

        // Without a domain reload (Enter Play Mode options) statics survive Play; a desk left open must not reappear.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { open = notes = false; }

        internal static bool IsOpen => open;
        internal static void Open()
        {
            open = true;
            notes = false;
            page.Reset(ExpeditionFieldNotes.All.Count);
        }

        internal static bool Draw(GameSession game)
        {
            if (!open) return false;
            if (heading == null || text.font != game.bodyFont)
            {
                heading = new GUIStyle(GUI.skin.label) { font = game.titleFont, fontSize = 42, normal = { textColor = LowPolyUI.Gold } };
                text = new GUIStyle(GUI.skin.label) { font = game.bodyFont, fontSize = 28, normal = { textColor = LowPolyUI.Ink } };
                detail = new GUIStyle(text) { alignment = TextAnchor.UpperLeft, wordWrap = true, fontSize = 31 };
                small = new GUIStyle(text) { fontSize = 26, wordWrap = true, normal = { textColor = LowPolyUI.Muted } };
                button = LowPolyUI.ButtonStyle(game.titleFont, 26, false);
                primary = LowPolyUI.ButtonStyle(game.titleFont, 26, true);
            }
            LowPolyUI.Board(new Rect(154, 60, 1132, 780));
            GUI.Label(new Rect(214, 92, 560, 70), notes ? "Field notes" : "The workshop", heading);
            Event e = Event.current;
            if (LowPolyUI.Button(new Rect(726, 98, 236, 58), notes ? "Workshop" : "Field notes", button) ||
                (e.type == EventType.KeyDown && e.keyCode == KeyCode.Tab))
            {
                notes = !notes;
                e.Use();
            }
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
            Event e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.DownArrow))
            {
                page.Move(e.keyCode == KeyCode.UpArrow ? -1 : 1);
                e.Use();
            }
            var rows = ExpeditionFieldNotes.All;
            for (int i = 0; i < rows.Count; i++)
                if (LowPolyUI.Button(new Rect(214, 207 + i * 79, 290, 68), rows[i].Name, i == page.Index ? primary : button))
                    page.Reset(rows.Count, i);

            FieldNote entry = rows[page.Index];
            LowPolyUI.Inset(new Rect(538, 207, 688, 463));
            GUI.Label(new Rect(578, 236, 608, 42), "WARNING SIGN", small);
            GUI.Label(new Rect(578, 288, 608, 145), entry.Tell, detail);
            LowPolyUI.Fill(new Rect(578, 429, 608, 2), LowPolyUI.Gold);
            GUI.Label(new Rect(578, 464, 608, 42), "HOW TO ESCAPE", small);
            GUI.Label(new Rect(578, 520, 608, 140), entry.Counter, detail);
            GUI.Label(new Rect(214, 708, 1012, 96), ExpeditionFieldNotes.LampRule, small);
        }

        private static void Workshop()
        {
            GUI.Label(new Rect(214, 176, 1012, 44), HouseProgress.Credits + " marks available   /   Endless Expedition only", text);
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
            GUI.Label(new Rect(214, 682, 1012, 104), "Extract with your quota to earn at least 3 marks. Earn more for streaks, extra loot and completing a rite.", small);
        }
    }
}
