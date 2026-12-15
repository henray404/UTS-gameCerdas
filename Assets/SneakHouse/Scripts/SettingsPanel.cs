using UnityEngine;

namespace SneakHouse
{
    // Volume sliders (Master, SFX, Ambience, Music) and the caption toggle, on the AudioSettingsStore API.
    // Shared by the main menu and the expedition pause card. Keyboard: Up/Down/Tab choose a row, Left/Right adjust
    // (5 % steps; on the caption row they flip it), Enter/Space activate, Esc goes back. Mouse: click or drag a track.
    // Drawn in the 1440x900 menu canvas (SettingsRules holds the layout), so it fits any screen down to 960x540.
    internal sealed class SettingsPanel
    {
        private static int lastDrawnFrame = -10;
        // True while any settings card is on screen; GameSession leaves Esc to the card instead of un-pausing.
        internal static bool IsOpen => Time.frameCount - lastDrawnFrame <= 1;

        private readonly Font titleFont, bodyFont;
        private readonly MenuFocus focus = new MenuFocus();
        private GUIStyle title, label, value, note, button, primary;
        private bool open;
        private int dragging = -1;

        internal SettingsPanel(Font titleFont, Font bodyFont) { this.titleFont = titleFont; this.bodyFont = bodyFont; }

        internal bool Showing => open;

        internal void Open()
        {
            open = true;
            dragging = -1;
            focus.Reset(SettingsRules.Rows);
            lastDrawnFrame = Time.frameCount;
        }

        internal void Close()
        {
            if (!open) return;
            open = false;
            dragging = -1;
            AudioSettingsStore.Save();
        }

        private static float Get(int row)
        {
            switch (row)
            {
                case 0: return AudioSettingsStore.Master;
                case 1: return AudioSettingsStore.Sfx;
                case 2: return AudioSettingsStore.Ambience;
                default: return AudioSettingsStore.Music;
            }
        }

        private static void Set(int row, float v)
        {
            switch (row)
            {
                case 0: AudioSettingsStore.Master = v; break;
                case 1: AudioSettingsStore.Sfx = v; break;
                case 2: AudioSettingsStore.Ambience = v; break;
                default: AudioSettingsStore.Music = v; break;
            }
        }

