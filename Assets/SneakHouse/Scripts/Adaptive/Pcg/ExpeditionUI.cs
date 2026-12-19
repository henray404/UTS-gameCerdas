using SneakHouse.Pcg;
using UnityEngine;

namespace SneakHouse
{
    // Journal pages use the menu canvas. Live panels use the real screen edges, not letterbox edges.
    internal sealed class ExpeditionUI
    {
        private readonly GameSession game;
        private GUIStyle title, body, small, line, marker, report, primary, secondary, big;
        private GUIStyle status, statusRight, lowStatus, goal, prompt, warning, alert, caption, captionWarning, value, number;
        private static readonly Color Shade = new Color(.067f, .057f, .051f, .93f);
        private static readonly Color Track = new Color(.35f, .29f, .24f, .78f);
        private static readonly Color Rule = new Color(.63f, .48f, .30f, .58f);
        private const float PageWidth = 720, Inset = 40, TextWidth = PageWidth - 2 * Inset;
        private const string Controls = "WASD Move  ·  Mouse Look  ·  Shift Sprint\n" +
            "C Sneak  ·  F Hide  ·  E Interact  ·  T Lamp\n" +
            "1-4 / Wheel Select  ·  G Drop  ·  Q Decoy";
        private readonly GUIContent measure = new GUIContent();
        private readonly HudLayout hud = new HudLayout();
        private readonly MenuFocus focus = new MenuFocus();
        private Vector2 reportScroll, difficultyScroll;
        private readonly HudText quotaLine = new HudText(), dayLine = new HudText(), lightLine = new HudText(),
            sanityLine = new HudText(), cansLine = new HudText(), shortLine = new HudText(),
            exitMarkerLine = new HudText();
        private static readonly string[] SlotNumbers = { "1", "2", "3", "4" };
        private GameSession.ScreenState focusScreen = (GameSession.ScreenState)(-1);
        private int activate = -1;
        private bool confirmAbandon, fieldNotes, difficultyDetails;
        private SettingsPanel settings;
        private string lastInteraction, interactionWithHide, threats;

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
                    if (game.Phase == GameSession.ScreenState.Results && HouseDesk.Draw(game)) return;
                    Menu(run, run.DebugVisible ? 98 : (1440 - PageWidth) / 2);
                }
                if (game.DebugMode && live) AdaptiveDebugUI.DrawGuardCards(game, line);
                if (run.DebugVisible) Diagnostics(run);
                else reportScroll = Vector2.zero;
            }
            finally { GUI.matrix = previous; }
        }

        private void CreateStyles()
        {
            title = Label(game.titleFont, 54, LowPolyUI.Gold);
            big = Label(game.titleFont, 48, LowPolyUI.Cream);
            body = Label(game.bodyFont, 29, LowPolyUI.Cream);
            small = Label(game.bodyFont, UiLayout.MinFont, LowPolyUI.Muted);
            line = new GUIStyle(small) { fontSize = 22 };
            status = new GUIStyle(small) { wordWrap = false };
            statusRight = new GUIStyle(status) { alignment = TextAnchor.MiddleRight, normal = { textColor = LowPolyUI.Cream } };
            lowStatus = new GUIStyle(status) { normal = { textColor = LowPolyUI.Red } };
            goal = Label(game.titleFont, 32, LowPolyUI.Gold);
            value = new GUIStyle(statusRight) { alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold };
            number = new GUIStyle(status) { alignment = TextAnchor.UpperLeft };
            prompt = Label(game.bodyFont, 29, LowPolyUI.Cream, TextAnchor.MiddleCenter);
            prompt.clipping = TextClipping.Clip;
            warning = new GUIStyle(prompt) { normal = { textColor = LowPolyUI.Red } };
            alert = new GUIStyle(prompt) { normal = { textColor = LowPolyUI.Gold } };
            caption = Label(game.bodyFont, 28, LowPolyUI.Cream);
            caption.clipping = TextClipping.Clip;
            captionWarning = new GUIStyle(caption) { fontStyle = FontStyle.Bold, normal = { textColor = LowPolyUI.Red } };
            marker = Label(null, 12, LowPolyUI.Cream, TextAnchor.MiddleCenter);
            marker.fontStyle = FontStyle.Bold;
            report = new GUIStyle(line) { alignment = TextAnchor.UpperLeft };
            primary = LowPolyUI.ButtonStyle(game.titleFont, 30, true);
            secondary = LowPolyUI.ButtonStyle(game.titleFont, UiLayout.MinFont, false);
        }

        private static GUIStyle Label(Font font, int size, Color colour, TextAnchor anchor = TextAnchor.MiddleLeft) =>
            new GUIStyle(GUI.skin.label)
            {
                font = font, fontSize = size, alignment = anchor, wordWrap = true, padding = new RectOffset(),
                normal = { textColor = colour }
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

        private static bool BackPressed()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown || e.keyCode != KeyCode.Escape) return false;
            e.Use();
            return true;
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

        private void Journal(Rect page, string folio, string heading)
        {
            LowPolyUI.Board(page);
            GUI.Label(new Rect(page.x + Inset, page.y + 28, TextWidth, 36), folio, small);
            GUI.Label(new Rect(page.x + Inset, page.y + 68, TextWidth, 66), heading, title);
            RuleAt(page, 148);
        }

        private static void RuleAt(Rect page, float y) =>
            LowPolyUI.Fill(new Rect(page.x + Inset, page.y + y, TextWidth, 2), Rule);

        private void Briefing(ModularExpedition run, float x)
        {
            bool ready = run.Layout != null;
            if (fieldNotes && ready)
            {
                FieldNotes(run, x);
                return;
            }

            ReadKeys(ready ? 3 : 2);
            var page = new Rect(x, 176, PageWidth, 548);
            x += Inset;
            float y = page.y;
            Journal(page, game.PracticeRun ? $"Practice  ·  Day {run.Day}" : $"Endless expedition  /  Day {run.Day}", "Before nightfall");
            if (ready)
            {
                GUI.Label(new Rect(x, y + 175, TextWidth, 62), $"Collect relics worth {run.Quota}.", big);
                GUI.Label(new Rect(x, y + 243, TextWidth, 70), game.PracticeRun
                    ? "Return to the lantern. No rewards or progress in practice."
                    : "Return to the porch lantern. Leave short and the day repeats.", body);
                if (run.Threats.Count > 0)
                    GUI.Label(new Rect(x, y + 324, TextWidth, 34), "First inside: " + run.Threats[0], small);
                GUI.Label(new Rect(x, y + 363, TextWidth, 34), "WASD Move   ·   Mouse Look   ·   E Interact", small);
            }
            else
            {
                GUI.Label(new Rect(x, y + 175, TextWidth, 62), "No route into the house", big);
                GUI.Label(new Rect(x, y + 243, TextWidth, 124),
                    string.IsNullOrEmpty(run.ResultReason) ? game.Message : run.ResultReason, body);
            }

            if (Action(new Rect(x, y + 412, 268, 65), ready ? "Enter the house" : "Reroll", primary, 0))
            {
                if (ready) game.BeginMission();
                else game.Restart();
                return;
            }
            if (ready && Action(new Rect(x + 286, y + 416, 168, 57), "Field notes", secondary, 1))
            {
                fieldNotes = true;
                focus.Reset(2);
                return;
            }
            if (Action(new Rect(x + 472, y + 416, 168, 57), "Main menu", secondary, ready ? 2 : 1))
            {
                game.ShowMainMenu();
                return;
            }
            GUI.Label(new Rect(x, y + 486, TextWidth, 36), ready ? "F2 Diagnostics   ·   F3 Practice difficulty" : "F2 Layout diagnostics", small);
        }

        private void FieldNotes(ModularExpedition run, float x)
        {
            ReadKeys(2);
            var page = new Rect(x, 94, PageWidth, 712);
            x += Inset;
            float y = page.y;
            Journal(page, $"Briefing  /  Day {run.Day}", "Field notes");
            if (run.Threats.Count > 0)
            {
                threats ??= string.Join(", ", run.Threats);
                GUI.Label(new Rect(x, y + 163, TextWidth, 60), threats, body);
                FieldNote first = ExpeditionFieldNotes.Find(run.Threats[0]);
                if (first != null) GUI.Label(new Rect(x, y + 225, TextWidth, 66), first.Counter, small);
            }
            if (run.HasRite)
            {
                GUI.Label(new Rect(x, y + 302, TextWidth, 40), RiteTitle(run), body);
                GUI.Label(new Rect(x, y + 344, TextWidth, 74), game.PracticeRun ? run.ObjectiveHint
                    : run.ObjectiveHint + " Extract to earn the bonus.", small);
            }
            GUI.Label(new Rect(x, y + 423, TextWidth, 108), Controls, small);
            GUI.Label(new Rect(x, y + 549, TextWidth, 46),
                game.PracticeRun ? "Practice: " + DifficultyMode + "  ·  Not recorded" : DifficultyMode, small);

            if (Action(new Rect(x, y + 609, 200, 62), "Back", primary, 0) || BackPressed())
            {
                fieldNotes = false;
                focus.Reset(3, 1);
                return;
            }
            if (Action(new Rect(x + 218, y + 613, 248, 54), "Difficulty [F3]", secondary, 1)) game.CycleBriefingDifficulty();
        }

        private static string DifficultyMode => AdaptiveDdaController.OverrideMode switch
        {
            DdaOverrideMode.ForceLow => "Lower difficulty",
            DdaOverrideMode.ForceHigh => "Higher difficulty",
            _ => AdaptiveDdaController.DdaEnabled ? "Adaptive difficulty on" : "Adaptive difficulty off"
        };

        private string RiteTitle(ModularExpedition run) => game.PracticeRun
            ? $"Optional rite: {run.ObjectiveTitle}"
            : $"Optional rite: {run.ObjectiveTitle} (+{ExpeditionLoop.RiteBonus} marks)";

        private void Pause(ModularExpedition run, float x)
        {
            if (settings != null && settings.Draw(x, SettingsRules.DefaultTop)) return;
            if (confirmAbandon)
            {
                ConfirmAbandon(run, x);
                return;
            }

            ReadKeys(3);
            var page = new Rect(x, 136, PageWidth, 630);
            x += Inset;
            float y = page.y;
            Journal(page, $"{(game.PracticeRun ? "Practice" : "Expedition")}  /  Day {run.Day}", "Paused");
            GUI.Label(new Rect(x, y + 171, TextWidth, 58), run.CanExtract ? "Return to the porch" : "Find relics", big);
            GUI.Label(new Rect(x, y + 229, TextWidth, 40), $"Relics  {run.CarriedValue} / {run.Quota}", body);
            if (run.HasRite)
                GUI.Label(new Rect(x, y + 278, TextWidth, 86), run.RiteDone ? "Optional rite complete"
                    : $"{RiteTitle(run)}\n{run.ObjectiveHint}", small);
            GUI.Label(new Rect(x, y + 376, TextWidth, 104), Controls, small);

            if (Action(new Rect(x, y + 507, 210, 66), "Resume", primary, 0)) { game.TogglePause(); return; }
            if (Action(new Rect(x + 228, y + 511, 142, 58), "Settings", secondary, 1))
            {
                if (settings == null) settings = new SettingsPanel(game.titleFont, game.bodyFont);
                settings.Open();
                return;
            }
            if (Action(new Rect(x + 388, y + 511, 252, 58), "Abandon expedition", secondary, 2))
            {
                confirmAbandon = true;
                focus.Reset(2);
                return;
            }
            GUI.Label(new Rect(x, y + 582, TextWidth, 36), "Esc Resume   ·   F2 Diagnostics", small);
        }

        private void ConfirmAbandon(ModularExpedition run, float x)
        {
            ReadKeys(2);
            var page = new Rect(x, 237, PageWidth, 426);
            x += Inset;
            Journal(page, $"Day {run.Day}", "Leave the expedition?");
            GUI.Label(new Rect(x, page.y + 177, TextWidth, 80), game.PracticeRun
                ? "Your saved expedition is unchanged." : "You lose this haul. Your next expedition starts at Day 1.", body);
            if (Action(new Rect(x, page.y + 308, 292, 66), "Keep playing", primary, 0))
            {
                confirmAbandon = false;
                game.TogglePause();
                return;
            }
            if (Action(new Rect(x + 312, page.y + 312, 328, 58), "Leave to main menu", secondary, 1)) game.ShowMainMenu();
        }

        private void Results(ModularExpedition run, float x)
        {
            if (difficultyDetails)
            {
                DifficultyDetails(run, x);
                return;
            }

            ReadKeys(4);
            ExpeditionStats.Entry entry = HouseProgress.LastEntry;
            ExpeditionStats stats = HouseProgress.Stats;
            RunOutcome outcome = run.Outcome;
            bool practice = game.PracticeRun;
            int next = practice ? stats.ContinueDay : ExpeditionLoop.NextDay(run.Day, outcome);
            string heading = outcome == RunOutcome.Extracted ? "Day cleared"
                : outcome == RunOutcome.Retreated ? "Back at the porch"
                : outcome == RunOutcome.Abandoned ? "Expedition abandoned"
                : run.WasCaught ? "Caught in the dark" : "Lost your nerve";
            var page = new Rect(x, 152, PageWidth, 596);
            x += Inset;
            float y = page.y;
            Journal(page, practice ? $"Practice log  /  Day {run.Day}" : $"Field report  /  Day {run.Day}", heading);
            string consequence = practice ? $"Nothing recorded. Your saved day is Day {next}."
                : outcome == RunOutcome.Extracted ? $"Day {next} is next."
                : outcome == RunOutcome.Retreated ? $"Day {next} repeats in the same house."
                : "The expedition starts over at Day 1.";
            GUI.Label(new Rect(x, y + 164, TextWidth, 50), consequence, body);

            GUI.Label(new Rect(x, y + 225, 304, 36), "Relics / quota", small);
            GUI.Label(new Rect(x, y + 263, 304, 62), $"{run.CarriedValue} / {run.Quota}", big);
            int marks = practice ? 0 : (entry?.Marks ?? HouseProgress.LastReward);
            GUI.Label(new Rect(x + 322, y + 225, 318, 36), $"Balance  {HouseProgress.Credits}", small);
            GUI.Label(new Rect(x + 322, y + 263, 318, 62), $"+{marks} marks", big);

            string rite = !run.HasRite ? null : !run.RiteDone ? "Rite skipped"
                : outcome == RunOutcome.Extracted && !practice ? $"Rite bonus +{ExpeditionLoop.RiteBonus}"
                : "Rite complete";
            string record = !practice && entry != null && (entry.NewBestDay || entry.NewBestHaul)
                ? (entry.NewBestDay && entry.NewBestHaul ? "New best day and haul" : entry.NewBestDay ? "New best day" : "New best haul")
                : $"Best day {stats.BestDay}  ·  Best haul {stats.BestHaul}";
            GUI.Label(new Rect(x, y + 335, TextWidth, 46), rite == null ? record : $"{rite}   /   {record}", small);
            RuleAt(page, 400);

            string again = practice ? "Back to Day " + next
                : outcome == RunOutcome.Extracted ? "Next: Day " + next
                : outcome == RunOutcome.Retreated ? "Retry Day " + next : "New expedition";
            if (Action(new Rect(x, y + 427, 386, 65), again, primary, 0)) { game.Restart(); return; }
            if (Action(new Rect(x + 404, y + 431, 236, 57), "Workshop", secondary, 1)) { HouseDesk.Open(); return; }
            if (Action(new Rect(x, y + 514, 192, 52), "Difficulty", secondary, 2))
            {
                difficultyDetails = true;
                difficultyScroll = Vector2.zero;
                focus.Reset(1);
                return;
            }
            if (Action(new Rect(x + 448, y + 514, 192, 52), "Main menu", secondary, 3)) game.ShowMainMenu();
        }

        private void DifficultyDetails(ModularExpedition run, float x)
        {
            ReadKeys(1);
            var page = new Rect(x, 174, PageWidth, 552);
            x += Inset;
            float y = page.y;
            Journal(page, $"Field report  /  Day {run.Day}", "Difficulty");
            GUI.Label(new Rect(x, y + 164, TextWidth, 48),
                game.PracticeRun ? "Practice: " + DifficultyMode : DifficultyMode, body);

            string summary = game.PracticeRun ? "This run did not change adaptive difficulty." : AdaptiveDdaController.LastAdaptationSummary;
            if (string.IsNullOrEmpty(summary)) summary = "No difficulty adjustment recorded.";
            var viewport = new Rect(x, y + 224, TextWidth, 192);
            float textWidth = viewport.width - 28;
            measure.text = summary;
            float textHeight = small.CalcHeight(measure, textWidth);
            if (textHeight > viewport.height)
            {
                Event e = Event.current;
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.PageUp || e.keyCode == KeyCode.PageDown))
                {
                    difficultyScroll.y = Mathf.Clamp(difficultyScroll.y + (e.keyCode == KeyCode.PageUp ? -1 : 1) * viewport.height,
                        0, textHeight - viewport.height);
                    e.Use();
                }
                difficultyScroll = GUI.BeginScrollView(viewport, difficultyScroll, new Rect(0, 0, textWidth, textHeight));
                GUI.Label(new Rect(0, 0, textWidth, textHeight), measure, small);
                GUI.EndScrollView();
                GUI.Label(new Rect(x, y + 421, TextWidth, 36), "Mouse wheel or Page Up / Down to read more", small);
            }
            else GUI.Label(new Rect(x, viewport.y, textWidth, textHeight), measure, small);
            if (Action(new Rect(x, y + 469, 200, 60), "Back", primary, 0) || BackPressed())
            {
                difficultyDetails = false;
                focus.Reset(4, 2);
                return;
            }
            GUI.Label(new Rect(x + 222, y + 479, TextWidth - 222, 40), "F2 Full diagnostics", small);
        }

        // ---------- live HUD ----------

        private void Hud(ModularExpedition run, float width, float height)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool canExtract = run.CanExtract, atExit = run.AtExit;
            PlayerStamina stamina = game.player.Stamina;
            bool tired = stamina != null && stamina.Normalized < 1f;
            bool anyItem = run.CarriedValue > 0;

            GUIStyle promptStyle = prompt;
            string hint = ContextPrompt(run, atExit, canExtract, ref promptStyle);
            Measure(hint, promptStyle, HudLayout.PromptMaxWidth, out float promptW, out float promptH);

            string notice = game.HasNotification ? game.Message : null;
            GUIStyle noticeStyle = game.MessageLevel == NoticeLevel.Danger ? warning
                : game.MessageLevel == NoticeLevel.Warning ? alert : prompt;
            Measure(notice, noticeStyle, HudLayout.NoticeMaxWidth, out float noticeW, out float noticeH);

            string audio = game.CaptionText;
            bool attack = game.CaptionIsWarning;
            GUIStyle audioStyle = attack ? captionWarning : caption;
            Measure(audio, audioStyle, HudLayout.CaptionWidthFor(width, anyItem), out float captionW, out float captionH);

            hud.Compute(width, height, tired, anyItem, run.SelectedSlot, promptW, promptH, noticeW, noticeH, captionW, captionH);

            StatusPanel(run, stamina, tired, atExit, canExtract);
            Slots(run);
            if (canExtract) ExitMarker(run, width, height);
            if (hint != null) Banner(hud.Prompt, hint, promptStyle, promptStyle == warning ? LowPolyUI.Red : default);
            if (notice != null) Banner(hud.Notice, notice, noticeStyle,
                noticeStyle == warning ? LowPolyUI.Red : noticeStyle == alert ? LowPolyUI.Gold : default);
            if (audio != null) Banner(hud.Caption, audio, audioStyle, attack ? LowPolyUI.Red : Rule);
        }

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
            const float halfW = 150, halfH = 24;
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
            // Stay clear of the status panel in the top-left corner.
            Rect status = R(hud.Status);
            if (badge.Overlaps(status)) badge.y = status.yMax + 8;
            LowPolyUI.Fill(badge, Shade);
            Frame(badge, LowPolyUI.Green, 2);
            GUI.Label(badge, exitMarkerLine.Get(ExitMeters(run), n => "Porch lantern  " + n + " m"), prompt);
        }

        private string ContextPrompt(ModularExpedition run, bool atExit, bool canExtract, ref GUIStyle style)
        {
            PlayerHiding hiding = game.player.Hiding;
            if (hiding.IsHidden)
            {
                if (hiding.Compromised) style = warning;
                return hiding.Compromised ? "Spotted!  [F] Leave" : "Hidden  ·  [F] Leave";
            }
            if (game.WantsCursor) return "Click to look around";
            if (atExit)
            {
                if (canExtract) return "[E] Extract";
                if (run.ConfirmingExit)
                {
                    style = warning;
                    return game.PracticeRun ? "[E] Confirm retreat" : "[E] Confirm retreat  ·  Repeat this day";
                }
                // Don't invite a new player to leave while the entry tip is explaining how to start.
                if (run.CarriedValue == 0 && game.Elapsed < 5f && game.HasNotification) return null;
                return run.CarriedValue == 0 ? "[E] Leave empty-handed" :
                    shortLine.Get(run.Quota - run.CarriedValue, n => n + " short  ·  [E] Retreat");
            }

            string hint = run.ActionPrompt;
            if (hint == null && run.NearestPickup is ModularPickup item) hint = run.PromptFor(item);
            if (hint == null)
            {
                // The vigil supplies a lamp prompt only at the memorial; longer rite notes live in the journal.
                string riteHint = run.ObjectiveHint;
                if (riteHint != null && riteHint.StartsWith("[T]", System.StringComparison.Ordinal)) hint = riteHint;
            }
            if (hiding.NearestSpot == null) return hint;
            if (hint == null) return "[F] Hide";
            if (hint != lastInteraction)
            {
                lastInteraction = hint;
                interactionWithHide = hint + "  ·  [F] Hide";
            }
            return interactionWithHide;
        }

        private void StatusPanel(ModularExpedition run, PlayerStamina stamina, bool tired, bool atExit, bool canExtract)
        {
            Rect box = R(hud.Status);
            LowPolyUI.Fill(box, Shade);
            float x = box.x + 14, w = box.width - 28, y = box.y;
            GUI.Label(new Rect(x, y + 5, 130, 32), game.PracticeRun ? "Practice" : dayLine.Get(run.Day, d => $"Day {d}"), status);
            GUI.Label(new Rect(x + 130, y + 5, w - 130, 32),
                quotaLine.Get(run.CarriedValue, run.Quota, 0, (c, q, _) => $"{c} / {q}"), statusRight);
            GUI.Label(new Rect(x, y + 37, w, 40), canExtract ? (atExit ? "Quota met" : "Return to the porch") : "Find relics", goal);
            LowPolyUI.Fill(new Rect(x, y + 80, w, 1), Rule);

            float half = (w - 18) / 2;
            int light = HudText.Percent(run.Charge), sanity = HudText.Percent(run.Sanity);
            GUI.Label(new Rect(x, y + 82, half, 32), lightLine.Get(light, n => "Light " + n + "%"), light < 20 ? lowStatus : status);
            GUI.Label(new Rect(x + half + 18, y + 82, half, 32), sanityLine.Get(sanity, n => "Sanity " + n + "%"), sanity < 35 ? lowStatus : status);
            Meter(new Rect(x, y + 115, half, 4), run.Charge, light < 20 ? LowPolyUI.Red : LowPolyUI.Cream);
            Meter(new Rect(x + half + 18, y + 115, half, 4), run.Sanity, sanity < 35 ? LowPolyUI.Red : LowPolyUI.Cream);

            if (!tired) return;
            GUI.Label(new Rect(x, y + 120, 116, 29), stamina.Exhausted ? "Winded" : "Stamina", stamina.Exhausted ? lowStatus : status);
            Meter(new Rect(x + 116, y + 135, w - 116, 4), stamina.Normalized, stamina.Exhausted ? LowPolyUI.Red : LowPolyUI.Gold);
        }

        private static void Meter(Rect rect, float fraction, Color colour)
        {
            LowPolyUI.Fill(rect, Track);
            if (fraction > 0) LowPolyUI.Fill(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fraction), rect.height), colour);
        }

        private void Slots(ModularExpedition run)
        {
            for (int i = 0; i < hud.Slots.Length; i++)
            {
                ModularPickup item = run.Slots[i];
                DrawSlot(R(hud.Slots[i]), SlotNumbers[i], i == run.SelectedSlot,
                    item == null ? null : LowPolyUI.RelicIcon(item.Kind), item?.ValueText);
            }
            DrawSlot(R(hud.Cans), "Q", false, LowPolyUI.RelicIcon(EstatePickup.Can),
                cansLine.Get(game.player.Distractions.Remaining, n => "×" + n));
        }

        private void DrawSlot(Rect box, string key, bool selected, Texture2D icon, string count)
        {
            LowPolyUI.Fill(box, Shade);
            if (selected) Frame(box, LowPolyUI.Gold, 2);
            else LowPolyUI.Fill(new Rect(box.x, box.y, box.width, 1), Rule);
            GUI.Label(new Rect(box.x + 6, box.y + 3, 26, 29), key, number);
            if (icon == null) return;
            float side = box.width - 29;
            GUI.DrawTexture(new Rect(box.x + 21, box.y + 2, side, side), icon, ScaleMode.ScaleToFit);
            GUI.Label(new Rect(box.x + 4, box.yMax - 29, box.width - 10, 27), count, value);
        }

        private void Measure(string text, GUIStyle style, float maxWidth, out float width, out float height)
        {
            if (text == null) { width = height = 0; return; }
            measure.text = text;
            // Leave a glyph of slack: scaled IMGUI rounds glyph advances to physical pixels.
            width = Mathf.Min(maxWidth, Mathf.Ceil(style.CalcSize(measure).x) + 54);
            height = style.CalcHeight(measure, width - 42) + 16;
        }

        private void Banner(UiBox area, string text, GUIStyle style, Color edge)
        {
            Rect box = R(area);
            LowPolyUI.Fill(box, Shade);
            if (edge.a > 0) LowPolyUI.Fill(new Rect(box.x, box.y, 3, box.height), edge);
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
