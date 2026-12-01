using System;
using SneakHouse;

public static class TelemetryRulesTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }
    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-4f;

    public static int Main()
    {
        // 3+ distinct stealth play styles produce distinct multi-label profiles (12.2).
        var ghostPerf = new PlayerPerformance(true, false, 110, 120, 0, 0, 0, 0, 3, 100, 100, 0, .2f, 0);
        StyleVector ghostStyle = PlayerProfile.ScoreMission(ghostPerf, 0, 0, 0, 4);
        Check(ghostStyle.Ghost >= .90f && ghostStyle.RiskTaker < .15f && ghostStyle.Distractor == 0f,
            "Ghost play style scores highest on Ghost");

        var hiderPerf = new PlayerPerformance(true, false, 140, 120, 2, 1, 8, 0, 3, 100, 100, 1, .3f, 0);
        StyleVector hiderStyle = PlayerProfile.ScoreMission(hiderPerf, 4, 45f, 5f, 4);
        Check(hiderStyle.Hider >= .85f && hiderStyle.Hider > hiderStyle.Ghost,
            "Hider play style scores highest on Hider");

        var distractorPerf = new PlayerPerformance(true, false, 110, 120, 3, 1, 10, 0, 3, 100, 100, 4, .2f, 0);
        StyleVector distractorStyle = PlayerProfile.ScoreMission(distractorPerf, 1, 5f, 10f, 4);
        Check(distractorStyle.Distractor >= .90f && distractorStyle.Distractor > distractorStyle.Ghost,
            "Distractor play style scores highest on Distractor");

        var speedPerf = new PlayerPerformance(true, false, 35, 120, 1, 1, 5, 0, 3, 100, 100, 0, .1f, 0);
        StyleVector speedStyle = PlayerProfile.ScoreMission(speedPerf, 0, 0f, 20f, 4);
        Check(speedStyle.Speedrunner >= .75f, "Fast win with sprint scores high on Speedrunner");

        var riskPerf = new PlayerPerformance(true, false, 95, 120, 4, 4, 45, 2, 3, 100, 100, 1, .5f, 0);
        StyleVector riskStyle = PlayerProfile.ScoreMission(riskPerf, 0, 0f, 35f, 4);
        Check(riskStyle.RiskTaker >= .75f && riskStyle.Ghost < .20f, "Aggressive chases/sprints score high on Risk-taker");

        // Cold start (< 3 missions) vs 1 vs 5 missions EMA and policy table (12.3, 12.4, 12.5).
        var profile = new PlayerProfile();
        Check(profile.Confidence == 0f && !profile.StyleAdaptationActive && !profile.EvaluatePolicy().Active,
            "Fresh profile is in cold start");

        profile.RecordMission(hiderPerf, 4, 45f, 5f, 4);
        float hiderAfter1 = profile.LongTerm.Hider;
        Check(profile.MissionCount == 1 && Near(profile.Confidence, 1f / 6f), "1 mission recorded");
        Check(!profile.StyleAdaptationActive && !profile.EvaluatePolicy().Active, "Cold start holds after 1 mission");

        profile.RecordMission(hiderPerf, 4, 45f, 5f, 4);
        Check(profile.MissionCount == 2 && !profile.StyleAdaptationActive && !profile.EvaluatePolicy().Active,
            "Cold start holds below 3 missions");

        profile.RecordMission(hiderPerf, 4, 45f, 5f, 4);
        StylePolicy activeAt3 = profile.EvaluatePolicy();
        Check(profile.StyleAdaptationActive && activeAt3.Active && activeAt3.BoostHidingChecks,
            "Adaptation activates at mission 3 with Hider policy");

        profile.RecordMission(hiderPerf, 4, 45f, 5f, 4);
        profile.RecordMission(hiderPerf, 4, 45f, 5f, 4);
        float hiderAfter5 = profile.LongTerm.Hider;
        Check(profile.MissionCount == 5 && hiderAfter5 > hiderAfter1 && Near(profile.Confidence, 5f / 6f),
            "Long-term EMA and confidence grow between 1 and 5 missions");

        // Policy table checks across Distractor, Speedrunner, Ghost, Risk-taker.
        var distProfile = new PlayerProfile(4, distractorStyle, new StyleVector(.1f, .1f, .8f, .1f, .1f));
        StylePolicy distPolicy = distProfile.EvaluatePolicy();
        Check(distPolicy.IgnoreRepeatedCans && distPolicy.RepeatedCanThreshold == 2, "Distractor policy ignores repeat cans");

        var speedProfile = new PlayerProfile(4, speedStyle, new StyleVector(.1f, .1f, .1f, .8f, .1f));
        StylePolicy speedPolicy = speedProfile.EvaluatePolicy();
        Check(speedPolicy.BoostExitIntercept && speedPolicy.ExitInterceptWeightBoost > 0f, "Speedrunner policy guards exit");

        var ghostProfile = new PlayerProfile(4, ghostStyle, new StyleVector(.8f, .1f, .1f, .1f, .1f));
        StylePolicy ghostPolicy = ghostProfile.EvaluatePolicy();
        Check(ghostPolicy.BoostPeekPatrol, "Ghost policy increases peek patrol frequency");

        var riskProfile = new PlayerProfile(4, riskStyle, new StyleVector(.1f, .1f, .1f, .1f, .8f));
        StylePolicy riskPolicy = riskProfile.EvaluatePolicy();
        Check(riskPolicy.BoostAmbushChase, "Risk-taker policy boosts ambush/chase");

        // Serialization roundtrip & malformed input rejection.
        string serialized = profile.Serialize();
        Check(PlayerProfile.TryDeserialize(serialized, out PlayerProfile loaded) &&
            loaded.MissionCount == profile.MissionCount && Near(loaded.LongTerm.Hider, profile.LongTerm.Hider),
            "Profile serialization roundtrip");
        Check(!PlayerProfile.TryDeserialize("bad|data", out _), "Malformed profile string rejected");

        // CSV formatting and comma sanitization (12.1).
        string eventRow = TelemetryCsv.FormatEventRow("m1", 12.34f, RunMode.Campaign, 3, "CanThrown", 1.5f, -2.5f, "near,wall");
        string[] eventCols = eventRow.Split(',');
        Check(eventCols.Length == TelemetryCsv.EventsHeader.Split(',').Length && eventCols[7] == "near;wall",
            "Event CSV preserves schema and sanitizes commas");

        string missionRow = TelemetryCsv.FormatMissionRow("m1", RunMode.Endless, 2, hiderPerf, 4, 45f, 5f, .55f, .72f, .61f, hiderStyle);
        Check(missionRow.Split(',').Length == TelemetryCsv.MissionsHeader.Split(',').Length,
            "Mission CSV column count matches header");

        Console.WriteLine("PASS: " + checks + " telemetry and player modeling assertions");
        return 0;
    }
}
