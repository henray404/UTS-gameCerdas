using UnityEngine;

namespace SneakHouse
{
    // Per-monster sound: a short tell while idle, one cue per state change (suspicious, aggro, wind-up, lost you) and
    // footsteps in every moving state, all 3D and wall-occluded through the SoundPool. Silence between tells is
    // deliberate. Added next to MonsterSkin by HorrorDirector.
    [DisallowMultipleComponent, RequireComponent(typeof(GuardBrain)), DefaultExecutionOrder(200)]
    public sealed class MonsterVoice : MonoBehaviour
    {
        private GuardBrain guard;
        private MonsterVoiceKind kind;
        private MonsterSoundState state = MonsterSoundState.Idle;
        private float nextRepeat, stride;
        private string lastSignature;
        private CueDef stepCue;
        private bool locked, focused, glaring;
        private int beat;
        private float lastStrike;
        private static CueDef Tell(string id, string path, string caption, float db = -8f) =>
            new CueDef(id, new[] { path }, CueRole.Info, AudioBus.Sfx, db, 1.5f, 12f, 0, caption);

        private static readonly CueDef Keys = Tell("keys", "estate-latch", "Warden locks on");
        internal static bool AudibleClick(Vector3 position)
        {
            var pool = SoundPool.Active;
            if (pool == null || pool.Listener == null) return false;
            Vector3 mouth = position + Vector3.up * 1.4f;
            return Vector3.Distance(pool.Listener.position, mouth) < AudioRules.AudibleRange(Click.MaxDistance, pool.Blocked(mouth));
        }

        private static readonly CueDef Click = Tell("click", "Steps/monster-skitter-0", "Hare listening");
        private static readonly CueDef Sniff = Tell("sniff", "Monsters/bull-idle-0", "Crawler inspecting");
        private static readonly CueDef Scratch = Tell("scratch", "Scares/scrape", "Claws scrape");
        private static readonly CueDef Snap = Tell("snap", "Steps/wood-0", "Glutton snaps its jaws");
        private static readonly CueDef Hammer = Tell("hammer", "Steps/monster-heavy-1", "Bull heading locked", -2);
        private static readonly CueDef Breath = Tell("reverse", "Monsters/hollow-windup-0", "Hollow Man recoils");
        private readonly System.Random random = new System.Random();
        private readonly CueGate softCues = new CueGate();
        private static int voices;
        private readonly int id = ++voices;

        public MonsterSoundState State => state;
        public MonsterVoiceKind Kind => kind;
        public int Cues { get; private set; }
        public int Steps { get; private set; }

        private void Awake() { guard = GetComponent<GuardBrain>(); }

        private void OnEnable()
        {
            state = MonsterSoundState.Idle;
            lastSignature = null;
            stride = 0f;
            nextRepeat = Time.time + 3f + (float)random.NextDouble() * 4f;
        }

        internal static MonsterVoiceKind KindOf(MonsterKind kind)
        {
            switch (kind)
            {
                case MonsterKind.Hare: return MonsterVoiceKind.Hare;
                case MonsterKind.Glutton: return MonsterVoiceKind.Glutton;
                case MonsterKind.Crawler: return MonsterVoiceKind.Crawler;
                case MonsterKind.Sentry: return MonsterVoiceKind.Bull;
                case MonsterKind.Hollow: return MonsterVoiceKind.Hollow;
                default: return MonsterVoiceKind.Warden;
            }
        }

        private static float StrideFor(MonsterVoiceKind kind)
        {
            switch (kind)
            {
                case MonsterVoiceKind.Hare: return .55f;
                case MonsterVoiceKind.Crawler: return .38f;
                case MonsterVoiceKind.Hollow: return .95f;
                case MonsterVoiceKind.Glutton: return .82f;
                default: return .74f;
            }
        }

        // GuardBrain.Cue (MonsterRules.MonsterCue) mapped by name, so reordering that enum cannot shift the sounds.
        // Polling the property is equivalent to GuardBrain.CueChanged and needs no static subscription to clean up.
        internal static int AiCue(GuardBrain guard)
        {
            switch (guard.Cue)
            {
                case MonsterCue.Idle: return AudioRules.AiCueIdle;
                case MonsterCue.Suspicious: return AudioRules.AiCueSuspicious;
                case MonsterCue.Alerted: return AudioRules.AiCueAlerted;
                case MonsterCue.Aggro: return AudioRules.AiCueAggro;
                case MonsterCue.WindUp: return AudioRules.AiCueWindUp;
                case MonsterCue.Strike: return AudioRules.AiCueStrike;
                case MonsterCue.Recover: return AudioRules.AiCueRecover;
                case MonsterCue.Signature: return AudioRules.AiCueSignature;
                default: return -1;
            }
        }

