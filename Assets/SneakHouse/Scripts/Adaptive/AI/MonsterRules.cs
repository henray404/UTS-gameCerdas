using System;

namespace SneakHouse
{
    // Training is the neutral baseline the RL hunter loop runs with; it carries no signature.
    internal enum MonsterKind { Warden, Hare, Glutton, Crawler, Sentry, Hollow, Training }

    // What the audio/presentation layer can react to. Additive: nothing in the AI reads it back.
    public enum MonsterCue { Idle, Suspicious, Alerted, Aggro, WindUp, Strike, Recover, Signature }

    public enum StrikeOutcome { Miss, Wound, Fatal }

    public enum LeadResponse { Ignore, Refresh, Redirect, Restart }

    // Per-monster identity. Each monster keeps the level/DDA baseline and adds one or two learnable rules.
    internal sealed class MonsterTraits
    {
        public MonsterKind Kind;
        public float SightMul = 1f, FovMul = 1f, HearingMul = 1f, RestMul = 1f, ChaseSpeedMul = 1f;
        public float WindupSec = .45f, DamageMul = 1f, ReachMeters = MonsterTactics.AttackRangeMeters;
        public float RecoverAfterHitSec = 2.2f, RecoverAfterMissSec = 1.0f;
        // How far a lamp pointed at it is noticed, as a multiple of its own vision distance.
        public float LampSightMul = 1.3f;
        // Hollow Man only: feels a beam on its body even when it is not facing the lamp; a held beam briefly slows it.
        public bool FeelsBeamOnBody, GlareSlows;
        // Unwitnessed hiding spots are checked only when evidence this close and this fresh points at them.
        public float SniffRadius = 1.1f, SniffMaxAgeSec = 4f, InspectSec = .8f;
        // Pause at a reached lead before searching; Hare listens longer and its ears are exact.
        public float ListenSec = .9f, CuriousSec = .6f, InvestigateSpeed = 1.65f;
        public bool ExactHearing, AlwaysTakesBait, ChargeAttack;
        public string Signature = "baseline";

        private static readonly MonsterTraits[] table = Build();

        public static MonsterTraits For(MonsterKind kind)
        {
            int i = (int)kind;
            return i >= 0 && i < table.Length ? table[i] : table[(int)MonsterKind.Training];
        }

        private static MonsterTraits[] Build()
        {
            var t = new MonsterTraits[7];
            t[(int)MonsterKind.Warden] = new MonsterTraits
            {
                Kind = MonsterKind.Warden, FovMul = .74f, RestMul = .35f, LampSightMul = 1.5f,
                Signature = "narrow steady gaze, rarely rests, spots lamps from far"
            };
            t[(int)MonsterKind.Hare] = new MonsterTraits
            {
                Kind = MonsterKind.Hare, SightMul = .72f, HearingMul = 1.4f, ChaseSpeedMul = 1.05f,
                WindupSec = .40f, DamageMul = .8f, ReachMeters = 1.3f, RecoverAfterHitSec = 1.8f, RecoverAfterMissSec = .8f,
                LampSightMul = .9f, ListenSec = 2.0f, CuriousSec = .35f, InvestigateSpeed = 2.1f,
                ExactHearing = true, AlwaysTakesBait = true,
                Signature = "goes to the exact last noise and listens"
            };
            t[(int)MonsterKind.Glutton] = new MonsterTraits
            {
                Kind = MonsterKind.Glutton, ChaseSpeedMul = .86f, WindupSec = .72f, DamageMul = 1.3f, ReachMeters = 1.6f,
                RecoverAfterHitSec = 3.0f, RecoverAfterMissSec = 1.6f,
                Signature = "slow, long lunge, long recovery"
            };
            t[(int)MonsterKind.Crawler] = new MonsterTraits
            {
                Kind = MonsterKind.Crawler, HearingMul = .75f, WindupSec = .55f, ReachMeters = 1.3f, LampSightMul = 1.1f,
                SniffRadius = 3.0f, SniffMaxAgeSec = 8f, InspectSec = 1.3f,
                Signature = "sniffs hiding spots near fresh evidence"
            };
            t[(int)MonsterKind.Sentry] = new MonsterTraits
            {
                Kind = MonsterKind.Sentry, FovMul = .9f, HearingMul = .9f, ChaseSpeedMul = .8f, WindupSec = .6f,
                DamageMul = 1.15f, RecoverAfterHitSec = 2.4f, RecoverAfterMissSec = ChargeRules.RecoverSec,
                ChargeAttack = true,
                Signature = "locks a heading, then charges in a straight line"
            };
            t[(int)MonsterKind.Hollow] = new MonsterTraits
            {
                Kind = MonsterKind.Hollow, ChaseSpeedMul = 1.12f, WindupSec = .5f, LampSightMul = 2.0f,
                FeelsBeamOnBody = true, GlareSlows = true,
                Signature = "drawn to lamps; a held beam staggers it once, then it adapts"
            };
            t[(int)MonsterKind.Training] = new MonsterTraits { Kind = MonsterKind.Training };
            return t;
        }
    }

