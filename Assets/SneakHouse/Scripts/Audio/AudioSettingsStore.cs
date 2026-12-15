using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SneakHouse
{
    // Persistent volume sliders (0..1) and the caption toggle. New PlayerPrefs keys only; nothing existing is renamed.
    // Menu usage (SettingsPanel): read Master/Sfx/Ambience/Music for slider positions, assign on change, call Save() when the
    // menu closes. Master applies to AudioListener.volume immediately; the other buses are read by every audio script
    // through Gain(bus) each frame or when a sound starts.
    public static class AudioSettingsStore
    {
        public const string MasterKey = "SneakHouse.Audio.Master.v1";
        public const string SfxKey = "SneakHouse.Audio.Sfx.v1";
        public const string AmbienceKey = "SneakHouse.Audio.Ambience.v1";
        public const string MusicKey = "SneakHouse.Audio.Music.v1";
        public const string CaptionsKey = "SneakHouse.Audio.Captions.v1";
        public const float DefaultSlider = 1f;

        private static bool loaded, captions;
        private static readonly float[] sliders = new float[4];   // 0 master, 1 sfx, 2 ambience, 3 music
        private static readonly float[] gains = new float[4];

        public static event Action Changed;

        public static float Master { get => Get(0); set => Set(0, MasterKey, value); }
        public static float Sfx { get => Get(1); set => Set(1, SfxKey, value); }
        public static float Ambience { get => Get(2); set => Set(2, AmbienceKey, value); }
        public static float Music { get => Get(3); set => Set(3, MusicKey, value); }

        // Captions default on: they are the non-audio channel for warnings and the extraction cue.
        public static bool Captions
        {
            get { Load(); return captions; }
            set
            {
                Load();
                if (captions == value) return;
                captions = value;
                PlayerPrefs.SetInt(CaptionsKey, value ? 1 : 0);
                Changed?.Invoke();
            }
        }

        public static float Gain(AudioBus bus) { Load(); return gains[1 + (int)bus]; }

        public static void Save() { PlayerPrefs.Save(); }

        public static void ResetDefaults()
        {
            Master = Sfx = Ambience = Music = DefaultSlider;
            Captions = true;
            Save();
        }

        // Applies the stored master volume. Runs on boot (before the first scene) and after every scene load, so a
        // reload never resets it; HorrorDirector.Start also calls it. The other buses are read live through Gain().
        public static void Apply() { Load(); AudioListener.volume = gains[0]; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            loaded = false;                 // re-read PlayerPrefs even when domain reload is off in the editor
            Changed = null;
            Apply();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply();

        private static float Get(int index) { Load(); return sliders[index]; }

        private static void Set(int index, string key, float value)
        {
            Load();
            value = AudioRules.Clamp01(value);
            if (Mathf.Approximately(sliders[index], value)) return;
            sliders[index] = value;
            gains[index] = AudioRules.SliderToGain(value);
            PlayerPrefs.SetFloat(key, value);
            if (index == 0) AudioListener.volume = gains[0];
            Changed?.Invoke();
        }

        private static void Load()
        {
            if (loaded) return;
            loaded = true;
            string[] keys = { MasterKey, SfxKey, AmbienceKey, MusicKey };
            for (int i = 0; i < keys.Length; i++)
            {
                sliders[i] = AudioRules.Clamp01(PlayerPrefs.GetFloat(keys[i], DefaultSlider));
                gains[i] = AudioRules.SliderToGain(sliders[i]);
            }
            captions = PlayerPrefs.GetInt(CaptionsKey, 1) != 0;
        }
    }
}