        private MonsterSoundState Observe()
        {
            int ai = AiCue(guard);
            if (ai >= 0) return AudioRules.FromAiCue(ai, state);
            GuardBrain.Mode mode = guard.State;
            bool tracking = mode == GuardBrain.Mode.Investigate || mode == GuardBrain.Mode.Search ||
                            mode == GuardBrain.Mode.CheckHidingSpot || mode == GuardBrain.Mode.Intercept;
            // An ambusher waiting in place stays silent; so does a monster backing off after a hit. (GuardBrain never
            // enters Flee any more: light does not scare monsters. The check stays for the unused enum value.)
            bool quiet = mode == GuardBrain.Mode.Retreat || mode == GuardBrain.Mode.Flee || mode == GuardBrain.Mode.Ambush;
            // IsThreat covers Chase and the Bull's Charge; Attack is the wind-up.
            bool attacking = mode == GuardBrain.Mode.Attack;
            return AudioRules.Classify(attacking, guard.IsThreat && !attacking, tracking, quiet, guard.Suspicion);
        }

        private void LateUpdate()
        {
            if (HunterDecision.Looping || !guard.isActiveAndEnabled)
            {
                ResetTells();
                return;
            }
            GameSession game = GameSession.Instance;
            SoundPool pool = SoundPool.Active;
            if (game == null || pool == null || game.Phase != GameSession.ScreenState.Playing) return;

            MonsterVoiceKind current = KindOf(guard.Kind);
            if (stepCue == null || current != kind)
            {
                kind = current;
                string root = AudioRules.MonsterStepPool(kind) + "-";
                stepCue = new CueDef("steps-" + AudioRules.KindKey(kind) + "-" + id, new[] { root + "0", root + "1", root + "2" },
                    CueRole.Step, AudioBus.Sfx, AudioRules.MonsterStepLevelDb(kind), 1f, AudioRules.MonsterStepMaxDistance, 0f, null);
            }

            MonsterSoundState next = Observe();
            float now = Time.time;
            if (Signature(pool))
            {
                state = next;
                nextRepeat = now + 3;
                stride = 0;
                return;
            }
            // Hare listening / a monster inspecting a hiding spot: one labelled cue when the signature starts.
            string signature = guard.Cue == MonsterCue.Signature
                ? AudioRules.SignatureCaption(kind, guard.Listening, guard.Inspecting) : null;
            bool newSignature = signature != null && !ReferenceEquals(signature, lastSignature);
            lastSignature = signature;
            bool changed = next != state;
            if (changed)
            {
                MonsterSoundState cue = AudioRules.TransitionCue(state, next);
                state = next;
                // A labelled signature cue is information, so the soft-cue cooldown does not hold it back.
                bool labelled = newSignature && cue == MonsterSoundState.Suspicious;
                if (labelled) newSignature = false;
                if (cue != MonsterSoundState.Silent && (labelled ||
                    !AudioRules.IsSoftCue(cue) || softCues.TryPass(AudioRules.StateKey(cue), now, AudioRules.SoftCueCooldown)))
                    Say(pool, cue, labelled ? signature : null);
                nextRepeat = now + AudioRules.RepeatInterval(state, random.NextDouble());
            }
            if (newSignature && state != MonsterSoundState.WindUp)
            {
                Say(pool, MonsterSoundState.Suspicious, signature);
                nextRepeat = now + AudioRules.RepeatInterval(state, random.NextDouble());
            }
            else if (!changed && now >= nextRepeat)
            {
                float wait = AudioRules.RepeatInterval(state, random.NextDouble());
                if (wait > 0f && (state != MonsterSoundState.Idle || guard.Agent.velocity.sqrMagnitude > .04f || random.NextDouble() < .4))
                    Say(pool, state);
                nextRepeat = now + Mathf.Max(2f, wait);
            }

            float speed = guard.Agent != null && guard.Agent.isOnNavMesh ? guard.Agent.velocity.magnitude : 0f;
            float stateDb = AudioRules.MonsterStepStateDb(state);
            if (speed < .15f || stateDb <= -99f) { stride = 0f; return; }
            stride += speed * Time.deltaTime;
            if (stride < StrideFor(kind)) return;
            stride = 0f;
            float pitch = AudioRules.MonsterStepPitch(kind) * (.96f + .08f * (float)random.NextDouble());
            if (pool.Play(stepCue, transform.position + Vector3.up * .1f, stateDb, pitch))
            {
                Steps++;
                if (kind == MonsterVoiceKind.Warden && Steps % 3 == 0) Say(pool, Keys, 1.65f, false, -10);
            }
        }

