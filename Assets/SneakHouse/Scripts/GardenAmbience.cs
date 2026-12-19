using System;
using UnityEngine;

namespace SneakHouse
{
    public class GardenAmbience : MonoBehaviour
    {
        [Serializable] public class Sway
        {
            public Transform target;
            public float degrees = 1.5f, speed = .8f;
            [NonSerialized] public Quaternion rest;
            [NonSerialized] public Vector3 tiltAxis, crossAxis;
        }
        [Tooltip("Disable drifting leaves and plant motion. Water keeps a gentle ripple.")]
        public bool ambientMotion = true;
        [Range(0, 1)] public float ambienceVolume = .65f;
        public Sway[] sways = new Sway[0];
        public Transform[] leaves = new Transform[0];
        public LineRenderer[] ripples = new LineRenderer[0];
        public AudioSource wind, birds, water;
        private Vector3[] leafOrigins;
        private const float WaterRange = 8f;
        private float clock, nextBird, outdoorMix, mixDuck = 1;
        private bool audioPlaying, waterLoaded;
        private HouseShell shell;
        private ChaseAtmosphere chaseAtmosphere;
        public float AnimationClock => clock;

        private void Awake()
        {
            Camera view = Camera.main;
            if (view != null) chaseAtmosphere = view.GetComponent<ChaseAtmosphere>();
            if (GameSession.Instance != null) shell = GameSession.Instance.GetComponent<HouseShell>();
            foreach (Sway sway in sways) if (sway.target != null)
            {
                sway.rest = sway.target.localRotation;
                sway.tiltAxis = sway.target.InverseTransformDirection(Vector3.forward);
                sway.crossAxis = sway.target.InverseTransformDirection(Vector3.right);
            }
            leafOrigins = new Vector3[leaves.Length];
            for (int i = 0; i < leaves.Length; i++) if (leaves[i] != null) leafOrigins[i] = leaves[i].localPosition;
            // EstateAmbience owns wind in both modes.
            if (wind != null) { wind.playOnAwake = false; wind.Stop(); }
            if (water != null)
            {
                water.playOnAwake = false;
                water.loop = true;
                water.spatialBlend = 1;
                water.dopplerLevel = 0;
                water.rolloffMode = AudioRolloffMode.Linear;
                water.minDistance = 1.6f;
                water.maxDistance = WaterRange;
                water.priority = 210;
            }
            if (birds != null) { birds.playOnAwake = false; birds.priority = 205; }
        }
        private void Update()
        {
            GameSession game = GameSession.Instance;
            bool paused = game != null && game.Phase == GameSession.ScreenState.Paused;
            if (!paused) clock += Time.unscaledDeltaTime;
            for (int i = 0; i < sways.Length; i++)
            {
                Sway sway = sways[i];
                if (sway.target == null) continue;
                float t = clock * sway.speed + i * 1.73f;
                sway.target.localRotation = sway.rest * Quaternion.AngleAxis(ambientMotion ? Mathf.Sin(t) * sway.degrees : 0, sway.tiltAxis)
                    * Quaternion.AngleAxis(ambientMotion ? Mathf.Sin(t * .7f) * sway.degrees * .35f : 0, sway.crossAxis);
            }
            for (int i = 0; i < leaves.Length; i++)
            {
                if (leaves[i] == null) continue;
                leaves[i].gameObject.SetActive(ambientMotion);
                float t = Mathf.Repeat(clock * (.065f + i * .003f) + i * .23f, 1);
                leaves[i].localPosition = leafOrigins[i] + new Vector3(t * .9f + Mathf.Sin(t * 10 + i) * .18f, -t * 1.65f, Mathf.Sin(t * 6 + i) * .28f);
                leaves[i].localRotation = Quaternion.Euler(25 + t * 140, t * 280 + i * 40, Mathf.Sin(t * 8) * 35);
            }
            for (int i = 0; i < ripples.Length; i++)
            {
                if (ripples[i] == null) continue;
                float t = Mathf.Repeat(clock * .28f + i * .5f, 1);
                ripples[i].transform.localScale = Vector3.one * Mathf.Lerp(.05f, .31f, t);
                Color c = new Color(.82f, .89f, .76f, (1 - t) * .42f);
                ripples[i].startColor = ripples[i].endColor = c;
            }
            UpdateAudio(game);
        }

        private void UpdateAudio(GameSession game)
        {
            if (game == null || game.Phase != GameSession.ScreenState.Playing || game.player == null)
            {
                if (audioPlaying) StopAudio();
                return;
            }

            if (!audioPlaying) nextBird = clock + 12f;
            float targetDuck = HorrorScares.AmbienceDuck(game, chaseAtmosphere);
            mixDuck = Mathf.MoveTowards(mixDuck, targetDuck, Time.deltaTime * (targetDuck < mixDuck ? 9 : 1.4f));
            bool indoors = shell != null && shell.Current != null && shell.Contains(game.player.transform.position);
            outdoorMix = Mathf.MoveTowards(outdoorMix, indoors ? 0f : 1f, Time.deltaTime * 2);
            float foreground = SoundPool.BackgroundGain;
            float gain = ambienceVolume * mixDuck * outdoorMix * AudioSettingsStore.Gain(AudioBus.Ambience) * foreground;
            if (water != null)
            {
                water.volume = .22f * gain;
                bool nearby = (water.transform.position - game.player.transform.position).sqrMagnitude < WaterRange * WaterRange;
                if (nearby && water.volume >= .001f)
                {
                    if (!waterLoaded)
                    {
                        water.clip = SoundPool.Clip("estate-birdbath");
                        waterLoaded = true;
                    }
                    if (!water.isPlaying && water.clip != null) water.Play();
                }
                else if (water.isPlaying) water.Stop();
            }
            if (birds != null)
            {
                birds.volume = .10f * gain;
                if (!indoors && targetDuck > HorrorScares.ChaseDuck && foreground > .9f && birds.volume >= .001f && clock >= nextBird)
                {
                    birds.Play();
                    nextBird = clock + 25 + Mathf.Sin(clock) * 5;
                }
            }
            audioPlaying = true;
        }

        private void StopAudio()
        {
            if (water != null) water.Stop();
            if (birds != null) birds.Stop();
            audioPlaying = false;
        }

        private void OnDisable()
        {
            if (audioPlaying) StopAudio();
        }
        private void OnDestroy()
        {
            // Restore poses when domain reload is disabled in Editor play settings.
            foreach (Sway sway in sways) if (sway.target != null) sway.target.localRotation = sway.rest;
        }
    }
}
