using SneakHouse.Pcg;
using UnityEngine;

namespace SneakHouse
{
    internal sealed class ExpeditionUI
    {
        private readonly GameSession game;
        private GUIStyle title, body, small, line, slot, marker, report, primary, secondary;
        private GUIStyle status, prompt, warning, accent, quiet;
        private static readonly Color Shade = new Color(.025f, .045f, .07f, .93f);
        private static readonly Color Track = new Color(.29f, .32f, .35f, .75f);
        private readonly GUIContent interaction = new GUIContent();
        private Vector2 reportScroll;
        private readonly HudText quotaLine = new HudText(), vitalsLine = new HudText(), keysLine = new HudText();
        private static readonly string[] SlotNumbers = { "1", "2", "3", "4", "5", "6", "7", "8" };

        internal ExpeditionUI(GameSession game) { this.game = game; }

        internal void Draw(ModularExpedition run)
        {
            if (title == null) CreateStyles();
            bool live = game.Phase == GameSession.ScreenState.Playing;
            Matrix4x4 previous = GUI.matrix;
            try
            {
                GUI.matrix = Matrix4x4.identity;
                if (!live)
                    LowPolyUI.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, .45f));
                float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
                GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1440 * scale) / 2,
                    (Screen.height - 900 * scale) / 2, 0), Quaternion.identity, Vector3.one * scale);
                if (live) Hud(run);
                else Menu(run, run.DebugVisible ? 98 : 360);
                if (game.DebugMode && live) AdaptiveDebugUI.DrawGuardCards(game, line);
                if (run.DebugVisible) Diagnostics(run);
                else reportScroll = Vector2.zero;
            }
            finally { GUI.matrix = previous; }
        }

        private void CreateStyles()
        {
            title = Label(game.titleFont, 40);
            title.normal.textColor = LowPolyUI.Gold;
            body = Label(game.bodyFont, 28);
            small = Label(game.bodyFont, 23);
            line = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft, fontSize = 21 };
            slot = Label(game.bodyFont, 25);
            accent = Label(game.bodyFont, 27);
            accent.normal.textColor = LowPolyUI.Gold;
            quiet = Label(game.bodyFont, 24);
            quiet.normal.textColor = LowPolyUI.Muted;
            slot.normal.textColor = LowPolyUI.Cream;
            status = new GUIStyle(slot) { alignment = TextAnchor.MiddleLeft, fontSize = 27 };
            prompt = new GUIStyle(slot) { fontSize = 29 };
            warning = new GUIStyle(prompt) { normal = { textColor = LowPolyUI.Red } };
            marker = Label(null, 12);
            marker.fontStyle = FontStyle.Bold;
            report = new GUIStyle(line) { alignment = TextAnchor.UpperLeft };
            primary = LowPolyUI.ButtonStyle(game.titleFont, 27, true);
            secondary = LowPolyUI.ButtonStyle(game.titleFont, 26, false);
        }

        private static GUIStyle Label(Font font, int size) => new GUIStyle(GUI.skin.label)
        {
            font = font, fontSize = size, alignment = TextAnchor.MiddleCenter, wordWrap = true,
            normal = { textColor = LowPolyUI.Ink }
        };

        private void Menu(ModularExpedition run, float x)
        {
            LowPolyUI.Board(new Rect(x, 130, 720, 568));
            bool contract = !string.IsNullOrEmpty(run.ObjectiveTitle);
            string tally = $"Day {run.Day}   /   Carried {run.CarriedValue} of {run.Quota}";
            if (game.Phase == GameSession.ScreenState.Briefing)
            {
                bool ready = run.Layout != null;
                GUI.Label(new Rect(x + 28, 154, 664, 56), "Endless Expedition", title);
                GUI.Label(new Rect(x + 36, 212, 648, 36), $"Day {run.Day}   /   Quota {run.Quota}   /   4 slots", accent);
                if (ready)
                {
                    LowPolyUI.Inset(new Rect(x + 44, 260, 632, 130));
                    GUI.Label(new Rect(x + 56, 268, 608, 40), contract ? run.ObjectiveTitle : "Relic hunt", body);
                    GUI.Label(new Rect(x + 56, 308, 608, 66), contract ? run.ObjectiveHint :
                        "Taking a relic wakes the house.", slot);
                    GUI.Label(new Rect(x + 36, 394, 648, 38), contract
                        ? "Finish the contract, meet quota and return to the porch."
                        : "Meet quota and return to the porch.", slot);
                    GUI.Label(new Rect(x + 44, 440, 632, 90),
                        "WASD  Move     Shift  Run     C  Sneak\nE  Interact / exit     F  Hide     T  Flashlight\n1–4  Select     G  Drop     Q  Distract", quiet);
                }
                else GUI.Label(new Rect(x + 44, 260, 632, 260), "No playable layout was selected.\n" +
                    (string.IsNullOrEmpty(run.ResultReason) ? game.Message : run.ResultReason), body);
                GUI.Label(new Rect(x + 36, 532, 648, 36), run.DebugVisible
                    ? AdaptiveDebugUI.DifficultyLabel(run.TargetDifficulty) + "   /   F3 Reroll difficulty"
                    : "Batteries restore charge. Pills restore sanity.", small);
                if (LowPolyUI.Button(new Rect(x + 44, 586, 306, 70), ready ? "Begin" : "Reroll", primary))
                {
                    if (ready) game.BeginMission();
                    else game.Restart();
                }
            }
            else if (game.Phase == GameSession.ScreenState.Paused)
            {
                GUI.Label(new Rect(x + 28, 230, 664, 70), "Expedition Paused", title);
                GUI.Label(new Rect(x + 36, 312, 648, 48), tally, accent);
                if (contract)
                {
                    GUI.Label(new Rect(x + 44, 368, 632, 40), run.ObjectiveTitle, body);
                    GUI.Label(new Rect(x + 44, 408, 632, 66), run.ObjectiveHint, slot);
                }
                GUI.Label(new Rect(x + 36, 500, 648, 46), "Returning to the menu ends this expedition.", quiet);
                if (LowPolyUI.Button(new Rect(x + 44, 586, 306, 70), "Resume", primary)) game.TogglePause();
            }
            else if (game.Phase == GameSession.ScreenState.Results)
            {
                GUI.Label(new Rect(x + 28, 154, 664, 60), game.Won ? "Day Cleared" : "Expedition Lost", title);
                GUI.Label(new Rect(x + 44, 220, 632, 40), tally, body);
                if (contract)
                    GUI.Label(new Rect(x + 44, 262, 632, 40),
                        $"{run.ObjectiveTitle}   /   {(run.ObjectiveComplete ? "Complete" : "Unfinished")}", slot);
                GUI.Label(new Rect(x + 48, 306, 624, 72), run.ResultReason, slot);
                GUI.Label(new Rect(x + 44, 382, 632, 44),
                    $"Marks earned   +{HouseProgress.LastReward}      Balance   {HouseProgress.Credits}", accent);
                LowPolyUI.Inset(new Rect(x + 44, 444, 632, 118));
                GUI.Label(new Rect(x + 58, 452, 604, 26), AdaptiveDebugUI.ResultsTitle(game.ActiveDifficulty.D), small);
                string adaptSummary = string.IsNullOrEmpty(AdaptiveDdaController.LastAdaptationSummary)
                    ? "Baseline expedition parameters active." : AdaptiveDdaController.LastAdaptationSummary;
                GUI.Label(new Rect(x + 58, 480, 604, 74), adaptSummary, line);
                if (LowPolyUI.Button(new Rect(x + 44, 586, 306, 70), game.Won ? "Next Day" : "Retry Day 1", primary)) game.Restart();
            }
            if (LowPolyUI.Button(new Rect(x + 368, 586, 308, 70), "Main Menu", secondary)) game.ShowMainMenu();
        }

        private void Hud(ModularExpedition run)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool canExtract = run.CanExtract;
            bool atExit = run.AtExit;
            LowPolyUI.Fill(new Rect(22, 22, 376, 96), Shade);
            GUI.Label(new Rect(40, 28, 340, 36),
                quotaLine.Get(run.Day, run.CarriedValue, run.Quota, (d, c, q) => $"Day {d}     Quota   {c} / {q}"), status);
            LowPolyUI.Fill(new Rect(40, 66, 340, 3), Track);
            LowPolyUI.Fill(new Rect(40, 66, 340 * Mathf.Clamp01(run.CarriedValue / (float)run.Quota), 3), LowPolyUI.Gold);
            GUI.Label(new Rect(40, 74, 340, 36), vitalsLine.Get(HudText.Percent(run.Charge), HudText.Percent(run.Sanity), 0,
                (l, s, _) => $"Light {l}%     Sanity {s}%"), status);
            if (!string.IsNullOrEmpty(run.ObjectiveTitle))
            {
                float x = run.DebugVisible ? 22 : 808;
                float y = run.DebugVisible ? 184 : 22;
                LowPolyUI.Fill(new Rect(x, y, 610, 112), Shade);
                GUI.Label(new Rect(x + 12, y + 6, 586, 36), run.ObjectiveComplete
                    ? run.ObjectiveTitle + "   /   Complete" : run.ObjectiveTitle, accent);
                GUI.Label(new Rect(x + 12, y + 42, 586, 64), run.ObjectiveHint, slot);
            }

            PlayerStamina stamina = game.player.Stamina;
            if (stamina != null && stamina.Normalized < 1f)
            {
                LowPolyUI.Fill(new Rect(22, 126, 376, 44), Shade);
                GUI.Label(new Rect(40, 130, 150, 36), stamina.Exhausted ? "Recovering" : "Stamina", status);
                LowPolyUI.Fill(new Rect(188, 145, 192, 6), Track);
                LowPolyUI.Fill(new Rect(188, 145, 192 * stamina.Normalized, 6), stamina.Exhausted ? LowPolyUI.Red : LowPolyUI.Gold);
            }

            PlayerHiding hiding = game.player.Hiding;
            string hint = null;
            if (hiding.IsHidden) hint = hiding.Compromised ? "Spotted!  [F] Leave" : "Hidden   [F] Leave";
            else if (atExit)
            {
                if (canExtract) hint = run.ConfirmingExit ? "[E] Confirm extraction" : "[E] Extract";
                else
                {
                    int shortfall = run.Quota - run.CarriedValue;
                    string missing = shortfall > 0 ? $"Quota short by {shortfall}" : "Contract unfinished";
                    if (shortfall > 0 && !run.ObjectiveComplete) missing += "   /   Rite unfinished";
                    hint = run.ConfirmingExit ? missing + "\n[E] Confirm loss. Step away to cancel."
                        : run.CarriedValue == 0 ? "Find relics inside.   [E] Abandon expedition"
                        : missing + "\n[E] Leave early and lose expedition";
                }
            }
            else
            {
                hint = run.ActionPrompt;
                if (hint == null)
                {
                    ModularPickup item = run.NearestPickup;
                    if (item != null) hint = item.Prompt;
                }
                if (hiding.NearestSpot != null) hint = hint == null ? "[F] Hide" : "[F] Hide     " + hint;
            }
            if (hint != null)
                Banner(hint, 526, (atExit && !canExtract && (run.ConfirmingExit || run.CarriedValue > 0)) || hiding.Compromised
                    ? warning : prompt, run.DebugVisible);

            if (game.HasNotification || (canExtract && !atExit))
                Banner(game.HasNotification ? game.Message : "Follow the lantern back to the porch.", 660, slot, run.DebugVisible);

            for (int i = 0; i < run.Slots.Count; i++)
            {
                ModularPickup item = run.Slots[i];
                bool selected = i == run.SelectedSlot;
                Rect box = new Rect(310 + 206 * i, 730, 202, 98);
                LowPolyUI.Inset(box);
                if (selected) LowPolyUI.Fill(new Rect(box.x + 5, box.y, box.width - 10, 4), LowPolyUI.Gold);
                GUI.Label(new Rect(box.x + 6, box.y, 32, box.height), i < SlotNumbers.Length ? SlotNumbers[i] : (i + 1).ToString(), selected ? accent : quiet);
                if (item == null) continue;
                GUI.DrawTexture(new Rect(box.x + 39, box.y + 7, 86, 86), LowPolyUI.RelicIcon(item.Kind));
                GUI.Label(new Rect(box.x + 124, box.y, 74, box.height), item.ValueText, selected ? accent : slot);
            }
            int cans = game.player.Distractions.Remaining;
            Rect keys = new Rect(310, 832, 820, 42);
            LowPolyUI.Fill(keys, Shade);
            GUI.Label(keys, keysLine.Get(cans, n => $"1–4  Select     G  Drop     Q  Distract ({n})     T  Light     Esc  Pause"), quiet);
        }

        private void Banner(string text, float y, GUIStyle style, bool debug)
        {
            interaction.text = text;
            float width = Mathf.Min(debug ? 800 : 1080, style.CalcSize(interaction).x + 48);
            float height = style.CalcHeight(interaction, width - 32) + 18;
            Rect box = new Rect((debug ? 430 : 720) - width / 2, y, width, height);
            LowPolyUI.Fill(box, Shade);
            GUI.Label(new Rect(box.x + 16, y, width - 32, height), interaction, style);
        }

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
            string text = run.Report ?? string.Empty;
            float height = Mathf.Max(viewport.height, report.CalcHeight(new GUIContent(text), 496));
            reportScroll = GUI.BeginScrollView(viewport, reportScroll, new Rect(0, 0, 496, height));
            GUI.Label(new Rect(0, 0, 496, height), text, report);
            GUI.EndScrollView();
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
