using System;
using System.Collections.Generic;
using SneakHouse.Pcg;
using SneakHouse;

public static class AdaptivePcgRulesTests
{
    private static int checks;

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    private static void Throws<T>(Action action, string message) where T : Exception
    {
        bool threw = false;
        try { action(); } catch (T) { threw = true; }
        Check(threw, message);
    }

    public static int Main()
    {
        var easiest = new LevelMetrics(0, 0, 10, 10);
        var hardest = new LevelMetrics(100, 1, 0, 0);
        Check(Math.Abs(easiest.ComplexityScore(0, 100, 10, 10)) < .0001f,
            "Lowest route coverage with maximum hiding and patrol distance maps to zero");
        Check(Math.Abs(hardest.ComplexityScore(0, 100, 10, 10) - 1) < .0001f,
            "Longest route fully covered without hiding near patrol maps to one");
        Check(easiest.ComplexityScore(0, 100, 10, 10) >= 0 && hardest.ComplexityScore(0, 100, 10, 10) <= 1,
            "Complexity score stays in normalized range");
        Check(new LevelMetrics(50, .5f, 5, 5).ComplexityScore(0, 100, 10, 10) > .4f &&
            new LevelMetrics(50, .5f, 5, 5).ComplexityScore(0, 100, 10, 10) < .6f,
            "Midpoint metrics produce midpoint complexity");
        Check(new LevelMetrics(200, .5f, 5, 20).ComplexityScore(0, 100, 10, 10) ==
            new LevelMetrics(100, .5f, 5, 10).ComplexityScore(0, 100, 10, 10),
            "Normalization clamps out-of-range observations");

        var partialSoftConstraints = new LevelMetrics(50, .75f, 2, 5, 1, 2);
        Check(partialSoftConstraints.NearbyHidingSpots == 2 &&
            partialSoftConstraints.LootCandidatesWithNearbyHidingSpotCount == 1 &&
            partialSoftConstraints.LootCandidateCount == 2,
            "Soft-constraint metrics preserve route hides and per-loot hide coverage");
        Check(!partialSoftConstraints.EveryLootCandidateHasNearbyHidingSpot &&
            partialSoftConstraints.HasRouteSampleOutsidePatrolLineOfSight,
            "A partly covered route reports a sample outside patrol line of sight");
        var fullSoftConstraints = new LevelMetrics(50, .75f, 2, 5, 2, 2);
        Check(fullSoftConstraints.EveryLootCandidateHasNearbyHidingSpot,
            "Every loot candidate with a nearby hiding approach satisfies the soft constraint");
        var fullyVisibleRoute = new LevelMetrics(50, 1f, 2, 5, 2, 2);
        Check(!fullyVisibleRoute.HasRouteSampleOutsidePatrolLineOfSight,
            "A fully covered route has no sample outside patrol line of sight");
        Check(!new LevelMetrics(50, .75f, 0, 5, 0, 0).EveryLootCandidateHasNearbyHidingSpot,
            "No loot candidates cannot vacuously satisfy hiding coverage");
        Throws<ArgumentOutOfRangeException>(() => new LevelMetrics(1, .5f, 0, 0, 2, 1),
            "Hiding coverage cannot exceed the loot candidate count");

        LayoutCandidate[] candidates =
        {
            new LayoutCandidate("far", new LevelMetrics(0, 0, 10, 10), true),
            new LayoutCandidate("near-b", new LevelMetrics(50, .5f, 5, 5), true),
            new LayoutCandidate("near-a", new LevelMetrics(50, .5f, 5, 5), true),
            new LayoutCandidate("high", hardest, true),
            new LayoutCandidate("invalid", hardest, false)
        };
        Check(AdaptiveLayoutPicker.Select(candidates, .5f, 0, 100, 10, 10) == 2,
            "Picker selects closest valid layout and breaks ties by ordinal signature");
        Check(AdaptiveLayoutPicker.Select(candidates, 0f, 0, 100, 10, 10) == 0 &&
            AdaptiveLayoutPicker.Select(candidates, 1f, 0, 100, 10, 10) == 3,
            "Low and high D choose different valid layout candidates");
        Check(AdaptiveLayoutPicker.Select(candidates, 1f, 0, 100, 10, 10) != 4,
            "Invalid layouts never win, even when their score is closest");
        Check(AdaptiveLayoutPicker.Select(new[] { candidates[4] }, .5f, 0, 100, 10, 10) == -1,
            "Picker reports no candidate when every layout is invalid");
        Throws<ArgumentOutOfRangeException>(() => AdaptiveLayoutPicker.Select(candidates, -0.1f, 0, 100, 10, 10),
            "Difficulty target must stay in the 0..1 range");
        Throws<ArgumentOutOfRangeException>(() => easiest.ComplexityScore(5, 5, 10, 10),
            "Route normalization requires a non-empty range");
        Check(WeightedPicker.Select(new[] { 0f, 0f, 1f }, new Random(7)) == 2,
            "Zero-weight choices are never selected");
        Check(WeightedPicker.Select(new[] { 1f, 0f, 0f }, new Random(7)) == 0,
            "A single positive weight always selects its entry");
        var firstRandom = new Random(123);
        var secondRandom = new Random(123);
        IReadOnlyList<float> weights = new[] { 1f, 2f, 7f };
        for (int i = 0; i < 128; i++)
            Check(WeightedPicker.Select(weights, firstRandom) == WeightedPicker.Select(weights, secondRandom),
                "Weighted choice sequence must be reproducible from the same seed");
        Throws<ArgumentOutOfRangeException>(() => WeightedPicker.Select(new[] { 0f, 0f }, new Random(1)),
            "All-zero weights must be rejected");
        Throws<ArgumentOutOfRangeException>(() => WeightedPicker.Select(new[] { -1f, 1f }, new Random(1)),
            "Negative weights must be rejected");
        Throws<ArgumentOutOfRangeException>(() => WeightedPicker.Select(new[] { float.NaN }, new Random(1)),
            "NaN weights must be rejected");
        Throws<ArgumentNullException>(() => WeightedPicker.Select(null, new Random(1)),
            "Null weights must be rejected");
        Throws<ArgumentOutOfRangeException>(() => new LevelMetrics(1, 1.1f, 0, 0),
            "Patrol coverage outside 0..1 is rejected");

        for (int day = 1; day <= 15; day++)
        {
            float d = ExpeditionRules.Difficulty(day);
            Check(d >= 0f && d <= 1f, "Expedition difficulty stays in 0..1");
            Check(ExpeditionRules.RoomCount(day) >= 12, "Expedition room count stays >= 12");
            Check(ExpeditionRules.Quota(day) >= 96, "Expedition quota is positive");
            Check(ExpeditionRules.NextDay(day, true) == day + 1, "Winning advances endless day");
            Check(ExpeditionRules.NextDay(day, false) == 1, "Losing resets endless to day 1");
        }
        Check(ExpeditionRules.Quota(3) > ExpeditionRules.Quota(1) &&
            ExpeditionRules.Difficulty(4) > ExpeditionRules.Difficulty(1),
            "Higher endless days scale quota and difficulty");
        Check(ExpeditionRules.LootValue(6) > ExpeditionRules.LootValue(1),
            "Deeper rooms yield higher relic value");

        // Soft constraint score (10.1).
        Check(fullSoftConstraints.SoftConstraintScore > partialSoftConstraints.SoftConstraintScore,
            "Full hiding coverage scores higher on soft constraints");
        Check(fullyVisibleRoute.SoftConstraintScore < fullSoftConstraints.SoftConstraintScore,
            "Fully patrol-exposed route scores lower on soft constraints");

        // ResourceSpawnRules (9.2 & 10.2 repair).
        var lowProf = DifficultyProfile.FromD(.1f);
        var highProf = DifficultyProfile.FromD(.9f);
        ResourceSpawnRules.ComputeTargetCounts(lowProf, 1, 1, 2, out int lowBat, out int lowPills, out int lowCans);
        ResourceSpawnRules.ComputeTargetCounts(highProf, 1, 1, 2, out int highBat, out int highPills, out int highCans);
        Check(lowBat >= highBat && lowPills >= highPills && lowCans > highCans,
            "Low D allocates more resources than high D");

        var patrols = new[] { new ResourcePoint(0f, 0f, 0f) };
        var hides = new[] { new ResourcePoint(10f, 0f, 0f) };
        var candidatesList = new[]
        {
            new ResourcePoint(1f, 0f, 0f),   // too close to patrol (< 5m)
            new ResourcePoint(10.2f, 0f, 0f),// inside hiding spot (< 0.9m)
            new ResourcePoint(6f, 0f, 0f),   // valid
            new ResourcePoint(7f, 0f, 0f),   // within 3m of 6,0 -> relaxed in pass 3
        };
        var reqs = new[] { ResourceKind.Battery, ResourceKind.SanityPills };
        var repairLogs = new List<string>();
        List<ResourcePlacementDecision> plan = ResourceSpawnRules.Plan(candidatesList, patrols, hides, reqs, 5f, repairLogs);
        int acceptedCount = 0;
        bool sawPatrolRejection = false;
        bool sawHideRejection = false;
        foreach (ResourcePlacementDecision d in plan)
        {
            if (d.Accepted) acceptedCount++;
            else if (d.Reason.Contains("patrol")) sawPatrolRejection = true;
            else if (d.Reason.Contains("hiding")) sawHideRejection = true;
        }
        Check(acceptedCount == 2 && sawPatrolRejection && sawHideRejection && repairLogs.Count >= 1,
            "ResourceSpawnRules rejects patrol/hiding violations and logs repair relaxation");

        // Weighted monster/loot frequency across 100 seeds (9.3).
        float[] monsterWeights = { 4f, 2f, 1f, 1f };
        int[] monsterFreq = new int[4];
        for (int s = 0; s < 100; s++)
            monsterFreq[WeightedPicker.Select(monsterWeights, new Random(s * 31 + 7))]++;
        Check(monsterFreq[0] > monsterFreq[2] && monsterFreq[0] > monsterFreq[3],
            "Higher weighted monster appears more frequently across 100 seeds");
        Console.WriteLine("MONSTER WEIGHT FREQUENCY (100 seeds): W0=" + monsterFreq[0] +
            ", W1=" + monsterFreq[1] + ", W2=" + monsterFreq[2] + ", W3=" + monsterFreq[3]);

        Console.WriteLine("PASS: " + checks + " adaptive PCG assertions");
        return 0;
    }
}
