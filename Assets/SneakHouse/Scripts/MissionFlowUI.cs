using UnityEngine;

namespace SneakHouse
{
    [RequireComponent(typeof(GameSession))]
    public class MissionFlowUI : MonoBehaviour
    {
        private GameSession game;
        private Texture2D cover, watcher;
        private string playLabel, endlessLabel, endlessLine;
        private GUIStyle masthead, link, utility, caption;
        private const string StillKey = "HollowHouse.StillMenu";
        private bool stillMenu;
        private bool showGuide, showCredits, showRecords, showPrivacy;
        // Records tabs: 0 Endless (default), 1 Campaign score, 2 Campaign speedrun.
        private int boardMode;
        private bool speedBoard => boardMode == 2;
        private readonly MenuFocus focus = new MenuFocus();
        private int activate = -1;
        private string privacyStatus = string.Empty;
        private int boardLevel = 1;
        private LevelSelectionUI levelMenu;
        private SettingsPanel settings;
        private ExpeditionUI expeditionUI;
        private GUIStyle heading, body, small, number, action, secondary, row, selectedRow, left, hero;
        private GUIStyle tab, selectedTab, cell, cellRight, header, headerRight, badge;
        private readonly Color ink = LowPolyUI.Ink;
        private readonly Color muted = LowPolyUI.Muted;