    // Vertical bands, feet to feet (the player pivot and the NavMeshAgent base offset are both at the feet).
    // Each constant has exactly one meaning; storeys are 3.15 m (annex upper floor) and 3.6 m (campaign house-3).
    // Some code outside MonsterRules (PlayerMotor, UiLayout, ResourceSpawnRules, ExpeditionHauntings) still carries
    // literal copies of these heights; keep them in step when a band changes.
    public static class FloorBands
    {
        // Same walkable floor: bodies touch, strike and charge only inside it, hearing and monster arrivals treat it
        // as the player's floor. Under half the lowest storey, so a slab always separates two floors; the lower
        // ~40 % of the annex stair still counts as the floor at its foot.
        public const float SameFloorMeters = 1.3f;
        // Player hand reach to a pickup (PlayerMotor): items stand on furniture up to ~1 m above the floor and the
        // player may be a few steps up a stair. A reach, not a floor test.
        public const float PickupReachMeters = 1.8f;
        // Resource placement spacing (ResourceSpawnRules): points further apart than this vertically are on
        // different floors and do not crowd each other.
        public const float PlacementSpacingMeters = 1.5f;
        // Caption direction (UiLayout): a sound is captioned "above" or "below" only beyond most of a storey.
        public const float CaptionAboveBelowMeters = 2.2f;
    }

    // Senses. All callers still occlusion-check with the wall layer; these rules decide what a clear signal means.
    public static class SenseRules
    {
        // A monster can only touch or strike what is on its own floor band (stairs included, slabs excluded).
        public const float FloorBandMeters = FloorBands.SameFloorMeters;
        public const float WallMuffle = SoundPropagation.WallFactor, FloorMuffle = .45f, DecoyWallMuffle = .8f;
        public const float LitSightMul = 1.2f;
        // A sound line that hits a surface facing up or down more than ~45 degrees hit a floor or ceiling.
        public const float FloorNormalMinY = .7f;

        public static bool SameFloorBand(float verticalGap) => Math.Abs(verticalGap) <= FloorBandMeters;

        // Floor muffling needs an actual floor between source and listener, not just a height difference: the
        // annex stair is open air, so a player high on it is heard unmuffled from its foot. Off the floor band,
        // the sound line must hit a floor/ceiling-like surface, or be steeper than any open stair (SightPitchOk),
        // which also covers a floor that has no collider.
        public static bool FloorBetween(float verticalGap, float flatDistance, bool lineBlocked, float hitNormalY) =>
            !SameFloorBand(verticalGap) &&
            ((lineBlocked && Math.Abs(hitNormalY) >= FloorNormalMinY) || !SightPitchOk(verticalGap, flatDistance));

        // Sight through a floor or ceiling: a target steeper than ~35 degrees (plus 0.5 m of slack for stairs) is
        // not seen even if a floor collider is missing. A stair run (3 m up over 4 m) stays visible.
        public const float SightPitchSlope = .7f, SightPitchSlackMeters = .5f;
        public static bool SightPitchOk(float verticalGap, float flatDistance) =>
            Math.Abs(verticalGap) <= flatDistance * SightPitchSlope + SightPitchSlackMeters;

