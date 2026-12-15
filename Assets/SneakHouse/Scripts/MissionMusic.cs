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
        private bool audioPaused, running;

        private void Update() { Tick(Time.unscaledDeltaTime); }
        public void Tick(float delta)
        {
            GameSession game = GameSession.Instance;
            if (!musicEnabled || game == null || game.player == null)
            { StopMusic(); return; }
            if (game.Phase == GameSession.ScreenState.Paused)
            {
                if (running && !audioPaused)
                {
                    if (exploration != null) exploration.Pause();
                    if (pursuit != null) pursuit.Pause();
                    audioPaused = true;
                }
                return;
            }
            if (game.Phase != GameSession.ScreenState.Playing) { StopMusic(); return; }
            if (audioPaused)
            {
                if (exploration != null) exploration.UnPause();
                if (pursuit != null) pursuit.UnPause();
                audioPaused = false;
            }
            running = true;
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
            // Keep both transports running silently so a short chase cannot restart the song.
            float duck = atmosphere != null ? Mathf.Lerp(1, .65f, atmosphere.Intensity) : 1;
            float bus = musicVolume * AudioSettingsStore.Gain(AudioBus.Music);
            Layer(exploration, (1 - ChaseBlend) * .22f * bus);
            Layer(pursuit, ChaseBlend * .25f * bus * duck);
        }
        private void Layer(AudioSource source, float volume)
        {
            if (source == null || source.clip == null) return;
            source.volume = Mathf.Clamp01(volume);
            if (!source.isPlaying) source.Play();
        }
        private void StopMusic()
        {
            if (!running) return;
            ChaseBlend = threatHold = 0;
            audioPaused = running = false;
            if (exploration != null) exploration.Stop();
            if (pursuit != null) pursuit.Stop();
        }
        private void OnDisable() { StopMusic(); }
    }
}