        private void Awake()
        {
            game = GetComponent<GameSession>();
            cover = Resources.Load<Texture2D>("Horror/Cover");
            watcher = Resources.Load<Texture2D>("Horror/Watcher");
            stillMenu = PlayerPrefs.GetInt(StillKey) != 0;
            boardLevel = game.Level.Number;
            levelMenu = new LevelSelectionUI(game);
            settings = new SettingsPanel(game.titleFont, game.bodyFont);
        }
        private void OnDestroy() { levelMenu?.Dispose(); settings?.Close(); }
        private GUIStyle Label(int size, Color colour, Font font)
        {
            GUIStyle style = new GUIStyle(GUI.skin.label) { font = font, fontSize = size, wordWrap = true };
            foreach (GUIStyleState state in new[] { style.normal, style.hover, style.active, style.focused })
                state.textColor = colour;
            return style;
        }
        private void Styles()
        {
            if (body != null) return;
            heading = Label(42, LowPolyUI.Gold, game.titleFont);
            body = Label(27, ink, game.bodyFont);
            small = Label(UiLayout.MinFont, muted, game.bodyFont);
            number = Label(58, ink, game.bodyFont);
            heading.alignment = number.alignment = TextAnchor.MiddleCenter;
            body.alignment = small.alignment = TextAnchor.MiddleCenter;
            action = LowPolyUI.ButtonStyle(game.titleFont, 30, true);
            secondary = LowPolyUI.ButtonStyle(game.titleFont, 27, false);
            left = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft };
            hero = LowPolyUI.ButtonStyle(game.titleFont, 32, true);
            masthead = Label(106, LowPolyUI.Cream, game.titleFont);
            masthead.wordWrap = false;
            masthead.alignment = TextAnchor.MiddleLeft;
            link = Label(32, LowPolyUI.Ink, game.bodyFont);
            link.alignment = TextAnchor.MiddleLeft;
            link.hover.textColor = link.active.textColor = LowPolyUI.Gold;
            utility = new GUIStyle(link) { fontSize = 26, normal = { textColor = LowPolyUI.Muted } };
            caption = new GUIStyle(utility) { normal = { textColor = LowPolyUI.Gold } };
            row = LowPolyUI.ButtonStyle(game.bodyFont, 21, false);
            selectedRow = LowPolyUI.ButtonStyle(game.bodyFont, 21, true);
            row.alignment = selectedRow.alignment = TextAnchor.MiddleLeft;
            row.wordWrap = selectedRow.wordWrap = true;
            tab = LowPolyUI.ButtonStyle(game.bodyFont, 22, false);
            selectedTab = LowPolyUI.ButtonStyle(game.bodyFont, 22, true);
            cell = Label(24, ink, game.bodyFont);
            cell.alignment = TextAnchor.MiddleLeft; cell.wordWrap = false; cell.clipping = TextClipping.Clip;
            cellRight = new GUIStyle(cell) { alignment = TextAnchor.MiddleRight };
            header = Label(22, LowPolyUI.Gold, game.bodyFont);
            header.alignment = TextAnchor.MiddleLeft; header.wordWrap = false;
            headerRight = new GUIStyle(header) { alignment = TextAnchor.MiddleRight };
            badge = Label(22, ink, game.bodyFont);
            badge.alignment = TextAnchor.MiddleCenter; badge.wordWrap = false;
        }
        private static void Fill(Rect rect, Color colour) { LowPolyUI.Fill(rect, colour); }
        private static void Card(Rect rect) { LowPolyUI.Board(rect); }
        private bool Button(Rect rect, string label, bool primary = true)
        {
            return LowPolyUI.Button(rect, label, primary ? action : secondary);
        }
        private void Text(float x, float y, float w, float h, string value, GUIStyle style)
        {
            if (style == heading || style == number) LowPolyUI.Title(new Rect(x, y, w, h), value, style);
            else GUI.Label(new Rect(x, y, w, h), value, style);
        }
        public static string FormatTime(float seconds)
        {
            int whole = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return (whole / 60).ToString("00") + ":" + (whole % 60).ToString("00");
        }
        public static string FormatSplit(float seconds)
        {
            int hundredths = Mathf.Max(0, Mathf.RoundToInt(seconds * 100));
            return (hundredths / 6000).ToString("00") + ":" + (hundredths / 100 % 60).ToString("00") + "." + (hundredths % 100).ToString("00");
        }
        private static string Points(int value) => value > 0 ? value.ToString("N0") : "-";
        private static string Split(float seconds) => seconds > 0 ? FormatSplit(seconds) : "-";
        private void OnGUI()
        {
            if (game.Phase != GameSession.ScreenState.MainMenu || game.Expedition != null) endlessLabel = null;
            if (game.Expedition != null)
            {
                if (expeditionUI == null) expeditionUI = new ExpeditionUI(game);
                expeditionUI.Draw(game.Expedition);
                return;
            }
            if (game.Phase == GameSession.ScreenState.Playing || game.Phase == GameSession.ScreenState.Paused) return;
            Styles();
            Fill(new Rect(0, 0, UnityEngine.Screen.width, UnityEngine.Screen.height), new Color(.012f, .033f, .038f, .84f));
            Matrix4x4 previous = GUI.matrix;
            float scale = Mathf.Min(UnityEngine.Screen.width / 1440f, UnityEngine.Screen.height / 900f);
            GUI.matrix = Matrix4x4.TRS(new Vector3((UnityEngine.Screen.width - 1440 * scale) / 2,
                (UnityEngine.Screen.height - 900 * scale) / 2, 0), Quaternion.identity, Vector3.one * scale);
            switch (game.Phase)
            {
                case GameSession.ScreenState.MainMenu: MainMenu(); break;
                case GameSession.ScreenState.LevelSelect: levelMenu.Draw(); break;
                case GameSession.ScreenState.Briefing: Briefing(); break;
                case GameSession.ScreenState.Results: Results(); break;
            }
            GUI.matrix = previous;
        }
        // Keyboard: Up/Down/Tab move the gold focus frame, Enter/Space activate. The Endless action has focus by default.
        private void ReadKeys(int count)
        {
            if (focus.Count != count) focus.Reset(count);
            activate = -1;
            Event e = Event.current;
            if (e.type != EventType.KeyDown) return;
            switch (e.keyCode)
            {
                case KeyCode.UpArrow: focus.Move(-1); e.Use(); break;
                case KeyCode.DownArrow: case KeyCode.Tab: focus.Move(e.shift ? -1 : 1); e.Use(); break;
                case KeyCode.Return: case KeyCode.KeypadEnter: case KeyCode.Space: activate = focus.Index; e.Use(); break;
            }
        }
        private bool Action(Rect rect, string label, GUIStyle style, int index)
        {
            if (focus.Index == index || rect.Contains(Event.current.mousePosition))
                Fill(new Rect(rect.x - 15, rect.y + 9, 4, rect.height - 18), LowPolyUI.Gold);
            bool clicked = GUI.Button(rect, label, style);
            if (clicked) focus.Reset(focus.Count, index);
            return clicked || activate == index;
        }
        private static bool Back() =>
            Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape && Use();
        private static bool Use() { Event.current.Use(); return true; }

