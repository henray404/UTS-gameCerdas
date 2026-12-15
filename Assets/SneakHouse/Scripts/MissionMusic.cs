using UnityEngine;

namespace SneakHouse
{
    [DisallowMultipleComponent]
    public class MissionMusic : MonoBehaviour
    {
        public AudioSource exploration, pursuit;
        public ChaseAtmosphere atmosphere;
        public bool musicEnabled = true;
        [Range(0, 1)] public float musicVolume = .65f;
        [Min(.1f)] public float crossfadeSeconds = .8f;
        [Min(0)] public float calmDelay = 4;
        public float ChaseBlend { get; private set; }
        private float threatHold;
        private bool audioPaused;

        private void Awake()
        {
            // Exploration leaves room for footsteps and positional cues, not a constant score.
            if (exploration != null) { exploration.playOnAwake = false; exploration.Stop(); }
            if (pursuit != null) { pursuit.playOnAwake = false; pursuit.priority = 190; }
        }

        private void Update() { Tick(Time.unscaledDeltaTime); }
        public void Tick(float delta)
        {
            GameSession game = GameSession.Instance;
            if (!musicEnabled || game == null || game.player == null)
            { StopMusic(); return; }
            if (game.Phase == GameSession.ScreenState.Paused)
            {
                if (pursuit != null && pursuit.isPlaying && !audioPaused)
                {
                    pursuit.Pause();
                    audioPaused = true;
                }
                return;
            }
            if (game.Phase != GameSession.ScreenState.Playing) { StopMusic(); return; }
            if (audioPaused)
            {
                if (pursuit != null) pursuit.UnPause();
                audioPaused = false;
            }
            delta = Mathf.Max(0, delta);
            bool threat = false;
            if (!game.player.IsHidden)
                foreach (GuardBrain guard in game.guards)
                    if (guard != null && guard.isActiveAndEnabled && guard.IsThreat)
                    { threat = true; break; }
            if (threat) threatHold = calmDelay;
            else if (game.player.IsHidden) threatHold = 0;
            else threatHold = Mathf.Max(0, threatHold - delta);
            ChaseBlend = Mathf.MoveTowards(ChaseBlend, threat || threatHold > 0 ? 1 : 0,
                delta / Mathf.Max(.1f, crossfadeSeconds));
            float duck = atmosphere != null ? Mathf.Lerp(1, .65f, atmosphere.Intensity) : 1;
            float bus = musicVolume * AudioSettingsStore.Gain(AudioBus.Music) * SoundPool.BackgroundGain;
            Layer(pursuit, ChaseBlend * .13f * bus * duck);
        }
        private void Layer(AudioSource source, float volume)
        {
            if (source == null || source.clip == null) return;
            source.volume = Mathf.Clamp01(volume);
            if (source.volume >= .001f)
            {
                if (!source.isPlaying) source.Play();
            }
            else if (source.isPlaying) source.Stop();
        }
        private void StopMusic()
        {
            ChaseBlend = threatHold = 0;
            if (pursuit != null && (audioPaused || pursuit.isPlaying)) pursuit.Stop();
            audioPaused = false;
        }
        private void OnDisable() { StopMusic(); }
    }
}
