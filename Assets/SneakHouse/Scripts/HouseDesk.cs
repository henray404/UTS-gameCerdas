using UnityEngine;
using Gear = SneakHouse.HouseProgress.Gear;

namespace SneakHouse
{
    internal static class HouseDesk
    {
        private static bool open, notes;
        private static GUIStyle heading, text, small, button, primary;
        private static readonly string[] equipment = { "Decoy bandolier", "Copper filament", "Felt insoles" };
        private static readonly string[] benefits = { "+1 distraction can per rank", "10% less battery drain per rank", "10% less sprint drain per rank" };
        private static readonly string[] names = { "The Warden", "The Hare", "The Glutton", "The Crawler", "Sentry Bull", "The Hollow Man" };
        private static readonly string[] reports = {
            "Rarely rests. Slip past its narrow gaze from the side.",
            "Tracks footsteps at range. Crouch; its sight is poor.",
            "Hits hard but lunges late. Back away when the jaw opens.",
            "Searches nearby hiding spots. Break its trail before hiding.",
            "Charges down straight halls. Turn a corner to shake it.",
            "Rushes in darkness. Shine your light on it to slow it down."
        };

        internal static void Open() { open = true; notes = false; }

        internal static bool Draw(GameSession game)
        {
            if (!open) return false;
            if (heading == null || text.font != game.bodyFont)
            {
                heading = new GUIStyle(GUI.skin.label) { font = HorrorDirector.TitleFont ?? game.titleFont, fontSize = 46, normal = { textColor = LowPolyUI.Gold } };
                text = new GUIStyle(GUI.skin.label) { font = game.bodyFont, fontSize = 26, normal = { textColor = LowPolyUI.Ink } };
                small = new GUIStyle(text) { fontSize = 24, normal = { textColor = LowPolyUI.Muted } };
                button = LowPolyUI.ButtonStyle(game.bodyFont, 22, false);
                primary = LowPolyUI.ButtonStyle(game.bodyFont, 22, true);
            }
            LowPolyUI.Board(new Rect(154, 84, 1132, 730));
            GUI.Label(new Rect(214, 126, 660, 74), notes ? "Field notes" : "The workshop", heading);
            if (LowPolyUI.Button(new Rect(948, 130, 278, 58), notes ? "Workshop" : "Field notes", button)) notes = !notes;
            if (notes)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    int top = 224 + i * 75;
                    LowPolyUI.Inset(new Rect(214, top, 1012, 64));
                    GUI.Label(new Rect(234, top + 12, 236, 46), names[i], text);
                    GUI.Label(new Rect(478, top + 15, 736, 44), reports[i], small);
                }
            }
            else
            {
                GUI.Label(new Rect(214, 204, 1012, 50), $"{HouseProgress.Credits} marks     /     Best day cleared: {HouseProgress.BestDay}     /     Expedition gear only", text);
                for (int i = 0; i < equipment.Length; i++)
                {
                    Gear gear = (Gear)i;
                    int top = 274 + i * 135;
                    int rank = HouseProgress.Rank(gear), cost = HouseProgress.Cost(gear);
                    bool full = rank == HouseProgress.MaxRank;
                    LowPolyUI.Inset(new Rect(214, top, 1012, 118));
                    GUI.Label(new Rect(242, top + 16, 620, 46), $"{equipment[i]}     {rank} / {HouseProgress.MaxRank}", text);
                    GUI.Label(new Rect(242, top + 61, 620, 42), benefits[i], small);
                    Rect purchase = new Rect(932, top + 29, 264, 60);
                    if (full || cost > HouseProgress.Credits)
                        GUI.Label(purchase, full ? "Fully fitted" : $"Needs {cost} marks", text);
                    else if (LowPolyUI.Button(purchase, $"Fit  /  {cost} marks", primary))
                        HouseProgress.Buy(gear);
                }
                GUI.Label(new Rect(214, 698, 730, 68), "Escape for 3+ marks. Earn 1 extra per 30 over quota (max 3).", small);
            }
            if (LowPolyUI.Button(new Rect(962, 700, 264, 60), "Back", button) ||
                (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)) open = false;
            return true;
        }
    }
}
