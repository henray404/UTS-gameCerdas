using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using SneakHouse;
using SneakHouse.Pcg;

// Pure C# simulation of the Hunter *decision layer* against ThiefPolicy on Endless room graphs (ModularGrid).
// Not the Unity game: no NavMesh, no animation, rooms are nodes, one second per tick. It answers one question
// on identical, held-out layouts: does a learned action choice beat "always GoLastKnown"?
// Everything the hunter observes goes through HunterContract (same 48-state / 28-float contract as the game);
// the situation is built only from the hunter's memory, never from the thief's live room.
public static class HunterSim
{
    public const float CellMetres = 6f, TickSeconds = 1f, MaxSeconds = 180f;
    public const int TargetCount = 3;
    // Calibration (rooms per second, per-tick sight / strike probabilities). Picked by a sweep on held-out houses
    // 100000..100039 so GoLastKnown catches ~70% (neither side wins every episode); see ml/results/sim/hunter_sim_summary.md.
    public static float ChaseSpeed = .45f, CatchSeconds = 1f, ThiefRun = .55f, LookSeconds = 2f;
    public static double StrikeChance = .12;
    public static float ThreatMemory = 3f;
    public static double SightNew1 = .4, SightKeep1 = .6, SightNew2 = .16, SightKeep2 = .3;

    public sealed class House
    {
        public int N;
        public int[] X, Z;
        public List<int>[] Adj;
        public bool[] Hiding;
        public int[] Targets;
        public int[,] Dist, Next;
        public List<int>[] Sight1, Sight2; // rooms visible through 1 or 2 aligned doorways
        public int Exit;

        public static House Build(int seed, int rooms)
        {
            GridCell[] cells = ModularGrid.Generate(seed, rooms);
            var h = new House { N = cells.Length, X = new int[cells.Length], Z = new int[cells.Length] };
            var index = new Dictionary<long, int>();
            for (int i = 0; i < h.N; i++) { h.X[i] = cells[i].X; h.Z[i] = cells[i].Z; index[Key(cells[i].X, cells[i].Z)] = i; }
            int[] dx = { 0, 1, 0, -1 }, dz = { 1, 0, -1, 0 };
            h.Adj = new List<int>[h.N]; h.Sight1 = new List<int>[h.N]; h.Sight2 = new List<int>[h.N];
            for (int i = 0; i < h.N; i++) { h.Adj[i] = new List<int>(); h.Sight1[i] = new List<int>(); h.Sight2[i] = new List<int>(); }
            for (int i = 0; i < h.N; i++)
                for (int d = 0; d < 4; d++)
                {
                    if ((cells[i].Openings & (1 << d)) == 0) continue;
                    int j;
                    if (!index.TryGetValue(Key(cells[i].X + dx[d], cells[i].Z + dz[d]), out j)) continue;
                    if (!h.Adj[i].Contains(j)) h.Adj[i].Add(j);
                    if (!h.Adj[j].Contains(i)) h.Adj[j].Add(i);
                    h.Sight1[i].Add(j);
                    int k;
                    if ((cells[j].Openings & (1 << d)) != 0 && index.TryGetValue(Key(cells[j].X + dx[d], cells[j].Z + dz[d]), out k))
                        h.Sight2[i].Add(k);
                }
            h.Dist = new int[h.N, h.N]; h.Next = new int[h.N, h.N];
            for (int s = 0; s < h.N; s++)
                for (int t = 0; t < h.N; t++) { h.Dist[s, t] = int.MaxValue; h.Next[s, t] = -1; }
            for (int s = 0; s < h.N; s++)
            {
                // BFS from s; Next[t, s] = first hop from t towards s.
                var q = new Queue<int>(); q.Enqueue(s); h.Dist[s, s] = 0; h.Next[s, s] = s;
                while (q.Count > 0)
                {
                    int u = q.Dequeue();
                    foreach (int v in h.Adj[u])
                        if (h.Dist[s, v] == int.MaxValue) { h.Dist[s, v] = h.Dist[s, u] + 1; h.Next[v, s] = u; q.Enqueue(v); }
                }
            }
            var rng = new Random(seed ^ 0x5EED);
            h.Hiding = new bool[h.N];
            int hides = 0;
            for (int i = 1; i < h.N; i++) if (rng.NextDouble() < .45) { h.Hiding[i] = true; hides++; }
            for (int i = h.N - 1; hides < 2 && i > 0; i--) if (!h.Hiding[i]) { h.Hiding[i] = true; hides++; }
            var far = new List<int>();
            for (int i = 1; i < h.N; i++) if (h.Dist[0, i] >= 2) far.Add(i);
            if (far.Count < TargetCount) for (int i = 1; i < h.N; i++) if (!far.Contains(i)) far.Add(i);
            h.Targets = new int[TargetCount];
            for (int t = 0; t < TargetCount; t++) { int pick = rng.Next(far.Count); h.Targets[t] = far[pick]; far.RemoveAt(pick); }
            h.Exit = 0;
            return h;
        }

