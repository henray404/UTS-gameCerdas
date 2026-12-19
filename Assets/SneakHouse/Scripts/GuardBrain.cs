using UnityEngine;
using UnityEngine.AI;

namespace SneakHouse
{
    [RequireComponent(typeof(NavMeshAgent))]
    public class GuardBrain : MonoBehaviour
    {
        // Flee is no longer entered (light does not scare monsters); it stays so later values keep their numbers.
        public enum Mode { Patrol, Investigate, Chase, Search, Return, Attack, Flee, Retreat, Intercept, Ambush, CheckHidingSpot, Charge }
        private static readonly string[] ModeNames = System.Enum.GetNames(typeof(Mode));
        private static readonly Vector3[] SearchOffsets = { Vector3.right, Vector3.forward, Vector3.left, Vector3.back };
        // Audio/presentation hook: fires when a monster's cue changes (idle, suspicious, alerted, aggro, wind-up, strike...).
        public static event System.Action<GuardBrain, MonsterCue> CueChanged;
        // After any monster lands a hit, no monster may begin a strike before this time (AttackRules.SharedHitGraceSec).
        internal static float SharedHitGraceUntil = -100f;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { CueChanged = null; SharedHitGraceUntil = -100f; }

        public Transform[] patrol;
        public ActorAnimation acting;
        public string patrolZone = "House";
        public string characterName = "Bogo";
        [Min(.5f)] public float eyeHeight = 1.2f;
        [Min(0)] public float patrolPause = .65f;
        [Min(1)] public float visionDistance = 9;
        [Range(30, 180)] public float fieldOfView = 120;
        [Range(0, 1)] public float hearingSuspicion = .35f;
        [Min(.05f)] public float suspicionRate = .9f;
        [Min(0)] public float suspicionDecay = .65f;
        // Shared by all monsters so a pack that spots the player at once raises one warning, not four.
        private const float SpottedNoticeGapSec = 8f;
        private static float lastSpottedNotice = -100f;
        [Min(1)] public float chaseSpeed = 3.05f;
        [Min(.1f)] public float loseSightSeconds = .75f;
        public float searchDuration = 7;
        [Header("Level tuning")]
        public float idleMin, idleMax, idleChance;
        public float hearingScale = 1, hearingError, alertRadius = 999;
        // Waypoints visited only every peekEvery laps of patrol; they sit closer to the objectives than the home loop.
        public Transform[] peek;
        [Min(0)] public int peekEvery;
        // Set only on guards[0] when the game runs with -hunter or when D >= 0.6; null keeps the FSM/Utility AI in charge.
        [HideInInspector] public HunterDecision hunter;
        public bool CaughtPlayer { get; internal set; }
        public Vector3 LastSeenVelocity { get; private set; }
        public bool Idling { get; private set; }
        public HfsmLayer Layer => MonsterTactics.LayerOf(ModeNames[(int)State]);
        public TacticalRole Role { get; private set; } = TacticalRole.Sweeper;
        public UtilityDecision LastUtility { get; private set; }
        public string DecisionReason { get; private set; } = "Patrol";
        public string SubStateLabel =>
            Idling ? "Idle" : State == Mode.Patrol && peekIndex >= 0 ? "Peek" : State == Mode.Patrol && CanSeePlayer && Suspicion > .08f ? "Curious"
            : State == Mode.Investigate && Time.time < curiousUntil ? "Curious" : State == Mode.Charge ? (chargeRunning ? "Charging" : "Wind-up")
            : checkingSpot != null ? "Inspecting" : listening ? "Listening" : ModeNames[(int)State];
        // Debug/F1: how close the lamp is to giving this monster a lead (0..1.25, reveal at 1).
        public float LampExposure { get; private set; }
        public string LampNote { get; private set; } = "-";
        public bool Touching { get; private set; }
        public string LastHeard { get; private set; } = "-";
        public float LastHeardTime { get; private set; } = -100f;
        public string SignatureNote { get; private set; } = "-";
        public string StrikeNote { get; private set; } = "-";
        public MonsterCue Cue { get; private set; } = MonsterCue.Idle;
        public float SanityDamage { get; internal set; } = 34f;
        public float AttackCooldown { get; internal set; } = 2.5f;
        public static DecoyMemory SharedDecoys { get; } = new DecoyMemory();
        internal MonsterKind Kind { get; set; }
        private MonsterKind Behaviour => HunterDecision.Looping ? MonsterKind.Training : Kind;
        internal MonsterTraits Traits => MonsterTraits.For(Behaviour);
        internal float Windup => State == Mode.Charge ? ChargeRules.WindupSec : Traits.WindupSec;
        internal bool WindingUp => State == Mode.Attack || (State == Mode.Charge && !chargeRunning);
        // Signature details for audio captions (MonsterVoice): frozen at a noise to listen, or inspecting a hiding spot.
        internal bool Listening => listening;
        internal bool Inspecting => checkingSpot != null;
        internal HidingSpot InspectionTarget => checkingSpot;
        internal float InspectionProgress => Mathf.Clamp01((Time.time - checkSince) / Traits.InspectSec);
        internal float ListenAge => Traits.ListenSec - (dwellUntil - Time.time);
        internal bool HeadingLocked => State == Mode.Charge && headingLocked;
        internal Vector3 LockedDirection => chargeDir;
        internal float GhostPhase => SignatureRules.Ghost(glared, Time.time, glare);
        internal bool Focused => CanSeePlayer && Suspicion > .08f &&
            (!Touching || Sees(GameSession.Instance.player.transform.position));
        internal float StrikeProgress => WindingUp
            ? Mathf.Clamp01(1f - (attackWindupUntil - Time.time) / Windup) : 0f;
        // A resting guard sees a shorter, narrower cone and builds suspicion slowly.
        public float EffectiveVision => visionDistance * (Idling ? .75f : 1f) * Traits.SightMul;
        public float EffectiveFieldOfView => Mathf.Min(180f, fieldOfView * (Idling ? .6f : 1f) * Traits.FovMul);
        public Mode State { get; private set; } = Mode.Patrol;
        internal bool IsThreat => State == Mode.Chase || State == Mode.Attack || State == Mode.Charge;
        private bool Committed => State == Mode.Attack || State == Mode.Retreat || State == Mode.Charge;
        public bool CanSeePlayer { get; private set; }
        public float Suspicion { get; private set; }
        public bool HasMemory { get; private set; }
        public Vector3 LastKnownPosition { get; private set; }
        public float LastSeenTime { get; private set; }
        public float LastEvidenceTime { get; private set; }
        public string MemorySource { get; private set; } = "-";
        public float MemoryConfidence => HasMemory ? MemoryRules.Confidence(Time.time - LastEvidenceTime) : 0f;
        public NavMeshAgent Agent { get; private set; }
        public Vector3 Destination => destination;
        private int waypoint, searchPoint, lap, peekIndex = -1;
        private float stateSince, dwellUntil, lastVisible = -100;
        private float travelBudget = 10, searchSince = -1;
        private float attackWindupUntil, attackCooldownUntil = -100, recoverFor = 1f, arrivalGraceUntil = -100;
        private float curiousUntil = -1, lastLampReveal = -100, interceptReadyAt = -100;
        private bool retreatMoves, listening;
        private Vector3 destination;
        private HidingSpot witnessedSpot;
        private HidingSpot checkingSpot;
        private HidingSpot tacticalSpot;
        private HidingSpot lastSniffed;
        private float lastSniffedAt = -100, checkSince;
        private VisionCone cone;
        private LineRenderer pathLine;
        private bool assistingSearch;
        private NavMeshPath candidatePath;
        private HorrorDirector director;
        private HidingSpot[] spots = new HidingSpot[0];
        private static readonly RaycastHit[] hearingHits = new RaycastHit[8];
        private float spotsRefreshedAt = -100;
        // Sentry Bull charge.
        private bool chargeRunning, headingLocked;
        private Vector3 chargeDir;
        private float chargeRunSince, chargeReadyAt = -100, baseAcceleration = 8f;
        // Hollow Man glare.
        private GlareState glare;
        private bool glared;

