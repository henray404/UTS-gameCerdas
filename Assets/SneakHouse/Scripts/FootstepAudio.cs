using UnityEngine;

namespace SneakHouse
{
    [DisallowMultipleComponent]
    public class FootstepAudio : MonoBehaviour
    {
        public AudioSource steps;
        public int StepCount { get; private set; }
        public StepSurface LastSurface { get; private set; }
        public float LastGain { get; private set; }
        private PlayerMotor motor;
        private readonly int[] previous = { -1, -1, -1, -1 };
        private readonly System.Random random = new System.Random();

        private void Awake() { motor = GetComponent<PlayerMotor>(); }

        public void PlayStep(bool running, bool sneaking)
        {
            GameSession game = GameSession.Instance;
            if (game == null || game.Phase != GameSession.ScreenState.Playing || game.player == null || game.player.IsHidden || steps == null) return;
            StepCount++;
            // Authored FootstepSurface clips win (Campaign floors); otherwise the collider name picks a pool,
            // which is what the generated Expedition floors, porch, stairs and annex decking use.
            AudioClip clip = FootstepSurface.ClipAt(transform.position, StepCount, null, out StepSurface surface);
            if (clip == null)
            {
                int index = AudioRules.NextClip(AudioRules.StepPoolSize(surface), previous[(int)surface], random.NextDouble());
                previous[(int)surface] = index;
                clip = SoundPool.Clip(AudioRules.StepPool(surface) + "-" + index);
            }
            if (clip == null) clip = steps.clip;
            if (clip == null) return;
            LastSurface = surface;
            // The step gain follows the radius PlayerMotor sends to the guards (walk 3.2 m, run 6 m, sneak: none).
            float walk = motor != null ? motor.walkingNoiseRadius : 3.2f, run = motor != null ? motor.runningNoiseRadius : 6f;
            LastGain = AudioRules.PlayerStepGain(sneaking, running, walk, run) * AudioSettingsStore.Gain(AudioBus.Sfx);
            steps.priority = 130;
            steps.volume = 1f;
            steps.pitch = (running ? 1.03f : sneaking ? .94f : .98f) + ((float)random.NextDouble() - .5f) * .07f;
            // Audible player feedback is separate from the hearing evidence emitted by PlayerMotor.
            if (LastGain > 0f) steps.PlayOneShot(clip, LastGain);
        }

        private void Update()
        {
            GameSession game = GameSession.Instance;
            if (steps != null && steps.isPlaying && (game == null || game.Phase != GameSession.ScreenState.Playing ||
                game.player == null || game.player.IsHidden)) steps.Stop();
        }
        private void OnDisable() { if (steps != null) steps.Stop(); }
    }
}