        private void MainMenu()
        {
            TitleScene();
            if (HouseDesk.Draw(game)) { endlessLabel = null; return; }
            if (settings.Draw((1440 - SettingsRules.PanelWidth) / 2, SettingsRules.DefaultTop)) return;
            if (showPrivacy) { Privacy(); return; }
            if (showCredits) { Credits(); return; }
            if (showGuide) { Guide(); return; }
            if (showRecords) { Records(); return; }
#if UNITY_WEBGL && !UNITY_EDITOR
            ReadKeys(9);
#else
            ReadKeys(10);
#endif
            if (endlessLabel == null)
            {
                ExpeditionStats stats = HouseProgress.Stats;
                int next = Mathf.Clamp(game.Progress.HighestUnlocked, 1, CampaignLevels.Count);
                playLabel = game.Progress.HighestCompleted >= CampaignLevels.Count ? "Campaign  /  Replay" : "Campaign  /  Level " + next;
                int day = stats.ContinueDay;
                endlessLabel = stats.Runs == 0 ? "Begin Day 1" : stats.ContinueSeed != 0 ? "Retry Day " + day
                    : day > 1 ? "Continue Day " + day : "New expedition";
                endlessLine = HouseProgress.RecoveredAbandon != null ? "Last run interrupted. Streak lost."
                    : stats.Runs == 0 ? "Take the relics. Return to the lantern."
                    : "Best day " + stats.BestDay + "    /    " + HouseProgress.Credits + " marks";
            }

            Text(56, 54, 610, 139, "HOLLOW", masthead);
            Text(56, 153, 610, 139, "HOUSE", masthead);
            Fill(new Rect(62, 319, 42, 2), LowPolyUI.Gold);
            Text(116, 297, 394, 42, "ENDLESS EXPEDITION", caption);
            Text(60, 340, 580, 42, endlessLine, left);
            if (Action(new Rect(62, 404, 399, 73), endlessLabel, hero, 0)) game.StartExpedition();
            if (Action(new Rect(62, 501, 382, 53), playLabel, link, 1)) OpenLevels();
            if (Action(new Rect(62, 555, 382, 53), "Workshop", link, 2)) HouseDesk.Open();
            if (Action(new Rect(62, 609, 382, 53), "Records", link, 3)) OpenRecords();
            if (Action(new Rect(62, 663, 382, 53), "How to play", link, 4)) showGuide = true;
            if (Action(new Rect(62, 717, 382, 53), "Settings", link, 5)) settings.Open();

            Fill(new Rect(62, 800, 1316, 1), new Color(.96f, .81f, .55f, .38f));
            string ddaLabel = AdaptiveDdaController.DdaEnabled ? "Adaptive difficulty: On" : "Adaptive difficulty: Off";
            if (Action(new Rect(62, 813, 274, 52), ddaLabel, utility, 6))
                AdaptiveDdaController.SetDdaEnabled(!AdaptiveDdaController.DdaEnabled);
            if (Action(new Rect(366, 813, 218, 52), stillMenu ? "Menu motion: Off" : "Menu motion: On", utility, 7))
            {
                stillMenu = !stillMenu;
                PlayerPrefs.SetInt(StillKey, stillMenu ? 1 : 0);
                PlayerPrefs.Save();
            }
            if (Action(new Rect(1130, 813, 121, 52), "Privacy", utility, 8)) { privacyStatus = string.Empty; showPrivacy = true; }
#if !UNITY_WEBGL || UNITY_EDITOR
            if (Action(new Rect(1300, 813, 78, 52), "Quit", utility, 9)) Quit();
#endif
        }
        private void TitleScene()
        {
            if (Event.current.type != EventType.Repaint) return;
            float width = Screen.width / GUI.matrix.m00, height = Screen.height / GUI.matrix.m11;
            Rect full = new Rect(720 - width / 2, 450 - height / 2, width, height);
            GUI.DrawTexture(full, cover, ScaleMode.ScaleAndCrop, false);
            float sway = stillMenu ? 0 : Mathf.Sin(Time.unscaledTime * .65f);
            float rise = stillMenu ? 0 : Mathf.Sin(Time.unscaledTime * 1.42f);
            GUI.DrawTexture(new Rect(full.xMax - 406 + 7 * sway, full.yMax - 660 + 4 * rise, 425, 680), watcher);
            if (settings.Showing || HouseDesk.IsOpen || showGuide || showRecords || showPrivacy || showCredits)
                Fill(full, new Color(.015f, .04f, .055f, .72f));
        }
        private static string SpeedTotal(ScoreProfile scores)
        {
            int timed = scores.TimedLevels(CampaignLevels.Count);
            if (timed == 0) return "Speedrun total  -";
            string total = "Speedrun total  " + FormatSplit(scores.TotalBestTime(CampaignLevels.Count));
            return timed == CampaignLevels.Count ? total : total + "  (" + timed + " / " + CampaignLevels.Count + " levels)";
        }
        private void OpenRecords()
        {
            boardLevel = Mathf.Clamp(game.Level.Number, 1, CampaignLevels.Count);
            boardMode = 0;
            showRecords = true;
        }
        private void Records()
        {
            ScoreProfile scores = game.Scores;
            Card(new Rect(100, 70, 1240, 770));
            LowPolyUI.Title(new Rect(145, 90, 1150, 66), "Hall of Records", heading, true);
            Text(150, 160, 1140, 34, boardMode == 0 ? "Endless Expedition. Personal bests and every run on this device." :
                speedBoard ? "Campaign: fastest escapes per level. Lower time ranks higher; only timed wins count." :
                "Campaign: highest scores per level. Only wins are ranked; faster time breaks ties.", small);
            if (LowPolyUI.Button(new Rect(150, 206, 200, 54), "ENDLESS", boardMode == 0 ? selectedTab : tab)) boardMode = 0;
            if (LowPolyUI.Button(new Rect(364, 206, 200, 54), "SCORE", boardMode == 1 ? selectedTab : tab)) boardMode = 1;
            if (LowPolyUI.Button(new Rect(578, 206, 200, 54), "SPEEDRUN", boardMode == 2 ? selectedTab : tab)) boardMode = 2;
            if (boardMode == 0)
            {
                EndlessBoard(new Rect(150, 280, 1140, 420));
                if (Button(new Rect(150, 758, 250, 58), "Back", false) || Back()) showRecords = false;
                return;
            }
            for (int i = 1; i <= CampaignLevels.Count; i++)
                if (LowPolyUI.Button(new Rect(150, 280 + (i - 1) * 72, 414, 62), i.ToString("00") + "   " + CampaignLevels.Get(i).Name,
                    i == boardLevel ? selectedRow : row)) boardLevel = i;
            BoardTable(new Rect(600, 276, 690, 426), CampaignLevels.Get(boardLevel), scores.Find(boardLevel));
            Text(150, 714, 1140, 32, "Total best score  " + scores.TotalBestScore(CampaignLevels.Count).ToString("N0") + "      /      " + SpeedTotal(scores), small);
            if (Button(new Rect(150, 758, 250, 58), "Back", false) || Back()) showRecords = false;
            GUI.Label(new Rect(430, 760, 860, 54), "Local profile: " + scores.PlayerName + "  -  records are saved on this device only.", left);
        }
        private void EndlessBoard(Rect area)
        {
            ExpeditionStats stats = HouseProgress.Stats;
            LowPolyUI.Inset(area);
            string[] labels = { "Best day cleared", "Best haul", "Longest streak", "Runs", "Extracted", "Went home early",
                "Lost or abandoned", "Rites fulfilled", "Marks earned", "Next expedition" };
            int[] values = { stats.BestDay, stats.BestHaul, stats.LongestStreak, stats.Runs, stats.Extractions, stats.Retreats,
                stats.Deaths, stats.Rites, stats.MarksEarned, stats.ContinueDay };
            for (int i = 0; i < labels.Length; i++)
            {
                float x = area.x + 30 + (i % 2) * (area.width / 2), y = area.y + 24 + (i / 2) * 76;
                GUI.Label(new Rect(x, y, 300, 40), labels[i], cell);
                GUI.Label(new Rect(x + 300, y, 200, 40), i == labels.Length - 1 ? "Day " + values[i] : values[i].ToString("N0"), cellRight);
            }
        }
        private void BoardTable(Rect area, CampaignLevel level, LevelRecord record)
        {
            LowPolyUI.Inset(area);
            int size = heading.fontSize; heading.fontSize = 34;
            Text(area.x + 20, area.y + 12, area.width - 40, 46, level.Name, heading);
            heading.fontSize = size;
            int best = record == null ? 0 : record.bestScore;
            float fastest = record == null ? 0 : record.bestTime;
            Text(area.x + 20, area.y + 58, area.width - 40, 30, level.MapName + "   /   Best " + Points(best) + "   /   Fastest " + Split(fastest), small);
            float x = area.x + 20, w = area.width - 40, top = area.y + 100;
            string first = speedBoard ? "TIME" : "SCORE", second = speedBoard ? "SCORE" : "TIME";
            GUI.Label(new Rect(x + 14, top, 70, 28), "RANK", header);
            GUI.Label(new Rect(x + 90, top, 150, 28), first, headerRight);
            GUI.Label(new Rect(x + 260, top, 150, 28), second, headerRight);
            GUI.Label(new Rect(x + 420, top, 90, 28), "ALERTS", headerRight);
            GUI.Label(new Rect(x + 530, top, 110, 28), "DATE", headerRight);
            System.Collections.Generic.List<ScoreEntry> entries = record == null ? null : speedBoard ? record.times : record.scores;
            for (int r = 0; r < LevelRecord.Keep; r++)
            {
                Rect line = new Rect(x, top + 34 + r * 56, w, 50);
                Fill(line, r == 0 ? new Color(.89f, .75f, .5f, .15f) : new Color(.6f, .8f, .78f, r % 2 == 1 ? .08f : .03f));
                GUI.Label(new Rect(line.x + 14, line.y, 70, line.height), "#" + (r + 1), cell);
                if (entries == null || r >= entries.Count)
                {
                    GUI.Label(new Rect(line.x + 90, line.y, 150, line.height), "-", cellRight);
                    continue;
                }
                ScoreEntry entry = entries[r];
                string score = entry.score.ToString("N0"), time = entry.Timed ? FormatSplit(entry.time) : "-";
                GUI.Label(new Rect(line.x + 90, line.y, 150, line.height), speedBoard ? time : score, cellRight);
                GUI.Label(new Rect(line.x + 260, line.y, 150, line.height), speedBoard ? score : time, cellRight);
                GUI.Label(new Rect(line.x + 420, line.y, 90, line.height), entry.date == ScoreEntry.LegacyDate ? "-" : entry.alerts.ToString(), cellRight);
                GUI.Label(new Rect(line.x + 530, line.y, 110, line.height), entry.date == ScoreEntry.LegacyDate ? "imported" : entry.date, cellRight);
            }
            if (entries == null || entries.Count == 0)
                Text(area.x + 20, area.y + area.height - 44, area.width - 40, 30, speedBoard ? "No timed escape yet. Win this level to set a time." : "No win recorded yet.", small);
        }
        private void Guide()
        {
            Card(new Rect(225, 80, 990, 740));
            Text(270, 108, 900, 64, "How to play", heading);
            Text(270, 180, 900, 42, "Meet your quota. Return to the porch lantern and press E.", body);
            Text(270, 222, 900, 42, "Leave short to retry the day. Get caught and restart at Day 1.", small);
            Binding(290, 296, "WASD", "Move");
            Binding(290, 366, "Mouse", "Look");
            Binding(290, 436, "Shift", "Sprint");
            Binding(290, 506, "Ctrl / C", "Sneak");
            Binding(290, 576, "F", "Hide / leave");
            Binding(744, 296, "E", "Take / use / extract");
            Binding(744, 366, "1–4 / Scroll", "Select item");
            Binding(744, 436, "G", "Drop item");
            Binding(744, 506, "Q", "Throw a can");
            Binding(744, 576, "T", "Flashlight");
            Text(270, 643, 900, 40, "Esc   /   Pause or go back", small);
            if (Button(new Rect(286, 709, 286, 63), "Audio & captions", false)) settings.Open();
            if (Button(new Rect(584, 709, 250, 63), "Credits", false)) showCredits = true;
            if (Button(new Rect(846, 709, 304, 63), "Back") || Back()) showGuide = false;
        }
        private void Binding(float x, float y, string keys, string meaning)
        {
            LowPolyUI.Inset(new Rect(x, y, 154, 54));
            Text(x, y, 154, 54, keys, small);
            Text(x + 174, y, 248, 54, meaning, left);
        }
        private void Credits()
        {
            Card(new Rect(330, 130, 780, 640));
            Text(380, 166, 680, 80, "Credits", heading);
            Text(380, 276, 680, 132, "Shadowlands 5 - Antechamber / Darkling\nKevin MacLeod (incompetech.com)\nCC BY 4.0\ncreativecommons.org/licenses/by/4.0/", small);
            Text(380, 440, 680, 114, "Spooky sounds: bart (OpenGameArt.org), CC BY 3.0\nMusic box: Kim Lightyear, CC BY 3.0\nOther sounds, textures, props: CC0", small);
            Text(380, 566, 680, 70, "PT Serif & PT Sans by ParaType (SIL OFL 1.1)\nFull credits and licenses in StreamingAssets", small);
            if (Button(new Rect(490, 646, 460, 72), "Back", false) || Back()) showCredits = false;
        }
        private void Privacy()
        {
            PlayerProfile prof = TelemetryLog.CurrentProfile;
            Card(new Rect(240, 54, 960, 792));
            Text(300, 86, 840, 70, "Data & Privacy", heading);
            Text(300, 166, 840, 108,
                "Gameplay logs, difficulty estimates and play styles stay on this device. No personal data is collected or sent over the network.", body);
            LowPolyUI.Inset(new Rect(290, 302, 860, 238));
            Text(314, 318, 812, 40,
                string.Format("Adaptive Skill: {0:0.00}   |   Difficulty D: {1:0.00}   |   Missions: {2}",
                    AdaptiveDdaController.CurrentSkill, AdaptiveDdaController.CurrentD, prof.MissionCount), small);
            Text(314, 362, 812, 60,
                string.Format("Confidence: {0:P0}   |   Style: {1}   |   Policy: {2}",
                    prof.Confidence, prof.LongTerm.DominantName(), prof.StyleAdaptationActive ? "Active" : "Cold Start (<3)"), small);
            Text(314, 428, 812, 96, "Local folder: " + TelemetryLog.TelemetryDirectory, left);
            if (!string.IsNullOrEmpty(privacyStatus))
                Text(300, 548, 840, 80, privacyStatus, small);
            if (Button(new Rect(386, 640, 668, 64), "Delete Local Telemetry & Adaptive Data"))
                privacyStatus = TelemetryLog.DeleteAllLocalData()
                    ? "Local telemetry CSVs and adaptive player profiles deleted."
                    : "Adaptive profile reset. Some CSVs could not be removed. Close any app using them and retry.";
            if (Button(new Rect(490, 726, 460, 62), "Back", false) || Back()) showPrivacy = false;
        }
        private void OpenLevels()
        {
            levelMenu.Open();
        }
        private void Briefing()
        {
            CampaignLevel level = game.Level;
            Card(new Rect(330, 85, 780, 730));
            int titleSize = heading.fontSize;
            string title = "Level " + level.Number + "  /  " + level.Name;
            heading.fontSize = Mathf.Min(42, Mathf.FloorToInt(1240f / title.Length));
            Text(368, 118, 704, 76, title, heading);
            heading.fontSize = titleSize;
            Text(380, 194, 680, 46, level.MapName + "   /   " + AdaptiveDebugUI.DifficultyLabel(game.ActiveDifficulty.D), body);
            Text(380, 248, 680, 60, "Take " + game.RequiredTargetCount + (game.RequiredTargetCount == 1 ? " cursed relic." : " cursed relics.") + " Escape through the entrance.", body);
            RequiredPortraits();
            int guards = game.ActiveGuards;
            Text(380, 504, 680, 38, $"{guards} {(guards == 1 ? "monster" : "monsters")}  /  {game.player.Distractions.Remaining} cans  /  F3 Change difficulty", small);
            Text(390, 548, 660, 112, game.MissionReady ? level.TacticalHint : game.MissionIssue, small);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && game.MissionReady;
            if (Button(new Rect(380, 688, 330, 76), "Enter House") || (GUI.enabled && Confirm())) game.BeginMission();
            GUI.enabled = enabled;
            if (Button(new Rect(730, 688, 330, 76), "Levels", false)) OpenLevels();
        }
        private void RequiredPortraits()
        {
            float width = 660f / Mathf.Max(1, game.RequiredTargetCount);
            int slot = 0;
            foreach (int index in game.Level.TargetIndices)
            {
                if (index < 0 || index >= game.targets.Length) continue;
                LootTarget target = game.targets[index];
                if (target == null) continue;
                if (!game.IsRequiredTarget(target)) continue;
                float x = 390 + slot++ * width;
                LowPolyUI.Portrait(new Rect(x + (width - 104) / 2, 326, 104, 104), game.TargetIndex(target));
                Text(x + 5, 440, width - 10, 52, target.Label, small);
            }
        }
        private void Results()
        {
            bool finalWin = game.Won && game.Level.Number == CampaignLevels.Count;
            Card(new Rect(350, 32, 740, 836));
            int size = heading.fontSize; heading.fontSize = 42;
            Text(388, 60, 664, 70, finalWin ? "You Survived" : game.Won ? "You Escaped" : "They Got You", heading);
            heading.fontSize = size;
            Text(400, 128, 640, 32, "Level " + game.Level.Number + "  /  " + game.Level.Name, small);
            LowPolyUI.Inset(new Rect(410, 166, 620, 114));
            Text(430, 172, 580, 28, game.NewRecord ? "NEW LEVEL BEST" : "SCORE", small);
            Text(430, 198, 580, 76, game.ResultScore.ToString("N0"), number);
            LowPolyUI.Inset(new Rect(410, 290, 620, 134));
            Breakdown(306, "Objective", game.Won ? "" : game.Collected + " of " + game.RequiredTargetCount + " items", game.ObjectivePoints);
            Breakdown(342, "Stealth", game.AlertReports + (game.AlertReports == 1 ? " alert" : " alerts"), game.StealthPoints);
            Breakdown(378, "Time", game.Won ? FormatSplit(game.RecordedTime) : FormatSplit(game.Elapsed), game.TimePoints);
            Text(410, 430, 620, 30, "Best score " + Points(game.BestScore) + "   /   Fastest " + Split(game.BestTime), small);
            if (game.Won && game.NewTimeRecord)
            {
                Rect mark = new Rect(600, 462, 240, 30);
                Fill(mark, LowPolyUI.Blood);
                GUI.Label(mark, "NEW BEST TIME", badge);
            }
            LowPolyUI.Inset(new Rect(410, 498, 620, 96));
            GUI.Label(new Rect(426, 504, 588, 26), AdaptiveDebugUI.ResultsTitle(game.ActiveDifficulty.D), header);
            string adaptText = string.IsNullOrEmpty(AdaptiveDdaController.LastAdaptationSummary)
                ? "Baseline active." : AdaptiveDdaController.LastAdaptationSummary;
            GUI.Label(new Rect(426, 528, 588, 60), adaptText, left);

            string progress = finalWin ? "All " + CampaignLevels.Count + " contracts complete. Every level is replayable." :
                game.NewlyUnlocked ? "Level " + (game.Level.Number + 1) + " unlocked." :
                game.Won ? "You escaped. For now." : "The dead keep no records. Try another route.";
            Text(410, 600, 620, 30, progress, small);
            bool next = game.Won && !finalWin;
            bool enter = Confirm();
            if (next && (Button(new Rect(410, 638, 620, 58), "Next Level") || enter)) game.StartLevel(game.Level.Number + 1);
            if (Button(new Rect(410, next ? 706 : 644, 620, 54), "Replay Level", !next) || (enter && !next)) game.Restart();
            if (Button(new Rect(410, next ? 770 : 710, 620, 48), "Levels", false)) OpenLevels();
        }
        // Enter / keypad Enter: the primary action of a campaign card screen.
        private static bool Confirm() => Event.current.type == EventType.KeyDown &&
            (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter) && Use();
        private void Breakdown(float y, string label, string detail, int points)
        {
            GUI.Label(new Rect(458, y, 160, 34), label, cell);
            GUI.Label(new Rect(610, y, 230, 34), detail, header);
            GUI.Label(new Rect(840, y, 146, 34), (points > 0 ? "+" : "") + points.ToString("N0"), cellRight);
        }
        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
