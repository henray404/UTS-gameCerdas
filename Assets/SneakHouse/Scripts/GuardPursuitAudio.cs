using UnityEngine;

namespace SneakHouse
{
    // Fallback chase steps for scene guards. When a MonsterVoice is present (HorrorDirector adds one to every guard)
    // it owns all monster footsteps, so this stays silent instead of doubling them.
    public class GuardPursuitAudio : MonoBehaviour
    {
        public GuardBrain guard;
        public AudioSource steps;
        public AudioLowPassFilter muffling;
        public ChaseAtmosphere atmosphere;
        [Min(.2f)] public float strideDistance = .704f;
        public int StepCount { get; private set; }
        private float distance;
        private MonsterVoice voice;
        private int architecture;

        private void Awake() { architecture = LayerMask.GetMask("Architecture"); }

        private void Update()
        {
            GameSession game = GameSession.Instance;
            if (voice == null && guard != null) voice = guard.GetComponent<MonsterVoice>();
            bool active = !HunterDecision.Looping && voice == null && game != null && game.Phase == GameSession.ScreenState.Playing &&
                atmosphere != null && atmosphere.isActiveAndEnabled && atmosphere.horrorEnabled &&
                guard != null && guard.isActiveAndEnabled && guard.IsThreat;   // Chase, Attack and the Bull's Charge
            if (!active) { distance = 0; if (steps != null) steps.Stop(); return; }
            if (steps == null || steps.clip == null || !guard.Agent.isOnNavMesh) return;
            float speed = guard.Agent.velocity.magnitude;
            if (speed < .15f) { distance = 0; return; }
            distance += speed * Time.deltaTime;
            if (distance < strideDistance) return;
            distance %= strideDistance; StepCount++;
            Camera view = Camera.main;
            bool blocked = view != null && Physics.Linecast(view.transform.position, guard.transform.position + Vector3.up,
                architecture, QueryTriggerInteraction.Ignore);
            // Muffle through walls (the case the player must notice), not by facing.
            if (muffling != null) muffling.cutoffFrequency = AudioRules.OcclusionCutoff(blocked);
            steps.maxDistance = AudioRules.AudibleRange(14f, blocked);
            steps.priority = 120;
            steps.volume = .32f * atmosphere.soundVolume * atmosphere.effectIntensity * AudioSettingsStore.Gain(AudioBus.Sfx);
            steps.pitch = .92f + Mathf.Sin(StepCount * 1.7f) * .07f;
            steps.PlayOneShot(FootstepSurface.ClipAt(guard.transform.position, StepCount, steps.clip));
        }
        private void OnDisable() { distance = 0; if (steps != null) steps.Stop(); }
    }
}
