using System;
using System.Globalization;
using System.Text;
using SneakHouse.Pcg;
using UnityEngine;

namespace SneakHouse
{
    // Unified F1 AI/Hunter/Utility explainability cards & F2 DDA/Telemetry/Profile/PCG panel (P11.8, P12.6, P13.2, P13.5).
    public static class AdaptiveDebugUI
    {
        private static readonly string[] ActionShort = { "GoLast", "Sweep", "Intcp", "Ambush", "Hide", "GiveUp" };
        private static Vector2 f2Scroll;

        internal static string DifficultyLabel(float activeDifficulty)
        {
            var mode = AdaptiveDdaController.OverrideMode;
            if (mode == DdaOverrideMode.Auto && !AdaptiveDdaController.DdaEnabled) return "DDA off";
            return $"D {activeDifficulty:0.00} / {mode}";
        }

        internal static string ResultsTitle(float activeDifficulty)
        {
            if (AdaptiveDdaController.OverrideMode != DdaOverrideMode.Auto)
                return "ADAPTATION (DEBUG " + DifficultyLabel(activeDifficulty) + ")";
            return AdaptiveDdaController.DdaEnabled
                ? $"ADAPTATION (Skill {AdaptiveDdaController.CurrentSkill:0.00} | D {AdaptiveDdaController.CurrentD:0.00})"
                : "ADAPTATION (OFF — player choice)";
        }