        private enum InspectResult { NotHere, InProgress, Done }

        private void Awake()
        {
            Agent = GetComponent<NavMeshAgent>(); cone = GetComponent<VisionCone>();
            Kind = HouseCast.Kind(MonsterSkin.NameFor(characterName));
            candidatePath = new NavMeshPath();
            baseAcceleration = Agent.acceleration;
            pathLine = gameObject.AddComponent<LineRenderer>();
            pathLine.material = new Material(Shader.Find("Sprites/Default"));
            pathLine.startColor = pathLine.endColor = new Color(.1f, .62f, .43f, .8f);
            pathLine.widthMultiplier = .045f; pathLine.useWorldSpace = true; pathLine.positionCount = 0;
        }
        private void OnEnable()
        {
            GameSession.Noise += Hear; GameSession.SharedAlert += ReceiveAlert;
            // Expedition monsters arrive mid-run; campaign guards are placed before the mission starts.
            if (GameSession.Instance != null && GameSession.Instance.Expedition != null)
                arrivalGraceUntil = Time.time + AttackRules.ArrivalGraceSec;
            if (Agent != null && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 1, NavMesh.AllAreas))
            {
                if (!Agent.enabled) { transform.position = hit.position; Agent.enabled = true; }
            }
        }
        private void OnDisable() { GameSession.Noise -= Hear; GameSession.SharedAlert -= ReceiveAlert; }
        private void Start() { SetMode(Mode.Patrol, Time.time); }
        private void Update()
        {
            GameSession game = GameSession.Instance;
            if (game == null || game.Finished || game.Paused || !Agent.isOnNavMesh) return;
            Step(Time.deltaTime, Time.time);
            if (game.DebugMode || pathLine.enabled) DrawPath(game.DebugMode);
        }
        public bool Sees(Vector3 position)
        {
            Vector3 eye = transform.position + Vector3.up * eyeHeight;
            Vector3 direction = position + Vector3.up * 1.05f - eye;
            Vector3 flat = new Vector3(direction.x, 0, direction.z);
            float distance = flat.magnitude;
            if (distance > EffectiveVision || !SenseRules.SightPitchOk(direction.y, distance) ||
                Vector3.Angle(transform.forward, flat) > EffectiveFieldOfView * .5f) return false;
            return !Physics.Raycast(eye, direction.normalized, direction.magnitude, 1 << 8, QueryTriggerInteraction.Ignore);
        }
        public void Step(float delta, float now)
        {
            GameSession game = GameSession.Instance;
            PlayerMotor player = game.player;
            DifficultyProfile profile = game.ActiveDifficulty;
            PlayerPerformanceTracker tracker = game.PerformanceTracker;
            MonsterTraits traits = Traits;
            float rubberSuspicion = tracker != null ? tracker.RubberBand.SuspicionMultiplier : 1f;
            float lampMul = (profile != null ? profile.LampNoticeMul : 1f) * (tracker != null ? tracker.RubberBand.LampNoticeMultiplier : 1f);

            Vector3 self = transform.position, target = player.transform.position;
            float gap = target.y - self.y;
            float playerDist = Vector3.Distance(self, target);
            Vector3 toPlayer = target - self; toPlayer.y = 0;
            bool training = HunterDecision.Looping;

            // Senses: sight (cone + wall raycast), touch (0.9 m, wall linecast, same floor), lamp, hearing (event).
            Touching = SenseRules.SameFloorBand(gap) && MonsterTactics.SensesContact(playerDist, player.IsHidden, false) &&
                !Physics.Linecast(self + Vector3.up, target + Vector3.up, 1 << 8, QueryTriggerInteraction.Ignore);
            bool sees = !player.IsHidden && Sees(target);
            // Capture the bearing before a state transition, only when a strike could read it.
            float bearing = !training && !Committed && !(playerDist > traits.ReachMeters) &&
                (sees || Touching) && toPlayer.sqrMagnitude > .0001f ? Vector3.Angle(transform.forward, toPlayer) : 0f;
            CanSeePlayer = sees || Touching;
            bool lampOn = LampGlance(player, traits.GlareSlows || (!CanSeePlayer && !training),
                out BeamGlance glance, out Vector3 lampPos);
            if (CanSeePlayer)
            {
                // Touch keeps the "Vision" memory label: HunterContract.KindFromSource maps it to its observation.
                Remember(target, now, "Vision");
                LastSeenVelocity = player.Velocity;
                lastVisible = now;
                if (sees)
                {
                    float flatDistance = toPlayer.magnitude;
                    // RL lab loops keep the original build-up so results stay comparable with earlier runs.
                    bool reactive = !HunterDecision.Looping;
                    float reaction = reactive ? SenseRules.ReactionMul(flatDistance) : 1f;
                    Suspicion = Mathf.Min(1, Suspicion + delta * rubberSuspicion * reaction * SenseRules.SightGainMul(lampOn) * CampaignLevel.SuspicionGain(
                        suspicionRate * (Idling ? .6f : 1f), player.Sneaking, flatDistance, visionDistance));
                    if (reactive && SenseRules.PointBlank(flatDistance, bearing, player.Sneaking)) Suspicion = 1f;
                }
                else if (Suspicion < AttackRules.AlarmedSuspicion - .05f)
                {
                    // A bump from behind startles it: it turns to look, it does not strike blind.
                    Suspicion = AttackRules.AlarmedSuspicion - .05f;
                    if (State == Mode.Patrol) DecisionReason = "Felt a touch from behind -> turning to look";
                }
                if (Suspicion >= 1 && State != Mode.Chase && !Committed)
                {
                    SetMode(Mode.Chase, now, sees ? "Saw intruder: suspicion full" : "Grabbed at by intruder");
                    game.Broadcast(this, LastKnownPosition, now);
                    if (!HunterDecision.Looping && now - lastSpottedNotice > SpottedNoticeGapSec)
                    {
                        lastSpottedNotice = now;
                        game.Notify(characterName + " sees you! Run, or break its line of sight.", NoticeLevel.Danger);
                    }
                }
            }
            else Suspicion = Mathf.Max(0, Suspicion - delta * suspicionDecay);

            // Lamp: a monster that can see the lamp gets an approximate lead and comes to look. It never flees.
            float lampRate = 0f;
            if (lampOn && !CanSeePlayer && !training)
            {
                lampRate = LightRules.NoticeRate(glance, traits, lampMul);
                if (lampRate > 0f)
                {
                    glance.Occluded = Physics.Linecast(self + Vector3.up * eyeHeight, lampPos, 1 << 8, QueryTriggerInteraction.Ignore);
                    if (glance.Occluded) lampRate = 0f;
                }
            }
            LampExposure = LightRules.UpdateExposure(LampExposure, lampRate, delta);
            if (game.DebugMode) LampNote = !lampOn ? "lamp off" : CanSeePlayer ? "sees you (lamp: sight x" + SenseRules.LitSightMul.ToString("0.0") + ")"
                : lampRate > 0f ? "watching lamp " + LampExposure.ToString("0.00") : glance.Occluded ? "lamp occluded" : "lamp not in view";
            if (lampRate > 0f && LightRules.Reveals(LampExposure, now, lastLampReveal))
            {
                lastLampReveal = now; LampExposure = LightRules.ExposureAfterReveal;
                Vector2 jitter = Random.insideUnitCircle * LightRules.LeadErrorMeters(glance.Distance);
                Vector3 lead = new Vector3(lampPos.x + jitter.x, target.y, lampPos.z + jitter.y);
                OnLead(lead, now, "Lamp light", LightRules.RevealSuspicion,
                    "Saw a lamp " + glance.Distance.ToString("0") + " m away -> investigate (error " + LightRules.LeadErrorMeters(glance.Distance).ToString("0.0") + " m)");
            }

            // Hollow Man: a held beam staggers it for at most 1.5 s, then it adapts for 5 s.
            glared = traits.GlareSlows && GlareRules.Step(ref glare,
                State == Mode.Chase && lampOn && glance.BeamOffAxisDeg <= LightRules.BeamHalfAngleDeg &&
                glance.Distance <= EffectiveVision * traits.LampSightMul &&
                SenseRules.SightPitchOk(glance.VerticalGap, glance.FlatDistance) && (CanSeePlayer || !glance.Occluded),
                now, delta);

            if (training)
            {
                if (!player.IsHidden && playerDist < .72f && SenseRules.SameFloorBand(gap) &&
                    !Physics.Linecast(self + Vector3.up, target + Vector3.up, 1 << 8, QueryTriggerInteraction.Ignore))
                { game.Catch(this); return; }
            }
            else if (!Committed)
            {
                var check = new StrikeCheck
                {
                    Hostile = State == Mode.Chase, Suspicion = Suspicion, Sees = sees, Touching = Touching,
                    PlayerHidden = player.IsHidden, BearingDeg = bearing, Distance = playerDist, Reach = traits.ReachMeters,
                    VerticalGap = gap, Now = now, CooldownUntil = attackCooldownUntil, SharedGraceUntil = SharedHitGraceUntil,
                    ArrivalGraceUntil = arrivalGraceUntil
                };
                bool strike = AttackRules.CanBeginStrike(check, out string why);
                StrikeNote = why;
                if (strike) { SetMode(Mode.Attack, now, "Strike wind-up " + traits.WindupSec.ToString("0.00") + "s: " + why); return; }
            }

            // Memory decays: an old lead is dropped instead of being chased forever.
            // Investigate keeps its own travel budget, so a distant lead is still reached before it is judged stale.
            if (HasMemory && (State == Mode.Search || State == Mode.CheckHidingSpot) && hunter == null && MemoryRules.ShouldForget(now - LastEvidenceTime))
            { SetMode(Mode.Return, now, "Trail went cold (" + MemoryRules.HorizonSec.ToString("0") + " s) -> return"); }

            listening = false;
            switch (State)
            {
                case Mode.Investigate when hunter != null:
                case Mode.Search when hunter != null:
                    HuntStep(delta, now);
                    break;
                case Mode.Patrol:
                    if (CanSeePlayer && Suspicion > .08f)
                    {
                        Idling = false; Agent.isStopped = true; Face(target, delta);
                        if (sees) DecisionReason = game.DebugMode ? "Curious: staring at a shape (" + Suspicion.ToString("0.00") + ")" : "Curious: staring at a shape";
                    }
                    else
                    {
                        Agent.isStopped = false;
                        if (HasMemory && Suspicion > .15f && !CanSeePlayer)
                        { SetMode(Mode.Investigate, now, "Shape slipped out of view -> check where it was"); break; }
                        if (Reached())
                        {
                            if (dwellUntil == 0) BeginDwell(now);
                            if (now >= dwellUntil) { Idling = false; dwellUntil = 0; AdvanceWaypoint(); }
                        }
                    }
                    break;
                case Mode.Investigate:
                    if (now < curiousUntil)
                    {
                        Agent.isStopped = true; Face(LastKnownPosition, delta);
                        break;
                    }
                    if (Agent.isStopped && checkingSpot == null) Agent.isStopped = false;
                    if (Reached())
                    {
                        Agent.isStopped = true;
                        if (dwellUntil == 0) dwellUntil = now + traits.ListenSec;
                        if (now < dwellUntil)
                        {
                            listening = true;
                            transform.Rotate(0, 30 * delta, 0);
                            if (traits.ExactHearing) SignatureNote = "Listening at the exact noise spot";
                            break;
                        }
                        if (CheckHiding(now)) return;
                        ChooseTacticalAction(now);
                    }
                    else if (now - stateSince > travelBudget) SetMode(Mode.Return, now, "Lead out of reach in time -> return");
                    break;
                case Mode.Chase:
                    Role = TacticalRole.Chaser;
                    Agent.speed = chaseSpeed * traits.ChaseSpeedMul * (glared ? GlareRules.SlowMul : 1f);
                    if (traits.GlareSlows && game.DebugMode) SignatureNote = glared ? "Staggered by the beam" : now < glare.AdaptedUntil
                        ? "Adapted to the beam " + (glare.AdaptedUntil - now).ToString("0.0") + "s" : "Hunting in the dark";
                    // Same timers as a strike: no charge inside the arrival grace, the strike recovery or the shared grace.
                    if (traits.ChargeAttack && sees &&
                        ChargeRules.Ready(now, arrivalGraceUntil, attackCooldownUntil, SharedHitGraceUntil, chargeReadyAt))
                    {
                        float straight = toPlayer.sqrMagnitude > .0001f ? Vector3.Dot(transform.forward, toPlayer.normalized) : 0f;
                        if (ChargeRules.ShouldWind(sees, toPlayer.magnitude, straight, gap, laneClear: true) &&
                            !NavMesh.Raycast(self, target, out _, Agent.areaMask)) { BeginCharge(now); break; }
                    }
                    if (sees)
                    {
                        Go(LastKnownPosition + player.Velocity * .35f);
                        DecisionReason = "Chasing: target in sight";
                    }
                    else if (now - lastVisible > loseSightSeconds)
                        SetMode(Mode.Search, now, "Lost sight for " + loseSightSeconds.ToString("0.0") + "s -> search last known area");
                    else DecisionReason = "Chasing: following last seen heading";
                    break;
                case Mode.Charge:
                    ChargeStep(delta, now, player, tracker, game, target, gap);
                    return;
                case Mode.Attack:
                    Agent.isStopped = true;
                    Face(target, delta * 2.5f);
                    if (AttackRules.WindupCancels(player.IsHidden, CanSeePlayer, playerDist, traits.ReachMeters, gap))
                    {
                        Recover(now, false, "Wind-up cancelled: target broke away");
                        break;
                    }
                    if (now >= attackWindupUntil)
                    {
                        float damage = SanityDamage * traits.DamageMul;
                        StrikeOutcome outcome = AttackRules.Resolve(playerDist <= traits.ReachMeters, CanSeePlayer, player.IsHidden, gap,
                            tracker != null ? tracker.Sanity : 0f, damage);
                        if (outcome == StrikeOutcome.Miss) Recover(now, false, "Strike missed: target out of reach");
                        else if (Land(game, tracker, damage, now)) return;
                    }
                    break;
                case Mode.Retreat:
                    if (now - stateSince >= recoverFor || (retreatMoves && Reached() && now - stateSince >= recoverFor * .5f))
                        SetMode(Mode.Search, now, "Recovered -> search last known area");
                    break;
                case Mode.Flee:
                    SetMode(Mode.Return, now, "Returning to patrol");
                    break;
                case Mode.CheckHidingSpot:
                    if (tacticalSpot == null || now - stateSince > travelBudget) { SetMode(Mode.Search, now, "Hiding spot out of reach -> search"); break; }
                    if (Reached() || Vector3.Distance(transform.position, tacticalSpot.Approach) <= 1.1f)
                    {
                        InspectResult r = InspectStep(tacticalSpot, now);
                        if (r == InspectResult.InProgress) return;
                        if (r == InspectResult.Done && State != Mode.CheckHidingSpot) return;
                        string spotName = tacticalSpot.displayName;
                        tacticalSpot = null;
                        SetMode(Mode.Search, now, "Checked the " + spotName + ": empty -> search");
                    }
                    break;
                case Mode.Intercept:
                case Mode.Ambush:
                    if (CanSeePlayer && Suspicion >= 1f) { SetMode(Mode.Chase, now, "Spotted from the post"); break; }
                    if (now - LastEvidenceTime > HunterContract.MemoryHorizon || now - stateSince > travelBudget)
                        SetMode(Mode.Return, now, "Waited long enough -> return");
                    else if (Reached())
                    {
                        Agent.isStopped = true;
                        transform.Rotate(0, 40 * delta, 0);
                        if (now - stateSince > 5f) SetMode(Mode.Search, now, "Nothing came by -> search");
                    }
                    break;
                case Mode.Search:
                    if (searchSince >= 0 ? now - searchSince > searchDuration : now - stateSince > travelBudget)
                    { SetMode(Mode.Return, now, "Search time up (" + searchDuration.ToString("0") + "s) -> return"); break; }
                    if (Reached())
                    {
                        if (searchSince < 0) searchSince = now;
                        if (CheckHiding(now)) return;
                        Agent.isStopped = true;
                        transform.Rotate(0, 50 * delta, 0);
                        if (dwellUntil == 0) dwellUntil = now + .9f;
                        if (now >= dwellUntil)
                        {
                            searchPoint++; Agent.isStopped = false; dwellUntil = 0;
                            if (searchPoint % 2 == 1) ChooseTacticalAction(now);
                            else Go(LastKnownPosition + SearchOffset(searchPoint + SearchSector()));
                        }
                    }
                    break;
                case Mode.Return:
                    if (Reached()) { HasMemory = false; MemorySource = "-"; Role = TacticalRole.Sweeper; SetMode(Mode.Patrol, now, "Back on patrol"); }
                    break;
            }
            Present(now);
        }

