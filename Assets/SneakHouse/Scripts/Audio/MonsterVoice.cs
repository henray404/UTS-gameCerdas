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
        private bool legacyChecked;
        private string lastSignature;
        private CueDef stepCue;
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

        // MonsterSkin (AI area) still owns a continuous growl loop and plays the exit latch as its wind-up click.
        // Until that is removed there, mute that one source: MonsterSkin never writes AudioSource.mute.
        private void MuteLegacyGrowl()
        {
            legacyChecked = true;
            foreach (AudioSource source in GetComponents<AudioSource>())
                if (source.clip != null && source.clip.name == "monster-loop") source.mute = true;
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
            // IsThreat covers Chase (and the Bull's Charge once the AI area lands); Attack is the wind-up.
            bool attacking = mode == GuardBrain.Mode.Attack;
            return AudioRules.Classify(attacking, guard.IsThreat && !attacking, tracking, quiet, guard.Suspicion);
        }

        private void LateUpdate()
        {
            if (HunterDecision.Looping) return;
            if (!legacyChecked && Time.frameCount > 1) MuteLegacyGrowl();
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
            if (pool.Play(stepCue, transform.position + Vector3.up * .1f, stateDb, pitch)) Steps++;
        }

        // captionOverride replaces the state's caption (signature labels); idle tells stay uncaptioned.
        private void Say(SoundPool pool, MonsterSoundState cueState, string captionOverride = null)
        {
            CueDef cue = AudioRules.MonsterCue(kind, cueState);
            if (cue == null) return;
            Vector3 mouth = transform.position + Vector3.up * (kind == MonsterVoiceKind.Crawler ? .5f : 1.5f);
            bool caption = cueState != MonsterSoundState.Idle;
            if (!pool.Play(cue, mouth, 0f, .97f + .06f * (float)random.NextDouble(), caption && captionOverride == null)) return;
            if (captionOverride != null) AudioCaptions.Raise(cue, mouth, pool.Listener, captionOverride);
            Cues++;
            // Any monster voice keeps ambient scares away for a while so the two are never confused.
            pool.Gate.Quiet(Time.time, 8f);
        }
    }
}