        // F2 DDA block shared by Campaign (DrawDdaPanel) and the Endless F2 panel (ExpeditionUI):
        // input -> D before/after -> effective parameters + reason of the last update, and a live preview.
        public static string DdaStatusText(GameSession game)
        {
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "[DDA] {0} | D {1:0.00} S {2:0.00} | loss streak {3} | runs {4}\n",
                AdaptiveDdaController.OverrideMode != DdaOverrideMode.Auto ? "F3 " + AdaptiveDdaController.OverrideMode
                    : AdaptiveDdaController.DdaEnabled ? "Auto" : "Off",
                game != null ? game.ActiveDifficulty.D : AdaptiveDdaController.CurrentD, AdaptiveDdaController.CurrentSkill,
                AdaptiveDdaController.LossStreak, AdaptiveDdaController.MissionCount);
            if (game != null && game.Expedition != null)
            {
                int day = game.Expedition.Day;
                float curve = EndlessDifficulty.DayCurve(day);
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "Day {0}: route target {1:0.00} (day curve {2:0.00} {3:+0.00;-0.00;+0.00} DDA), used {4:0.00}, spawn >= {5:0.0} m\n",
                    day, AdaptiveDdaController.EndlessLayoutTarget(day), curve,
                    AdaptiveDdaController.EndlessLayoutTarget(day) - curve, game.Expedition.TargetDifficulty,
                    AdaptiveDdaController.EndlessSpawnDistance);
            }
            DdaExplanation last = AdaptiveDdaController.LastExplanation;
            sb.Append("Last update: ").Append(last != null ? last.ToDebugText() : "none this session").Append('\n');
            PlayerPerformanceTracker tr = game != null ? game.PerformanceTracker : null;
            if (tr != null && game.Phase == GameSession.ScreenState.Playing)
            {
                DdaStep preview = AdaptiveDdaController.Preview(tr.BuildSnapshot(true, false));
                if (preview != null)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "If you walked out now: score {0:0.00} (weight {1:0.00}) -> D {2:0.00}->{3:0.00}, {4}\n",
                        preview.Score, preview.Evidence, preview.DBefore, preview.DAfter, DdaExplain.RuleLabel(preview.Rule));
            }
            return sb.ToString();
        }

        public static void DrawGuardCards(GameSession game, GUIStyle small)
        {
            if (game == null || small == null) return;
            int card = 0;
            foreach (GuardBrain g in game.guards)
            {
                if (g == null || !g.gameObject.activeInHierarchy) continue;
                float x = 24 + (card % 2) * 468;
                float y = 326 + (card / 2) * 204;
                LowPolyUI.Board(new Rect(x, y, 452, 192));

                string roleText = g.hunter != null ? "Hunter(RL)" : g.Role.ToString();
                float now = Time.time;
                var sb = new StringBuilder();
                // Line 1: who, layer/state/sub-state, role, audio cue.
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "{0} / {1}:{2} ({3}) [{4}] cue:{5}\n",
                    g.characterName, g.Layer, g.State, g.SubStateLabel, roleText, g.Cue);
                // Line 2: the real reason behind the current choice.
                sb.Append("Why: ").Append(g.DecisionReason).Append('\n');
                // Line 3: senses this frame (sight/touch, hearing, lamp) and the strike gate.
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "See:{0}{1} Susp:{2:0.00} | Heard:{3} | Lamp:{4} | Strike:{5}\n",
                    g.CanSeePlayer ? "Y" : "N", g.Touching ? "+touch" : "", g.Suspicion,
                    now - g.LastHeardTime < 6f ? g.LastHeard + " " + (now - g.LastHeardTime).ToString("0.0", CultureInfo.InvariantCulture) + "s" : "-",
                    g.LampNote, g.StrikeNote);
                // Line 4: memory and the monster's signature state.
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "Mem:{0} {1}s conf:{2:0.00} | Sig:{3} | Reports:{4}\n",
                    g.MemorySource, g.HasMemory ? (now - g.LastEvidenceTime).ToString("0.0", CultureInfo.InvariantCulture) : "-",
                    g.MemoryConfidence, g.SignatureNote, game.AlertReports);

                if (g.hunter != null)
                {
                    HunterDecision h = g.hunter;
                    sb.AppendFormat(CultureInfo.InvariantCulture, "Hunter S{0} -> {1} | Q: ",
                        h.LastStateIndex, h.Decisions > 0 ? h.LastAction.ToString() : "-");
                    for (int a = 0; a < HunterContract.ActionCount; a++)
                    {
                        if (a > 0) sb.Append(' ');
                        sb.AppendFormat(CultureInfo.InvariantCulture, "{0}:{1:0.00}", ActionShort[a], h.LastQValues[a]);
                    }
                }
                else if (g.LastUtility.Scores != null)
                {
                    float[] sc = g.LastUtility.Scores;
                    sb.AppendFormat(CultureInfo.InvariantCulture,
                        "Utility Inv:{0:0.00} Srch:{1:0.00} Hide:{2:0.00} Int:{3:0.00} Amb:{4:0.00} Ret:{5:0.00}",
                        sc[0], sc[1], sc[2], sc[3], sc[4], sc[5]);
                }

                GUI.Label(new Rect(x + 16, y + 8, 424, 180), sb.ToString(), small);
                card++;
            }
        }

        public static void DrawDdaPanel(GameSession game, GUIStyle heading, GUIStyle line)
        {
            if (game == null || heading == null || line == null) return;
            var panel = new Rect(856, 22, 562, 706);
            LowPolyUI.Board(panel);
            GUI.Label(new Rect(872, 32, 530, 38), "ADAPTIVE AI & DDA DIAGNOSTICS [F2]", heading);

            DifficultyProfile prof = game.ActiveDifficulty;
            PlayerPerformanceTracker tr = game.PerformanceTracker;
            PlayerProfile pp = TelemetryLog.CurrentProfile;
            StylePolicy pol = TelemetryLog.CurrentPolicy;
            float pFail = AdaptiveDdaController.LastFailProbability;
            string pFailText = pFail >= 0f ? pFail.ToString("0.000", CultureInfo.InvariantCulture) : "n/a";
            string dirText = AdaptiveDdaController.LastDirectorReason;
            string ovr = AdaptiveDdaController.OverrideMode == DdaOverrideMode.Auto ? "Auto"
                : AdaptiveDdaController.OverrideMode.ToString();

            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "[DDA] Enabled:{0} | Override(F3):{1} | D={2:0.00} | S={3:0.00} | LastP={4}\n",
                AdaptiveDdaController.DdaEnabled, ovr, prof.D, AdaptiveDdaController.CurrentSkill,
                AdaptiveDdaController.LastPerformanceScore >= 0f ? AdaptiveDdaController.LastPerformanceScore.ToString("0.00") : "-");
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "ML P(gagal)={0} (model:{1}) | Dir: {2}\n",
                pFailText, !AdaptiveDdaController.HasMlModel ? "none"
                    : AdaptiveDdaController.Predictor.BeatsBaseline ? "JSON, bobot 0.4" : "JSON, tampilan saja: AUC < aturan", dirText);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "Params: Vis x{0:0.00} Fov x{1:0.00} Susp x{2:0.00} Hear x{3:0.00} Guards:{4} Cans{5:+#;-#;0} Bat{6:+#;-#;0} Pills{7:+#;-#;0}\n",
                prof.VisionMul, prof.FovMul, prof.SuspicionMul, prof.HearingMul,
                game.ActiveRunConfig != null ? game.ActiveRunConfig.Monsters : game.ActiveGuards,
                prof.ExtraCans, prof.ExtraBatteries, prof.ExtraSanityPills);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "Flags: HideChk={0} Hunter(D>=.6)={1} Lamp x{2:0.00} Ambush={3} | ResPatrol>={4:0.0}m\n",
                prof.ChecksNearbyHiding, prof.InterceptorRole || (tr != null && tr.RubberBand.PressureHunterActive),
                prof.LampNoticeMul, prof.AmbushUnclaimedLoot, prof.ResourceMinPatrolDistance);

            sb.Append(DdaStatusText(game));

            if (tr != null)
            {
                PlayerPerformance snap = tr.BuildSnapshot(game.Won, !game.Won && game.Finished);
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "\n[Live Metrics] Time {0:0.0}/{1:0}s ({2:0.00}) | Alerts:{3} Det:{4} Chase:{5:0.0}s Hits:{6}/{7}\n",
                    snap.ElapsedSec, snap.ReferenceSec, snap.TimeNorm, snap.Alerts, snap.TimesDetected,
                    snap.ChaseSec, snap.HitsTaken, snap.MaxHits);
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "CansUsed:{0} BatUsed:{1:0.00} Hide:{2} Retries:{3} | RubberBand: {4}\n",
                    snap.CansUsed, snap.BatteryUsed, tr.HidingEntries, snap.Retries,
                    string.IsNullOrEmpty(tr.RubberBand.LastEvent) ? "none" : tr.RubberBand.LastEvent);
            }

            StyleVector lt = pp.LongTerm;
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "\n[Player Model] Missions:{0} Conf:{1:P0} Dom:{2} | Policy: {3}\n",
                pp.MissionCount, pp.Confidence, lt.DominantName(), pol.Summary);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "Styles: Ghost:{0:0.00} Hider:{1:0.00} Distr:{2:0.00} Speed:{3:0.00} Risk:{4:0.00}\n",
                lt.Ghost, lt.Hider, lt.Distractor, lt.Speedrunner, lt.RiskTaker);

            if (game.ResourcesSpawner != null)
                sb.Append('\n').Append(game.ResourcesSpawner.FormatReport()).Append('\n');

            if (game.Expedition == null)
            {
                RuntimeNavigation nav = game.GetComponent<RuntimeNavigation>();
                if (nav != null)
                {
                    LevelMetrics m = nav.LastMetrics;
                    sb.AppendFormat(CultureInfo.InvariantCulture,
                        "\n[Campaign PCG] Score:{0:0.00} Soft:{1:0.00} | L={2:0.0}m C={3:P0} H={4} T={5:0.0}m\n",
                        nav.LastComplexityScore, m.SoftConstraintScore, m.RouteLength, m.PatrolCoverage,
                        m.NearbyHidingSpots, m.ClosestPatrolDistance);
                    if (!string.IsNullOrEmpty(nav.ValidationReport))
                        sb.Append(nav.ValidationReport).Append('\n');
                }
            }

            var viewport = new Rect(872, 76, 530, panel.yMax - 92);
            string bodyText = sb.ToString();
            float height = Mathf.Max(viewport.height, line.CalcHeight(new GUIContent(bodyText), 502));
            f2Scroll = GUI.BeginScrollView(viewport, f2Scroll, new Rect(0, 0, 502, height));
            GUI.Label(new Rect(0, 0, 502, height), bodyText, line);
            GUI.EndScrollView();
        }
    }
}
