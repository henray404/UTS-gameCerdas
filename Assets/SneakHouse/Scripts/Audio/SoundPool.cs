using System.Collections.Generic;
using UnityEngine;

namespace SneakHouse
{
    // Pooled one-shots with a priority voice cap, bus volumes and simple wall occlusion.
    // Lives on the GameSession object (added by HorrorDirector), so a scene reload destroys it with everything else.
    [DisallowMultipleComponent, DefaultExecutionOrder(250)]
    public sealed class SoundPool : MonoBehaviour
    {
        public static SoundPool Active { get; private set; }

        private sealed class Voice
        {
            internal AudioSource Source;
            internal AudioLowPassFilter Filter;
            internal CueDef Cue;
            internal MonsterVoice Owner;
            internal float BaseGain;
            internal bool Blocked;
        }

        private static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, int> lastClip = new Dictionary<string, int>();
        private Voice[] voices;
        private bool[] busy;
        private int[] priority;
        private float[] startedAt;
        private readonly System.Random random = new System.Random();
        private int architecture;
        private float nextProbe;
        private float foregroundUntil = float.NegativeInfinity;

        // Based on an audible cue's duration, not caption settings or the longer scare cooldown.
        internal static float BackgroundGain => Active == null ? 1f
            : Mathf.Lerp(.22f, 1f, (Time.time - Active.foregroundUntil) / .65f);
        private bool paused;
        private Transform listener;

        public readonly CueGate Gate = new CueGate();
        public int Playing { get; private set; }