        // Footsteps scale with level hearing and the monster's ears; thrown cans are loud and only muffled by walls.
        public static float HearingReach(float radius, float hearingScale, float earsMul, bool decoy, bool wallBetween, bool otherFloor)
        {
            float reach = Math.Max(0f, radius) * (decoy ? 1f : Math.Max(0f, hearingScale) * Math.Max(0f, earsMul));
            if (wallBetween) reach *= decoy ? DecoyWallMuffle : WallMuffle;
            if (otherFloor) reach *= FloorMuffle;
            return reach;
        }

        public static bool Hears(float distance, float reach) => distance <= reach;

        // Muffled sounds are harder to place; Hare ears are exact; cans always land where they land.
        public static float LocateErrorMeters(float baseError, bool exactEars, bool decoy, bool muffled)
        {
            if (exactEars || decoy) return 0f;
            return Math.Max(0f, baseError) * (muffled ? 1.6f : 1f);
        }

        // A player carrying a lit lamp is easier to make out once inside the monster's normal cone.
        public static float SightGainMul(bool lampOn) => lampOn ? LitSightMul : 1f;

        // Reaction: a player right in front of a monster is noticed at once; a sneaking one only closer.
        // Inside QuickNoticeMeters suspicion builds up to QuickNoticeMul faster; far away keeps the level's slow build.
        public const float PointBlankMeters = 2.5f, SneakPointBlankMeters = 1.5f, QuickNoticeMeters = 6f, QuickNoticeMul = 2.5f;
        public static bool PointBlank(float flatDistance, float bearingDeg, bool sneaking) =>
            flatDistance <= (sneaking ? SneakPointBlankMeters : PointBlankMeters) && bearingDeg <= AttackRules.FrontHalfAngleDeg;
        public static float ReactionMul(float flatDistance)
        {
            if (flatDistance >= QuickNoticeMeters) return 1f;
            float t = Math.Max(0f, flatDistance - PointBlankMeters) / (QuickNoticeMeters - PointBlankMeters);
            return QuickNoticeMul + (1f - QuickNoticeMul) * t;
        }
    }

    public struct BeamGlance
    {
        public bool LampOn;
        public bool Occluded;
        // Lamp to monster eye, metres.
        public float Distance;
        // Lamp height minus monster eye height, and horizontal lamp distance: the same pitch gate as Sees.
        public float VerticalGap, FlatDistance;
        // Angle between the monster's facing and the direction to the lamp.
        public float LampBearingDeg;
        // Angle between the beam axis and the direction from lamp to monster.
        public float BeamOffAxisDeg;
        public float MonsterFov;
        public float MonsterVision;
    }

    // The flashlight is a navigation tool. It never scares a monster away; a monster that can actually see the lamp
    // (line of sight, facing, distance, time) gets an approximate lead and comes to look. Turning it off is the counter.
    public static class LightRules
    {
        public const float BeamHalfAngleDeg = 32f;
        public const float DecayPerSec = .7f, MaxExposure = 1.25f, RevealCooldownSec = 2.5f;
        public const float RevealSuspicion = .45f, ExposureAfterReveal = .5f;

        internal static float NoticeRate(in BeamGlance g, MonsterTraits t, float noticeMul)
        {
            if (!g.LampOn || g.Occluded || t == null) return 0f;
            // A lamp straight through a floor or ceiling is not seen, even where a floor collider is missing.
            if (!SenseRules.SightPitchOk(g.VerticalGap, g.FlatDistance)) return 0f;
            float reach = Math.Max(.1f, g.MonsterVision * t.LampSightMul);
            if (g.Distance > reach || g.Distance < 0f) return 0f;
            bool lampInView = g.LampBearingDeg <= g.MonsterFov * .5f;
            bool beamOnMonster = g.BeamOffAxisDeg <= BeamHalfAngleDeg;
            float kind;
            if (lampInView && beamOnMonster) kind = 1f;          // staring into the lamp
            else if (lampInView) kind = .35f;                    // sees the glow and spill
            else if (beamOnMonster && t.FeelsBeamOnBody) kind = .8f;
            else return 0f;                                      // light on its back means nothing
            float near = 1f - g.Distance / reach;
            return kind * (.6f + 1.4f * near) * Math.Max(0f, noticeMul);
        }

        public static float UpdateExposure(float exposure, float rate, float delta)
        {
            if (delta <= 0f) return Clamp(exposure);
            return rate > 0f ? Clamp(exposure + rate * delta) : Clamp(exposure - DecayPerSec * delta);
        }

