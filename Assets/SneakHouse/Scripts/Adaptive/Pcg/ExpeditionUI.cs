using SneakHouse.Pcg;
using UnityEngine;

namespace SneakHouse
{
    internal sealed class ExpeditionUI
    {
        private readonly GameSession game;
        private GUIStyle title, body, small, line, slot, marker, report, primary, secondary;
        private GUIStyle status, prompt, warning;
        private static readonly Color Shade = new Color(.035f, .029f, .023f, .88f);
        private static readonly Color Brass = new Color(.91f, .72f, .41f);
        private readonly GUIContent interaction = new GUIContent();
        private Vector2 reportScroll;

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
                if (game.DebugMode && live) AdaptiveDebugUI.DrawGuardCards(game, small);
                if (run.DebugVisible) Diagnostics(run);
                else reportScroll = Vector2.zero;
            }
            finally { GUI.matrix = previous; }
        }

        private void CreateStyles()
        {
            title = Label(game.titleFont, 36);
            body = Label(game.bodyFont, 24);
            small = Label(game.bodyFont, 19);
            line = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft };
            slot = Label(null, 23);
            slot.normal.textColor = LowPolyUI.Cream;
            status = new GUIStyle(slot) { alignment = TextAnchor.MiddleLeft };
            prompt = new GUIStyle(slot) { fontSize = 25, fontStyle = FontStyle.Bold };
            warning = new GUIStyle(prompt) { normal = { textColor = new Color(1f, .59f, .42f) } };
            marker = Label(null, 12);
            marker.fontStyle = FontStyle.Bold;
            report = new GUIStyle(line) { alignment = TextAnchor.UpperLeft };
            primary = LowPolyUI.ButtonStyle(game.bodyFont, 26, true);
            secondary = LowPolyUI.ButtonStyle(game.bodyFont, 24, false);
        }

        private static GUIStyle Label(Font font, int size) => new GUIStyle(GUI.skin.label)
        {
            font = font, fontSize = size, alignment = TextAnchor.MiddleCenter, wordWrap = true,
            normal = { textColor = LowPolyUI.Ink }
        };

        private void Menu(ModularExpedition run, float x)
        {
            var panel = new Rect(x, 178, 720, 528);
            LowPolyUI.Board(panel);
            if (game.Phase == GameSession.ScreenState.Briefing)
            {
                bool ready = run.Layout != null;
                GUI.Label(new Rect(x + 28, 206, 664, 70), "ENDLESS EXPEDITION", title);
                GUI.Label(new Rect(x + 36, 284, 648, 40), $"Day {run.Day}   /   Quota {run.Quota}   /   4 slots", body);
                string details = ready
                    ? "Meet the quota and return to the porch.\nTaking a relic wakes the house.\n\nWASD  Move     Shift  Run     C  Sneak\nE  Take / exit     F  Hide     T  Flashlight\n1–4  Select     G  Drop     Q  Distract"
                    : "No playable layout was selected.\n" + (string.IsNullOrEmpty(run.ResultReason) ? game.Message : run.ResultReason);
                GUI.Label(new Rect(x + 44, 329, 632, 205), details, body);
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
                GUI.Label(new Rect(x + 28, 230, 664, 70), "EXPEDITION PAUSED", title);
                GUI.Label(new Rect(x + 36, 331, 648, 56), $"Day {run.Day}  /  Carried {run.CarriedValue} of {run.Quota}", body);
                GUI.Label(new Rect(x + 36, 400, 648, 46), "Returning to the menu ends this expedition.", small);
                if (LowPolyUI.Button(new Rect(x + 44, 586, 306, 70), "Resume", primary)) game.TogglePause();
            }
            else if (game.Phase == GameSession.ScreenState.Results)
            {
                GUI.Label(new Rect(x + 28, 206, 664, 62), game.Won ? "DAY CLEARED" : "EXPEDITION LOST", title);
                LowPolyUI.Inset(new Rect(x + 44, 282, 632, 82));
                GUI.Label(new Rect(x + 56, 290, 608, 64), $"Day {run.Day}  /  Carried {run.CarriedValue} of {run.Quota}", body);
                GUI.Label(new Rect(x + 48, 372, 624, 64), run.ResultReason, body);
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
            bool met = run.CarriedValue >= run.Quota;
            LowPolyUI.Fill(new Rect(22, 22, 394, 99), Shade);
            LowPolyUI.Fill(new Rect(22, 22, 5, 99), Brass);
            GUI.Label(new Rect(44, 31, 350, 36), $"Day {run.Day}     Quota   {run.CarriedValue} / {run.Quota}", status);
            LowPolyUI.Fill(new Rect(44, 69, 350 * Mathf.Clamp01(run.CarriedValue / (float)run.Quota), 4), Brass);
            GUI.Label(new Rect(44, 77, 350, 36), $"Charge {run.Charge:P0}     Sanity {run.Sanity:P0}", status);

            PlayerStamina stamina = game.player.Stamina;
            if (stamina != null && stamina.Normalized < 1f)
            {
                LowPolyUI.Fill(new Rect(22, 128, 394, 44), Shade);
                GUI.Label(new Rect(44, 131, 155, 36), stamina.Exhausted ? "Recovering" : "Stamina", status);
                LowPolyUI.Fill(new Rect(198, 146, 196, 8), LowPolyUI.Muted);
                LowPolyUI.Fill(new Rect(198, 146, 196 * stamina.Normalized, 8), stamina.Exhausted ? LowPolyUI.Red : Brass);
            }

            PlayerHiding hiding = game.player.Hiding;
            string hint = null;
            if (hiding.IsHidden) hint = hiding.Compromised ? "Spotted!  [F] Leave" : "Hidden   [F] Leave";
            else if (run.AtExit)
            {
                if (run.ConfirmingExit)
                    hint = met ? "[E] Confirm extraction" : "[E] Confirm loss of expedition. Step away to cancel.";
                else if (run.CarriedValue == 0) hint = $"Find relics worth {run.Quota}. Return here to escape.";
                else hint = met ? "[E] Leave with quota met" : "[E] Leave early and lose expedition";
            }
            else
            {
                ModularPickup item = run.NearestPickup;
                if (item != null) hint = item.Value > 0 ? $"[E] Take {item.Label}  +{item.Value}" : $"[E] Use {item.Label}";
                if (hiding.NearestSpot != null) hint = hint == null ? "[F] Hide" : hint + "     [F] Hide";
            }
            if (hint != null)
            {
                interaction.text = hint;
                float width = Mathf.Min(1080, prompt.CalcSize(interaction).x + 52);
                Rect box = new Rect(720 - width / 2, 526, width, 54);
                LowPolyUI.Fill(box, Shade);
                bool losing = !met && run.AtExit && (run.ConfirmingExit || run.CarriedValue > 0);
                GUI.Label(box, interaction, losing || hiding.Compromised ? warning : prompt);
            }

            if (game.HasNotification || met)
            {
                Rect notice = new Rect(225, 682, 990, 54);
                LowPolyUI.Fill(notice, Shade);
                GUI.Label(notice, game.HasNotification ? game.Message : "Quota met. Follow the lantern back to the porch.", slot);
            }
            for (int i = 0; i < run.Slots.Count; i++)
            {
                ModularPickup item = run.Slots[i];
                bool selected = i == run.SelectedSlot;
                Rect box = new Rect(225 + 249 * i, 744, 243, 82);
                LowPolyUI.Fill(box, selected ? LowPolyUI.Blood : Shade);
                if (selected) LowPolyUI.Fill(new Rect(box.x, box.y, box.width, 4), Brass);
                string label = item == null ? $"{i + 1}\nEmpty" : $"{i + 1}    +{item.Value}\n{item.Label}";
                GUI.Label(box, label, slot);
            }
            int cans = game.player.Distractions.Remaining;
            LowPolyUI.Fill(new Rect(225, 832, 990, 46), Shade);
            GUI.Label(new Rect(225, 832, 990, 46), $"1–4  Select      G  Drop      Q  Distract ({cans})      T  Flashlight      Esc  Pause", slot);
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
            LowPolyUI.Fill(rect, LowPolyUI.Cream);
            GUI.Label(rect, text, marker);
        }
    }
}