        private void Present(float now)
        {
            float speed = Agent.velocity.magnitude;
            acting?.SetLocomotion(speed, State == Mode.Chase || (State == Mode.Charge && chargeRunning),
                State == Mode.Search || Idling || listening || checkingSpot != null ? "LookAround"
                : (Suspicion > .1f || State == Mode.Attack || State == Mode.Charge) ? "FaceActing" : "Idle");
            if (cone != null) cone.SetAlert(Suspicion, IsThreat);
            bool windingUp = WindingUp;
            bool signature = (State == Mode.Charge && chargeRunning) || glared || checkingSpot != null ||
                (listening && Traits.ExactHearing);
            SetCue(CueRules.CueFor(ModeNames[(int)State], Suspicion, windingUp, signature));
        }

        private void SetCue(MonsterCue cue)
        {
            if (cue == Cue) return;
            Cue = cue;
            CueChanged?.Invoke(this, cue);
        }

        // Applies a landed hit. Returns true when the run ended (fatal) so the caller stops stepping.
        private bool Land(GameSession game, PlayerPerformanceTracker tracker, float damage, float now)
        {
            bool died = tracker == null || tracker.ApplySanityDamage(damage, out _);
            if (died) { game.Catch(this); return true; }
            SharedHitGraceUntil = now + AttackRules.SharedHitGraceSec;
            Cue = MonsterCue.Strike; CueChanged?.Invoke(this, MonsterCue.Strike);
            game.Notify("Struck by " + characterName + "! Sanity " + tracker.Sanity.ToString("P0"), NoticeLevel.Danger);
            Recover(now, true, "Hit landed -> back off and recover");
            return false;
        }

