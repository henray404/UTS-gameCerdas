using System;
using SneakHouse;

public static class MonsterTacticsRulesTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    public static int Main()
    {
        // HFSM layers.
        Check(MonsterTactics.LayerOf("Patrol") == HfsmLayer.Calm && MonsterTactics.LayerOf("Peek") == HfsmLayer.Calm, "Calm layer");
        Check(MonsterTactics.LayerOf("Investigate") == HfsmLayer.Alert && MonsterTactics.LayerOf("Search") == HfsmLayer.Alert, "Alert layer");
        Check(MonsterTactics.LayerOf("Chase") == HfsmLayer.Hostile && MonsterTactics.LayerOf("Attack") == HfsmLayer.Hostile, "Hostile layer");
        Check(MonsterTactics.LayerOf("Flee") == HfsmLayer.Recover && MonsterTactics.LayerOf("Retreat") == HfsmLayer.Recover, "Recover layer");

        // Utility AI: Hider policy favors CheckHidingSpot; Speedrunner policy favors Intercept when teammate chases.
        var hiderPolicy = new StylePolicy(true, true, .45f, false, 99, false, 0f, false, false, "Hider");
        var hiderCtx = new TacticalContext
        {
            DistanceToLastKnown = 6f, MemoryAge = 5f, Suspicion = .6f, HasMemory = true,
            HasHidingSpotNearEvidence = true, HidingSpotDistance = 2f, HasUnclaimedTarget = true,
            DifficultyD = .65f, ChecksNearbyHiding = true, InterceptorEnabled = false,
            AmbushEnabled = false, Policy = hiderPolicy
        };
        UtilityDecision hiderDec = MonsterTactics.Evaluate(hiderCtx);
        Check(hiderDec.Chosen == UtilityAction.CheckHidingSpot, "Hider policy + nearby spot selects CheckHidingSpot");

        var speedPolicy = new StylePolicy(true, false, 0f, false, 99, true, .45f, false, false, "Speedrunner");
        var speedCtx = new TacticalContext
        {
            DistanceToLastKnown = 10f, MemoryAge = 6f, Suspicion = .6f, HasMemory = true,
            HasHidingSpotNearEvidence = false, HasUnclaimedTarget = true, TeammateChasing = true,
            TeammateIntercepting = false, DifficultyD = .7f, ChecksNearbyHiding = false,
            InterceptorEnabled = true, AmbushEnabled = false, Policy = speedPolicy
        };
        UtilityDecision speedDec = MonsterTactics.Evaluate(speedCtx);
        Check(speedDec.Chosen == UtilityAction.Intercept && speedDec.Role == TacticalRole.Interceptor,
            "Speedrunner policy with chasing teammate assigns Interceptor");

        // Role deduplication: if teammate is already intercepting, don't pick Intercept.
        speedCtx.TeammateIntercepting = true;
        UtilityDecision dedupDec = MonsterTactics.Evaluate(speedCtx);
        Check(dedupDec.Chosen != UtilityAction.Intercept, "Teammate role deduplication avoids duplicate Interceptor");

        // Decoy memory (Distractor adaptation).
        var decoys = new DecoyMemory();
        var distPolicy = new StylePolicy(true, false, 0f, true, 2, false, 0f, false, false, "Distractor");
        Check(!decoys.RegisterCanAndCheckIgnore(5f, 5f, 10f, distPolicy, out int c1) && c1 == 1, "First can not ignored");
        Check(decoys.RegisterCanAndCheckIgnore(5.5f, 5.2f, 20f, distPolicy, out int c2) && c2 == 2,
            "Second can at same spot ignored under Distractor policy");
        Check(!decoys.RegisterCanAndCheckIgnore(5.5f, 5.2f, 25f, StylePolicy.Inactive(1, 3), out _),
            "Cold start policy does not ignore repeat cans");

        // Flashlight flee vs immunity (12.6).
        var lowProf = DifficultyProfile.FromD(.2f);
        var highProf = DifficultyProfile.FromD(.85f);
        float exp = MonsterTactics.UpdateExposure(0f, true, 1.2f, 0f);
        Check(MonsterTactics.ShouldFleeLight(exp, lowProf), "Low D monster flees flashlight after exposure");
        Check(!MonsterTactics.ShouldFleeLight(exp, highProf), "High D >= 0.75 monster is immune to flashlight");

        // Hunter D >= 0.6 gate (14.7).
        Check(!MonsterTactics.ShouldEnableHunter(DifficultyProfile.FromD(.55f), false, false, false), "Hunter off when D < 0.6");
        Check(MonsterTactics.ShouldEnableHunter(DifficultyProfile.FromD(.60f), false, false, false), "Hunter on when D >= 0.6");
        Check(MonsterTactics.ShouldEnableHunter(DifficultyProfile.FromD(.30f), true, false, false), "Hunter on when rubber-band pressure active");
        Check(!MonsterTactics.ShouldEnableHunter(DifficultyProfile.FromD(.90f), true, false, true), "Baseline CLI overrides Hunter off");

        // Style Q-bias.
        Check(MonsterTactics.StyleHunterBias(HunterAction.CheckHidingSpot, hiderPolicy) > 0f, "Hider biases CheckHidingSpot");
        Check(MonsterTactics.StyleHunterBias(HunterAction.InterceptExit, speedPolicy) > 0f, "Speedrunner biases InterceptExit");

        // Contact sense: a bump from behind is noticed, a pass at arm's length is not.
        Check(MonsterTactics.ContactRangeMeters < MonsterTactics.AttackRangeMeters, "Contact radius sits inside attack range");
        Check(MonsterTactics.SensesContact(.6f, false, false), "Bumping an unhidden player is sensed");
        Check(!MonsterTactics.SensesContact(1.2f, false, false), "Passing behind beyond contact range is not sensed");
        Check(!MonsterTactics.SensesContact(.6f, true, false), "A hidden player is never sensed by touch");
        Check(!MonsterTactics.SensesContact(.6f, false, true), "A wall blocks the contact sense");
        Console.WriteLine("PASS: " + checks + " monster tactics assertions");
        return 0;
    }
}