        private void Styles()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { font = titleFont, fontSize = SettingsRules.TitleFont, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = LowPolyUI.Gold;
            label = new GUIStyle(GUI.skin.label) { font = bodyFont, fontSize = SettingsRules.LabelFont, alignment = TextAnchor.MiddleLeft, wordWrap = false };
            label.normal.textColor = LowPolyUI.Ink;
            value = new GUIStyle(label) { alignment = TextAnchor.MiddleRight };
            note = new GUIStyle(label) { fontSize = SettingsRules.NoteFont, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            note.normal.textColor = LowPolyUI.Muted;
            button = LowPolyUI.ButtonStyle(titleFont, SettingsRules.ButtonFont, false);
            primary = LowPolyUI.ButtonStyle(titleFont, SettingsRules.ButtonFont, true);
        }

        private static Rect R(UiBox b) => new Rect(b.X, b.Y, b.W, b.H);

        // Draws the card at (x, y) in the caller's 1440x900 canvas. Returns true while open, so the caller skips its
        // own screen (and its own key handling) that frame.
        internal bool Draw(float x, float y)
        {
            if (!open) return false;
            lastDrawnFrame = Time.frameCount;
            Styles();
            int activate = ReadKeys();
            if (!open) return true;

            LowPolyUI.Board(R(SettingsRules.Panel(x, y)));
            GUI.Label(R(SettingsRules.Title(x, y)), "Settings", title);
            GUI.Label(R(SettingsRules.Hint(x, y)), SettingsRules.KeysHint, note);
            for (int i = 0; i < SettingsRules.Sliders; i++) SliderRow(i, x, y);

            string captions = AudioSettingsStore.Captions ? "Sound captions: ON" : "Sound captions: OFF";
            if (Action(SettingsRules.Captions(x, y), captions, button, SettingsRules.CaptionsRow, activate))
                AudioSettingsStore.Captions = !AudioSettingsStore.Captions;
            GUI.Label(R(SettingsRules.Note(x, y)), SettingsRules.CaptionNote, note);
            if (Action(SettingsRules.Reset(x, y), "Reset to defaults", button, SettingsRules.ResetRow, activate))
                AudioSettingsStore.ResetDefaults();
            if (Action(SettingsRules.Back(x, y), "Back", primary, SettingsRules.BackRow, activate)) Close();
            return true;
        }

        private int ReadKeys()
        {
            if (focus.Count != SettingsRules.Rows) focus.Reset(SettingsRules.Rows);
            Event e = Event.current;
            if (e.type != EventType.KeyDown) return -1;
            int row = focus.Index;
            switch (e.keyCode)
            {
                case KeyCode.UpArrow: focus.Move(-1); break;
                case KeyCode.DownArrow: case KeyCode.Tab: focus.Move(e.shift ? -1 : 1); break;
                case KeyCode.LeftArrow: case KeyCode.RightArrow:
                    int dir = e.keyCode == KeyCode.RightArrow ? 1 : -1;
                    if (row < SettingsRules.Sliders) Set(row, SettingsRules.Nudge(Get(row), dir));
                    else if (row == SettingsRules.CaptionsRow) AudioSettingsStore.Captions = dir > 0;
                    else focus.Reset(SettingsRules.Rows, row == SettingsRules.ResetRow ? SettingsRules.BackRow : SettingsRules.ResetRow);
                    break;
                case KeyCode.Home: if (row < SettingsRules.Sliders) Set(row, 0f); break;
                case KeyCode.End: if (row < SettingsRules.Sliders) Set(row, 1f); break;
                case KeyCode.Return: case KeyCode.KeypadEnter: case KeyCode.Space: e.Use(); return row;
                case KeyCode.Escape: Close(); break;
                default: return -1;
            }
            e.Use();
            return -1;
        }

        private void SliderRow(int row, float x, float y)
        {
            UiBox track = SettingsRules.Track(row, x, y);
            UiBox rowBox = SettingsRules.Row(row, x, y);
            if (row == focus.Index) Frame(R(rowBox), LowPolyUI.Gold);
            GUI.Label(R(SettingsRules.Label(row, x, y)), SettingsRules.SliderLabels[row], label);

            Event e = Event.current;
            Rect hit = new Rect(track.X - 10, rowBox.Y, track.W + 20, rowBox.H);
            if (e.type == EventType.MouseDown && e.button == 0 && hit.Contains(e.mousePosition))
            {
                dragging = row;
                focus.Reset(SettingsRules.Rows, row);
            }
            if (dragging == row && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
            {
                Set(row, SettingsRules.FromPointer(e.mousePosition.x, track));
                e.Use();
            }
            if (dragging == row && e.rawType == EventType.MouseUp) { dragging = -1; AudioSettingsStore.Save(); }

            float v = Get(row);
            LowPolyUI.Fill(R(track), new Color(0f, 0f, 0f, .55f));
            LowPolyUI.Fill(new Rect(track.X, track.Y, track.W * v, track.H), LowPolyUI.Gold);
            float knob = track.X + track.W * v;
            LowPolyUI.Fill(new Rect(knob - 6, track.Y - 10, 12, track.H + 20), LowPolyUI.Cream);
            GUI.Label(R(SettingsRules.Value(row, x, y)), SettingsRules.Percent(v), value);
        }

        private bool Action(UiBox box, string text, GUIStyle style, int index, int activate)
        {
            Rect r = R(box);
            if (index == focus.Index) Frame(new Rect(r.x - 5, r.y - 5, r.width + 10, r.height + 10), LowPolyUI.Gold);
            bool clicked = LowPolyUI.Button(r, text, style);
            if (clicked) focus.Reset(SettingsRules.Rows, index);
            return clicked || activate == index;
        }

        private static void Frame(Rect r, Color colour)
        {
            LowPolyUI.Fill(new Rect(r.x, r.y, r.width, 3), colour);
            LowPolyUI.Fill(new Rect(r.x, r.yMax - 3, r.width, 3), colour);
            LowPolyUI.Fill(new Rect(r.x, r.y, 3, r.height), colour);
            LowPolyUI.Fill(new Rect(r.xMax - 3, r.y, 3, r.height), colour);
        }
    }
}
