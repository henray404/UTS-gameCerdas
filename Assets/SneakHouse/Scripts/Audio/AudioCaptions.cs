using System;
using UnityEngine;

namespace SneakHouse
{
    // Non-audio hints for key cues. The audio code raises captions; the HUD decides how to draw them
    // (ExpeditionUI in Expedition, GameSession.DrawCampaignCaption in Campaign).
    // Subscribe to Raised, or poll Latest/Recent from OnGUI. Captions are raised even when the audio buses are muted
    // and whatever the caption toggle says; consumers filter with Shows(caption), which applies the toggle
    // (AudioSettingsStore.Captions, exposed as Enabled) to non-warnings only: a Warning (monster wind-up) always shows.
    // GameSession forwards Raised to its HUD caption lane.
    public struct AudioCaption
    {
        public string Text;          // "BULL CHARGING!" (at most AudioRules.MaxCaptionWords words)
        public string Direction;     // "ahead" | "behind" | "left" | "right" | "close" | null (2D)
        public CueRole Role;         // Warning > Threat > Info > Interaction > ... (see AudioRules.PriorityOf)
        public int Priority;
        public float Time;           // Time.unscaledTime when raised
        public float Seconds;        // suggested display time
        public Vector3 Position;
        public bool Positional;
    }

    public static class AudioCaptions
    {
        public const int Capacity = 6;
        private static readonly AudioCaption[] ring = new AudioCaption[Capacity];
        private static int count, head;

        public static event Action<AudioCaption> Raised;
        public static bool Enabled => AudioSettingsStore.Captions;
        public static bool Shows(AudioCaption caption) => caption.Role == CueRole.Warning || Enabled;
        public static int Count => count;

        // Newest first: Recent(0) is the latest caption.
        public static AudioCaption Recent(int index) => ring[(head - 1 - index + Capacity * 2) % Capacity];
        public static bool TryLatest(float maxAge, out AudioCaption caption)
        {
            caption = count > 0 ? Recent(0) : default;
            return count > 0 && UnityEngine.Time.unscaledTime - caption.Time <= maxAge;
        }

        public static void Raise(CueDef cue, Vector3 position, Transform listener, string textOverride = null)
        {
            string text = textOverride ?? cue?.Caption;
            if (string.IsNullOrEmpty(text)) return;
            var caption = new AudioCaption
            {
                Text = text,
                Role = cue.Role,
                Priority = cue.Priority,
                Time = UnityEngine.Time.unscaledTime,
                Seconds = cue.Role == CueRole.Warning ? 1.6f : cue.Role == CueRole.Scare ? 2.2f : 3f,
                Position = position,
                Positional = cue.Spatial,
            };
            if (cue.Spatial && listener != null)
            {
                Vector3 to = position - listener.position;
                caption.Direction = to.sqrMagnitude < 1.2f ? "close"
                    : AudioRules.Direction(listener.forward.x, listener.forward.z, to.x, to.z);
            }
            ring[head] = caption;
            head = (head + 1) % Capacity;
            if (count < Capacity) count++;
            Raised?.Invoke(caption);
        }

        public static void Clear() { count = head = 0; }
    }
}
