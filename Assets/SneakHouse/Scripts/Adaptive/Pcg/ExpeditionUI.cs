using SneakHouse.Pcg;
using UnityEngine;

namespace SneakHouse
{
    // Endless Expedition screens. Live: an edge-anchored HUD laid out by HudLayout (scaled to the real screen,
    // never letter-boxed). Briefing, pause and results: one centred card on the 1440x900 menu canvas, keyboard first
    // (Up/Down/Tab move, Enter/Space activate, primary action focused by default).
    internal sealed class ExpeditionUI
    {
        private readonly GameSession game;
        private GUIStyle title, body, small, line, slot, marker, report, primary, secondary;
        private GUIStyle status, statusRight, prompt, warning, accent, quiet, header, value, number, tip, big;
        private static readonly Color Shade = new Color(.025f, .045f, .07f, .86f);
        private static readonly Color Track = new Color(.29f, .32f, .35f, .75f);
        private readonly GUIContent measure = new GUIContent();
        private readonly HudLayout hud = new HudLayout();
        private readonly MenuFocus focus = new MenuFocus();
        private Vector2 reportScroll;
        private readonly HudText quotaLine = new HudText(), dayLine = new HudText(), lightLine = new HudText(),
            sanityLine = new HudText(), cansLine = new HudText(), shortLine = new HudText(),
            findLine = new HudText(), escapeLine = new HudText(), exitMarkerLine = new HudText();
        private static readonly string[] SlotNumbers = { "1", "2", "3", "4", "5", "6", "7", "8" };
        private GameSession.ScreenState focusScreen = (GameSession.ScreenState)(-1);
        private int activate = -1;
        private bool confirmAbandon;
        private SettingsPanel settings;
        private string riteHeading, riteDoneLine;

        internal ExpeditionUI(GameSession game) { this.game = game; }