        private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        public bool Connected(int a, int b) => Dist[a, b] != int.MaxValue;
        public int Step(int from, int to) => from == to ? to : Next[from, to];
    }

    // Hunter policies: situation + mask -> action.
    public delegate HunterAction Policy(in HunterSituation s, bool[] allowed, Random rng);

    public sealed class Result
    {
        public bool Caught, Escaped, TimedOut;
        public float Time;
        public int Decisions, EmptyChecks, DryArrivals, FoundHidden;
        public int[] Actions = new int[HunterContract.ActionCount];
        public bool MaskViolated;
        public long DecisionTicks;
    }

    private enum GuardMode { Patrol, Chase, Hunt, Search }

    // One episode. policy == null runs the FSM baseline (go to memory, search 8 s, return to patrol).
    public static Result Episode(House h, Policy policy, ThiefStyle style, int seed, QLearningHunter learner = null,
        float epsilon = 0f)
    {
        var rng = new Random(seed);
        var thiefRng = new Random(seed ^ 0x7417);
        var res = new Result();
        // Thief state.
        int tRoom = h.Exit, tTo = h.Exit; float tProg = 0f; bool hidden = false; int cans = 2;
        var collected = new bool[TargetCount];
        float sinceSeen = 99f, lastGuardSeenAt = -99f; int lastGuardRoom = -1;
        float sinceThreat = 99f, waited = 0f; bool prefersHiding = false, wantsCan = false, wantsWait = false, wasSpotted = false, wasOnRoute = false;
        int lastThiefMoveDirX = 0, lastThiefMoveDirZ = 0;
        // Guard state: spawns in the room farthest from the exit.
        int gRoom = 0;
        for (int i = 0; i < h.N; i++) if (h.Dist[h.Exit, i] > h.Dist[h.Exit, gRoom]) gRoom = i;
        int gTo = gRoom, gDest = gRoom; float gProg = 0f;
        GuardMode mode = GuardMode.Patrol;
        int memRoom = -1; float memTime = -100f; MemoryKind memKind = MemoryKind.Sound; float velX = 0, velZ = 0;
        float lookUntil = -1f, searchUntil = 0f, lastGiveUp = -100f, lastReacquire = -100f, sameRoomTicks = 0f;
        bool hasPrev = false; HunterAction prev = HunterAction.GoLastKnown, pending = HunterAction.GoLastKnown;
        int pendingState = 0; bool hasPending = false; float pendingReward = 0f;
        bool checking = false; int checkRoom = -1, sweep = 0;
        var allowed = new bool[HunterContract.ActionCount];
        var sw = new Stopwatch();

        for (float t = 0f; t < MaxSeconds; t += TickSeconds)
        {
            // ---------- Perception ----------
            bool sees = false;
            if (!hidden)
            {
                if (tRoom == gRoom) sees = true;
                else if (h.Sight1[gRoom].Contains(tRoom)) sees = rng.NextDouble() < (wasSpotted ? SightKeep1 : SightNew1);
                else if (h.Sight2[gRoom].Contains(tRoom)) sees = rng.NextDouble() < (wasSpotted ? SightKeep2 : SightNew2);
            }
            bool heard = false;
            if (sees)
            {
                if (mode != GuardMode.Chase && hasPending && now(t) - lastReacquire >= HunterContract.ReacquireCooldown)
                { pendingReward += HunterContract.ReacquireReward; lastReacquire = t; }
                memRoom = tRoom; memTime = t; memKind = MemoryKind.Vision;
                velX = lastThiefMoveDirX * 3f; velZ = lastThiefMoveDirZ * 3f;
                mode = GuardMode.Chase; checking = false;
            }
            sinceThreat = sees || mode == GuardMode.Chase ? 0f : sinceThreat + TickSeconds;
            sinceSeen = sees ? 0f : sinceSeen + TickSeconds;

            // ---------- Catch ----------
            if (sees && tRoom == gRoom && mode == GuardMode.Chase)
            {
                sameRoomTicks += TickSeconds;
                // Wind-up of CatchSeconds, then each second in reach the strike lands with StrikeChance.
                if (sameRoomTicks >= CatchSeconds && rng.NextDouble() < StrikeChance) { res.Caught = true; res.Time = t; break; }
            }
            else sameRoomTicks = 0f;

            // ---------- Thief decision ----------
            // ThiefBot: Spotted = a guard sees or is chasing; the bot keeps running ThreatMemory s after losing sight.
            bool spotted = sees || sinceSeen < ThreatMemory;
            if (spotted && !wasSpotted) { prefersHiding = thiefRng.NextDouble() < style.HideChance; wantsCan = thiefRng.NextDouble() < style.CanChance; }
            bool guardVisible = !hidden && (gRoom == tRoom || h.Sight1[tRoom].Contains(gRoom) || h.Sight2[tRoom].Contains(gRoom));
            float nearest = guardVisible ? h.Dist[tRoom, gRoom] * CellMetres : float.PositiveInfinity;
            int goalRoom = NextTargetRoom(h, tRoom, collected);
            bool targetsLeft = goalRoom >= 0;
            int routeTo = targetsLeft ? goalRoom : h.Exit;
            if (guardVisible) { lastGuardRoom = gRoom; lastGuardSeenAt = t; }
            bool onRoute = lastGuardRoom >= 0 && t - lastGuardSeenAt < 5f && style.Caution > 0f && !spotted &&
                h.Dist[lastGuardRoom, h.Step(tRoom, routeTo)] <= 1;
            if (onRoute && !wasOnRoute) { wantsWait = thiefRng.NextDouble() < style.Caution; waited = 0f; }
            wasOnRoute = onRoute;
            int hideRoom = NearestHiding(h, tRoom);
            var sense = new ThiefSense
            {
                Hidden = hidden, Spotted = spotted, NearestGuard = nearest, SinceThreat = sinceThreat,
                TargetsLeft = targetsLeft, HidingNearby = hideRoom >= 0 && h.Dist[tRoom, hideRoom] <= 1, Cans = cans,
                PrefersHiding = prefersHiding, WantsCan = wantsCan, ThreatOnRoute = onRoute, WantsWait = wantsWait, WaitedSeconds = waited
            };
            wasSpotted = spotted;
            ThiefIntent intent = ThiefPolicy.Decide(sense, style);
            float tSpeed = intent.Run ? ThiefRun : intent.Sneak ? .2f : .33f;
            bool moved = false;
            int roomBefore = tRoom;
            if (intent.DropCan && cans > 0)
            {
                cans--; wantsCan = false;
                int decoy = h.Adj[tRoom].Count > 0 ? h.Adj[tRoom][thiefRng.Next(h.Adj[tRoom].Count)] : tRoom;
                if (h.Dist[decoy, gRoom] <= 2 && !sees) { memRoom = decoy; memTime = t; memKind = MemoryKind.Sound; velX = velZ = 0; heard = true; }
            }
            switch (intent.Goal)
            {
                case ThiefGoal.StayHidden: break;
                case ThiefGoal.LeaveHiding: hidden = false; break;
                case ThiefGoal.Wait: waited += TickSeconds; break;
                case ThiefGoal.Hide:
                    if (hideRoom == tRoom && tProg == 0f)
                    {
                        hidden = true;
                        if (sees) { memRoom = tRoom; memTime = t; memKind = MemoryKind.HidingEntry; }
                    }
                    else moved = Move(h, ref tRoom, ref tTo, ref tProg, hideRoom >= 0 ? hideRoom : tRoom, tSpeed);
                    break;
                case ThiefGoal.Flee:
                    moved = Move(h, ref tRoom, ref tTo, ref tProg, FleeRoom(h, tRoom, gRoom), tSpeed);
                    break;
                default:
                    moved = Move(h, ref tRoom, ref tTo, ref tProg, routeTo, tSpeed);
                    break;
            }
            if (tRoom != roomBefore)
            {
                lastThiefMoveDirX = Math.Sign(h.X[tRoom] - h.X[roomBefore]);
                lastThiefMoveDirZ = Math.Sign(h.Z[tRoom] - h.Z[roomBefore]);
            }
            for (int k = 0; k < TargetCount; k++) if (!collected[k] && h.Targets[k] == tRoom && tProg == 0f) collected[k] = true;
            if (goalRoom < 0 && tRoom == h.Exit && !hidden) { res.Escaped = true; res.Time = t; break; }
            // Footsteps: running carries 2 rooms, walking 1, sneaking none.
            if (moved && !sees && !hidden)
            {
                int range = intent.Run ? 2 : intent.Sneak ? -1 : 1;
                if (h.Dist[tRoom, gRoom] <= range && rng.NextDouble() < (intent.Run ? .6 : .3))
                { memRoom = tRoom; memTime = t; memKind = MemoryKind.Sound; velX = velZ = 0; heard = true; }
            }

            if (Trace != null) Trace.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "t={0} thief r{1}->{2} p{3:0.00} hid={4} goal={5} got={6} | guard r{7}->{8} dest {9} {10} sees={11} heard={12} mem r{13}",
                t, tRoom, tTo, tProg, hidden, intent.Goal, Count(collected), gRoom, gTo, gDest, mode, sees, heard, memRoom));
            // ---------- Guard decision ----------
            bool lostSight = mode == GuardMode.Chase && !sees;
            // On arrival without new evidence the hunter looks around for LookSeconds before choosing again
            // (GuardBrain pauses at a reached point; this keeps decisions/episode in the game's range).
            bool arrived = mode == GuardMode.Hunt && gRoom == gDest && gProg == 0f;
            if (arrived && lookUntil < 0f) lookUntil = t + LookSeconds;
            if (!arrived) lookUntil = -1f;
            bool needDecision = lostSight || (heard && mode != GuardMode.Chase) || (arrived && t >= lookUntil);
            if (needDecision) lookUntil = -1f;
            if (mode == GuardMode.Hunt && t - memTime > 15f && !needDecision) mode = GuardMode.Patrol;
            if (policy == null)
            {
                if (lostSight || (heard && mode != GuardMode.Chase)) { mode = GuardMode.Hunt; gDest = memRoom; searchUntil = -1f; }
                if (mode == GuardMode.Hunt && gRoom == gDest && gProg == 0f)
                {
                    if (searchUntil < 0f) searchUntil = t + 8f;
                    if (t >= searchUntil) mode = GuardMode.Patrol;
                    else if (h.Adj[gRoom].Count > 0) gDest = h.Adj[gRoom][rng.Next(h.Adj[gRoom].Count)];
                }
            }
            else if (needDecision && memRoom >= 0)
            {
                if (checking && gRoom == checkRoom)
                {
                    checking = false;
                    if (hidden && tRoom == checkRoom)
                    {
                        hidden = false; res.FoundHidden++; pendingReward += HunterContract.FoundHiddenReward;
                        memRoom = tRoom; memTime = t; memKind = MemoryKind.Vision; mode = GuardMode.Chase;
                        goto Move;
                    }
                    res.EmptyChecks++; pendingReward += HunterContract.EmptyHidingCheckReward;
                }
                else if (mode == GuardMode.Hunt && !heard) res.DryArrivals++;
                HunterSituation s = Situation(h, gRoom, memRoom, t - memTime, memKind, velX, velZ, collected, hasPrev, prev,
                    mode == GuardMode.Chase || heard);
                sw.Start();
                int state = HunterContract.StateIndex(s);
                for (int a = 0; a < allowed.Length; a++) allowed[a] = HunterContract.IsAllowed(s, (HunterAction)a);
                if (t - lastGiveUp < 5f) allowed[(int)HunterAction.GiveUp] = false;
                if (learner != null && hasPending) learner.Update(pendingState, pending, pendingReward, state, allowed, false);
                HunterAction action = learner != null ? learner.Choose(state, allowed, epsilon, rng) : policy(s, allowed, rng);
                sw.Stop();
                if (!allowed[(int)action]) res.MaskViolated = true;
                res.Decisions++; res.Actions[(int)action]++;
                hasPending = true; pending = action; pendingState = state; pendingReward = HunterContract.StepReward;
                hasPrev = true; prev = action;
                mode = GuardMode.Hunt;
                switch (action)
                {
                    case HunterAction.GoLastKnown: gDest = memRoom; break;
                    case HunterAction.SweepSector:
                        gDest = h.Adj[memRoom].Count > 0 ? h.Adj[memRoom][sweep++ % h.Adj[memRoom].Count] : memRoom; break;
                    case HunterAction.InterceptExit: gDest = InterceptRoom(h, memRoom); break;
                    case HunterAction.AmbushTarget: gDest = AmbushRoom(h, gRoom, collected); break;
                    case HunterAction.CheckHidingSpot: checkRoom = NearestHiding(h, memRoom); checking = true; gDest = checkRoom; break;
                    default: mode = GuardMode.Patrol; lastGiveUp = t; break;
                }
            }
            Move:
            if (mode == GuardMode.Chase) gDest = sees ? tRoom : memRoom;
            if (mode == GuardMode.Patrol && gRoom == gDest && gProg == 0f) gDest = rng.Next(h.N);
            float gSpeed = mode == GuardMode.Chase ? ChaseSpeed : mode == GuardMode.Hunt ? .4f : .3f;
            Move(h, ref gRoom, ref gTo, ref gProg, gDest, gSpeed);
        }
        if (!res.Caught && !res.Escaped) { res.TimedOut = true; res.Time = MaxSeconds; }
        if (learner != null && hasPending)
        {
            if (HunterContract.IsTerminal(res.TimedOut))
                learner.Update(pendingState, pending, pendingReward + HunterContract.TerminalReward(res.Caught, res.Escaped), 0,
                    new bool[HunterContract.ActionCount], true);
            else learner.Update(pendingState, pending, pendingReward, pendingState, allowed, false);
        }
        res.DecisionTicks = sw.ElapsedTicks;
        return res;
    }

    private static float now(float t) => t;
    public static StringBuilder Trace;
    private static int Count(bool[] c) { int n = 0; foreach (bool b in c) if (b) n++; return n; }

    // Built only from the hunter's memory and static map knowledge (HunterDecision.Situation equivalent).
    public static HunterSituation Situation(House h, int guardRoom, int memRoom, float memAge, MemoryKind kind,
        float velX, float velZ, bool[] collected, bool hasPrev, HunterAction prev, bool fresh)
    {
        var s = new HunterSituation
        {
            ToLastKnownX = (h.X[memRoom] - h.X[guardRoom]) * CellMetres,
            ToLastKnownZ = (h.Z[memRoom] - h.Z[guardRoom]) * CellMetres,
            MemoryAge = memAge, Memory = kind, Suspicion = fresh ? 1f : .6f,
            LastKnownToExitX = (h.X[h.Exit] - h.X[memRoom]) * CellMetres,
            LastKnownToExitZ = (h.Z[h.Exit] - h.Z[memRoom]) * CellMetres,
            HasPrevious = hasPrev, Previous = prev
        };
        if (kind == MemoryKind.Vision) { s.LastSeenVelocityX = velX; s.LastSeenVelocityZ = velZ; }
        int got = 0;
        foreach (bool c in collected) if (c) got++;
        s.CollectedRatio = got / (float)collected.Length;
        int amb = AmbushRoom(h, guardRoom, collected);
        s.HasTarget = amb >= 0 && got < collected.Length;
        if (s.HasTarget) { s.ToTargetX = (h.X[amb] - h.X[guardRoom]) * CellMetres; s.ToTargetZ = (h.Z[amb] - h.Z[guardRoom]) * CellMetres; }
        int hide = NearestHiding(h, memRoom);
        s.HasHidingSpot = hide >= 0 && h.Dist[memRoom, hide] * CellMetres < HunterContract.HidingScale;
        if (s.HasHidingSpot) { s.LastKnownToHidingX = (h.X[hide] - h.X[memRoom]) * CellMetres; s.LastKnownToHidingZ = (h.Z[hide] - h.Z[memRoom]) * CellMetres; }
        return s;
    }

    private static bool Move(House h, ref int room, ref int to, ref float prog, int dest, float speed)
    {
        if (dest < 0 || (room == dest && prog == 0f)) return false;
        if (prog == 0f) to = h.Step(room, dest);
        if (to < 0) return false;
        prog += speed;
        if (prog >= 1f) { room = to; prog = 0f; }
        return true;
    }

    private static int NextTargetRoom(House h, int from, bool[] collected)
    {
        int best = -1;
        for (int k = 0; k < collected.Length; k++)
            if (!collected[k] && (best < 0 || h.Dist[from, h.Targets[k]] < h.Dist[from, best])) best = h.Targets[k];
        return best;
    }

    private static int AmbushRoom(House h, int from, bool[] collected) => NextTargetRoom(h, from, collected);

    public static int NearestHiding(House h, int from)
    {
        int best = -1;
        for (int i = 0; i < h.N; i++) if (h.Hiding[i] && (best < 0 || h.Dist[from, i] < h.Dist[from, best])) best = i;
        return best;
    }

    private static int FleeRoom(House h, int from, int guard)
    {
        int best = from;
        foreach (int v in h.Adj[from]) if (h.Dist[v, guard] > h.Dist[best, guard]) best = v;
        return best;
    }

    private static int InterceptRoom(House h, int from)
    {
        int d = h.Dist[from, h.Exit], steps = (int)Math.Round(d * .6f), room = from;
        for (int i = 0; i < steps; i++) room = h.Step(room, h.Exit);
        return room;
    }

    // ---------------- Policies ----------------
    public static HunterAction GoLastKnown(in HunterSituation s, bool[] allowed, Random rng) => HunterAction.GoLastKnown;

    public static HunterAction RandomAllowed(in HunterSituation s, bool[] allowed, Random rng)
    {
        int count = 0;
        foreach (bool ok in allowed) if (ok) count++;
        int pick = rng.Next(Math.Max(1, count));
        for (int a = 0; a < allowed.Length; a++) if (allowed[a] && pick-- == 0) return (HunterAction)a;
        return HunterAction.GoLastKnown;
    }

    public static Policy Greedy(QLearningHunter table) =>
        (in HunterSituation s, bool[] allowed, Random rng) => table.Best(HunterContract.StateIndex(s), allowed);

    // ---------------- Experiments ----------------
    public static int Rooms(int layoutSeed) => 12 + 2 * (Math.Abs(layoutSeed) % 3); // Day 1, 3, 5 sizes

    public static ThiefStyle TrainStyle(Random r) => ThiefStyle.ForSkill((float)(.1 + .8 * r.NextDouble()), r);

    public static QLearningHunter Train(int trainSeed, int episodes, int layoutBase, int layoutCount, int epsDecay)
    {
        var q = new QLearningHunter { EpsilonDecayEpisodes = epsDecay };
        var r = new Random(trainSeed);
        var houses = new House[layoutCount];
        for (int i = 0; i < layoutCount; i++) houses[i] = House.Build(layoutBase + i, Rooms(layoutBase + i));
        for (int e = 0; e < episodes; e++)
        {
            House h = houses[r.Next(layoutCount)];
            Episode(h, (in HunterSituation s, bool[] a, Random g) => HunterAction.GoLastKnown, TrainStyle(r), r.Next(), q, q.Epsilon);
            q.Episodes++;
        }
        return q;
    }

    public sealed class Eval
    {
        public string Name;
        public int N, Caught, Escaped, TimedOut, Decisions, EmptyChecks, DryArrivals;
        public double CatchTimeSum;
        public long DecisionTicks;
        public int[] Actions = new int[HunterContract.ActionCount];
        public bool MaskViolated;
        public double Rate => N > 0 ? (double)Caught / N : 0;
    }

    public static Eval Evaluate(string name, Policy policy, House[] houses, int episodesPerHouse, float thiefSkill, int evalSeed)
    {
        var e = new Eval { Name = name };
        for (int i = 0; i < houses.Length; i++)
            for (int k = 0; k < episodesPerHouse; k++)
            {
                int seed = unchecked(evalSeed * 1000003 + i * 9176 + k * 131);
                var styleRng = new Random(seed ^ 0x51);
                ThiefStyle style = thiefSkill < 0 ? ThiefStyle.Random(styleRng) : ThiefStyle.ForSkill(thiefSkill, styleRng);
                Result r = Episode(houses[i], policy, style, seed);
                e.N++;
                if (r.Caught) { e.Caught++; e.CatchTimeSum += r.Time; }
                if (r.Escaped) e.Escaped++;
                if (r.TimedOut) e.TimedOut++;
                e.Decisions += r.Decisions; e.EmptyChecks += r.EmptyChecks; e.DryArrivals += r.DryArrivals;
                e.DecisionTicks += r.DecisionTicks; e.MaskViolated |= r.MaskViolated;
                for (int a = 0; a < e.Actions.Length; a++) e.Actions[a] += r.Actions[a];
            }
        return e;
    }

    public static void Wilson(int k, int n, out double lo, out double hi)
    {
        double z = 1.96, p = n > 0 ? (double)k / n : 0, d = 1 + z * z / n;
        double c = (p + z * z / (2 * n)) / d, w = z * Math.Sqrt(p * (1 - p) / n + z * z / (4.0 * n * n)) / d;
        lo = c - w; hi = c + w;
    }

    // Two-sided two-proportion z test p-value.
    public static double TwoProportionP(int k1, int n1, int k2, int n2)
    {
        double p = (double)(k1 + k2) / (n1 + n2), se = Math.Sqrt(p * (1 - p) * (1.0 / n1 + 1.0 / n2));
        if (se <= 0) return 1;
        double z = Math.Abs((double)k1 / n1 - (double)k2 / n2) / se;
        return Erfc(z / Math.Sqrt(2));
    }

    private static double Erfc(double x)
    {
        double t = 1 / (1 + .5 * x);
        double y = t * Math.Exp(-x * x - 1.26551223 + t * (1.00002368 + t * (.37409196 + t * (.09678418 + t * (-.18628806 +
            t * (.27886807 + t * (-1.13520398 + t * (1.48851587 + t * (-.82215223 + t * .17087277)))))))));
        return y;
    }

    public static string Row(Eval e, Eval reference)
    {
        double lo, hi; Wilson(e.Caught, e.N, out lo, out hi);
        string vs = reference == null || reference == e ? "–" : string.Format(CultureInfo.InvariantCulture, "{0:+0.0;-0.0} pts, p={1:0.000}",
            100 * (e.Rate - reference.Rate), TwoProportionP(e.Caught, e.N, reference.Caught, reference.N));
        var mix = new StringBuilder();
        int total = 0; foreach (int a in e.Actions) total += a;
        for (int a = 0; a < e.Actions.Length; a++)
            mix.Append(a == 0 ? "" : " ").Append(total > 0 ? (100.0 * e.Actions[a] / total).ToString("0", CultureInfo.InvariantCulture) : "-");
        double us = e.Decisions > 0 ? e.DecisionTicks * 1e6 / Stopwatch.Frequency / e.Decisions : 0;
        return string.Format(CultureInfo.InvariantCulture,
            "| {0} | {1}/{2} | {3:0.0}% [{4:0.0}, {5:0.0}] | {6} | {7:0.0} | {8:0.0}% | {9:0.00} | {10:0.00} | {11:0.00} | {12} | {13:0.0} |",
            e.Name, e.Caught, e.N, 100 * e.Rate, 100 * lo, 100 * hi, vs, e.Caught > 0 ? e.CatchTimeSum / e.Caught : 0,
            100.0 * e.TimedOut / Math.Max(1, e.N), (double)e.Decisions / Math.Max(1, e.N), (double)e.EmptyChecks / Math.Max(1, e.N),
            (double)e.DryArrivals / Math.Max(1, e.N), mix, us);
    }

    public const string Header =
        "| policy | caught/episodes | catch rate [95% Wilson] | vs GoLastKnown | mean catch time s | timeouts | decisions/ep | empty hide checks/ep | dry arrivals/ep | action mix % (GoLast Sweep Intcp Ambush Check GiveUp) | us/decision |\n" +
        "|---|---:|---|---|---:|---:|---:|---:|---:|---|---:|";

    // Full experiment (ml/sim/run-hunter-sim.sh).
    public static void Report(string dir, string shippedTablePath, int trainSeeds, int trainEpisodes, int heldOut, int perHouse)
    {
        Directory.CreateDirectory(dir);
        var sb = new StringBuilder();
        var houses = new House[heldOut];
        for (int i = 0; i < heldOut; i++) houses[i] = House.Build(100000 + i, Rooms(100000 + i));
        QLearningHunter shipped = null;
        if (shippedTablePath != null && File.Exists(shippedTablePath)) QLearningHunter.TryParse(File.ReadAllText(shippedTablePath), out shipped);
        var tables = new List<QLearningHunter>();
        var clock = Stopwatch.StartNew();
        for (int s = 1; s <= trainSeeds; s++) tables.Add(Train(s, trainEpisodes, 0, 1000, 600));
        double trainSec = clock.Elapsed.TotalSeconds;
        sb.AppendLine("# Hunter decision-layer simulation (pure C#, CPU)");
        sb.AppendLine();
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
            "- Train layouts: ModularGrid seeds 0..999 (12/14/16 rooms). Held-out layouts: seeds 100000..{0} ({1} houses), never used in training.", 100000 + heldOut - 1, heldOut));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
            "- Q-learning: {0} independent tables (train seeds 1..{0}), {1} episodes each, epsilon 1 -> 0.05 over 600 episodes, thief skill U(0.1, 0.9). Training wall time {2:0.0} s total.",
            trainSeeds, trainEpisodes, trainSec));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
            "- Evaluation: greedy, {0} episodes per held-out house per condition, identical episode seeds for every policy (paired). Episode cap {1:0} s = timeout (truncation).", perHouse, MaxSeconds));
        sb.AppendLine("- Shipped table = `Resources/Adaptive/hunter_qtable.json` (trained in the old Unity build on Campaign shells), evaluated here without retraining: a transfer check, not a claim about the game.");
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
            "- p = two-sided two-proportion z test against GoLastKnown in the same condition, uncorrected. With {0} Q-learning comparisons (3 thieves x {1} seeds) the Bonferroni threshold is {2:0.0000}.",
            3 * trainSeeds, trainSeeds, .05 / (3 * trainSeeds)));
        sb.AppendLine("- Baselines: \"FSM\" is a crude go-to-memory + 8 s random search, not the game's MonsterTactics Utility AI (that needs NavMesh/Unity and is not simulated here).");
        sb.AppendLine("- Calibration (chase speed, strike chance, sight probabilities) was swept once on houses 100000..100039 with GoLastKnown/FSM/random only, before any Q-table was trained, then frozen.");
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "- Runtime: {0}, CLR {1}, {2}. Command: `ml/sim/run-hunter-sim.sh` (args {3} {4} {5} {6}).",
            Type.GetType("Mono.Runtime") != null ? "Mono" : ".NET", Environment.Version, Environment.OSVersion.Platform, trainSeeds, trainEpisodes, heldOut, perHouse));
        sb.AppendLine();
        foreach (float skill in new[] { .2f, .8f, -1f })
        {
            string label = skill < 0 ? "ThiefStyle.Random (legacy bot)" : "ThiefStyle.ForSkill(" + skill.ToString("0.0", CultureInfo.InvariantCulture) + ")";
            sb.AppendLine("## Thief: " + label);
            sb.AppendLine();
            sb.AppendLine(Header);
            Eval glk = Evaluate("Always GoLastKnown", GoLastKnown, houses, perHouse, skill, 7);
            Eval fsm = Evaluate("FSM baseline (search 8 s)", null, houses, perHouse, skill, 7);
            Eval rnd = Evaluate("Random allowed action", RandomAllowed, houses, perHouse, skill, 7);
            sb.AppendLine(Row(glk, glk)); sb.AppendLine(Row(fsm, glk)); sb.AppendLine(Row(rnd, glk));
            double sum = 0, sumSq = 0; int better = 0, worse = 0;
            for (int i = 0; i < tables.Count; i++)
            {
                Eval q = Evaluate("Q-learning seed " + (i + 1), Greedy(tables[i]), houses, perHouse, skill, 7);
                sb.AppendLine(Row(q, glk));
                sum += q.Rate; sumSq += q.Rate * q.Rate;
                double p = TwoProportionP(q.Caught, q.N, glk.Caught, glk.N);
                if (p < .05 && q.Rate > glk.Rate) better++;
                if (p < .05 && q.Rate < glk.Rate) worse++;
            }
            if (shipped != null) sb.AppendLine(Row(Evaluate("Shipped Q-table (no retrain)", Greedy(shipped), houses, perHouse, skill, 7), glk));
            double mean = sum / tables.Count, sd = tables.Count > 1 ? Math.Sqrt(Math.Max(0, (sumSq - tables.Count * mean * mean) / (tables.Count - 1))) : 0;
            sb.AppendLine();
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "Q-learning across seeds: mean {0:0.0}% (sd {1:0.0}) vs GoLastKnown {2:0.0}%; significantly better in {3}/{4} seeds, worse in {5}/{4}.",
                100 * mean, 100 * sd, 100 * glk.Rate, better, tables.Count, worse));
            sb.AppendLine();
        }
        string text = sb.ToString();
        File.WriteAllText(Path.Combine(dir, "hunter_sim_summary.md"), text);
        Console.WriteLine(text);
    }
}