        public static bool Reveals(float exposure, float now, float lastReveal) =>
            exposure >= 1f && now - lastReveal >= RevealCooldownSec;

        // The lead points at the lamp, not the player's exact feet, and gets vaguer with distance.
        public static float LeadErrorMeters(float distance) => Math.Min(3f, .12f * Math.Max(0f, distance));

        private static float Clamp(float v) => float.IsNaN(v) ? 0f : Math.Max(0f, Math.Min(MaxExposure, v));
    }

    public struct GlareState
    {
        public float LitSec, DarkSec, AdaptedUntil;
    }

    // Hollow Man only. A held beam staggers it for at most GlareMaxSec, then it adapts; flicking the lamp
    // faster than GlareResetDarkSec does not reset the count, so toggling cannot stunlock it.
    public static class GlareRules
    {
        public const float GlareMaxSec = 1.5f, GlareResetDarkSec = 1.5f, HabituateSec = 5f, SlowMul = .5f;

        public static bool Step(ref GlareState s, bool lit, float now, float delta)
        {
            if (delta < 0f) delta = 0f;
            if (now < s.AdaptedUntil) { s.LitSec = 0f; return false; }
            if (lit)
            {
                s.DarkSec = 0f;
                s.LitSec += delta;
                if (s.LitSec >= GlareMaxSec) { s.LitSec = 0f; s.AdaptedUntil = now + HabituateSec; return false; }
                return true;
            }
            s.DarkSec += delta;
            if (s.DarkSec >= GlareResetDarkSec) s.LitSec = 0f;
            return false;
        }
    }

    public struct StrikeCheck
    {
        public bool Hostile;
        public float Suspicion;
        public bool Sees;
        public bool Touching;
        public bool PlayerHidden;
        // Angle between the monster's facing and the player.
        public float BearingDeg;
        public float Distance;
        public float Reach;
        public float VerticalGap;
        public float Now;
        public float CooldownUntil;
        public float SharedGraceUntil;
        public float ArrivalGraceUntil;
    }

    public static class AttackRules
    {
        public const float FrontHalfAngleDeg = 50f;
        public const float AlarmedSuspicion = .6f;
        // After any monster lands a hit, nobody may start a strike for this long (no chain hits).
        public const float SharedHitGraceSec = 3f;
        // A monster that just entered the house cannot strike yet.
        public const float ArrivalGraceSec = 3f;

        public static bool CanBeginStrike(in StrikeCheck c, out string why)
        {
            if (c.PlayerHidden) { why = "target hidden"; return false; }
            if (!SenseRules.SameFloorBand(c.VerticalGap)) { why = "target on another floor"; return false; }
            if (c.Now < c.ArrivalGraceUntil) { why = "just arrived"; return false; }
            if (c.Now < c.CooldownUntil) { why = "recovering"; return false; }
            if (c.Now < c.SharedGraceUntil) { why = "another monster just struck"; return false; }
            if (c.Distance > c.Reach) { why = "out of reach"; return false; }
            if (!c.Sees && !c.Touching) { why = "no contact"; return false; }
            if (c.BearingDeg > FrontHalfAngleDeg) { why = "turning toward touch"; return false; }
            if (c.Hostile || c.Suspicion >= AlarmedSuspicion || c.Distance <= MonsterTactics.ContactRangeMeters)
            {
                why = c.Hostile ? "in reach while hunting" : c.Suspicion >= AlarmedSuspicion ? "in reach and alarmed" : "face to face";
                return true;
            }
            why = "not alarmed yet";
            return false;
        }

        // A wind-up is abandoned once the target is clearly gone; the monster then takes the short recovery.
        public static bool WindupCancels(bool playerHidden, bool hasLos, float distance, float reach, float verticalGap) =>
            playerHidden || !SenseRules.SameFloorBand(verticalGap) || distance > reach * 2f || (!hasLos && distance > reach);

        public static StrikeOutcome Resolve(bool inReach, bool hasLos, bool playerHidden, float verticalGap,
            float sanity01, float damagePoints)
        {
            if (!inReach || !hasLos || playerHidden || !SenseRules.SameFloorBand(verticalGap)) return StrikeOutcome.Miss;
            float after = sanity01 - Math.Max(0f, Math.Min(100f, damagePoints)) / 100f;
            return after <= .001f ? StrikeOutcome.Fatal : StrikeOutcome.Wound;
        }
    }