        internal void Draw(ModularExpedition run)
        {
            if (title == null) CreateStyles();
            bool live = game.Phase == GameSession.ScreenState.Playing;
            // Leaving the pause card (resume, death, menu) discards a half-open abandon confirmation, the settings card
            // and the pause focus, so the next pause always opens on "Resume".
            if (game.Phase != GameSession.ScreenState.Paused)
            {
                confirmAbandon = false;
                settings?.Close();
                if (focusScreen == GameSession.ScreenState.Paused) focusScreen = (GameSession.ScreenState)(-1);
            }
            Matrix4x4 previous = GUI.matrix;
            try
            {
                GUI.matrix = Matrix4x4.identity;
                if (live)
                {
                    float hudScale = UiLayout.Scale(Screen.width, Screen.height);
                    GUI.matrix = Matrix4x4.Scale(new Vector3(hudScale, hudScale, 1f));
                    Hud(run, Screen.width / hudScale, Screen.height / hudScale);
                }
                else LowPolyUI.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, .55f));
                float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
                GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1440 * scale) / 2,
                    (Screen.height - 900 * scale) / 2, 0), Quaternion.identity, Vector3.one * scale);
                if (!live)
                {
                    if (game.Phase == GameSession.ScreenState.Results && HouseDesk.Draw(game)) { }
                    else Menu(run, run.DebugVisible ? 98 : 360);
                }
                if (game.DebugMode && live) AdaptiveDebugUI.DrawGuardCards(game, line);
                if (run.DebugVisible) Diagnostics(run);
                else reportScroll = Vector2.zero;
            }
            finally { GUI.matrix = previous; }
        }

        private void CreateStyles()
        {
            title = Label(game.titleFont, 44);
            title.normal.textColor = LowPolyUI.Gold;
            big = Label(game.titleFont, 56);
            body = Label(game.bodyFont, 28);
            small = Label(game.bodyFont, 26);
            line = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft, fontSize = 22 };
            slot = Label(game.bodyFont, 27);
            slot.normal.textColor = LowPolyUI.Cream;
            accent = Label(game.bodyFont, 28);
            accent.normal.textColor = LowPolyUI.Gold;
            quiet = Label(game.bodyFont, 26);
            quiet.normal.textColor = LowPolyUI.Muted;
            tip = new GUIStyle(quiet) { fontStyle = FontStyle.Italic };
            header = new GUIStyle(accent) { alignment = TextAnchor.MiddleLeft, fontSize = 26 };
            status = new GUIStyle(slot) { alignment = TextAnchor.MiddleLeft, fontSize = UiLayout.MinFont + 1, wordWrap = false };
            statusRight = new GUIStyle(status) { alignment = TextAnchor.MiddleRight };
            value = new GUIStyle(status) { alignment = TextAnchor.LowerRight, fontSize = UiLayout.MinFont, fontStyle = FontStyle.Bold };
            number = new GUIStyle(status) { alignment = TextAnchor.UpperLeft, fontSize = UiLayout.MinFont };
            prompt = new GUIStyle(slot) { fontSize = 29 };
            warning = new GUIStyle(prompt) { normal = { textColor = LowPolyUI.Red } };
            marker = Label(null, 12);
            marker.fontStyle = FontStyle.Bold;
            report = new GUIStyle(line) { alignment = TextAnchor.UpperLeft };
            primary = LowPolyUI.ButtonStyle(game.titleFont, 28, true);
            secondary = LowPolyUI.ButtonStyle(game.titleFont, 26, false);
        }

        private static GUIStyle Label(Font font, int size) => new GUIStyle(GUI.skin.label)
        {
            font = font, fontSize = size, alignment = TextAnchor.MiddleCenter, wordWrap = true,
            normal = { textColor = LowPolyUI.Ink }
        };

        // ---------- keyboard focus for the card screens ----------

        private void ReadKeys(int count)
        {
            if (focusScreen != game.Phase)
            {
                focusScreen = game.Phase;
                focus.Reset(count);
            }
            else if (focus.Count != count) focus.Reset(count, focus.Index);
            activate = -1;
            Event e = Event.current;
            if (e.type != EventType.KeyDown) return;
            switch (e.keyCode)
            {
                case KeyCode.UpArrow: case KeyCode.LeftArrow: focus.Move(-1); e.Use(); break;
                case KeyCode.DownArrow: case KeyCode.RightArrow: case KeyCode.Tab: focus.Move(e.shift ? -1 : 1); e.Use(); break;
                case KeyCode.Return: case KeyCode.KeypadEnter: case KeyCode.Space: activate = focus.Index; e.Use(); break;
            }
        }

        // A button that also answers Enter when focused; the focused one gets a gold frame (not colour alone).
        private bool Action(Rect rect, string label, GUIStyle style, int index)
        {
            if (index == focus.Index) Frame(new Rect(rect.x - 5, rect.y - 5, rect.width + 10, rect.height + 10), LowPolyUI.Gold, 3);
            bool clicked = LowPolyUI.Button(rect, label, style);
            if (clicked) focus.Reset(focus.Count, index);
            return clicked || activate == index;
        }

        private static void Frame(Rect r, Color colour, float t)
        {
            LowPolyUI.Fill(new Rect(r.x, r.y, r.width, t), colour);
            LowPolyUI.Fill(new Rect(r.x, r.yMax - t, r.width, t), colour);
            LowPolyUI.Fill(new Rect(r.x, r.y, t, r.height), colour);
            LowPolyUI.Fill(new Rect(r.xMax - t, r.y, t, r.height), colour);
        }

        // ---------- briefing / pause / results ----------

        private void Menu(ModularExpedition run, float x)
        {
            if (game.Phase == GameSession.ScreenState.Briefing) Briefing(run, x);
            else if (game.Phase == GameSession.ScreenState.Paused) Pause(run, x);
            else if (game.Phase == GameSession.ScreenState.Results) Results(run, x);
        }

        private void Briefing(ModularExpedition run, float x)
        {
            ReadKeys(2);
            bool ready = run.Layout != null;
            LowPolyUI.Board(new Rect(x, 60, 720, 780));
            GUI.Label(new Rect(x + 28, 84, 664, 60), "Day " + run.Day, title);
            GUI.Label(new Rect(x + 36, 146, 648, 36), "Endless Expedition   ·   Quota " + run.Quota + "   ·   4 slots", accent);
            float y = 200;
            if (ready)
            {
                GUI.Label(new Rect(x + 48, y, 624, 32), run.Day <= 1 ? "TONIGHT: ONE MONSTER" : "TONIGHT", header);
                y += 38;
                int rows = Mathf.Min(4, run.Threats.Count);
                for (int i = 0; i < rows; i++)
                {
                    FieldNote note = ExpeditionFieldNotes.Find(run.Threats[i]);
                    LowPolyUI.Inset(new Rect(x + 44, y, 632, rows == 1 ? 118 : 74));
                    GUI.Label(new Rect(x + 60, y + 4, 600, 32), run.Threats[i], LeftStyle(body));
                    if (note != null)
                    {
                        string detail = rows == 1 ? note.Tell + "\nAvoid it: " + note.Counter : note.Counter;
                        GUI.Label(new Rect(x + 60, y + 36, 600, rows == 1 ? 78 : 34), detail, LeftStyle(quiet));
                    }
                    y += (rows == 1 ? 118 : 74) + 8;
                }
                if (run.Threats.Count > rows)
                {
                    GUI.Label(new Rect(x + 48, y, 624, 30), "+" + (run.Threats.Count - rows) + " more in the Workshop field notes", LeftStyle(quiet));
                    y += 34;
                }
                y += 6;
                if (run.HasRite)
                {
                    GUI.Label(new Rect(x + 48, y, 624, 32), "OPTIONAL RITE   +" + ExpeditionLoop.RiteBonus + " MARKS", header);
                    GUI.Label(new Rect(x + 48, y + 34, 624, 62), run.ObjectiveTitle + ": " + run.ObjectiveHint, LeftStyle(quiet));
                    y += 104;
                }
                GUI.Label(new Rect(x + 48, y, 624, 64), game.PracticeRun
                    ? "Practice run (F3): nothing is recorded, and the next run is your saved day again."
                    : run.Day <= 1
                    ? "Find relics worth " + run.Quota + ", then walk back to the lantern on the porch. Going home short is safe but repeats the day."
                    : "Extract with the quota to reach Day " + (run.Day + 1) + ". Going home short repeats this day; dying restarts at Day 1.",
                    LeftStyle(small));
                if (HouseProgress.Stats.Runs < 3)
                    GUI.Label(new Rect(x + 48, 660, 624, 44),
                        "WASD move  ·  C sneak  ·  F hide  ·  E take  ·  1-4 / wheel slot  ·  G drop  ·  Q can  ·  T light",
                        LeftStyle(line));
            }
            else GUI.Label(new Rect(x + 44, 220, 632, 300), "No playable layout was selected.\n" +
                (string.IsNullOrEmpty(run.ResultReason) ? game.Message : run.ResultReason), body);
            if (AdaptiveDdaController.OverrideMode != DdaOverrideMode.Auto)
                GUI.Label(new Rect(x + 36, 620, 648, 34), AdaptiveDebugUI.DifficultyLabel(run.TargetDifficulty) +
                    "   /   F3 practice: not recorded", warning);
            else if (run.DebugVisible)
                GUI.Label(new Rect(x + 36, 620, 648, 34), AdaptiveDebugUI.DifficultyLabel(run.TargetDifficulty) + "   /   F3 Demo difficulty", small);
            if (Action(new Rect(x + 44, 724, 360, 80), ready ? "Enter the house" : "Reroll", primary, 0))
            {
                if (ready) game.BeginMission();
                else game.Restart();
            }
            if (Action(new Rect(x + 424, 732, 252, 64), "Main Menu", secondary, 1)) game.ShowMainMenu();
        }

        private void Pause(ModularExpedition run, float x)
        {
            if (settings != null && settings.Draw(x, SettingsRules.DefaultTop)) return;
            ReadKeys(confirmAbandon ? 2 : 3);
            LowPolyUI.Board(new Rect(x, 170, 720, 520));
            GUI.Label(new Rect(x + 28, 196, 664, 64), "Paused", title);
            GUI.Label(new Rect(x + 36, 262, 648, 40), "Day " + run.Day + "   ·   Carried " + run.CarriedValue + " of " + run.Quota, accent);
            if (run.HasRite)
                GUI.Label(new Rect(x + 44, 310, 632, 70), (run.RiteDone ? "Rite complete" : run.ObjectiveTitle + ": " + run.ObjectiveHint), quiet);
            if (!confirmAbandon)
            {
                GUI.Label(new Rect(x + 44, 390, 632, 40), "Esc resumes.", quiet);
                if (Action(new Rect(x + 44, 440, 632, 76), "Resume", primary, 0)) game.TogglePause();
                if (Action(new Rect(x + 44, 530, 632, 58), "Settings", secondary, 1))
                {
                    if (settings == null) settings = new SettingsPanel(game.titleFont, game.bodyFont);
                    settings.Open();
                }
                if (Action(new Rect(x + 44, 604, 632, 58), "Abandon expedition", secondary, 2))
                {
                    confirmAbandon = true;
                    focus.Reset(2);
                }
                return;
            }
            GUI.Label(new Rect(x + 44, 386, 632, 76),
                "Abandoning counts as a death: no marks, and the expedition starts over at Day 1.", warning);
            if (Action(new Rect(x + 44, 470, 632, 80), "Keep playing", primary, 0)) { confirmAbandon = false; game.TogglePause(); }
            if (Action(new Rect(x + 44, 570, 632, 62), "Abandon and return to menu", secondary, 1)) game.ShowMainMenu();
        }

        private void Results(ModularExpedition run, float x)
        {
            ReadKeys(3);
            ExpeditionStats.Entry entry = HouseProgress.LastEntry;
            ExpeditionStats stats = HouseProgress.Stats;
            RunOutcome outcome = run.Outcome;
            bool practice = game.PracticeRun;
            int next = practice ? stats.ContinueDay : ExpeditionLoop.NextDay(run.Day, outcome);
            LowPolyUI.Board(new Rect(x, 40, 720, 820));
            string heading = outcome == RunOutcome.Extracted ? "Day " + run.Day + " cleared"
                : outcome == RunOutcome.Retreated ? "You went home early"
                : outcome == RunOutcome.Abandoned ? "Expedition abandoned"
                : run.WasCaught ? "Caught on Day " + run.Day : "Lost on Day " + run.Day;
            GUI.Label(new Rect(x + 28, 62, 664, 62), heading, title);
            string consequence = practice ? "Practice (F3): nothing recorded. Day " + next + " is next."
                : outcome == RunOutcome.Extracted ? "Day " + next + " is next."
                : outcome == RunOutcome.Retreated ? "Day " + next + " again, in the same house. No marks."
                : "The expedition starts over at Day 1.";
            GUI.Label(new Rect(x + 36, 126, 648, 36), consequence, accent);
            GUI.Label(new Rect(x + 48, 164, 624, 40), run.ResultReason, quiet);

            LowPolyUI.Inset(new Rect(x + 44, 214, 632, 140));
            GUI.Label(new Rect(x + 60, 222, 600, 30), "HAUL", header);
            GUI.Label(new Rect(x + 60, 252, 600, 66), run.CarriedValue + "  /  " + run.Quota, big);
            GUI.Label(new Rect(x + 60, 318, 600, 30), !run.HasRite ? "No rite on Day 1"
                : run.RiteDone ? "Rite complete" + (outcome == RunOutcome.Extracted && !practice ? "  +" + ExpeditionLoop.RiteBonus + " marks" : "")
                : "Rite skipped", quiet);

            int marks = entry != null ? entry.Marks : HouseProgress.LastReward;
            GUI.Label(new Rect(x + 44, 366, 632, 40), "+" + marks + " marks      Balance " + HouseProgress.Credits, accent);
            float badgeX = x + 44;
            if (entry != null && entry.NewBestDay) { Badge(new Rect(badgeX, 414, 300, 34), "NEW BEST DAY"); badgeX += 316; }
            if (entry != null && entry.NewBestHaul) Badge(new Rect(badgeX, 414, 300, 34), "NEW BEST HAUL");
            GUI.Label(new Rect(x + 44, 456, 632, 34), "Best day " + stats.BestDay + "   ·   Best haul " + stats.BestHaul +
                "   ·   " + stats.Extractions + " of " + stats.Runs + " runs extracted", quiet);

            LowPolyUI.Inset(new Rect(x + 44, 500, 632, 186));
            GUI.Label(new Rect(x + 60, 506, 600, 30), AdaptiveDebugUI.ResultsTitle(game.ActiveDifficulty.D), header);
            string adaptSummary = string.IsNullOrEmpty(AdaptiveDdaController.LastAdaptationSummary)
                ? "Baseline expedition parameters active." : AdaptiveDdaController.LastAdaptationSummary;
            GUI.Label(new Rect(x + 60, 538, 600, 142), adaptSummary, report);

            string again = practice ? "Back to Day " + next
                : outcome == RunOutcome.Extracted ? "Next: Day " + next
                : outcome == RunOutcome.Retreated ? "Retry Day " + next : "New expedition";
            if (Action(new Rect(x + 44, 708, 632, 76), again, primary, 0)) game.Restart();
            if (Action(new Rect(x + 44, 796, 304, 54), "Workshop", secondary, 1)) HouseDesk.Open();
            if (Action(new Rect(x + 372, 796, 304, 54), "Main Menu", secondary, 2)) game.ShowMainMenu();
        }

        private void Badge(Rect rect, string label)
        {
            LowPolyUI.Fill(rect, LowPolyUI.Blood);
            GUI.Label(rect, label, slot);
        }

        // Per instance: the keys are this UI's own styles, which die with the scene (a static map grew every load).
        private readonly System.Collections.Generic.Dictionary<GUIStyle, GUIStyle> lefts =
            new System.Collections.Generic.Dictionary<GUIStyle, GUIStyle>();
        private GUIStyle LeftStyle(GUIStyle style)
        {
            if (!lefts.TryGetValue(style, out GUIStyle left))
                lefts[style] = left = new GUIStyle(style) { alignment = TextAnchor.UpperLeft };
            return left;
        }

        // ---------- live HUD ----------

        private void Hud(ModularExpedition run, float width, float height)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool canExtract = run.CanExtract, atExit = run.AtExit;
            PlayerStamina stamina = game.player.Stamina;
            bool tired = stamina != null && stamina.Normalized < 1f;

            // Goal card, always on: what to do right now. The optional rite rides underneath when the day has one.
            // Measured first so the layout can reserve its height.
            float objectiveWidth = HudLayout.ObjectiveWidthFor(width), inner = objectiveWidth - 28;
            // The head carries the number; the body explains it, unless the rite needs the room.
            string goalHead = canExtract
                ? escapeLine.Get(ExitMeters(run), n => "Get out  ·  porch " + n + " m")
                : findLine.Get(Mathf.Max(0, run.Quota - run.CarriedValue), n => "Find relics  ·  " + n + " to go");
            string goalBody = canExtract ? GoalEscapeBody : GoalFindBody;
            string riteHead = null, riteText = null;
            if (run.HasRite)
            {
                if (riteHeading == null)
                {
                    riteHeading = "Optional rite  ·  " + run.ObjectiveTitle;
                    riteDoneLine = run.ObjectiveTitle + " complete  +" + ExpeditionLoop.RiteBonus + " marks";
                }
                riteHead = run.RiteDone ? riteDoneLine : riteHeading;
                riteText = run.RiteDone ? null : run.ObjectiveHint;
            }
            measure.text = riteHead == null ? goalBody : riteText;
            float goalHeight = riteHead == null ? quiet.CalcHeight(measure, inner) : 0;
            float riteTextHeight = riteText == null ? 0 : quiet.CalcHeight(measure, inner);
            float objectiveHeight = 36 + (riteHead == null ? goalHeight + 6 : 30 + riteTextHeight + 2);

            // Contextual prompt under the crosshair.
            GUIStyle promptStyle = prompt;
            string hint = ContextPrompt(run, atExit, canExtract, ref promptStyle);
            float promptW = 0, promptH = 0;
            if (hint != null) Measure(hint, promptStyle, HudLayout.PromptMaxWidth, out promptW, out promptH);

            // The single notification line, styled by urgency.
            string notice = game.HasNotification ? game.Message : null;
            GUIStyle noticeStyle = game.MessageLevel == NoticeLevel.Danger ? warning
                : game.MessageLevel == NoticeLevel.Warning ? accent : game.MessageLevel == NoticeLevel.Tip ? tip : slot;
            float noticeW = 0, noticeH = 0;
            if (notice != null) Measure(notice, noticeStyle, HudLayout.NoticeMaxWidth, out noticeW, out noticeH);

            string caption = game.CaptionText;
            GUIStyle captionStyle = game.CaptionIsWarning ? warning : quiet;
            float captionW = 0, captionH = 0;
            if (caption != null) Measure(caption, captionStyle, 420, out captionW, out captionH);

            bool anyItem = run.CarriedValue > 0;
            for (int i = 0; i < run.Slots.Count && !anyItem; i++) anyItem = run.Slots[i] != null;
            hud.Compute(width, height, tired, objectiveHeight, anyItem, run.SelectedSlot,
                promptW, promptH, noticeW, noticeH, captionW, captionH);

            StatusPanel(run, stamina, tired, canExtract);
            {
                Rect box = R(hud.Objective);
                LowPolyUI.Fill(box, Shade);
                GUI.Label(new Rect(box.x + 14, box.y + 2, box.width - 28, 34), goalHead, header);
                if (riteHead == null)
                    GUI.Label(new Rect(box.x + 14, box.y + 36, box.width - 28, box.yMax - box.y - 38), goalBody, LeftStyle(quiet));
                else
                {
                    GUI.Label(new Rect(box.x + 14, box.y + 36, box.width - 28, 30), riteHead, LeftStyle(quiet));
                    if (riteText != null)
                        GUI.Label(new Rect(box.x + 14, box.y + 66, box.width - 28, box.yMax - box.y - 66), riteText, LeftStyle(quiet));
                }
            }
            if (canExtract) ExitMarker(run, width, height);
            if (hint != null) Banner(hud.Prompt, hint, promptStyle);
            if (notice != null) Banner(hud.Notice, notice, noticeStyle);
            if (caption != null) Banner(hud.Caption, caption, captionStyle);
            Slots(run);
        }

        private const string GoalFindBody = "[E] takes a relic. With the quota, walk back to the porch lantern.";
        private const string GoalEscapeBody = "Quota met. Press E at the porch lantern to extract, or take more for bonus marks.";

        private int ExitMeters(ModularExpedition run) => run.Layout == null ? 0
            : Mathf.RoundToInt(Vector3.Distance(game.player.transform.position, run.Layout.Exit));

        // Once the quota is met, a badge points at the porch lantern: on screen when visible, at the edge otherwise.
        private void ExitMarker(ModularExpedition run, float width, float height)
        {
            Camera view = Camera.main;
            if (view == null || run.Layout == null || run.AtExit) return;
            float scale = Screen.width / Mathf.Max(1f, width);
            Vector3 point = view.WorldToScreenPoint(run.Layout.Exit + Vector3.up * 1.6f);
            bool behind = point.z <= 0;
            float x = point.x / scale, y = (Screen.height - point.y) / scale;
            if (behind) { x = width - x; y = height - y; }
            const float halfW = 120, halfH = 22;
            Vector2 centre = new Vector2(width * .5f, height * .5f);
            Vector2 at = new Vector2(x, y);
            bool visible = !behind && x >= halfW && x <= width - halfW && y >= halfH && y <= height - halfH;
            if (!visible)
            {
                Vector2 direction = at - centre;
                if (direction.sqrMagnitude < .001f) direction = Vector2.up;
                float reach = Mathf.Min((width * .5f - halfW - 16) / Mathf.Max(.001f, Mathf.Abs(direction.x)),
                    (height * .5f - halfH - 16) / Mathf.Max(.001f, Mathf.Abs(direction.y)));
                at = centre + direction * reach;
            }
            Rect badge = new Rect(at.x - halfW, at.y - halfH, halfW * 2, halfH * 2);
            // Stay clear of the status panel and goal card in the top corners.
            Rect status = R(hud.Status), goal = R(hud.Objective);
            if (badge.Overlaps(status) || badge.Overlaps(goal)) badge.y = Mathf.Max(status.yMax, goal.yMax) + 8;
            LowPolyUI.Fill(badge, Shade);
            Frame(badge, LowPolyUI.Green, 2);
            GUI.Label(badge, exitMarkerLine.Get(ExitMeters(run), n => "Porch lantern  " + n + " m"), slot);
        }

        private string ContextPrompt(ModularExpedition run, bool atExit, bool canExtract, ref GUIStyle style)
        {
            PlayerHiding hiding = game.player.Hiding;
            if (hiding.IsHidden)
            {
                if (hiding.Compromised) style = warning;
                return hiding.Compromised ? "Spotted!  [F] Leave" : "Hidden   [F] Leave";
            }
            if (game.WantsCursor) return "Click to look around";
            if (atExit)
            {
                if (canExtract) return "[E] Extract";
                int shortfall = run.Quota - run.CarriedValue;
                style = run.ConfirmingExit || run.CarriedValue > 0 ? warning : prompt;
                if (run.ConfirmingExit) return run.CarriedValue == 0 ? "[E] Confirm: go home empty-handed" : "[E] Confirm: go home short";
                return run.CarriedValue == 0 ? "Find relics inside.   [E] Go home"
                    : shortLine.Get(shortfall, n => "Quota short by " + n + "\n[E] Go home and repeat this day");
            }
            string hint = run.ActionPrompt;
            if (hint == null)
            {
                ModularPickup item = run.NearestPickup;
                if (item != null) hint = run.PromptFor(item);
            }
            if (hiding.NearestSpot != null) hint = hint == null ? "[F] Hide" : hint + "     [F] Hide";
            return hint;
        }

        private void StatusPanel(ModularExpedition run, PlayerStamina stamina, bool tired, bool canExtract)
        {
            Rect box = R(hud.Status);
            LowPolyUI.Fill(box, Shade);
            float x = box.x + 16, w = box.width - 32;
            GUI.Label(new Rect(x, box.y + 6, w, 34), dayLine.Get(run.Day, d => "Day " + d), status);
            GUI.Label(new Rect(x, box.y + 6, w, 34), quotaLine.Get(run.CarriedValue, run.Quota, 0, (c, q, _) => "Quota  " + c + " / " + q), statusRight);
            Meter(new Rect(x, box.y + 42, w, 6), run.CarriedValue / (float)Mathf.Max(1, run.Quota), canExtract ? LowPolyUI.Green : LowPolyUI.Gold);
            float half = (w - 16) / 2;
            int light = HudText.Percent(run.Charge), sanity = HudText.Percent(run.Sanity);
            GUI.Label(new Rect(x, box.y + 52, half, 30), lightLine.Get(light, n => "Light " + n + "%"), Tone(status, light < 20));
            GUI.Label(new Rect(x + half + 16, box.y + 52, half, 30), sanityLine.Get(sanity, n => "Sanity " + n + "%"), Tone(status, sanity < 35));
            Meter(new Rect(x, box.y + 84, half, 5), run.Charge, light < 20 ? LowPolyUI.Red : LowPolyUI.Cream);
            Meter(new Rect(x + half + 16, box.y + 84, half, 5), run.Sanity, sanity < 35 ? LowPolyUI.Red : LowPolyUI.Cream);
            if (tired)
            {
                GUI.Label(new Rect(x, box.y + 96, 150, 30), stamina.Exhausted ? "Winded" : "Stamina", status);
                Meter(new Rect(x + 150, box.y + 110, w - 150, 6), stamina.Normalized, stamina.Exhausted ? LowPolyUI.Red : LowPolyUI.Gold);
            }
        }

        private GUIStyle Tone(GUIStyle style, bool low)
        {
            if (!low) return style;
            if (lowStatus == null) lowStatus = new GUIStyle(style) { normal = { textColor = LowPolyUI.Red } };
            return lowStatus;
        }
        private GUIStyle lowStatus;

        private static void Meter(Rect rect, float fraction, Color colour)
        {
            LowPolyUI.Fill(rect, Track);
            LowPolyUI.Fill(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fraction), rect.height), colour);
        }

        // Four icon slots: number = hotkey, value in the corner, no item names. The active slot is raised,
        // larger and framed, so it reads without colour. An empty satchel draws a compact strip.
        private void Slots(ModularExpedition run)
        {
            for (int i = 0; i < run.Slots.Count && i < hud.Slots.Length; i++)
            {
                ModularPickup item = run.Slots[i];
                bool selected = i == run.SelectedSlot;
                Rect box = R(hud.Slots[i]);
                LowPolyUI.Fill(box, Shade);
                LowPolyUI.Inset(box);
                if (selected) Frame(box, LowPolyUI.Gold, 3);
                GUI.Label(new Rect(box.x + 7, box.y + 3, 30, 30), i < SlotNumbers.Length ? SlotNumbers[i] : "?", selected ? number : Dim(number));
                if (item == null) continue;
                float pad = hud.Compact ? 8 : 12;
                GUI.DrawTexture(new Rect(box.x + pad, box.y + pad, box.width - 2 * pad, box.height - 2 * pad - 8),
                    LowPolyUI.RelicIcon(item.Kind), ScaleMode.ScaleToFit);
                GUI.Label(new Rect(box.x + 4, box.y + 4, box.width - 9, box.height - 6), item.ValueText, value);
            }
            Rect cans = R(hud.Cans);
            LowPolyUI.Fill(cans, Shade);
            LowPolyUI.Inset(cans);
            GUI.DrawTexture(new Rect(cans.x + 10, cans.y + 10, cans.width - 20, cans.height - 26), LowPolyUI.RelicIcon(EstatePickup.Can), ScaleMode.ScaleToFit);
            GUI.Label(new Rect(cans.x + 7, cans.y + 3, 30, 30), "Q", Dim(number));
            GUI.Label(new Rect(cans.x + 4, cans.y + 4, cans.width - 9, cans.height - 6),
                cansLine.Get(game.player.Distractions.Remaining, n => "×" + n), value);
        }

        private GUIStyle Dim(GUIStyle style)
        {
            if (dimNumber == null) dimNumber = new GUIStyle(style) { normal = { textColor = LowPolyUI.Muted }, fontStyle = FontStyle.Normal };
            return dimNumber;
        }
        private GUIStyle dimNumber;

        private void Measure(string text, GUIStyle style, float maxWidth, out float width, out float height)
        {
            measure.text = text;
            width = Mathf.Min(maxWidth, style.CalcSize(measure).x + 40);
            height = style.CalcHeight(measure, width - 32) + 16;
        }

        private void Banner(UiBox area, string text, GUIStyle style)
        {
            Rect box = R(area);
            LowPolyUI.Fill(box, Shade);
            measure.text = text;
            GUI.Label(new Rect(box.x + 16, box.y, box.width - 32, box.height), measure, style);
        }

        private static Rect R(UiBox b) => new Rect(b.X, b.Y, b.W, b.H);

        private void Diagnostics(ModularExpedition run)
        {
            var panel = new Rect(852, 22, 566, 704);
            LowPolyUI.Board(panel);
            GUI.Label(new Rect(866, 32, 538, 42), "LAYOUT DIAGNOSTICS", body);
            var layout = run.Layout;
            float y = 86;
            if (layout != null)
            {
                var metrics = layout.Metrics;
                GUI.Label(new Rect(872, y, 526, 25), $"Seed {layout.View.GeneratedSeed}    Score {layout.Score:F3} / Day D {run.TargetDifficulty:F3}", line);
                GUI.Label(new Rect(872, y + 26, 526, 25), $"L route {metrics.RouteLength:F1} m    C/LOS {metrics.PatrolCoverage:P0}", line);
                GUI.Label(new Rect(872, y + 52, 526, 25), $"H hiding {metrics.NearbyHidingSpots}    T patrol gap {metrics.ClosestPatrolDistance:F1} m", line);
                GUI.Label(new Rect(872, y + 78, 526, 25), $"Loot near hiding: {metrics.LootCandidatesWithNearbyHidingSpotCount}/{metrics.LootCandidateCount}    Route out of LOS: {(metrics.HasRouteSampleOutsidePatrolLineOfSight ? "yes" : "no")}", line);
                LowPolyUI.Inset(new Rect(868, 192, 534, 278));
                if (Event.current.type == EventType.Repaint) Map(run, new Rect(880, 200, 510, 262));
                GUI.Label(new Rect(868, 474, 534, 26), "X Exit    S Spawn    P Patrol    A Upper archive    · Door", small);
                y = 505;
            }
            else
            {
                GUI.Label(new Rect(872, y, 526, 34), $"No layout selected  /  D {run.TargetDifficulty:F3}", line);
                y += 40;
            }
            string wave = run.NextSpawnAt is float due ? MissionFlowUI.FormatTime(Mathf.Max(0, due - game.Elapsed)) : "none";
            GUI.Label(new Rect(872, y, 526, 25), $"Enemies {run.ActiveEnemies}   Next: {wave}   Time: {MissionFlowUI.FormatTime(game.Elapsed)}", line);
            GUI.Label(new Rect(872, y + 25, 526, 22), string.IsNullOrEmpty(run.SpawnLog) ? run.SpawnStatus : run.SpawnLog, line);
            PlayerProfile pp = TelemetryLog.CurrentProfile;
            GUI.Label(new Rect(872, y + 48, 526, 24),
                $"DDA D={game.ActiveDifficulty.D:F2} S={AdaptiveDdaController.CurrentSkill:F2} P(fail)={(AdaptiveDdaController.LastFailProbability >= 0f ? AdaptiveDdaController.LastFailProbability.ToString("F2") : "n/a")} | Style {pp.LongTerm.DominantName()} ({pp.Confidence:P0})", line);
            y += 74;
            var viewport = new Rect(872, y, 526, panel.yMax - y - 14);
            string text = DdaPanelText(run);
            float height = Mathf.Max(viewport.height, report.CalcHeight(new GUIContent(text), 496));
            reportScroll = GUI.BeginScrollView(viewport, reportScroll, new Rect(0, 0, 496, height));
            GUI.Label(new Rect(0, 0, 496, height), text, report);
            GUI.EndScrollView();
        }

        // F2: DDA input -> D before/after -> next-run parameters, above the run report. Rebuilt only when either changes.
        private string ddaPanelCache, ddaPanelStatus, ddaPanelReport;
        private string DdaPanelText(ModularExpedition run)
        {
            string status = AdaptiveDebugUI.DdaStatusText(game) ?? string.Empty;
            string report = run.Report ?? string.Empty;
            if (ddaPanelCache == null || status != ddaPanelStatus || !ReferenceEquals(report, ddaPanelReport))
            {
                ddaPanelStatus = status; ddaPanelReport = report;
                ddaPanelCache = status.Length == 0 ? report : status + "\n\n" + report;
            }
            return ddaPanelCache;
        }

        private void Map(ModularExpedition run, Rect area)
        {
            var layout = run.Layout;
            var view = layout.View;
            Rect bounds = view.Footprint;
            float size = Mathf.Min(area.width / bounds.width, area.height / bounds.height);
            float originX = area.center.x - bounds.center.x * size;
            float originY = area.center.y + bounds.center.y * size;
            Vector2 ScreenPoint(float x, float z) => new Vector2(originX + x * size, originY - z * size);
            Vector3 exit = view.transform.InverseTransformPoint(layout.Exit);
            Vector2 porch = ScreenPoint(exit.x, exit.z);
            Room(porch, Vector2.one * (ModularGridView.CellSize * size), LowPolyUI.Green);
            for (int i = 0; i < view.Cells.Count; i++)
            {
                Rect room = view.RoomRect(i);
                Room(ScreenPoint(room.center.x, room.center.y), room.size * size,
                    i == 0 ? LowPolyUI.Gold : LowPolyUI.Muted);
            }
            for (int i = 0; i < view.Cells.Count; i++)
                for (int d = 0; d < (i == 0 ? 3 : 2); d++)
                {
                    var door = view.Door(i, d);
                    if (door.Width == 0f) continue;
                    Vector2 p = ScreenPoint(door.Center.x, door.Center.z);
                    float span = door.Width * size - (door.Continuous ? 2f : 0f);
                    LowPolyUI.Fill(d == 1 ? new Rect(p.x - 2, p.y - span / 2, 4, span) :
                        new Rect(p.x - span / 2, p.y - 2, span, 4),
                        door.Continuous ? LowPolyUI.Muted : LowPolyUI.Cream);
                }
            void Wing(float width, float start, float end)
            {
                Rect section = ModularAnnex.Project(view.Annex, Rect.MinMaxRect(-width / 2, start, width / 2, end));
                Room(ScreenPoint(section.center.x, section.center.y), section.size * size, LowPolyUI.Gold);
            }
            Wing(ModularAnnex.StairWidth, 0, ModularAnnex.StairEnd);
            Wing(ModularAnnex.BalconyWidth, ModularAnnex.StairEnd, ModularAnnex.BalconyEnd);
            Wing(ModularAnnex.CorridorWidth, ModularAnnex.BalconyEnd, ModularAnnex.CorridorEnd);
            Wing(ModularAnnex.RoomWidth, ModularAnnex.CorridorEnd, ModularAnnex.RoomEnd);
            Vector3 archive = view.transform.InverseTransformPoint(view.Annex.TransformPoint(ModularAnnex.RoomCenter));
            Mark(ScreenPoint(archive.x, archive.z), "A");
            Mark(porch, "X");
            foreach (var point in layout.Placements)
            {
                string label = point.Kind == GridSpawnKind.Enemy ? "S" : point.Kind == GridSpawnKind.Patrol ? "P" : null;
                if (label == null) continue;
                Vector3 local = view.transform.InverseTransformPoint(point.Position);
                Mark(ScreenPoint(local.x, local.z), label);
            }
        }

        private static void Room(Vector2 center, Vector2 size, Color color) =>
            LowPolyUI.Fill(new Rect(center - size * .5f + Vector2.one, size - Vector2.one * 2f), color);

        private void Mark(Vector2 center, string text)
        {
            var rect = new Rect(center.x - 7, center.y - 8, 14, 16);
            LowPolyUI.Fill(rect, Shade);
            GUI.Label(rect, text, marker);
        }
    }
}