        // Post-attack recovery: after a hit it backs off (disengage); after a miss it staggers in place.
        private void Recover(float now, bool hit, string reason)
        {
            MonsterTraits t = Traits;
            recoverFor = hit ? t.RecoverAfterHitSec : t.RecoverAfterMissSec;
            attackCooldownUntil = now + Mathf.Max(AttackCooldown, recoverFor);
            retreatMoves = hit;
            SetMode(Mode.Retreat, now, reason + " (" + recoverFor.ToString("0.0") + "s)");
        }

        private void BeginCharge(float now)
        {
            SetMode(Mode.Charge, now, "Planting hooves: charge wind-up " + ChargeRules.WindupSec.ToString("0.0") + "s");
        }

        private void ChargeStep(float delta, float now, PlayerMotor player, PlayerPerformanceTracker tracker, GameSession game,
            Vector3 target, float gap)
        {
            if (!chargeRunning)
            {
                Agent.isStopped = true;
                float progress = (now - stateSince) / ChargeRules.WindupSec;
                if (progress < ChargeRules.LockAtFraction) Face(target, delta * 1.5f);
                else if (!headingLocked)
                {
                    headingLocked = true;
                    chargeDir = transform.forward; chargeDir.y = 0; chargeDir.Normalize();
                    DecisionReason = "Heading locked -> sidestep now";
                }
                SignatureNote = headingLocked ? "Heading locked" : "Aiming";
                if (now >= attackWindupUntil)
                {
                    if (!headingLocked) { chargeDir = transform.forward; chargeDir.y = 0; chargeDir.Normalize(); headingLocked = true; }
                    Vector3 end = transform.position + chargeDir * (ChargeRules.MaxDistance + 2f);
                    if (NavMesh.Raycast(transform.position, end, out NavMeshHit wall, Agent.areaMask)) end = wall.position;
                    chargeRunning = true; chargeRunSince = now;
                    Agent.isStopped = false;
                    Agent.speed = ChargeRules.Speed(chaseSpeed);
                    Agent.acceleration = 40f;
                    if (!Go(end)) { EndCharge(); Recover(now, false, "Charge lane blocked"); return; }
                    DecisionReason = "Charging along locked heading";
                }
            }
            else
            {
                SignatureNote = "Charging";
                Vector3 rel = target - transform.position; rel.y = 0;
                float along = Vector3.Dot(rel, chargeDir);
                float lateral = Vector3.Dot(rel, Vector3.Cross(Vector3.up, chargeDir));
                if (!player.IsHidden && now >= SharedHitGraceUntil && ChargeRules.Connects(along, lateral, gap, wallBetween: false) &&
                    !Physics.Linecast(transform.position + Vector3.up * 1.1f, target + Vector3.up * 1.1f, 1 << 8, QueryTriggerInteraction.Ignore))
                {
                    EndCharge();
                    if (Land(game, tracker, SanityDamage * Traits.DamageMul, now)) return;
                    PresentAfterCharge(now);
                    return;
                }
                if (Reached() || now - chargeRunSince >= ChargeRules.MaxRunSec)
                {
                    EndCharge();
                    Recover(now, false, "Overshot the charge -> stagger");
                }
            }
            PresentAfterCharge(now);
        }