        private void ResetTells()
        {
            SoundPool.Active?.UpdateTell(this);
            locked = focused = glaring = false;
            beat = 0;
            lastStrike = 0;
            lastSignature = null;
        }

        private void OnDisable() => ResetTells();

        private bool Signature(SoundPool pool)
        {
            switch (kind)
            {
                case MonsterVoiceKind.Warden:
                    if (guard.Focused && !focused) Say(pool, Keys, 2.1f);
                    focused = guard.Focused;
                    break;
                case MonsterVoiceKind.Hare:
                    if (!guard.Listening) { beat = 0; break; }
                    if (beat < 3 && guard.ListenAge >= beat * .09f)
                    {
                        Say(pool, Click, 1.9f + beat * .15f, beat == 0);
                        beat++;
                    }
                    return true;
                case MonsterVoiceKind.Crawler:
                    if (!guard.Inspecting)
                    {
                        if (beat > 0) pool.UpdateTell(this);
                        beat = 0;
                        break;
                    }
                    if (beat < 3 && guard.InspectionProgress >= beat * .35f)
                    {
                        pool.UpdateTell(this, Sniff);
                        Say(pool, beat == 2 ? Scratch : Sniff, beat == 2 ? 2f : .94f, beat == 0);
                        beat++;
                    }
                    return true;
                case MonsterVoiceKind.Glutton:
                    if (!guard.WindingUp && lastStrike > .8f) Say(pool, Snap, 1.65f);
                    lastStrike = guard.StrikeProgress;
                    break;
                case MonsterVoiceKind.Bull:
                    if (guard.HeadingLocked && !locked) Say(pool, Hammer, .79f);
                    locked = guard.HeadingLocked;
                    break;
                case MonsterVoiceKind.Hollow:
                    float phase = guard.GhostPhase;
                    if (phase > 0 && !glaring)
                    {
                        var camera = Camera.main;
                        var atmosphere = camera != null ? camera.GetComponent<ChaseAtmosphere>() : null;
                        var recording = atmosphere != null && atmosphere.breathing != null ? atmosphere.breathing.clip : null;
                        Say(pool, Breath, -.8f, true, 0, recording);
                    }
                    if (phase > 0 || glaring) pool.UpdateTell(this, Breath, phase > 0 ? -.3f - phase : 0);
                    glaring = phase > 0;
                    break;
            }
            return false;
        }

        private void Say(SoundPool pool, CueDef cue, float pitch, bool caption = true, float db = 0, AudioClip recording = null)
        {
            float height = kind == MonsterVoiceKind.Crawler || cue == Hammer ? .35f : 1.4f;
            if (!pool.Play(cue, transform.position + Vector3.up * height, db, pitch, caption, this, recording)) return;
            Cues++;
            pool.Gate.Quiet(Time.time, 8f);
        }

        // captionOverride replaces the state's caption (signature labels); idle tells stay uncaptioned.
        private void Say(SoundPool pool, MonsterSoundState cueState, string captionOverride = null)
        {
            CueDef cue = AudioRules.MonsterCue(kind, cueState);
            if (cue == null) return;
            Vector3 mouth = transform.position + Vector3.up * (kind == MonsterVoiceKind.Crawler ? .5f : 1.5f);
            bool caption = cueState != MonsterSoundState.Idle;
            if (!pool.Play(cue, mouth, 0f, .97f + .06f * (float)random.NextDouble(), caption && captionOverride == null, this)) return;
            if (captionOverride != null) AudioCaptions.Raise(cue, mouth, pool.Listener, captionOverride);
            Cues++;
            // Any monster voice keeps ambient scares away for a while so the two are never confused.
            pool.Gate.Quiet(Time.time, 8f);
        }
    }
}