    // Sentry Bull: plant, lock a heading, charge straight; a sidestep or a corner makes it overshoot.
    public static class ChargeRules
    {
        public const float WindupSec = .8f, LockAtFraction = .6f, MaxRunSec = 1.4f, SpeedMul = 1.9f, MaxSpeed = 6f;
        public const float MinDistance = 2.5f, MaxDistance = 11f, MinStraightness = .85f, HitHalfWidth = .9f;
        public const float RecoverSec = 2.2f, CooldownSec = 4f;

        public static bool ShouldWind(bool sees, float distance, float straightness, float verticalGap, bool laneClear) =>
            sees && laneClear && SenseRules.SameFloorBand(verticalGap) && distance >= MinDistance && distance <= MaxDistance &&
            straightness >= MinStraightness;

        // The charge is a strike: it obeys the same timers as AttackRules.CanBeginStrike (arrival grace, the bull's
        // own strike recovery, the shared no-chain-hit grace) plus its own charge cooldown.
        public static bool Ready(float now, float arrivalGraceUntil, float strikeCooldownUntil, float sharedGraceUntil,
            float chargeReadyAt) =>
            now >= arrivalGraceUntil && now >= strikeCooldownUntil && now >= sharedGraceUntil && now >= chargeReadyAt;

        // Player position relative to the locked heading: along the lane and sideways from it.
        // wallBetween: a wall between the bull and the player blocks the hit; the charge stops at the NavMesh edge,
        // close enough that a player flush behind a thin wall would otherwise sit inside the hit window.
        public static bool Connects(float along, float lateral, float verticalGap, bool wallBetween) =>
            !wallBetween && along >= -.2f && along <= 1.2f && Math.Abs(lateral) <= HitHalfWidth && SenseRules.SameFloorBand(verticalGap);

        public static float Speed(float chaseSpeed) => Math.Min(MaxSpeed, Math.Max(0f, chaseSpeed) * SpeedMul);
    }

    // Where a monster may enter the house relative to the player. spawnDistance is the DDA lever
    // (EndlessDifficulty.SpawnDistance: 9.6 m at D 0, 8 m at D 0.5, 6.5 m at D 1).
    public static class SpawnRules
    {
        // Arrival clearance = ClearanceMul x spawnDistance: 12 m at the neutral 8 m (the "no arrival next door"
        // rule), 9.75 m at the hardest D and 14.4 m at the easiest, so the lever also acts on the player's floor.
        public const float ClearanceMul = 1.5f;
        // A route "starts to climb" where it first rises or drops this far from the spawn's floor height.
        public const float ClimbRiseMeters = .35f;

        public static float Clearance(float spawnDistance) => ClearanceMul * Math.Max(0f, spawnDistance);

        // straight: 3D spawn-to-player distance; flat: its horizontal part; verticalGap: spawn minus player (feet).
        // walk: NavMesh walking distance spawn -> player, negative when there is no complete path.
        // walkToClimb: walking distance from the spawn to where that route starts to climb (WalkToClimb).
        // Same floor: straight line and walk both at least the clearance (an unknown walk is not held against it).
        // Other floor: the straight line can be short (a slab is between them), so the walk must reach the
        // clearance, and the route's foot of the climb (the annex stair foot, the player's only way back down)
        // must be at least spawnDistance on foot from the spawn. Without a complete path neither can be shown.
        public static bool Allows(float spawnDistance, float straight, float flat, float verticalGap, float walk,
            float walkToClimb, out string why)
        {
            float clearance = Clearance(spawnDistance);
            if (straight < spawnDistance) { why = "closer than the spawn distance"; return false; }
            if (SenseRules.SameFloorBand(verticalGap))
            {
                if (flat < clearance) { why = "on the player's floor and inside the clearance"; return false; }
                if (walk >= 0f && walk < clearance) { why = "a short walk from the player"; return false; }
                why = "same floor, clear";
                return true;
            }
            if (walk < 0f) { why = "other floor, no complete route to judge"; return false; }
            if (walk < clearance) { why = "other floor, a short walk from the player"; return false; }
            if (walkToClimb < spawnDistance) { why = "at the foot of the player's climb"; return false; }
            why = "other floor, clear";
            return true;
        }

