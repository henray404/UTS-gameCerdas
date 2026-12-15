using SneakHouse.Pcg;
using UnityEngine;

namespace SneakHouse
{
    // One quiet wind layer serves both modes. Indoors, authored cues and enemy movement carry the soundscape.
    [DisallowMultipleComponent, RequireComponent(typeof(GameSession))]
    public sealed class EstateAmbience : MonoBehaviour
    {
        private GameSession game;
        private HouseShell shell;
        private ChaseAtmosphere atmosphere;
        private AudioSource exterior;
        private static readonly float WindGain = AudioRules.DbToGain(AudioRules.ExteriorBed.LevelDb);
        private float indoors = 1f, duck = 1f;
        private bool running, paused;

        public float Indoors => indoors;
        public bool Running => running;

        private void Awake()
        {
            game = GetComponent<GameSession>();
            shell = GetComponent<HouseShell>();
            exterior = Bed("AMBIENCE / Exterior night wind", AudioRules.ExteriorBed);
        }

        private void Start()
        {
            if (Camera.main != null) atmosphere = Camera.main.GetComponent<ChaseAtmosphere>();
        }

        private AudioSource Bed(string label, CueDef cue)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.priority = 200;
            source.volume = 0f;
            source.clip = SoundPool.Clip(cue.Clips[0]);
            return source;
        }

        // Expedition: inside the generated footprint or the upstairs annex. Campaign: the authored shell.
        private bool Inside(Vector3 point)
        {
            ModularGridView view = game.Expedition?.Layout?.View;
            if (view != null)
            {
                Vector3 local = view.transform.InverseTransformPoint(point);
                if (view.Footprint.Contains(new Vector2(local.x, local.z))) return true;
                if (view.Annex != null)
                {
                    Vector3 a = view.Annex.InverseTransformPoint(point);
                    return Mathf.Abs(a.x) <= ModularAnnex.RoomWidth * .5f + .2f && a.z >= -.2f && a.z <= ModularAnnex.RoomEnd + .2f;
                }
                return false;
            }
            return shell != null && shell.Current != null && shell.Contains(point);
        }

        private void Update()
        {
            GameSession.ScreenState phase = game.Phase;
            bool pause = phase == GameSession.ScreenState.Paused;
            if (pause != paused)
            {
                if (pause) exterior.Pause(); else exterior.UnPause();
                paused = pause;
            }
            if (paused) return;
            if (phase != GameSession.ScreenState.Playing || game.player == null || HunterDecision.Looping)
            {
                if (running) { exterior.Stop(); running = false; }
                indoors = duck = 1f;
                return;
            }
            float dt = Time.unscaledDeltaTime;
            indoors = Mathf.MoveTowards(indoors, Inside(game.player.transform.position) ? 1f : 0f, dt * 1.2f);
            float targetDuck = HorrorScares.AmbienceDuck(game, atmosphere);
            duck = Mathf.MoveTowards(duck, targetDuck, dt * (targetDuck < duck ? 4f : .7f));
            exterior.volume = WindGain * AudioRules.ExteriorExposure(indoors) *
                AudioSettingsStore.Gain(AudioBus.Ambience) * duck * SoundPool.BackgroundGain;
            if (exterior.volume < .001f)
            {
                if (running) exterior.Stop();
                running = false;
            }
            else if (!running && exterior.clip != null)
            {
                exterior.time = Random.Range(0f, exterior.clip.length * .9f);
                exterior.Play();
                running = true;
            }
        }

        private void OnDisable()
        {
            if (exterior != null) exterior.Stop();
            running = paused = false;
        }
    }
}