        private void PresentAfterCharge(float now) => Present(now);

        private void EndCharge()
        {
            chargeRunning = false; headingLocked = false;
            Agent.acceleration = baseAcceleration;
            chargeReadyAt = Time.time + ChargeRules.CooldownSec;
        }

        public void Hear(Vector3 point, float radius, string source)
        {
            GameSession game = GameSession.Instance;
            if (game == null || game.Finished || CanSeePlayer) return;
            MonsterTraits t = Traits;
            bool decoy = source == "Dropped can";
            Vector3 self = transform.position;
            Vector3 across = point - self;
            float distance = across.magnitude;
            float clearReach = SenseRules.HearingReach(radius, hearingScale, t.HearingMul, decoy, false, false);
            // Walls and floors can only reduce hearing reach.
            if (!SenseRules.Hears(distance, clearReach)) return;
            bool wall = Physics.Linecast(self + Vector3.up, point + Vector3.up, out RaycastHit block, 1 << 8, QueryTriggerInteraction.Ignore);
            // Only a floor/ceiling actually between them muffles as "another floor" (the annex stair is open air).
            bool sameFloor = SenseRules.SameFloorBand(across.y);
            float floorNormal = wall ? block.normal.y : 0f;
            if (wall && !sameFloor && Mathf.Abs(floorNormal) < SenseRules.FloorNormalMinY)
            {
                // The first hit was a wall: look along the whole line for a floor or ceiling behind it.
                int n = Physics.RaycastNonAlloc(self + Vector3.up, across.normalized, hearingHits, distance, 1 << 8,
                    QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                    if (Mathf.Abs(hearingHits[i].normal.y) >= SenseRules.FloorNormalMinY) { floorNormal = hearingHits[i].normal.y; break; }
            }
            bool otherFloor = !sameFloor &&
                SenseRules.FloorBetween(across.y, new Vector2(across.x, across.z).magnitude, wall, floorNormal);
            if ((wall || otherFloor) &&
                !SenseRules.Hears(distance, SenseRules.HearingReach(radius, hearingScale, t.HearingMul, decoy, wall, otherFloor))) return;
            float now = Time.time;
            LastHeard = source + (wall || otherFloor ? " (muffled)" : ""); LastHeardTime = now;
            if (decoy && !t.AlwaysTakesBait && game.IgnoreCan(point, out int repeatCount))
            {
                DecisionReason = "Distractor policy: ignored repeat can #" + repeatCount;
                return;
            }
            float error = SenseRules.LocateErrorMeters(hearingError, t.ExactHearing, decoy, wall || otherFloor);
            if (error > 0)
            {
                Vector2 jitter = Random.insideUnitCircle * error;
                point += new Vector3(jitter.x, 0, jitter.y);
            }
            OnLead(point, now, source, hearingSuspicion, "Heard " + LastHeard + " -> investigate");
        }

        // One entry point for new evidence. Avoids re-pathing on every footstep and never drops a chase for a sound.
        private void OnLead(Vector3 point, float now, string source, float suspicionFloor, string reason)
        {
            float leadDistance = HasMemory ? Vector3.Distance(point, LastKnownPosition) : float.PositiveInfinity;
            LeadResponse response = MemoryRules.OnNewLead(Layer, Committed, HasMemory, leadDistance, now - stateSince);
            if (response == LeadResponse.Ignore) return;
            HfsmLayer before = Layer;
            Remember(point, now, source);
            Suspicion = Mathf.Max(suspicionFloor, Suspicion);
            switch (response)
            {
                case LeadResponse.Refresh:
                    if (State == Mode.Chase && !CanSeePlayer) { Go(point); DecisionReason = "Chasing toward: " + source; }
                    break;
                case LeadResponse.Redirect:
                    if (State == Mode.Investigate)
                    {
                        Go(SpreadFromTeammates(point)); UpdateTravelBudget();
                        stateSince = now; dwellUntil = 0;
                        DecisionReason = reason + " (redirected)";
                    }
                    else SetMode(Mode.Investigate, now, reason);
                    break;
                default:
                    SetMode(Mode.Investigate, now, reason);
                    if (before == HfsmLayer.Calm) curiousUntil = now + Traits.CuriousSec;
                    break;
            }
        }
        public void NoticeHidingEntry(HidingSpot spot)
        {
            // Witnessed: the monster knows exactly which spot to open (HideCheckRules: witnessed is always checked).
            witnessedSpot = spot;
            Remember(spot.Approach, Time.time, "Saw hiding entry");
            Suspicion = Mathf.Max(.55f, Suspicion);
            if (!Committed) SetMode(Mode.Investigate, Time.time, "Saw the intruder hide in the " + spot.displayName);
        }
        public void NotifyHidingHit(float now)
        {
            // A hiding hit is a hit: start the shared grace so a second monster cannot strike straight after.
            SharedHitGraceUntil = now + AttackRules.SharedHitGraceSec;
            Recover(now, true, "Dragged the intruder out of hiding");
        }

        private HidingSpot[] Spots(float now)
        {
            if (now - spotsRefreshedAt > 3f)
            {
                spots = FindObjectsByType<HidingSpot>(FindObjectsSortMode.None);
                spotsRefreshedAt = now;
            }
            return spots;
        }

        private bool ChecksNearby(GameSession game) =>
            game != null && ((game.ActiveDifficulty != null && game.ActiveDifficulty.ChecksNearbyHiding) || TelemetryLog.CurrentPolicy.BoostHidingChecks);

        // Evidence-based hiding checks: a witnessed spot always; others only when fresh evidence points at them.
        private bool CheckHiding(float now)
        {
            if (witnessedSpot != null)
            {
                InspectResult r = InspectStep(witnessedSpot, now);
                if (r == InspectResult.InProgress) return true;
                if (r == InspectResult.Done) { witnessedSpot = null; return State != Mode.Investigate && State != Mode.Search; }
                if (Vector3.Distance(transform.position, witnessedSpot.Approach) > 1.15f && now - LastEvidenceTime < MemoryRules.HorizonSec)
                { GoCheck(witnessedSpot, now, "Saw the intruder hide there -> check the " + witnessedSpot.displayName); return true; }
                witnessedSpot = null;
            }
            if (!HasMemory) return false;
            MonsterTraits t = Traits;
            bool dda = ChecksNearby(GameSession.Instance);
            float age = now - LastEvidenceTime;
            HidingSpot best = null; float bestDistance = float.PositiveInfinity;
            foreach (HidingSpot spot in Spots(now))
            {
                if (spot == null || !spot.isActiveAndEnabled) continue;
                if (spot == lastSniffed && now - lastSniffedAt < 15f) continue;
                float d = Vector3.Distance(spot.Approach, LastKnownPosition);
                if (d < bestDistance && HideCheckRules.ShouldInspect(t, false, d, age, dda, false)) { best = spot; bestDistance = d; }
            }
            if (best == null) { checkingSpot = null; return false; }
            if (Vector3.Distance(transform.position, best.Approach) <= 1.15f)
            {
                InspectResult r = InspectStep(best, now);
                return r == InspectResult.InProgress || (r == InspectResult.Done && State != Mode.Investigate && State != Mode.Search);
            }
            GoCheck(best, now, "Fresh evidence " + bestDistance.ToString("0.0") + " m from the " + best.displayName + " -> sniff it");
            return true;
        }

        private void GoCheck(HidingSpot spot, float now, string reason)
        {
            tacticalSpot = spot;
            State = Mode.CheckHidingSpot; stateSince = now; dwellUntil = 0;
            Agent.isStopped = false; Agent.speed = 1.65f;
            Go(spot.Approach); UpdateTravelBudget();
            DecisionReason = reason;
        }

        // Inspecting takes the monster's InspectSec whether or not someone is inside, so its timing gives nothing away.
        private InspectResult InspectStep(HidingSpot spot, float now)
        {
            if (spot == null || Vector3.Distance(transform.position, spot.Approach) > 1.15f) return InspectResult.NotHere;
            if (checkingSpot != spot)
            {
                checkingSpot = spot; checkSince = now;
                if (spot.Occupant != null) GameSession.Instance.Notify(characterName + " is checking the " + spot.displayName + ".", NoticeLevel.Warning);
                DecisionReason = "Inspecting the " + spot.displayName + " (" + Traits.InspectSec.ToString("0.0") + "s)";
            }
            Agent.isStopped = true; acting?.Set("LookAround");
            Face(spot.anchor != null ? spot.anchor.position : spot.transform.position, Time.deltaTime);
            SignatureNote = Traits.Kind == MonsterKind.Crawler ? "Sniffing the " + spot.displayName : "Checking the " + spot.displayName;
            if (now - checkSince < Traits.InspectSec) return InspectResult.InProgress;
            checkingSpot = null; lastSniffed = spot; lastSniffedAt = now;
            if (spot.Occupant != null) spot.Inspect(this);
            return InspectResult.Done;
        }
        private void ReceiveAlert(GuardBrain sender, Vector3 point, float timestamp)
        {
            if (sender == this || State == Mode.Chase || Committed || CanSeePlayer || Time.time - timestamp > searchDuration ||
                (HasMemory && LastEvidenceTime > timestamp)) return;
            if (Vector3.Distance(sender.transform.position, transform.position) > alertRadius) return;
            Remember(point, timestamp, "Shared alert");
            Suspicion = Mathf.Max(.3f, Suspicion);
            assistingSearch = true;
            SetMode(Mode.Search, Time.time, sender.characterName + " raised the alarm -> sweep a sector near it");
        }
        private int SearchSector()
        {
            GuardBrain[] guards = GameSession.Instance.guards;
            int index = System.Array.IndexOf(guards, this);
            return Mathf.Max(0, index);
        }
        // Two monsters drawn to one lead stand a little apart instead of stacking on the same point.
        private Vector3 SpreadFromTeammates(Vector3 point)
        {
            GameSession game = GameSession.Instance;
            if (game == null || game.guards == null) return point;
            foreach (GuardBrain other in game.guards)
                if (other != null && other != this && other.isActiveAndEnabled && (other.Destination - point).sqrMagnitude < 1f)
                    return point + SearchOffset(SearchSector()) * .6f;
            return point;
        }
        private void Remember(Vector3 point, float now, string source)
        {
            assistingSearch = false;
            HasMemory = true; LastKnownPosition = point; LastEvidenceTime = now; MemorySource = source;
            if (source == "Vision") LastSeenTime = now;
        }
        private void SetMode(Mode mode, float now, string reason = null)
        {
            if (State == Mode.Charge && mode != Mode.Charge && (chargeRunning || headingLocked)) EndCharge();
            State = mode; stateSince = now; dwellUntil = 0; searchSince = -1; Agent.isStopped = false;
            checkingSpot = null; curiousUntil = -1;
            Idling = false; peekIndex = -1;
            MonsterTraits t = Traits;
            SignatureNote = t.Signature;
            Agent.speed = mode == Mode.Chase ? chaseSpeed * t.ChaseSpeedMul : mode == Mode.Patrol ? 1.15f
                : mode == Mode.Investigate ? t.InvestigateSpeed : 1.65f;
            if (mode == Mode.Chase) hunter?.OnChase(now);
            if (mode == Mode.Attack || mode == Mode.Charge)
            {
                attackWindupUntil = now + (mode == Mode.Charge ? ChargeRules.WindupSec : t.WindupSec);
                Agent.isStopped = true;
                chargeRunning = false; headingLocked = false;
                DecisionReason = reason ?? "Strike wind-up";
                return;
            }
            if (mode == Mode.Retreat)
            {
                if (retreatMoves) { Go(FurthestSafePoint()); UpdateTravelBudget(); }
                else Agent.isStopped = true;
                DecisionReason = reason ?? "Recovering after attack";
                return;
            }
            if (mode == Mode.Patrol || mode == Mode.Return || mode == Mode.Flee)
            {
                if (mode != Mode.Patrol)
                {
                    float best = float.PositiveInfinity;
                    for (int i = 0; i < patrol.Length; i++)
                    {
                        float distance = (patrol[i].position - transform.position).sqrMagnitude;
                        if (distance < best) { best = distance; waypoint = i; }
                    }
                }
                DecisionReason = reason ?? (mode == Mode.Patrol ? "Patrol" : "Returning to patrol");
                Go(patrol[waypoint].position);
            }
            else
            {
                if (hunter != null) { DecisionReason = reason ?? "Hunter policy"; NextHunt(now); return; }
                searchPoint = 0;
                Vector3 point = LastKnownPosition;
                if (mode == Mode.Search && assistingSearch) point += SearchOffset(SearchSector());
                if (mode == Mode.Investigate) point = SpreadFromTeammates(point);
                if (!Go(point)) Go(LastKnownPosition);
                UpdateTravelBudget();
                DecisionReason = reason ?? (mode == Mode.Investigate ? "Investigating " + MemorySource : "Searching last known area");
            }
        }
        private void UpdateTravelBudget()
        {
            // Crossing wings/floors can exceed a fixed timeout before the guard reaches evidence.
            float distance = 0; Vector3[] corners = candidatePath.corners;
            for (int i = 1; i < corners.Length; i++) distance += Vector3.Distance(corners[i-1],corners[i]);
            travelBudget = Mathf.Clamp(distance/Mathf.Max(.1f,Agent.speed)+5,10,60);
        }
        // Hunter: Investigate/Search destinations come from HunterDecision (plans/rl-enemy-design.md section 2).
        private void HuntStep(float delta, float now)
        {
            if (now - LastEvidenceTime > HunterContract.MemoryHorizon) { SetMode(Mode.Return, now, "Hunter: memory horizon passed"); return; }
            if (!Reached())
            {
                if (now - stateSince > travelBudget) NextHunt(now);
                return;
            }
            if (witnessedSpot != null)
            {
                InspectResult r = InspectStep(witnessedSpot, now);
                if (r == InspectResult.InProgress) return;
                if (r == InspectResult.Done)
                {
                    witnessedSpot = null;
                    if (State != Mode.Investigate && State != Mode.Search) return;
                }
                else if (witnessedSpot.Occupant == null) witnessedSpot = null;
            }
            Agent.isStopped = true;
            HidingSpot spot = hunter.CheckingSpot;
            if (spot != null) { acting?.Set("LookAround"); Face(spot.anchor != null ? spot.anchor.position : spot.transform.position, delta); }
            else transform.Rotate(0, 50 * delta, 0);
            if (dwellUntil == 0) dwellUntil = now + (spot != null ? .8f : .9f);
            if (now < dwellUntil) return;
            if (spot != null && hunter.ResolveCheck()) return;
            NextHunt(now);
        }
        private void NextHunt(float now)
        {
            stateSince = now; dwellUntil = 0; Agent.isStopped = false;
            if (!hunter.Decide(now, out Vector3 point)) { SetMode(Mode.Return, now, "Hunter chose GiveUp"); return; }
            DecisionReason = "Hunter: " + hunter.LastAction;
            if (!Go(point)) Go(LastKnownPosition);
            UpdateTravelBudget();
        }
        private void BeginDwell(float now)
        {
            Idling = peekIndex < 0 && idleMax > 0 && Random.value < idleChance * Traits.RestMul;
            dwellUntil = now + (Idling ? Random.Range(idleMin, idleMax) : patrolPause);
        }
        // Home loop; every peekEvery laps the guard also walks the peek waypoints once.
        private void AdvanceWaypoint()
        {
            if (peekIndex >= 0)
            {
                peekIndex++;
                Go(peekIndex < peek.Length ? peek[peekIndex].position : patrol[waypoint].position);
                if (peekIndex >= peek.Length) peekIndex = -1;
                return;
            }
            waypoint = (waypoint + 1) % patrol.Length;
            int effectivePeekEvery = TelemetryLog.CurrentPolicy.Active && TelemetryLog.CurrentPolicy.BoostPeekPatrol
                ? Mathf.Max(1, peekEvery - 1) : peekEvery;
            if (waypoint == 0 && effectivePeekEvery > 0 && peek != null && peek.Length > 0 && ++lap % effectivePeekEvery == 0)
            { peekIndex = 0; Go(peek[0].position); DecisionReason = "Peeking objective route"; return; }
            Go(patrol[waypoint].position);
        }

        // Lamp state affects suspicion even when this guard does not need beam geometry.
        private bool LampGlance(PlayerMotor player, bool measureGeometry, out BeamGlance glance, out Vector3 lampPos)
        {
            glance = default; lampPos = default;
            if (director == null && GameSession.Instance != null) director = GameSession.Instance.GetComponent<HorrorDirector>();
            Light torch = director != null ? director.Flashlight : null;
            if (torch == null || !torch.enabled || !torch.gameObject.activeInHierarchy || player == null || player.IsHidden) return false;
            if (!measureGeometry) return true;
            lampPos = torch.transform.position;
            Vector3 eye = transform.position + Vector3.up * eyeHeight;
            Vector3 toLamp = lampPos - eye;
            glance.LampOn = true;
            glance.Distance = toLamp.magnitude;
            glance.LampBearingDeg = Vector3.Angle(transform.forward, new Vector3(toLamp.x, 0, toLamp.z));
            glance.VerticalGap = toLamp.y;
            glance.FlatDistance = new Vector2(toLamp.x, toLamp.z).magnitude;
            glance.BeamOffAxisDeg = Vector3.Angle(torch.transform.forward, -toLamp);
            glance.MonsterFov = EffectiveFieldOfView;
            glance.MonsterVision = EffectiveVision;
            return true;
        }

        private Vector3 FurthestSafePoint()
        {
            GameSession game = GameSession.Instance;
            Vector3 playerPos = game != null && game.player != null ? game.player.transform.position : transform.position;
            Vector3 best = patrol != null && patrol.Length > 0 ? patrol[0].position : transform.position - transform.forward * 6f;
            float bestDist = -1f;
            if (patrol != null)
            {
                for (int i = 0; i < patrol.Length; i++)
                {
                    if (patrol[i] == null) continue;
                    float d = (patrol[i].position - playerPos).sqrMagnitude;
                    if (d > bestDist) { bestDist = d; best = patrol[i].position; }
                }
            }
            return best;
        }

        private void ChooseTacticalAction(float now)
        {
            GameSession game = GameSession.Instance;
            if (game == null) { SetMode(Mode.Search, now); return; }
            DifficultyProfile profile = game.ActiveDifficulty;
            StylePolicy policy = TelemetryLog.CurrentPolicy;
            bool pressureHunter = game.PerformanceTracker != null && game.PerformanceTracker.RubberBand.PressureHunterActive;

            bool teammateChasing = false, teammateIntercepting = false, teammateAmbushing = false;
            foreach (GuardBrain other in game.guards)
            {
                if (other == null || other == this || !other.isActiveAndEnabled) continue;
                if (other.IsThreat) teammateChasing = true;
                if (other.State == Mode.Intercept || other.Role == TacticalRole.Interceptor) teammateIntercepting = true;
                if (other.State == Mode.Ambush || other.Role == TacticalRole.Ambusher) teammateAmbushing = true;
            }

            // A deliberate hiding check still needs evidence pointing at the spot (HideCheckRules).
            MonsterTraits traits = Traits;
            bool dda = ChecksNearby(game);
            float age = now - LastEvidenceTime;
            HidingSpot nearSpot = null;
            float bestSpotDist = 10f;
            foreach (HidingSpot s in Spots(now))
            {
                if (s == null || !s.isActiveAndEnabled || (s == lastSniffed && now - lastSniffedAt < 15f)) continue;
                float d = Vector3.Distance(s.Approach, LastKnownPosition);
                if (d < bestSpotDist && HideCheckRules.ShouldInspect(traits, s == witnessedSpot, d, age, dda, true))
                { bestSpotDist = d; nearSpot = s; }
            }

            bool canAmbush = !teammateAmbushing && ((profile != null && profile.AmbushUnclaimedLoot) ||
                (policy.Active && policy.BoostAmbushChase));
            Vector3 ambushPoint = default;
            bool hasLoot = canAmbush && game.TryAmbushPoint(transform.position, out ambushPoint);
            var ctx = new TacticalContext
            {
                DistanceToLastKnown = Vector3.Distance(transform.position, LastKnownPosition),
                MemoryAge = age,
                Suspicion = Suspicion,
                HasMemory = HasMemory,
                HasHidingSpotNearEvidence = nearSpot != null,
                HidingSpotDistance = bestSpotDist,
                HasUnclaimedTarget = hasLoot,
                TeammateChasing = teammateChasing,
                TeammateIntercepting = teammateIntercepting,
                TeammateAmbushing = teammateAmbushing,
                DifficultyD = profile != null ? profile.D : .5f,
                ChecksNearbyHiding = dda,
                InterceptorEnabled = (profile != null && profile.InterceptorRole) || (policy.Active && policy.BoostExitIntercept) || pressureHunter,
                AmbushEnabled = canAmbush,
                InterceptOnCooldown = now < interceptReadyAt,
                Policy = policy
            };

            LastUtility = MonsterTactics.Evaluate(ctx);
            Role = LastUtility.Role;
            string why = "Utility: " + LastUtility.Reason;

            switch (LastUtility.Chosen)
            {
                case UtilityAction.CheckHidingSpot when nearSpot != null:
                    GoCheck(nearSpot, now, why + " -> check the " + nearSpot.displayName);
                    break;
                case UtilityAction.Intercept:
                    Vector3 exitPoint;
                    if (game.Expedition != null && game.Expedition.Layout != null) exitPoint = game.Expedition.Layout.Exit;
                    else
                    {
                        ExtractionZone exit = FindFirstObjectByType<ExtractionZone>();
                        exitPoint = exit != null ? exit.transform.position : LastKnownPosition;
                    }
                    State = Mode.Intercept;
                    stateSince = now;
                    Agent.isStopped = false;
                    Agent.speed = 1.85f;
                    interceptReadyAt = now + MonsterTactics.InterceptCooldownSec;
                    MonsterTactics.InterceptPost(LastKnownPosition.x, LastKnownPosition.z, exitPoint.x, exitPoint.z, out float px, out float pz);
                    if (!Go(new Vector3(px, LastKnownPosition.y, pz))) Go(Vector3.Lerp(LastKnownPosition, exitPoint, .35f));
                    UpdateTravelBudget();
                    DecisionReason = why + " -> wait on the exit route (>= " + MonsterTactics.MinExitStandoffMeters.ToString("0") + " m from exit)";
                    break;
                case UtilityAction.Ambush when hasLoot:
                    State = Mode.Ambush;
                    stateSince = now;
                    Agent.isStopped = false;
                    Agent.speed = 1.65f;
                    Go(ambushPoint);
                    UpdateTravelBudget();
                    DecisionReason = why + " -> wait near unclaimed loot";
                    break;
                case UtilityAction.Return:
                    SetMode(Mode.Return, now, why);
                    break;
                default:
                    if (State != Mode.Search) SetMode(Mode.Search, now, why);
                    else DecisionReason = why;
                    break;
            }
        }
        private static Vector3 SearchOffset(int index) => SearchOffsets[index % SearchOffsets.Length] * 1.7f;
        private bool Go(Vector3 point)
        {
            if (!Agent.isOnNavMesh) return false;
            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 2.2f, Agent.areaMask) ||
                !Agent.CalculatePath(hit.position, candidatePath) || candidatePath.status != NavMeshPathStatus.PathComplete) return false;
            destination = hit.position;
            return Agent.SetPath(candidatePath);
        }
        private bool Reached()
        {
            return !Agent.pathPending && (transform.position - destination).sqrMagnitude < .40f * .40f;
        }
        private void Face(Vector3 point, float delta)
        {
            Vector3 flat = point - transform.position; flat.y = 0;
            if (flat.sqrMagnitude > .001f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flat), 150 * delta);
        }
        private void DrawPath(bool visible)
        {
            pathLine.enabled = visible;
            if (!visible || !Agent.hasPath) { pathLine.positionCount = 0; return; }
            Vector3[] corners = Agent.path.corners; pathLine.positionCount = corners.Length;
            for (int i = 0; i < corners.Length; i++) pathLine.SetPosition(i, corners[i] + Vector3.up * .10f);
        }
    }
}