        // Path corners as x, y, z triples, from the spawn (corner 0) toward the player.
        public static float Length(float[] xyz, int count)
        {
            float length = 0f;
            for (int i = 1; i < count; i++) length += Segment(xyz, i);
            return length;
        }

        // Walking distance along the corners until the height first leaves the spawn's floor by ClimbRiseMeters,
        // interpolated inside that segment. A route that never leaves the floor returns its full length.
        public static float WalkToClimb(float[] xyz, int count)
        {
            if (count <= 0) return 0f;
            float baseY = xyz[1], walked = 0f;
            for (int i = 1; i < count; i++)
            {
                float segment = Segment(xyz, i);
                float y0 = xyz[3 * i - 2] - baseY, y1 = xyz[3 * i + 1] - baseY;
                if (Math.Abs(y1) >= ClimbRiseMeters)
                {
                    float target = y1 > 0f ? ClimbRiseMeters : -ClimbRiseMeters;
                    float t = Math.Abs(y1 - y0) > 1e-5f ? Math.Max(0f, Math.Min(1f, (target - y0) / (y1 - y0))) : 0f;
                    return walked + segment * t;
                }
                walked += segment;
            }
            return walked;
        }

        private static float Segment(float[] xyz, int i)
        {
            float dx = xyz[3 * i] - xyz[3 * i - 3], dy = xyz[3 * i + 1] - xyz[3 * i - 2], dz = xyz[3 * i + 2] - xyz[3 * i - 1];
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }

    // Memory and anti-oscillation.
    public static class MemoryRules
    {
        public const float HorizonSec = 20f;
        public const float SameLeadMeters = 1.5f;
        public const float RetargetDwellSec = .75f;

        public static float Confidence(float age) => float.IsNaN(age) ? 0f : Math.Max(0f, Math.Min(1f, 1f - age / HorizonSec));

        public static bool ShouldForget(float age) => age >= HorizonSec;

        // How a monster reacts to a new lead (noise, lamp, alert) given what it is doing now.
        public static LeadResponse OnNewLead(HfsmLayer layer, bool committed, bool hasMemory,
            float distanceToCurrentLead, float sinceStateChange)
        {
            if (committed) return LeadResponse.Ignore;
            if (layer == HfsmLayer.Hostile) return LeadResponse.Refresh;
            if (hasMemory && distanceToCurrentLead <= SameLeadMeters && layer == HfsmLayer.Alert) return LeadResponse.Refresh;
            if (layer == HfsmLayer.Alert)
                return sinceStateChange < RetargetDwellSec ? LeadResponse.Refresh : LeadResponse.Redirect;
            return LeadResponse.Restart;
        }
    }

    public static class HideCheckRules
    {
        // Witnessed hides are always checked. Otherwise the evidence must be fresh and close to the spot.
        internal static bool ShouldInspect(MonsterTraits t, bool witnessed, float evidenceToSpot, float evidenceAge,
            bool ddaChecksNearby, bool deliberate)
        {
            if (witnessed) return true;
            if (t == null || float.IsNaN(evidenceToSpot) || float.IsNaN(evidenceAge)) return false;
            float radius = t.SniffRadius + (ddaChecksNearby ? 1f : 0f) + (deliberate ? 1.5f : 0f);
            float maxAge = t.SniffMaxAgeSec * (deliberate ? 1.5f : 1f);
            return evidenceToSpot <= radius && evidenceAge <= maxAge;
        }
    }

    public static class CueRules
    {
        public static MonsterCue CueFor(string modeName, float suspicion, bool windingUp, bool signatureActive)
        {
            if (windingUp) return MonsterCue.WindUp;
            if (signatureActive) return MonsterCue.Signature;
            switch (MonsterTactics.LayerOf(modeName))
            {
                case HfsmLayer.Hostile: return MonsterCue.Aggro;
                case HfsmLayer.Alert: return MonsterCue.Alerted;
                case HfsmLayer.Recover: return modeName == "Return" ? MonsterCue.Idle : MonsterCue.Recover;
                default: return suspicion > .08f ? MonsterCue.Suspicious : MonsterCue.Idle;
            }
        }
    }
}