        private void Awake()
        {
            Active = this;
            architecture = LayerMask.GetMask("Architecture");
            voices = new Voice[AudioRules.VoiceCap];
            busy = new bool[voices.Length];
            priority = new int[voices.Length];
            startedAt = new float[voices.Length];
            for (int i = 0; i < voices.Length; i++)
            {
                var go = new GameObject("Pooled voice " + i);
                go.transform.SetParent(transform, false);
                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.spread = 30f;
                voices[i] = new Voice { Source = source, Filter = go.AddComponent<AudioLowPassFilter>() };
                voices[i].Filter.cutoffFrequency = AudioRules.OpenCutoffHz;
                voices[i].Filter.enabled = false;
            }
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        public static AudioClip Clip(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (!clips.TryGetValue(path, out AudioClip clip) || clip == null)
            {
                clip = Resources.Load<AudioClip>(AudioRules.Root + path);
                clips[path] = clip;
            }
            return clip;
        }

        public Transform Listener
        {
            get
            {
                if (listener == null && Camera.main != null) listener = Camera.main.transform;
                return listener;
            }
        }

        // Is the straight line from the listener to a point blocked by architecture (same layer the AI uses)?
        public bool Blocked(Vector3 point)
        {
            Transform ear = Listener;
            return ear != null && Physics.Linecast(ear.position, point, architecture, QueryTriggerInteraction.Ignore);
        }

        // Convenience for other areas: play a catalog event by id (see AudioRules.Events).
        public static bool Cue(string id, Vector3 position)
        {
            CueDef cue = AudioRules.EventCue(id);
            return cue != null && Active != null && Active.Play(cue, position);
        }

        // Plays a cue. Returns false when it is gated, inaudible at this distance (occlusion included) or out-ranked.
        public bool Play(CueDef cue, Vector3 position, float extraDb = 0f, float pitch = 1f, bool caption = true,
            MonsterVoice owner = null, AudioClip recording = null)
        {
            if (cue == null || cue.Clips == null || cue.Clips.Length == 0 || paused) return false;
            bool blocked = false;
            if (cue.Spatial)
            {
                Transform ear = Listener;
                if (ear != null)
                {
                    blocked = Blocked(position);
                    float d = Vector3.Distance(ear.position, position);
                    if (AudioRules.DistanceGain(d, cue.MinDistance, cue.MaxDistance, blocked) <= 0f) return false;
                }
            }
            if (cue.Cooldown > 0f && !Gate.TryPass(cue.Id, Time.time, cue.Cooldown)) return false;
            int previous = lastClip.TryGetValue(cue.Id, out int last) ? last : -1;
            int pick = AudioRules.NextClip(cue.Clips.Length, previous, random.NextDouble());
            AudioClip clip = recording != null ? recording : Clip(cue.Clips[pick]);
            if (clip == null) return false;
            lastClip[cue.Id] = pick;

            RefreshBusy();
            int slot = AudioRules.PickVoice(busy, priority, startedAt, cue.Priority);
            if (slot < 0) return false;
            Voice voice = voices[slot];
            voice.Source.Stop();
            voice.Cue = cue;
            voice.Owner = owner;
            voice.BaseGain = AudioRules.DbToGain(cue.LevelDb + extraDb);
            voice.Blocked = blocked;
            AudioSource source = voice.Source;
            source.transform.position = position;
            source.spatialBlend = cue.Spatial ? 1f : 0f;
            source.minDistance = Mathf.Max(.1f, cue.MinDistance);
            source.maxDistance = cue.Spatial ? AudioRules.AudibleRange(cue.MaxDistance, blocked) : 500f;
            source.pitch = pitch;
            source.priority = 150 - cue.Priority;
            source.clip = clip;
            source.loop = false;
            voice.Filter.enabled = blocked;
            voice.Filter.cutoffFrequency = AudioRules.OcclusionCutoff(blocked);
            source.volume = Volume(voice);
            if (pitch < 0) source.timeSamples = clip.samples - 1;
            source.Play();
            busy[slot] = true;
            priority[slot] = cue.Priority;
            startedAt[slot] = Time.unscaledTime;
            if (cue.Role <= CueRole.Threat) Gate.Quiet(Time.time, 8f);
            if (source.volume > 0f && AudioRules.DucksBackground(cue))
                foregroundUntil = Mathf.Max(foregroundUntil, Time.time + clip.length / Mathf.Max(.1f, Mathf.Abs(source.pitch)));
            if (caption) AudioCaptions.Raise(cue, position, Listener);
            return true;
        }

        // A pooled slot may have been stolen since the tell started.
        internal void UpdateTell(MonsterVoice owner, CueDef cue = null, float pitch = 0)
        {
            foreach (Voice voice in voices)
            {
                if (voice.Owner != owner || (cue != null && voice.Cue != cue)) continue;
                if (pitch != 0) voice.Source.pitch = pitch;
                else
                {
                    voice.Source.Stop();
                    voice.Owner = null;
                }
            }
        }

        private float Volume(Voice voice) =>
            Mathf.Clamp01(voice.BaseGain * AudioSettingsStore.Gain(voice.Cue.Bus) * (voice.Blocked ? .7f : 1f));

        private void RefreshBusy()
        {
            int playing = 0;
            for (int i = 0; i < voices.Length; i++)
            {
                busy[i] = voices[i].Source.isPlaying || (paused && voices[i].Cue != null && voices[i].Source.time > 0f);
                if (busy[i]) playing++;
            }
            Playing = playing;
        }

        public void StopAll()
        {
            foreach (Voice voice in voices) { voice.Source.Stop(); voice.Cue = null; }
            paused = false;
            foregroundUntil = float.NegativeInfinity;
            Gate.Clear();
        }

        private void Update()
        {
            GameSession game = GameSession.Instance;
            bool pause = game != null && game.Phase == GameSession.ScreenState.Paused;
            if (pause != paused)
            {
                foreach (Voice voice in voices) { if (pause) voice.Source.Pause(); else voice.Source.UnPause(); }
                paused = pause;
            }
            if (paused) return;
            if (game == null || game.Phase != GameSession.ScreenState.Playing)
            {
                // Results, menus and briefings start from silence; nothing pooled leaks into them.
                foreach (Voice voice in voices) if (voice.Source.isPlaying) voice.Source.Stop();
                return;
            }
            bool probe = Time.unscaledTime >= nextProbe;
            if (probe) nextProbe = Time.unscaledTime + .15f;
            for (int i = 0; i < voices.Length; i++)
            {
                Voice voice = voices[i];
                if (voice.Cue == null || !voice.Source.isPlaying) continue;
                if (probe && voice.Cue.Spatial)
                {
                    voice.Blocked = Blocked(voice.Source.transform.position);
                    voice.Source.maxDistance = AudioRules.AudibleRange(voice.Cue.MaxDistance, voice.Blocked);
                }
                float cutoff = AudioRules.OcclusionCutoff(voice.Blocked);
                voice.Filter.enabled = voice.Blocked || voice.Filter.cutoffFrequency < AudioRules.OpenCutoffHz - 1f;
                if (voice.Filter.enabled)
                    voice.Filter.cutoffFrequency = AudioRules.Approach(voice.Filter.cutoffFrequency, cutoff, 60000f * Time.unscaledDeltaTime);
                voice.Source.volume = AudioRules.Approach(voice.Source.volume, Volume(voice), 4f * Time.unscaledDeltaTime);
            }
        }
    }
}
