using SneakHouse.Pcg;
using UnityEngine;

namespace SneakHouse
{
    // Interior room tone and exterior night wind, crossfaded by where the player stands. Expedition hides the authored
    // garden (and its GardenAmbience), so without this the main mode had no bed at all. In Campaign the garden
    // keeps its own wind; this adds only the room tone there.
    [DisallowMultipleComponent, RequireComponent(typeof(GameSession))]
    public sealed class EstateAmbience : MonoBehaviour
    {
        private GameSession game;
        private HouseShell shell;
        private ChaseAtmosphere atmosphere;
        private GardenAmbience garden;
        private AudioSource interior, exterior;
        private float indoors = 1f, duck = 1f, nextGardenCheck;
        private bool running, paused;

        public float Indoors => indoors;
        public bool Running => running;

        private void Awake()
        {
            game = GetComponent<GameSession>();
            shell = GetComponent<HouseShell>();
            interior = Bed("AMBIENCE / Interior room tone", AudioRules.InteriorBed);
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
                if (pause) { interior.Pause(); exterior.Pause(); } else { interior.UnPause(); exterior.UnPause(); }
                paused = pause;
            }
            if (paused) return;
            if (phase != GameSession.ScreenState.Playing || game.player == null || HunterDecision.Looping)
            {
                if (running) { interior.Stop(); exterior.Stop(); running = false; }
                return;
            }
            if (Time.unscaledTime >= nextGardenCheck)
            {
                nextGardenCheck = Time.unscaledTime + 2f;
                if (garden == null) garden = FindAnyObjectByType<GardenAmbience>();
            }
            float dt = Time.unscaledDeltaTime;
            indoors = Mathf.MoveTowards(indoors, Inside(game.player.transform.position) ? 1f : 0f, dt * 1.2f);
            float targetDuck = HorrorScares.AmbienceDuck(game, atmosphere);
            // Beds dip under a chase but never vanish: the house should not go dead silent mid-run.
            duck = Mathf.MoveTowards(duck, Mathf.Max(.45f, targetDuck), dt * (targetDuck < duck ? 3f : .8f));
            float bus = AudioSettingsStore.Gain(AudioBus.Ambience) * duck;
            bool gardenWind = garden != null && garden.isActiveAndEnabled;
            interior.volume = AudioRules.DbToGain(AudioRules.InteriorBed.LevelDb) * AudioRules.BedGain(true, indoors) * bus;
            exterior.volume = gardenWind ? 0f : AudioRules.DbToGain(AudioRules.ExteriorBed.LevelDb) * AudioRules.BedGain(false, indoors) * bus;
            if (!running)
            {
                if (interior.clip != null) { interior.time = Random.Range(0f, interior.clip.length * .9f); interior.Play(); }
                if (exterior.clip != null && !gardenWind) { exterior.time = Random.Range(0f, exterior.clip.length * .9f); exterior.Play(); }
                running = true;
            }
        }

        private void OnDisable()
        {
            if (interior != null) interior.Stop();
            if (exterior != null) exterior.Stop();
            running = paused = false;
        }
    }
}
