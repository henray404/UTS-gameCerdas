using UnityEngine;
using UnityEngine.AI;

namespace SneakHouse
{
    [RequireComponent(typeof(NavMeshAgent))]
    public class GuardBrain : MonoBehaviour
    {
        public enum Mode { Patrol, Investigate, Chase, Search, Return, Attack, Flee, Retreat, Intercept, Ambush, CheckHidingSpot }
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
        public HfsmLayer Layer => MonsterTactics.LayerOf(State.ToString());
        public TacticalRole Role { get; private set; } = TacticalRole.Sweeper;
        public UtilityDecision LastUtility { get; private set; }
        public string DecisionReason { get; private set; } = "Patrol";
        public string SubStateLabel => Idling ? "Idle" : (peekIndex >= 0 && State == Mode.Patrol) ? "Peek" : State.ToString();
        public float FlashlightExposure { get; private set; }
        public float SanityDamage { get; internal set; } = 34f;
        public float AttackCooldown { get; internal set; } = 2.5f;
        public static DecoyMemory SharedDecoys { get; } = new DecoyMemory();
        // A resting guard sees a shorter, narrower cone and builds suspicion slowly.
        internal MonsterKind Kind { get; set; }
        private MonsterKind Behaviour => HunterDecision.Looping ? MonsterKind.Training : Kind;
        internal float Windup => MonsterTactics.AttackTelegraphSec * (Kind == MonsterKind.Glutton ? 1.6f : 1f);
        internal float StrikeProgress => State == Mode.Attack ? Mathf.Clamp01(1f - (attackWindupUntil - Time.time) / Windup) : 0f;
        public float EffectiveVision => visionDistance * (Idling ? .75f : 1f) * (Behaviour == MonsterKind.Hare ? .72f : 1f);
        public float EffectiveFieldOfView => fieldOfView * (Idling ? .6f : 1f) * (Behaviour == MonsterKind.Warden ? .74f : 1f);
        public Mode State { get; private set; } = Mode.Patrol;
        internal bool IsThreat => State == Mode.Chase || State == Mode.Attack;
        private bool Committed => State == Mode.Attack || State == Mode.Retreat || State == Mode.Flee;
        public bool CanSeePlayer { get; private set; }
        public float Suspicion { get; private set; }
        public bool HasMemory { get; private set; }
        public Vector3 LastKnownPosition { get; private set; }
        public float LastSeenTime { get; private set; }
        public float LastEvidenceTime { get; private set; }
        public string MemorySource { get; private set; } = "-";
        public NavMeshAgent Agent { get; private set; }
        public Vector3 Destination => destination;
        private int waypoint, searchPoint, lap, peekIndex = -1;
        private float stateSince, dwellUntil, lastVisible = -100;
        private float travelBudget = 10, searchSince = -1;
        private float attackWindupUntil, attackCooldownUntil = -100, fleeUntil = -100;
        private Vector3 destination;
        private HidingSpot witnessedSpot;
        private HidingSpot checkingSpot;
        private HidingSpot tacticalSpot;
        private float checkSince;
        private VisionCone cone;
        private LineRenderer pathLine;
        private bool assistingSearch;
        private NavMeshPath candidatePath;
        private void Awake()
        {
            Agent = GetComponent<NavMeshAgent>(); cone = GetComponent<VisionCone>();
            Kind = HouseCast.Kind(MonsterSkin.NameFor(characterName));
            candidatePath = new NavMeshPath();
            pathLine = gameObject.AddComponent<LineRenderer>();
            pathLine.material = new Material(Shader.Find("Sprites/Default"));
            pathLine.startColor = pathLine.endColor = new Color(.1f, .62f, .43f, .8f);
            pathLine.widthMultiplier = .045f; pathLine.useWorldSpace = true; pathLine.positionCount = 0;
        }
        private void OnEnable()
        {
            GameSession.Noise += Hear; GameSession.SharedAlert += ReceiveAlert;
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
            DrawPath(game.DebugMode);
        }
        public bool Sees(Vector3 position)
        {
            Vector3 direction = position + Vector3.up * 1.05f - (transform.position + Vector3.up * eyeHeight);
            Vector3 flat = new Vector3(direction.x, 0, direction.z);
            if (flat.magnitude > EffectiveVision || Vector3.Angle(transform.forward, flat) > EffectiveFieldOfView * .5f) return false;
            return !Physics.Raycast(transform.position + Vector3.up * eyeHeight, direction.normalized, direction.magnitude, 1 << 8, QueryTriggerInteraction.Ignore);
        }
        public void Step(float delta, float now)
        {
            GameSession game = GameSession.Instance;
            PlayerMotor player = game.player;
            DifficultyProfile profile = game.ActiveDifficulty;
            PlayerPerformanceTracker tracker = game.PerformanceTracker;
            float rubberSuspicion = tracker != null ? tracker.RubberBand.SuspicionMultiplier : 1f;
            float rubberLightBonus = tracker != null ? tracker.RubberBand.FlashlightFleeBonus : 0f;

            float contactDist = Vector3.Distance(transform.position, player.transform.position);
            bool touching = MonsterTactics.SensesContact(contactDist, player.IsHidden,
                contactDist <= MonsterTactics.ContactRangeMeters &&
                Physics.Linecast(transform.position + Vector3.up, player.transform.position + Vector3.up, 1 << 8, QueryTriggerInteraction.Ignore));
            CanSeePlayer = !player.IsHidden && (touching || Sees(player.transform.position));
            if (CanSeePlayer)
            {
                Remember(player.transform.position, now, "Vision");
                LastSeenVelocity = player.Velocity;
                lastVisible = now;
                float flatDistance = Vector3.Distance(new Vector3(transform.position.x, 0, transform.position.z),
                    new Vector3(player.transform.position.x, 0, player.transform.position.z));
                Suspicion = Mathf.Min(1, Suspicion + delta * rubberSuspicion * CampaignLevel.SuspicionGain(
                    suspicionRate * (Idling ? .6f : 1f), player.Sneaking, flatDistance, visionDistance));
                if (Suspicion >= 1 && State != Mode.Chase && !Committed)
                {
                    SetMode(Mode.Chase, now);
                    game.Broadcast(this, LastKnownPosition, now);
                }
            }
            else Suspicion = Mathf.Max(0, Suspicion - delta * suspicionDecay);

            // Flashlight exposure & flee/immunity (12.6).
            bool illuminated = IsIlluminatedByFlashlight(game, player);
            FlashlightExposure = MonsterTactics.UpdateExposure(FlashlightExposure, illuminated, delta, rubberLightBonus);
            if (illuminated && profile != null && profile.FlashlightImmune && State != Mode.Chase && State != Mode.Attack)
            {
                Remember(player.transform.position, now, "Flashlight beam");
                Suspicion = Mathf.Max(.45f, Suspicion);
                DecisionReason = "D>=0.75 light immune -> turn toward beam";
                if (State == Mode.Patrol) SetMode(Mode.Investigate, now);
            }
            else if (!Committed && MonsterTactics.ShouldFleeLight(FlashlightExposure, profile))
            {
                FlashlightExposure = 0f;
                SetMode(Mode.Flee, now);
                return;
            }

            float playerDist = Vector3.Distance(transform.position, player.transform.position);
            if (HunterDecision.Looping)
            {
                if (!player.IsHidden && playerDist < .72f &&
                    !Physics.Linecast(transform.position + Vector3.up, player.transform.position + Vector3.up, 1 << 8, QueryTriggerInteraction.Ignore))
                { game.Catch(this); return; }
            }
            else if (!Committed && now >= attackCooldownUntil && CanSeePlayer && playerDist <= MonsterTactics.AttackRangeMeters)
            {
                SetMode(Mode.Attack, now);
                return;
            }

            switch (State)
            {
                case Mode.Investigate when hunter != null:
                case Mode.Search when hunter != null:
                    HuntStep(delta, now);
                    break;
                case Mode.Patrol:
                    if (CanSeePlayer && Suspicion > .08f)
                    {
                        Idling = false; Agent.isStopped = true; Face(player.transform.position, delta);
                    }
                    else
                    {
                        Agent.isStopped = false;
                        if (HasMemory && Suspicion > .15f && !CanSeePlayer) { SetMode(Mode.Investigate, now); break; }
                        if (Reached())
                        {
                            if (dwellUntil == 0) BeginDwell(now);
                            if (now >= dwellUntil) { Idling = false; dwellUntil = 0; AdvanceWaypoint(); }
                        }
                    }
                    break;
                case Mode.Investigate:
                    if (Reached())
                    {
                        if (CheckHiding()) return;
                        ChooseTacticalAction(now);
                    }
                    else if (now - stateSince > travelBudget) SetMode(Mode.Return, now);
                    break;
                case Mode.Chase:
                    Role = TacticalRole.Chaser;
                    DecisionReason = CanSeePlayer ? "Direct visual pursuit" : "Pursuing last known velocity";
                    if (Behaviour == MonsterKind.Sentry)
                    {
                        // A straight, visible run builds momentum; a corner costs the bull its charge.
                        bool straight = CanSeePlayer && Vector3.Dot(transform.forward, (LastKnownPosition - transform.position).normalized) > .93f;
                        float target = straight ? 1.27f : .68f;
                        Agent.speed = Mathf.MoveTowards(Agent.speed, chaseSpeed * target, delta * (straight ? 1.5f : 9f));
                    }
                    else if (Behaviour == MonsterKind.Hollow)
                        Agent.speed = chaseSpeed * (illuminated ? .48f : 1.15f);
                    if (CanSeePlayer)
                        Go(LastKnownPosition + player.Velocity * .35f);
                    else if (now - lastVisible > loseSightSeconds)
                        SetMode(Mode.Search, now);
                    break;
                case Mode.Attack:
                    Agent.isStopped = true;
                    Face(player.transform.position, delta * 2.5f);
                    if (now >= attackWindupUntil)
                    {
                        if (CanSeePlayer && playerDist <= MonsterTactics.AttackRangeMeters)
                        {
                            float damage = SanityDamage * (Kind == MonsterKind.Glutton ? 1.3f : 1f);
                            bool died = tracker != null && tracker.ApplySanityDamage(damage, out _);
                            if (died || tracker == null)
                            {
                                game.Catch(this);
                                return;
                            }
                            game.Notify("Struck! Sanity " + tracker.Sanity.ToString("P0"));
                        }
                        attackCooldownUntil = now + AttackCooldown;
                        SetMode(Mode.Retreat, now);
                    }
                    break;
                case Mode.Retreat:
                    if (now - stateSince >= Mathf.Min(2.2f, AttackCooldown * .7f) || Reached())
                        SetMode(Mode.Search, now);
                    break;
                case Mode.Flee:
                    if (now >= fleeUntil || Reached())
                        SetMode(Mode.Return, now);
                    break;
                case Mode.CheckHidingSpot:
                    if (tacticalSpot == null || now - stateSince > travelBudget) { SetMode(Mode.Search, now); break; }
                    if (Reached())
                    {
                        if (TryInspect(tacticalSpot)) return;
                        tacticalSpot = null;
                        SetMode(Mode.Search, now);
                    }
                    break;
                case Mode.Intercept:
                case Mode.Ambush:
                    if (CanSeePlayer && Suspicion >= 1f) { SetMode(Mode.Chase, now); break; }
                    if (now - LastEvidenceTime > HunterContract.MemoryHorizon || now - stateSince > travelBudget)
                        SetMode(Mode.Return, now);
                    else if (Reached())
                    {
                        Agent.isStopped = true;
                        transform.Rotate(0, 40 * delta, 0);
                        if (now - stateSince > 5f) SetMode(Mode.Search, now);
                    }
                    break;
                case Mode.Search:
                    if (searchSince >= 0 ? now - searchSince > searchDuration : now - stateSince > travelBudget)
                    { SetMode(Mode.Return, now); break; }
                    if (Reached())
                    {
                        if (searchSince < 0) searchSince = now;
                        if (CheckHiding()) return;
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
                    if (Reached()) { HasMemory = false; MemorySource = "-"; Role = TacticalRole.Sweeper; SetMode(Mode.Patrol, now); }
                    break;
            }
            float speed = Agent.velocity.magnitude;
            acting?.SetLocomotion(speed, State == Mode.Chase || State == Mode.Flee,
                State == Mode.Search || Idling ? "LookAround" : (Suspicion > .1f || State == Mode.Attack) ? "FaceActing" : "Idle");
            if (cone != null) cone.SetAlert(Suspicion, State == Mode.Chase || State == Mode.Attack);
        }
        public void Hear(Vector3 point, float radius, string source)
        {
            if (GameSession.Instance == null || GameSession.Instance.Finished || CanSeePlayer || Committed) return;
            // Thrown cans are loud and exact; footsteps are scaled by level and their source is only roughly located.
            bool decoy = source == "Dropped can";
            float attenuation = Physics.Linecast(transform.position + Vector3.up, point + Vector3.up, 1 << 8, QueryTriggerInteraction.Ignore) ? .65f : 1;
            float ears = Behaviour == MonsterKind.Hare ? 1.4f : Behaviour == MonsterKind.Crawler ? .75f : 1f;
            if (Vector3.Distance(transform.position, point) > radius * (decoy ? 1f : hearingScale * ears) * attenuation) return;
            if (decoy && GameSession.Instance.IgnoreCan(point, out int repeatCount))
            {
                DecisionReason = "Distractor policy: ignored repeat can #" + repeatCount;
                return;
            }
            if (!decoy && hearingError > 0)
            {
                Vector2 jitter = Random.insideUnitCircle * hearingError;
                point += new Vector3(jitter.x, 0, jitter.y);
            }
            Remember(point, Time.time, source); Suspicion = Mathf.Max(hearingSuspicion, Suspicion); SetMode(Mode.Investigate, Time.time);
        }
        public void NoticeHidingEntry(HidingSpot spot)
        {
            witnessedSpot=spot;Remember(spot.Approach,Time.time,"Saw hiding entry");Suspicion=Mathf.Max(.55f,Suspicion);SetMode(Mode.Investigate,Time.time);
        }
        public void NotifyHidingHit(float now)
        {
            attackCooldownUntil = now + AttackCooldown;
            SetMode(Mode.Retreat, now);
        }

        private bool CheckHiding()
        {
            if(witnessedSpot!=null)
            {
                if(TryInspect(witnessedSpot))return true;
                if(witnessedSpot.Occupant==null)witnessedSpot=null;
            }
            GameSession game = GameSession.Instance;
            bool extraHiding = game != null && (game.ActiveDifficulty.ChecksNearbyHiding || TelemetryLog.CurrentPolicy.BoostHidingChecks);
            float checkDist = Behaviour == MonsterKind.Crawler ? 3.1f : extraHiding ? 2.4f : 1.1f;
            // Investigate evidence near a hiding spot; casual patrols do not reveal occupants.
            foreach(HidingSpot spot in FindObjectsByType<HidingSpot>(FindObjectsSortMode.None))
                if(HasMemory && Vector3.Distance(spot.Approach,LastKnownPosition)<checkDist && TryInspect(spot))return true;
            checkingSpot=null;
            return false;
        }
        private bool TryInspect(HidingSpot spot)
        {
            if(spot.Occupant==null || Vector3.Distance(transform.position,spot.Approach)>1.15f)return false;
            if(checkingSpot!=spot){checkingSpot=spot;checkSince=Time.time;GameSession.Instance.Notify("Guard is checking the hiding spot.");}
            Agent.isStopped=true;acting?.Set("LookAround");Face(spot.anchor.position,Time.deltaTime);
            if(Time.time-checkSince>=.8f)spot.Inspect(this);
            return true;
        }
        private void ReceiveAlert(GuardBrain sender, Vector3 point, float timestamp)
        {
            if (sender == this || State == Mode.Chase || Committed || CanSeePlayer || Time.time - timestamp > searchDuration ||
                (HasMemory && LastEvidenceTime > timestamp)) return;
            if (Vector3.Distance(sender.transform.position, transform.position) > alertRadius) return;
            Remember(point, timestamp, "Shared alert");
            Suspicion = Mathf.Max(.3f, Suspicion);
            assistingSearch = true;
            SetMode(Mode.Search, Time.time);
        }
        private int SearchSector()
        {
            GuardBrain[] guards = GameSession.Instance.guards;
            int index = System.Array.IndexOf(guards, this);
            return Mathf.Max(0, index);
        }
        private void Remember(Vector3 point, float now, string source)
        {
            assistingSearch = false;
            HasMemory = true; LastKnownPosition = point; LastEvidenceTime = now; MemorySource = source;
            if (source == "Vision") LastSeenTime = now;
        }
        private void SetMode(Mode mode, float now)
        {
            State = mode; stateSince = now; dwellUntil = 0; searchSince = -1; Agent.isStopped = false;
            checkingSpot = null;
            Idling = false; peekIndex = -1;
            Agent.speed = mode == Mode.Chase ? chaseSpeed : mode == Mode.Flee ? chaseSpeed * 1.15f : mode == Mode.Patrol ? 1.15f : 1.65f;
            if (mode == Mode.Chase)
            {
                if (Behaviour == MonsterKind.Glutton) Agent.speed *= .86f;
                hunter?.OnChase(now);
            }
            if (mode == Mode.Attack)
            {
                attackWindupUntil = now + Windup;
                Agent.isStopped = true;
                DecisionReason = Kind == MonsterKind.Glutton ? "Heavy lunge (0.72s)" : "Attack telegraph (0.45s)";
                return;
            }
            if (mode == Mode.Flee || mode == Mode.Retreat)
            {
                if (mode == Mode.Flee) fleeUntil = now + 4f;
                Vector3 away = FurthestSafePoint();
                Go(away);
                UpdateTravelBudget();
                DecisionReason = mode == Mode.Flee ? "Fleeing flashlight beam" : "Retreating after attack";
                return;
            }
            if (mode == Mode.Patrol || mode == Mode.Return)
            {
                if (mode == Mode.Return)
                {
                    float best = float.PositiveInfinity;
                    for (int i = 0; i < patrol.Length; i++)
                    {
                        float distance = (patrol[i].position - transform.position).sqrMagnitude;
                        if (distance < best) { best = distance; waypoint = i; }
                    }
                    DecisionReason = "Returning to patrol";
                }
                else DecisionReason = "Patrol";
                Go(patrol[waypoint].position);
            }
            else
            {
                if (hunter != null) { NextHunt(now); return; }
                searchPoint = 0;
                Vector3 point = LastKnownPosition;
                if (mode == Mode.Search && assistingSearch) point += SearchOffset(SearchSector());
                if (!Go(point)) Go(LastKnownPosition);
                UpdateTravelBudget();
                if (mode == Mode.Investigate) DecisionReason = "Investigating " + MemorySource;
                else if (mode == Mode.Search) DecisionReason = "Searching last known area";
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
            if (now - LastEvidenceTime > HunterContract.MemoryHorizon) { SetMode(Mode.Return, now); return; }
            if (!Reached())
            {
                if (now - stateSince > travelBudget) NextHunt(now);
                return;
            }
            if (witnessedSpot != null)
            {
                if (TryInspect(witnessedSpot)) return;
                if (witnessedSpot.Occupant == null) witnessedSpot = null;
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
            if (!hunter.Decide(now, out Vector3 point)) { SetMode(Mode.Return, now); return; }
            if (!Go(point)) Go(LastKnownPosition);
            UpdateTravelBudget();
        }
        private void BeginDwell(float now)
        {
            float rest = Behaviour == MonsterKind.Warden ? .35f : 1f;
            Idling = peekIndex < 0 && idleMax > 0 && Random.value < idleChance * rest;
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

        private bool IsIlluminatedByFlashlight(GameSession game, PlayerMotor player)
        {
            if (game == null || player == null || player.IsHidden) return false;
            HorrorDirector director = game.GetComponent<HorrorDirector>();
            if (director == null || director.Flashlight == null || !director.Flashlight.enabled) return false;
            Vector3 lightPos = director.Flashlight.transform.position;
            Vector3 lightDir = director.Flashlight.transform.forward;
            Vector3 targetPos = transform.position + Vector3.up * eyeHeight;
            Vector3 toGuard = targetPos - lightPos;
            float dist = toGuard.magnitude;
            if (dist > 14f || dist < .1f) return false;
            if (Vector3.Angle(lightDir, toGuard) > 32f) return false;
            return !Physics.Linecast(lightPos, targetPos, 1 << 8, QueryTriggerInteraction.Ignore);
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

            HidingSpot nearSpot = null;
            float bestSpotDist = 10f;
            foreach (HidingSpot s in FindObjectsByType<HidingSpot>(FindObjectsSortMode.None))
            {
                if (s == null || !s.isActiveAndEnabled) continue;
                float d = Vector3.Distance(s.Approach, LastKnownPosition);
                if (d < bestSpotDist) { bestSpotDist = d; nearSpot = s; }
            }

            Vector3 exitPoint = game.Expedition != null && game.Expedition.Layout != null
                ? game.Expedition.Layout.Exit
                : (FindFirstObjectByType<ExtractionZone>() != null ? FindFirstObjectByType<ExtractionZone>().transform.position : LastKnownPosition);

            bool canAmbush = !teammateAmbushing && ((profile != null && profile.AmbushUnclaimedLoot) ||
                (policy.Active && policy.BoostAmbushChase));
            Vector3 ambushPoint = default;
            bool hasLoot = canAmbush && game.TryAmbushPoint(transform.position, out ambushPoint);
            var ctx = new TacticalContext
            {
                DistanceToLastKnown = Vector3.Distance(transform.position, LastKnownPosition),
                MemoryAge = now - LastEvidenceTime,
                Suspicion = Suspicion,
                HasMemory = HasMemory,
                HasHidingSpotNearEvidence = nearSpot != null,
                HidingSpotDistance = bestSpotDist,
                HasUnclaimedTarget = hasLoot,
                TeammateChasing = teammateChasing,
                TeammateIntercepting = teammateIntercepting,
                TeammateAmbushing = teammateAmbushing,
                DifficultyD = profile != null ? profile.D : .5f,
                ChecksNearbyHiding = (profile != null && profile.ChecksNearbyHiding) || (policy.Active && policy.BoostHidingChecks),
                InterceptorEnabled = (profile != null && profile.InterceptorRole) || (policy.Active && policy.BoostExitIntercept) || pressureHunter,
                AmbushEnabled = canAmbush,
                Policy = policy
            };

            LastUtility = MonsterTactics.Evaluate(ctx);
            Role = LastUtility.Role;
            DecisionReason = LastUtility.Reason;

            switch (LastUtility.Chosen)
            {
                case UtilityAction.CheckHidingSpot when nearSpot != null:
                    tacticalSpot = nearSpot;
                    State = Mode.CheckHidingSpot;
                    stateSince = now;
                    Agent.isStopped = false;
                    Agent.speed = 1.65f;
                    Go(nearSpot.Approach);
                    UpdateTravelBudget();
                    break;
                case UtilityAction.Intercept:
                    State = Mode.Intercept;
                    stateSince = now;
                    Agent.isStopped = false;
                    Agent.speed = 1.85f;
                    Go(Vector3.Lerp(LastKnownPosition, exitPoint, .60f));
                    UpdateTravelBudget();
                    break;
                case UtilityAction.Ambush when hasLoot:
                    State = Mode.Ambush;
                    stateSince = now;
                    Agent.isStopped = false;
                    Agent.speed = 1.65f;
                    Go(ambushPoint);
                    UpdateTravelBudget();
                    break;
                case UtilityAction.Return:
                    SetMode(Mode.Return, now);
                    break;
                default:
                    if (State != Mode.Search) SetMode(Mode.Search, now);
                    break;
            }
        }
        private static Vector3 SearchOffset(int index)
        {
            Vector3[] offsets = { Vector3.right, Vector3.forward, Vector3.left, Vector3.back };
            return offsets[index % 4] * 1.7f;
        }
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
