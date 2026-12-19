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
        int rank = 0;
        float nearest = float.PositiveInfinity;
        Check(SignatureRules.Prefer(false, false, 3, ref rank, ref nearest) &&
              SignatureRules.Prefer(false, false, 2, ref rank, ref nearest) &&
              SignatureRules.Prefer(false, true, 4, ref rank, ref nearest) &&
              SignatureRules.Prefer(true, false, 6, ref rank, ref nearest) &&
              !SignatureRules.Prefer(false, true, 1, ref rank, ref nearest) &&
              !SignatureRules.Prefer(true, false, 6, ref rank, ref nearest), "Stable signature priority");
        SignatureRules.Grade(.7f, out float vignette, out float fade);
        Check(vignette == 0 && fade == 0, "Healthy grade");
        SignatureRules.Grade(.4f, out vignette, out fade);
        Check(vignette == .08f && fade == .05f, "Mid grade");
        SignatureRules.Grade(-1, out vignette, out fade);
        Check(Math.Abs(vignette - .15f) < .00001f && fade == .1f, "Grade cap");
        Check(SignatureRules.Stomp(false, .675f) == 0 && SignatureRules.Stomp(true, .59f) == 0 &&
              SignatureRules.Stomp(true, .675f) > .999f && SignatureRules.Stomp(true, .76f) == 0, "Lock impulse");
        GlareState ghostState = new GlareState { AdaptedUntil = 5, LitSec = .75f };
        Check(SignatureRules.Ghost(false, 6, ghostState) == 0 && SignatureRules.Ghost(true, 4, ghostState) == 0 &&
              SignatureRules.Ghost(true, 5, ghostState) == .75f, "Ghost respects adaptation");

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

        // The universal flashlight flee and the D>=0.75 immunity are gone (light is a navigation tool).
        Check(typeof(MonsterTactics).GetMethod("ShouldFleeLight") == null && typeof(MonsterTactics).GetMethod("UpdateExposure") == null,
            "No flee-from-light rule remains");
        Check(typeof(DifficultyProfile).GetProperty("FlashlightImmune") == null, "No D-based light immunity flag remains");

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
        LightChecks();
        HearingChecks();
        MemoryChecks();
        HidingChecks();
        StrikeChecks();
        ChargeChecks();
        FloorChecks();
        SpawnChecks();
        ExitChecks(hiderPolicy);
        SignatureChecks();
        Console.WriteLine("PASS: " + checks + " monster tactics assertions");
        return 0;
    }

    private static BeamGlance Facing(float distance, bool occluded = false) => new BeamGlance
    {
        LampOn = true, Occluded = occluded, Distance = distance, LampBearingDeg = 5f, BeamOffAxisDeg = 5f,
        MonsterFov = 120f, MonsterVision = 9f
    };

    private static float SecondsToReveal(BeamGlance g, MonsterTraits t, float mul, float limit)
    {
        float exposure = 0f;
        for (float time = 0f; time < limit; time += .05f)
        {
            exposure = LightRules.UpdateExposure(exposure, LightRules.NoticeRate(g, t, mul), .05f);
            if (LightRules.Reveals(exposure, time, -100f)) return time;
        }
        return float.PositiveInfinity;
    }

    private static void LightChecks()
    {
        MonsterTraits warden = MonsterTraits.For(MonsterKind.Warden);
        MonsterTraits hollow = MonsterTraits.For(MonsterKind.Hollow);
        BeamGlance g = Facing(6f);
        Check(LightRules.NoticeRate(g, warden, 1f) > 0f, "A monster facing a lamp pointed at it notices it");
        Check(LightRules.NoticeRate(Facing(6f, true), warden, 1f) == 0f, "An occluded lamp is never noticed");
        BeamGlance off = g; off.LampOn = false;
        Check(LightRules.NoticeRate(off, warden, 1f) == 0f, "A lamp that is off is never noticed");
        Check(LightRules.NoticeRate(Facing(9f * warden.LampSightMul + .5f), warden, 1f) == 0f, "A lamp beyond lamp-sight range is not noticed");
        BeamGlance back = g; back.LampBearingDeg = 170f;
        Check(LightRules.NoticeRate(back, warden, 1f) == 0f, "A beam on a monster's back means nothing to it");
        Check(LightRules.NoticeRate(back, hollow, 1f) > 0f, "Only the Hollow Man feels a beam on its body");
        BeamGlance spill = g; spill.BeamOffAxisDeg = 70f;
        Check(LightRules.NoticeRate(spill, warden, 1f) < LightRules.NoticeRate(g, warden, 1f), "Spill is noticed slower than a beam in the face");
        Check(LightRules.NoticeRate(Facing(3f), warden, 1f) > LightRules.NoticeRate(Facing(9f), warden, 1f), "Nearer lamps are noticed faster");

        float near = SecondsToReveal(Facing(3f), warden, 1f, 10f), far = SecondsToReveal(Facing(11f), warden, 1f, 10f);
        Check(near >= .3f && near <= 1.2f && far > near && far <= 3f, "Reveal takes time and depends on distance: " + near + "s / " + far + "s");
        Check(float.IsPositiveInfinity(SecondsToReveal(Facing(3f, true), warden, 1f, 30f)), "Behind a wall the lamp never reveals");
        Check(SecondsToReveal(Facing(6f), warden, .75f, 10f) > SecondsToReveal(Facing(6f), warden, 1f, 10f), "Relief multiplier slows lamp notice");
        Check(LightRules.RevealSuspicion < 1f && LightRules.RevealSuspicion > .35f, "A lamp sighting starts an investigation, not a chase");
        Check(LightRules.LeadErrorMeters(10f) > .5f && LightRules.LeadErrorMeters(2f) < LightRules.LeadErrorMeters(10f),
            "Lamp lead is approximate and vaguer with distance (no GPS)");
        Check(!LightRules.Reveals(1.1f, 5f, 4f) && LightRules.Reveals(1.1f, 7f, 4f), "Reveal cooldown prevents re-triggering every frame");
        float e = LightRules.UpdateExposure(.9f, 0f, 1f);
        Check(e < .9f && e >= 0f, "Exposure decays in darkness");

        // Toggling cannot stunlock: Hollow glare is capped and habituates; quick flicks do not reset it.
        float[] onPeriods = { .2f, .5f, 1.4f, 30f };
        float[] offPeriods = { .2f, .5f, .2f, 0f };
        for (int p = 0; p < onPeriods.Length; p++)
        {
            var state = new GlareState();
            float slowed = 0f, run = 0f, longest = 0f, t = 0f, dt = .05f;
            while (t < 30f)
            {
                float cycle = onPeriods[p] + offPeriods[p];
                bool lit = offPeriods[p] <= 0f || (t % cycle) < onPeriods[p];
                bool slow = GlareRules.Step(ref state, lit, t, dt);
                if (slow) { slowed += dt; run += dt; longest = Math.Max(longest, run); } else run = 0f;
                t += dt;
            }
            Check(longest <= GlareRules.GlareMaxSec + .06f && slowed / 30f <= .3f,
                "Beam toggling pattern " + p + " slows Hollow at most " + (slowed / 30f).ToString("0.00") + " of the time");
        }
        var fresh = new GlareState();
        Check(GlareRules.Step(ref fresh, true, 0f, .1f), "A held beam does stagger the Hollow Man at first");

        // Lamp sighting has the same pitch gate as Sees: a lamp straight through a floor or ceiling is not seen.
        BeamGlance above = Facing(3.4f); above.VerticalGap = 3.1f; above.FlatDistance = 1.2f;
        Check(LightRules.NoticeRate(above, warden, 1f) == 0f, "A lamp one floor up, 1.2 m across, is not seen through the ceiling");
        BeamGlance below = Facing(3.6f); below.VerticalGap = -3.4f; below.FlatDistance = 1f;
        Check(LightRules.NoticeRate(below, hollow, 1f) == 0f, "A lamp one floor down is not seen through the floor either");
        BeamGlance stair = Facing(5f); stair.VerticalGap = 2f; stair.FlatDistance = 4.6f;
        Check(LightRules.NoticeRate(stair, warden, 1f) > 0f, "A lamp up the open annex stair (slope ~0.6) is still seen");
    }

    private static void HearingChecks()
    {
        Check(SenseRules.SightPitchOk(3f, 4f), "a stair run 3 m up over 4 m stays visible");
        Check(!SenseRules.SightPitchOk(3f, 1f), "a player one floor up and 1 m across is not seen through the floor");
        Check(!SenseRules.SightPitchOk(-3f, 2f), "a player one floor down and 2 m across is not seen through the floor");
        Check(SenseRules.SightPitchOk(.2f, 0f), "same-height targets are unaffected");
        Check(SenseRules.PointBlank(2f, 10f, false), "a walking player 2 m in front is noticed at once");
        Check(!SenseRules.PointBlank(2f, 10f, true) && SenseRules.PointBlank(1.2f, 10f, true), "a sneaking player must be closer");
        Check(!SenseRules.PointBlank(1f, 90f, false), "point blank needs the front cone; a touch from the side only startles");
        Check(SenseRules.ReactionMul(SenseRules.PointBlankMeters) == SenseRules.QuickNoticeMul &&
            SenseRules.ReactionMul(SenseRules.QuickNoticeMeters) == 1f && SenseRules.ReactionMul(20f) == 1f,
            "close sightings build suspicion faster; far ones keep the level's pace");
        Check(SenseRules.ReactionMul(3f) > SenseRules.ReactionMul(5f), "the closer the player, the faster the reaction");
        Check(MonsterTactics.ReactiveChaseSpeed(2.35f) > 2.6f && MonsterTactics.ReactiveChaseSpeed(3.05f) < 4.2f,
            "every level's chase outpaces a walk but not a sprint");
        Check(MonsterTactics.ReactiveLoseSight(.6f) == MonsterTactics.MinChaseMemorySec && MonsterTactics.ReactiveLoseSight(3f) == 3f,
            "a chase survives a brief loss of sight");
        float open = SenseRules.HearingReach(6f, 1f, 1f, false, false, false);
        float wall = SenseRules.HearingReach(6f, 1f, 1f, false, true, false);
        float floor = SenseRules.HearingReach(6f, 1f, 1f, false, true, true);
        Check(SenseRules.Hears(5f, open) && !SenseRules.Hears(5f, wall), "A wall muffles footsteps out of earshot");
        Check(floor < wall, "A floor muffles more than a wall");
        Check(SenseRules.WallMuffle == SoundPropagation.WallFactor && Math.Abs(wall - 6f * SoundPropagation.WallFactor) < 1e-4f,
            "Footsteps through a wall use the shared wall factor (same as audio playback)");
        Check(SenseRules.HearingReach(6f, 1f, 1.4f, false, false, false) > open, "Hare ears reach further");
        Check(SenseRules.HearingReach(20f, .5f, .5f, true, true, false) > SenseRules.HearingReach(20f, 1f, 1f, false, true, false),
            "A thrown can ignores level/ear scaling and is only lightly muffled");
        Check(SenseRules.LocateErrorMeters(1f, false, false, true) > SenseRules.LocateErrorMeters(1f, false, false, false),
            "Muffled sounds are placed less precisely");
        Check(SenseRules.LocateErrorMeters(1f, true, false, true) == 0f && SenseRules.LocateErrorMeters(1f, false, true, false) == 0f,
            "Hare ears and can impacts are exact");
        Check(SenseRules.SightGainMul(true) > SenseRules.SightGainMul(false), "A lit lamp makes the carrier easier to spot inside the cone");
    }

    private static void MemoryChecks()
    {
        Check(MemoryRules.Confidence(0f) == 1f && Math.Abs(MemoryRules.Confidence(10f) - .5f) < 1e-4f && MemoryRules.Confidence(25f) == 0f,
            "Memory confidence decays linearly");
        Check(!MemoryRules.ShouldForget(19f) && MemoryRules.ShouldForget(20f), "Memory is forgotten after the horizon");
        Check(MemoryRules.OnNewLead(HfsmLayer.Hostile, false, true, 8f, 5f) == LeadResponse.Refresh,
            "A footstep never demotes a chase; it only refreshes the lead");
        Check(MemoryRules.OnNewLead(HfsmLayer.Hostile, true, true, 8f, 5f) == LeadResponse.Ignore, "A committed strike/recovery ignores noise");
        Check(MemoryRules.OnNewLead(HfsmLayer.Alert, false, true, 1f, 5f) == LeadResponse.Refresh, "Same lead refreshes without re-pathing");
        Check(MemoryRules.OnNewLead(HfsmLayer.Alert, false, true, 6f, .3f) == LeadResponse.Refresh, "Minimum dwell stops footstep thrash");
        Check(MemoryRules.OnNewLead(HfsmLayer.Alert, false, true, 6f, 1f) == LeadResponse.Redirect, "A distinct lead after the dwell redirects");
        Check(MemoryRules.OnNewLead(HfsmLayer.Calm, false, false, float.PositiveInfinity, 30f) == LeadResponse.Restart, "A calm monster starts investigating");
        Check(MemoryRules.OnNewLead(HfsmLayer.Recover, false, true, 6f, 2f) == LeadResponse.Restart, "A returning monster can be drawn back");
    }

    private static void HidingChecks()
    {
        MonsterTraits crawler = MonsterTraits.For(MonsterKind.Crawler), warden = MonsterTraits.For(MonsterKind.Warden);
        Check(HideCheckRules.ShouldInspect(warden, true, 9f, 18f, false, false), "A witnessed hide is always checked");
        Check(HideCheckRules.ShouldInspect(crawler, false, 2.5f, 5f, false, false), "Crawler sniffs a spot near fresh evidence");
        Check(!HideCheckRules.ShouldInspect(warden, false, 2.5f, 5f, false, false), "Other monsters ignore an unwitnessed spot 2.5 m away");
        Check(!HideCheckRules.ShouldInspect(crawler, false, 2.5f, 10f, false, false), "Old evidence does not lead the Crawler to a spot");
        Check(HideCheckRules.ShouldInspect(warden, false, 1f, 2f, false, false), "Evidence right at a spot gets it checked");
        Check(!HideCheckRules.ShouldInspect(warden, false, 3f, 2f, false, false) && HideCheckRules.ShouldInspect(warden, false, 3f, 2f, true, true),
            "A deliberate (Utility) check with the DDA flag reaches a bit further, still evidence-based");
        Check(!HideCheckRules.ShouldInspect(warden, false, 8f, 1f, true, true), "No monster checks a spot far from any evidence");
        Check(crawler.InspectSec > warden.InspectSec, "Crawler's sniff is longer (a readable warning)");
    }

    private static StrikeCheck Base() => new StrikeCheck
    {
        Hostile = false, Suspicion = .55f, Sees = false, Touching = true, BearingDeg = 170f, Distance = .6f,
        Reach = MonsterTactics.AttackRangeMeters, VerticalGap = 0f, Now = 50f, CooldownUntil = 0f, SharedGraceUntil = 0f, ArrivalGraceUntil = 0f
    };

    private static void StrikeChecks()
    {
        StrikeCheck c = Base();
        Check(!AttackRules.CanBeginStrike(c, out string why) && why == "turning toward touch", "A touch from behind turns the monster, it does not strike blind");
        c.BearingDeg = 20f; c.Sees = true;
        Check(AttackRules.CanBeginStrike(c, out _), "Face to face inside contact range starts a wind-up");
        c = Base(); c.Touching = false; c.Sees = true; c.BearingDeg = 10f; c.Distance = 1.2f; c.Suspicion = .2f;
        Check(!AttackRules.CanBeginStrike(c, out why) && why == "not alarmed yet", "An unalarmed monster does not strike at arm's length");
        c.Hostile = true;
        Check(AttackRules.CanBeginStrike(c, out _), "A chasing monster strikes in reach");
        StrikeCheck h = c; h.PlayerHidden = true;
        Check(!AttackRules.CanBeginStrike(h, out _), "No strike on a hidden player");
        h = c; h.VerticalGap = 2.8f;
        Check(!AttackRules.CanBeginStrike(h, out why) && why == "target on another floor", "No cross-floor strike");
        h = c; h.SharedGraceUntil = 51f;
        Check(!AttackRules.CanBeginStrike(h, out why) && why == "another monster just struck", "No chain hit from a second monster");
        h = c; h.ArrivalGraceUntil = 52f;
        Check(!AttackRules.CanBeginStrike(h, out _), "A just-arrived monster cannot strike");
        h = c; h.CooldownUntil = 52f;
        Check(!AttackRules.CanBeginStrike(h, out _), "Own cooldown blocks a new strike");

        Check(AttackRules.Resolve(true, true, false, 0f, .5f, 34f) == StrikeOutcome.Wound, "Non-fatal hit wounds");
        Check(AttackRules.Resolve(true, true, false, 0f, .3f, 34f) == StrikeOutcome.Fatal, "Hit that empties sanity is fatal");
        Check(AttackRules.Resolve(false, true, false, 0f, .1f, 34f) == StrikeOutcome.Miss, "Out of reach at the end of the wind-up misses");
        Check(AttackRules.Resolve(true, true, true, 0f, .1f, 34f) == StrikeOutcome.Miss, "Hiding during the wind-up makes it miss");
        Check(AttackRules.Resolve(true, true, false, 3f, .1f, 34f) == StrikeOutcome.Miss, "Different floor at the end of the wind-up misses");

        Check(AttackRules.WindupCancels(true, true, .5f, 1.4f, 0f), "Wind-up cancels when the target hides");
        Check(AttackRules.WindupCancels(false, true, 3f, 1.4f, 0f), "Wind-up cancels when the target is far away");
        Check(!AttackRules.WindupCancels(false, false, 1f, 1.4f, 0f), "A brief LOS blink in reach does not cancel");
        Check(AttackRules.WindupCancels(false, false, 2f, 1.4f, 0f), "Out of sight and out of reach cancels");
        Check(AttackRules.SharedHitGraceSec >= 2f && AttackRules.ArrivalGraceSec >= 2f, "Grace windows are long enough to react");
    }

    private static void ChargeChecks()
    {
        Check(ChargeRules.ShouldWind(true, 6f, .95f, 0f, true), "Bull winds a charge down a straight, clear lane");
        Check(!ChargeRules.ShouldWind(true, 6f, .5f, 0f, true), "No charge around a corner");
        Check(!ChargeRules.ShouldWind(true, 1.5f, 1f, 0f, true), "No charge at point-blank range");
        Check(!ChargeRules.ShouldWind(true, 6f, 1f, 0f, false), "No charge when the lane is blocked");
        Check(!ChargeRules.ShouldWind(false, 6f, 1f, 0f, true), "No charge without sight");
        Check(!ChargeRules.ShouldWind(true, 6f, 1f, 3f, true), "No charge at another floor");
        Check(ChargeRules.Connects(.5f, .3f, 0f, false), "A target in the lane is hit");
        Check(!ChargeRules.Connects(.5f, 1.5f, 0f, false), "A sidestep out of the lane avoids the charge");
        Check(!ChargeRules.Connects(-1f, 0f, 0f, false), "The bull cannot hit what is behind it");
        Check(!ChargeRules.Connects(.91f, 0f, 0f, true), "A charge stopped by a wall cannot hit a player flush behind it");
        Check(ChargeRules.WindupSec >= .6f && ChargeRules.Speed(3.05f) <= ChargeRules.MaxSpeed, "Charge is telegraphed and speed-capped");
        // The charge obeys the strike timers (R1 P2-8d): arrival grace, its own strike recovery, the shared grace.
        Check(ChargeRules.Ready(10f, 5f, 5f, 5f, 5f), "A settled bull may charge");
        Check(!ChargeRules.Ready(10f, 12f, 5f, 5f, 5f), "No charge inside the arrival grace");
        Check(!ChargeRules.Ready(10f, 5f, 11f, 5f, 5f), "No charge while recovering from its last strike");
        Check(!ChargeRules.Ready(10f, 5f, 5f, 10.5f, 5f), "No charge right after another monster's hit");
        Check(!ChargeRules.Ready(10f, 5f, 5f, 5f, 13f), "No charge during the charge cooldown");
        var fresh = new StrikeCheck { Hostile = true, Sees = true, Distance = 1f, Reach = 1.4f, Now = 10f, ArrivalGraceUntil = 12f };
        Check(!AttackRules.CanBeginStrike(fresh, out _) && !ChargeRules.Ready(fresh.Now, fresh.ArrivalGraceUntil, 0f, 0f, 0f),
            "Strike and charge agree on the arrival grace");
    }

    // One floor band, and floor muffling only where a floor is actually between source and listener (R2 P2-6).
    private static void FloorChecks()
    {
        Check(SenseRules.FloorBandMeters == FloorBands.SameFloorMeters, "Senses use the shared same-floor band");
        Check(FloorBands.SameFloorMeters < 3.15f * .5f, "The same-floor band is under half the lowest storey (annex 3.15 m)");
        Check(FloorBands.SameFloorMeters < FloorBands.PlacementSpacingMeters && FloorBands.PlacementSpacingMeters < FloorBands.PickupReachMeters &&
            FloorBands.PickupReachMeters < FloorBands.CaptionAboveBelowMeters && FloorBands.CaptionAboveBelowMeters < 3.15f,
            "Every named band stays inside one storey");
        // Annex stair: 3.15 m up over 5.3 m, open air. A player 60 % up is 1.9 m above a monster at the foot.
        Check(!SenseRules.FloorBetween(1.9f, 3.2f, false, 0f), "A player high on the open stair is not behind a floor");
        Check(!SenseRules.FloorBetween(3.15f, 5.3f, false, 0f), "A player at the stair head over open air is not behind a floor");
        Check(SenseRules.FloorBetween(3.15f, 2f, true, -1f), "The annex deck between them is a floor");
        Check(SenseRules.FloorBetween(-3.15f, 2.5f, true, 1f), "Hearing down through a floor is muffled too");
        Check(SenseRules.FloorBetween(3.6f, 1f, false, 0f), "Straight down through a slab with no collider still counts as a floor");
        Check(!SenseRules.FloorBetween(2f, 8f, true, 0f), "Off-band behind a wall (hit normal horizontal) is a wall, not a floor");
        Check(!SenseRules.FloorBetween(.5f, 1f, true, -1f), "Same band never gets the floor muffle");
        float stair = SenseRules.HearingReach(6f, 1f, 1f, false, false, SenseRules.FloorBetween(1.9f, 3.2f, false, 0f));
        Check(stair == SenseRules.HearingReach(6f, 1f, 1f, false, false, false) &&
            SenseRules.LocateErrorMeters(1f, false, false, false) == 1f, "Open-stair footsteps: full reach, normal locate error");
    }

    // Monster arrivals (R2 P2-5, R1 P2-2): floor-aware, and the DDA spawn distance acts on the player's floor.
    private static void SpawnChecks()
    {
        Check(Math.Abs(SpawnRules.Clearance(8f) - 12f) < 1e-4f, "Neutral D keeps the 12 m same-floor rule");
        // Same floor, 10.5 m straight and a 14 m walk: fine at the hardest D (6.5 m), too close at the easiest (9.6 m).
        Check(SpawnRules.Allows(6.5f, 10.5f, 10.5f, 0f, 14f, 14f, out _), "Hard D lets a monster arrive 10.5 m away on the same floor");
        Check(!SpawnRules.Allows(9.6f, 10.5f, 10.5f, 0f, 14f, 14f, out _), "Easy D keeps it farther than 10.5 m");
        Check(!SpawnRules.Allows(8f, 8.5f, 8.5f, 0f, -1f, -1f, out _), "Same floor inside the clearance is rejected even without a path");
        Check(!SpawnRules.Allows(8f, 12.5f, 12.5f, .2f, 9f, 9f, out _), "Same floor: a short walk around a wall is rejected");
        Check(SpawnRules.Allows(8f, 12.5f, 12.5f, .2f, 16f, 16f, out _), "Same floor, far by line and by foot");
        // Player in the annex room (3.15 m up). Monster at the stair foot: 7.4 m flat, 13 m walk, climbing right away.
        float straight = (float)Math.Sqrt(7.4 * 7.4 + 3.15 * 3.15);
        Check(!SpawnRules.Allows(8f, straight, 7.4f, -3.15f, 13f, .4f, out string why) && why.Contains("climb"),
            "Never at the foot of the player's only way down: " + why);
        Check(!SpawnRules.Allows(8f, straight, 7.4f, -3.15f, 11f, 9f, out _), "Other floor still needs the clearance on foot");
        Check(SpawnRules.Allows(8f, 9f, 8f, -3.15f, 22f, 9f, out _), "Other floor, far on foot and away from the stair foot");
        Check(!SpawnRules.Allows(8f, 9f, 8f, -3.15f, -1f, -1f, out _), "Other floor without a complete route is not judged safe");
        Check(!SpawnRules.Allows(8f, 6f, 6f, -3.15f, 30f, 20f, out _), "Never inside the straight spawn distance");

        // Route: spawn at (0,0,0) -> stair foot (8,0,0) -> stair head (13.3,3.15,0) -> annex room (17,3.15,0).
        float[] route = { 0f, 0f, 0f, 8f, 0f, 0f, 13.3f, 3.15f, 0f, 17f, 3.15f, 0f };
        float rampRun = (float)Math.Sqrt(5.3 * 5.3 + 3.15 * 3.15);
        Check(Math.Abs(SpawnRules.Length(route, 4) - (8f + rampRun + 3.7f)) < 1e-3f, "Route length sums the corners");
        float toClimb = SpawnRules.WalkToClimb(route, 4);
        Check(toClimb > 8f && toClimb < 8f + rampRun * .15f, "The climb starts just up the stair foot: " + toClimb);
        float[] downhill = { 0f, 3.15f, 0f, 4f, 3.15f, 0f, 9.3f, 0f, 0f };
        Check(SpawnRules.WalkToClimb(downhill, 3) > 4f && SpawnRules.WalkToClimb(downhill, 3) < 5f, "A descent also counts as leaving the floor");
        float[] flat = { 0f, 0f, 0f, 5f, .1f, 0f, 9f, 0f, 3f };
        Check(Math.Abs(SpawnRules.WalkToClimb(flat, 3) - SpawnRules.Length(flat, 3)) < 1e-4f, "A route on one floor never climbs");
    }

    private static void ExitChecks(StylePolicy policy)
    {
        MonsterTactics.InterceptPost(3f, 0f, 0f, 0f, out float x, out float z);
        Check(Math.Sqrt(x * x + z * z) >= MonsterTactics.MinExitStandoffMeters - 1e-3, "Intercept post never sits on the exit");
        MonsterTactics.InterceptPost(20f, 0f, 0f, 0f, out x, out z);
        Check(Math.Abs(x - 8f) < 1e-3f && Math.Abs(z) < 1e-3f, "Far lead: post is 60% of the way to the exit");
        var ctx = new TacticalContext
        {
            DistanceToLastKnown = 10f, MemoryAge = 6f, Suspicion = .6f, HasMemory = true, HasUnclaimedTarget = false,
            TeammateChasing = true, DifficultyD = .7f, InterceptorEnabled = true, Policy = policy
        };
        Check(MonsterTactics.Evaluate(ctx).Chosen == UtilityAction.Intercept, "Interceptor picks Intercept when ready");
        ctx.InterceptOnCooldown = true;
        Check(MonsterTactics.Evaluate(ctx).Chosen != UtilityAction.Intercept, "Intercept cooldown stops exit camping");
        Check(MonsterTactics.LayerOf("Charge") == HfsmLayer.Hostile, "Charge is a hostile state");
    }

    private static void SignatureChecks()
    {
        int charge = 0, glare = 0, exact = 0, body = 0;
        float widestSniff = 0f, longestWindup = 0f; MonsterKind sniffer = MonsterKind.Training, lunger = MonsterKind.Training;
        for (int k = 0; k < 6; k++)
        {
            MonsterTraits t = MonsterTraits.For((MonsterKind)k);
            Check(t.Kind == (MonsterKind)k && !string.IsNullOrEmpty(t.Signature), "Traits table row " + k);
            Check(t.WindupSec >= .35f && t.RecoverAfterMissSec > 0f && t.RecoverAfterHitSec >= 1.5f, "Every attack is telegraphed and recovers: " + k);
            if (t.ChargeAttack) charge++;
            if (t.GlareSlows) glare++;
            if (t.ExactHearing) exact++;
            if (t.FeelsBeamOnBody) body++;
            if (t.SniffRadius > widestSniff) { widestSniff = t.SniffRadius; sniffer = t.Kind; }
            if (t.WindupSec > longestWindup) { longestWindup = t.WindupSec; lunger = t.Kind; }
        }
        Check(charge == 1 && MonsterTraits.For(MonsterKind.Sentry).ChargeAttack, "Only the Sentry Bull charges");
        Check(glare == 1 && body == 1 && MonsterTraits.For(MonsterKind.Hollow).GlareSlows, "Only the Hollow Man reacts to a beam on its body");
        Check(exact == 1 && MonsterTraits.For(MonsterKind.Hare).ExactHearing, "Only the Hare hears exactly");
        Check(sniffer == MonsterKind.Crawler && lunger == MonsterKind.Glutton, "Crawler sniffs widest; Glutton winds up longest");
        MonsterTraits baseline = MonsterTraits.For(MonsterKind.Training);
        Check(!baseline.ChargeAttack && !baseline.GlareSlows && !baseline.ExactHearing && baseline.SightMul == 1f, "RL baseline carries no signature");

        Check(CueRules.CueFor("Attack", .9f, true, false) == MonsterCue.WindUp && CueRules.CueFor("Chase", 1f, false, false) == MonsterCue.Aggro,
            "Audio cues: wind-up and aggro");
        Check(CueRules.CueFor("Patrol", .4f, false, false) == MonsterCue.Suspicious && CueRules.CueFor("Patrol", 0f, false, false) == MonsterCue.Idle,
            "Audio cues: suspicious vs idle");
        Check(CueRules.CueFor("Search", .4f, false, false) == MonsterCue.Alerted && CueRules.CueFor("Retreat", 0f, false, false) == MonsterCue.Recover
            && CueRules.CueFor("Return", 0f, false, false) == MonsterCue.Idle && CueRules.CueFor("Charge", 1f, false, true) == MonsterCue.Signature,
            "Audio cues: alerted, recover, signature");

        Check(MonsterFieldNotes.Count == 6 && MonsterFieldNotes.LampRule.Contains("No monster fears"), "Field notes cover six monsters and the lamp rule");
        for (int i = 0; i < MonsterFieldNotes.Count; i++)
        {
            MonsterFieldNotes.Entry n = MonsterFieldNotes.Get(i);
            string all = (n.Name + n.Short + n.Tell + n.Senses + n.Attack + n.Counterplay + n.Lamp).ToLowerInvariant();
            Check(!string.IsNullOrEmpty(n.Short) && n.Short.Length <= 90 && !string.IsNullOrEmpty(n.Counterplay), "Field note " + i + " is complete and short");
            Check(!all.Contains("flee") && !all.Contains("scare") && !all.Contains("shine your light on it"), "Field note " + i + " has no light-flee claim");
            Check(MonsterFieldNotes.IndexOf((MonsterKind)i) == i, "Field note order matches MonsterKind " + i);
        }
        Check(MonsterFieldNotes.Get(5).Lamp.Contains("1.5 s") && MonsterFieldNotes.Get(4).Short.Contains("charges"), "Notes match Hollow glare and Bull charge numbers");

        DifficultyProfile prev = DifficultyProfile.FromD(0f);
        Check(Math.Abs(prev.LampNoticeMul - .85f) < 1e-4f && Math.Abs(DifficultyProfile.FromD(1f).LampNoticeMul - 1.15f) < 1e-4f
            && DifficultyProfile.Neutral().LampNoticeMul == 1f, "Lamp notice scales gently with D, no threshold flip");
    }
}
