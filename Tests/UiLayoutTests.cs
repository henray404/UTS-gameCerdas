using System;
using SneakHouse;

public static class UiLayoutTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    // itch embed, laptop screens, 1080p, 4:3, 16:10, 21:9, 5:4 and a tiny window.
    private static readonly int[,] Screens =
    {
        { 960, 540 }, { 1280, 720 }, { 1366, 768 }, { 1920, 1080 }, { 1024, 768 },
        { 1280, 800 }, { 2560, 1080 }, { 1280, 1024 }, { 800, 600 }
    };

    public static int Main()
    {
        Hud();
        Notices();
        Focus();
        Captions();
        Settings();
        Console.WriteLine("PASS: " + checks + " UI layout assertions");
        return 0;
    }

    private static void Hud()
    {
        var hud = new HudLayout();
        float worstFull = 0, worstEmpty = 0;
        string report = "";
        for (int s = 0; s < Screens.GetLength(0); s++)
        {
            float sw = Screens[s, 0], sh = Screens[s, 1];
            float scale = UiLayout.Scale(sw, sh), vw = sw / scale, vh = sh / scale;
            Check(vw >= UiLayout.MinVirtualWidth - .5f && vh >= UiLayout.ReferenceHeight - .5f, "Virtual canvas never shrinks");
            float minPx = UiLayout.FontPixels(UiLayout.MinFont, scale);
            Check(sw < 960 || minPx >= 15f, $"Smallest HUD text {minPx:0.0}px at {sw}x{sh}");
            for (int state = 0; state < 16; state++)
            {
                bool stamina = (state & 1) != 0, items = (state & 2) != 0, busy = (state & 4) != 0, caption = (state & 8) != 0;
                for (int selected = 0; selected < hud.Slots.Length; selected++)
                {
                    // Normal two-line measured copy must fit; oversize messages stay in their own lanes.
                    float promptH = busy ? 90 : 46, noticeH = busy ? 84 : 46, captionH = caption ? 80 : 0;
                    hud.Compute(vw, vh, stamina, items, selected, busy ? 640 : 300, promptH, busy ? 700 : 420, noticeH,
                        HudLayout.CaptionWidthFor(vw, items), captionH);
                    string where = $" at {sw}x{sh} state {state} slot {selected}";
                    Check(hud.Prompt.H == promptH && hud.Notice.H == noticeH && hud.Caption.H == captionH, "Wrapped copy fits" + where);
                    Check(hud.Prompt.Y >= vh * .63f, "A pickup prompt leaves the approach visible below the reticle" + where);
                    UiBox notice = hud.Notice;
                    if (caption)
                    {
                        hud.Compute(vw, vh, stamina, items, selected, busy ? 640 : 300, promptH, busy ? 700 : 420, noticeH, 0, 0);
                        Check(hud.Notice.Y == notice.Y, "Caption does not move the notice lane" + where);
                    }
                    hud.Compute(vw, vh, stamina, items, selected, 2400, 240, 2000, 240, caption ? 900 : 0, caption ? 240 : 0);
                    UiBox[] boxes = { hud.Status, hud.Prompt, hud.Notice, hud.Caption, hud.Cans,
                        hud.Slots[0], hud.Slots[1], hud.Slots[2], hud.Slots[3], hud.Crosshair };
                    string[] names = { "status", "prompt", "notice", "caption", "cans", "slot1", "slot2", "slot3", "slot4", "crosshair" };
                    for (int i = 0; i < boxes.Length; i++)
                    {
                        if (boxes[i].IsEmpty) continue;
                        Check(boxes[i].Inside(vw, vh), names[i] + " inside screen " + boxes[i] + where);
                        for (int j = i + 1; j < boxes.Length; j++)
                            Check(!boxes[i].Overlaps(boxes[j]), names[i] + " overlaps " + names[j] + " " + boxes[i] + " " + boxes[j] + where);
                    }
                    for (int i = 0; i < hud.Slots.Length; i++)
                        if (i != selected)
                            Check(hud.Slots[selected].W > hud.Slots[i].W && hud.Slots[selected].Y < hud.Slots[i].Y,
                                "Active slot is larger and raised, not just coloured" + where);
                    Check(hud.Compact == !items, "Empty satchel draws the compact strip");
                    if (caption)
                        Check(hud.Caption.W >= 280 && hud.Caption.XMax <= hud.Strip.X - HudLayout.Margin,
                            "Readable caption width leaves a gutter beside the satchel" + where);
                    if (items) worstFull = Math.Max(worstFull, hud.Coverage);
                    if (!items && !stamina) worstEmpty = Math.Max(worstEmpty, hud.Coverage);
                }
            }
            hud.Compute(vw, vh, true, true, 0, 0, 0, 0, 0, 0, 0);
            report += $" {sw}x{sh}:{hud.Coverage:P1}";
        }
        Check(worstFull <= .085f, $"Persistent HUD covers at most 8.5% with a full satchel and stamina ({worstFull:P1})");
        Check(worstEmpty <= .055f, $"Idle HUD covers at most 5.5% when the satchel is empty ({worstEmpty:P1})");
        Console.WriteLine($"HUD COVERAGE (full satchel + stamina):{report}; worst full {worstFull:P1}, worst empty {worstEmpty:P1}");

        // A label wider than the screen is clamped, and centring never pushes it past a margin.
        UiBox wide = UiLayout.Centered(800, 10, 5000, 40, 1600, 22);
        Check(wide.X == 22 && Math.Abs(wide.XMax - 1578) < .01f, "Overlong label clamps to margins");
        UiBox off = UiLayout.Centered(1590, 10, 300, 40, 1600, 22);
        Check(off.XMax <= 1578.01f, "Off-centre label stays on screen");
        Check(Math.Abs(UiLayout.Scale(960, 540) - .6f) < .001f && UiLayout.Scale(0, 0) == 1f, "Scale guards zero size");
    }

    private static void Notices()
    {
        var q = new NoticeQueue();
        q.Push("Packed Grave Watch (36).", NoticeLevel.Info, 0f);
        Check(q.Text == "Packed Grave Watch (36).", "First notice shows at once");
        q.Push("Packed Grave Watch (36).", NoticeLevel.Info, 1f);
        Check(q.Waiting == 0, "Repeat refreshes instead of queueing");
        q.Advance(3.9f);
        Check(q.Text != null, "Refresh extends the display time");
        q.Advance(4.1f);
        Check(q.Text == null, "Notice expires after ShowSeconds");

        q.Push("Footsteps deeper in the house.", NoticeLevel.Warning, 10f);
        q.Push("Flashlight recharged.", NoticeLevel.Info, 10.2f);
        Check(q.Text == "Footsteps deeper in the house." && q.Waiting == 1, "Lower level waits, no overlap");
        q.Advance(10f + NoticeQueue.MinSeconds + .01f);
        Check(q.Text == "Flashlight recharged.", "Waiting notice cuts the visible one to MinSeconds");

        q.Push("Struck! Sanity 66%", NoticeLevel.Danger, 11.5f);
        Check(q.Text == "Struck! Sanity 66%", "Danger takes over immediately");
        Check(q.Waiting == 1, "Interrupted notice goes back to the queue");
        q.Advance(11.5f + NoticeQueue.MinSeconds + .01f);
        Check(q.Text == "Flashlight recharged.", "Interrupted notice resumes after the danger");

        var stale = new NoticeQueue();
        stale.Push("A", NoticeLevel.Warning, 0f);
        stale.Push("B", NoticeLevel.Tip, 0f);
        stale.Push("C", NoticeLevel.Danger, 0f);
        Check(stale.Text == "C", "Highest level first");
        stale.Advance(NoticeQueue.StaleSeconds + 2f);
        Check(stale.Text == null && stale.Waiting == 0, "Notices that waited too long are dropped, not shown late");

        var full = new NoticeQueue();
        full.Push("visible", NoticeLevel.Danger, 0f);
        for (int i = 0; i < NoticeQueue.Capacity; i++) full.Push("tip" + i, NoticeLevel.Tip, .1f * i);
        full.Push("warn", NoticeLevel.Warning, .5f);
        Check(full.Waiting == NoticeQueue.Capacity, "Queue is bounded");
        full.Push("tip-late", NoticeLevel.Tip, .6f);
        full.Advance(NoticeQueue.MinSeconds + .01f);
        Check(full.Text == "warn", "Full queue drops the least urgent entry, never the warning");
        full.Push(null, NoticeLevel.Danger, 2f);
        full.Push("", NoticeLevel.Danger, 2f);
        Check(full.Text == "warn", "Empty notices are ignored");
        full.Clear();
        Check(full.Text == null && full.Waiting == 0, "Clear empties the channel");

        var upgrade = new NoticeQueue();
        upgrade.Push("x", NoticeLevel.Danger, 0f);
        upgrade.Push("y", NoticeLevel.Tip, 0f);
        upgrade.Push("y", NoticeLevel.Warning, .1f);
        Check(upgrade.Waiting == 1, "A repeated waiting notice is not duplicated");

        // Tips (review P2-7): a tip is not cut short by the next tip, and the caller can see how long it was shown.
        var tips = new NoticeQueue();
        tips.Push("Find relics worth 96.", NoticeLevel.Tip, 0f, 1);
        tips.Push("Mouse to look.", NoticeLevel.Tip, .65f, 128);
        Check(tips.VisibleTag == 1 && tips.ShownFor(.65f) > .64f, "Visible tip reports its tag and time on screen");
        tips.Advance(NoticeQueue.MinSeconds + .01f);
        Check(tips.Text == "Find relics worth 96.", "A tip is not cut to MinSeconds by another tip");
        tips.Advance(NoticeQueue.TipMinSeconds + .01f);
        Check(tips.Text == "Mouse to look." && tips.VisibleTag == 128 && tips.ShownFor(NoticeQueue.TipMinSeconds + .01f) < .01f,
            "The next tip follows after TipMinSeconds");
        tips.Push("Footsteps deeper in the house.", NoticeLevel.Warning, 3f);
        Check(tips.Text == "Footsteps deeper in the house." && tips.VisibleTag == 0, "A warning still takes over a tip at once");
        var cut = new NoticeQueue();
        cut.Push("tip", NoticeLevel.Tip, 0f, 2);
        cut.Push("info", NoticeLevel.Info, .1f);
        Check(cut.Text == "info", "A more urgent notice replaces a tip");
        cut.Advance(.2f);
        Check(cut.Waiting == 1 && cut.VisibleTag == 0, "The interrupted tip waits, it was not shown long enough to count");
        var info = new NoticeQueue();
        info.Push("a", NoticeLevel.Info, 0f);
        info.Push("b", NoticeLevel.Tip, .1f);
        info.Advance(NoticeQueue.MinSeconds + .01f);
        Check(info.Text == "b", "Non-tip notices are still cut to MinSeconds");
        Check(new NoticeQueue().VisibleTag == 0 && new NoticeQueue().ShownFor(5f) == 0f, "Empty channel has no tag");
    }

    private static void Focus()
    {
        var focus = new MenuFocus();
        focus.Reset(5);
        Check(focus.Index == 0, "Primary action has default focus");
        focus.Move(-1);
        Check(focus.Index == 4, "Up from the first item wraps to the last");
        focus.Move(2);
        Check(focus.Index == 1, "Down wraps forward");
        focus.Reset(3, 9);
        Check(focus.Index == 2, "Start index clamps");
        focus.Reset(0);
        focus.Move(1);
        Check(focus.Index == 0, "Empty menu is safe");
    }

    private static void Captions()
    {
        Check(CaptionRules.Direction(0, 0, 0, 10) == "ahead", "Ahead");
        Check(CaptionRules.Direction(0, 10, 0, 0) == "right", "Right");
        Check(CaptionRules.Direction(0, -10, 0, 0) == "left", "Left");
        Check(CaptionRules.Direction(0, 0, 0, -10) == "behind", "Behind");
        Check(CaptionRules.Direction(90, 10, 0, 0) == "ahead", "Yaw rotates the frame");
        Check(CaptionRules.Direction(-170, 0, 0, 10) == "behind", "Angle wraps");
        Check(CaptionRules.Direction(0, 0, 3.5f, 4) == "upstairs" && CaptionRules.Direction(0, 0, -3, 4) == "downstairs", "Floors");
        Check(CaptionRules.Direction(0, .5f, 0, .5f) == "nearby", "Close sounds are nearby");
    }
    private static void Settings()
    {
        // Keyboard: 20 presses cover the slider, the ends clamp, off-grid values snap to the next 5 % mark.
        float v = 0f;
        for (int i = 0; i < 20; i++) v = SettingsRules.Nudge(v, 1);
        Check(Math.Abs(v - 1f) < 1e-5f, "20 Right presses reach 100 %");
        Check(SettingsRules.Nudge(1f, 1) == 1f && SettingsRules.Nudge(0f, -1) == 0f, "Slider ends clamp");
        Check(Math.Abs(SettingsRules.Nudge(.37f, 1) - .4f) < 1e-5f && Math.Abs(SettingsRules.Nudge(.37f, -1) - .3f) < 1e-5f,
            "Off-grid value snaps then steps");
        Check(SettingsRules.Nudge(float.NaN, 1) > 0f && SettingsRules.Nudge(5f, -1) <= 1f, "Bad stored values recover");
        for (int i = 0; i <= 20; i++)
        {
            string label = SettingsRules.Percent(i * SettingsRules.Step);
            Check(label == (i == 0 ? "Off" : (i * 5) + "%"), "Percent label " + i);
            Check(ReferenceEquals(label, SettingsRules.Percent(i * SettingsRules.Step)), "Percent label is cached " + i);
        }
        Check(SettingsRules.Percent(.001f) == "5%" && SettingsRules.Percent(float.NaN) == "Off", "Tiny volume is not shown as Off");
        var track = new UiBox(100, 0, 200, 20);
        Check(SettingsRules.FromPointer(50, track) == 0f && SettingsRules.FromPointer(400, track) == 1f &&
              Math.Abs(SettingsRules.FromPointer(150, track) - .25f) < 1e-5f, "Pointer maps onto the track");

        // Layout: everything inside the card, nothing overlapping, card inside the 1440x900 menu canvas.
        float x = (SettingsRules.CanvasWidth - SettingsRules.PanelWidth) / 2, y = SettingsRules.DefaultTop;
        UiBox panel = SettingsRules.Panel(x, y);
        Check(panel.X >= 0 && panel.XMax <= SettingsRules.CanvasWidth && panel.YMax <= SettingsRules.CanvasHeight, "Card fits the canvas");
        Check(SettingsRules.Panel(98, y).XMax <= SettingsRules.CanvasWidth, "Card fits beside the debug column too");
        var boxes = new System.Collections.Generic.List<UiBox>
        {
            SettingsRules.Title(x, y), SettingsRules.Hint(x, y), SettingsRules.Captions(x, y), SettingsRules.Note(x, y),
            SettingsRules.Reset(x, y), SettingsRules.Back(x, y)
        };
        for (int i = 0; i < SettingsRules.Sliders; i++)
        {
            UiBox row = SettingsRules.Row(i, x, y), label = SettingsRules.Label(i, x, y), bar = SettingsRules.Track(i, x, y), value = SettingsRules.Value(i, x, y);
            Check(!label.Overlaps(bar) && !bar.Overlaps(value) && !label.Overlaps(value), "Slider row parts do not overlap " + i);
            Check(label.X >= row.X && value.XMax <= row.XMax && bar.Y >= row.Y && bar.YMax <= row.YMax, "Slider parts inside the row " + i);
            boxes.Add(row);
        }
        for (int i = 0; i < boxes.Count; i++)
        {
            Check(boxes[i].X >= panel.X && boxes[i].Y >= panel.Y && boxes[i].XMax <= panel.XMax && boxes[i].YMax <= panel.YMax,
                "Settings box inside the card " + boxes[i]);
            for (int j = i + 1; j < boxes.Count; j++)
                Check(!boxes[i].Overlaps(boxes[j]), "Settings boxes do not overlap " + boxes[i] + " " + boxes[j]);
        }
        Check(SettingsRules.SliderLabels.Length == SettingsRules.Sliders && SettingsRules.Rows == SettingsRules.BackRow + 1,
            "Every row is reachable by keyboard");
        // 960x540: the menu canvas scales by min(960/1440, 540/900) = .6; the smallest text stays >= 15 px.
        float scale = Math.Min(960f / SettingsRules.CanvasWidth, 540f / SettingsRules.CanvasHeight);
        Check(SettingsRules.NoteFont * scale >= 15f && SettingsRules.ButtonFont * scale >= 15f && SettingsRules.LabelFont * scale >= 15f,
            "Settings text readable at 960x540");
        Check(panel.YMax * scale <= 540f && panel.XMax * scale <= 960f, "Card fits at 960x540");
    }
}
