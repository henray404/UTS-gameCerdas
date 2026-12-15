using UnityEngine;

namespace SneakHouse
{
    [DisallowMultipleComponent]
    public class FootstepSurface : MonoBehaviour
    {
        public AudioClip[] clips = new AudioClip[0];

        public static AudioClip ClipAt(Vector3 position, int step, AudioClip fallback) =>
            ClipAt(position, step, fallback, out _);

        // Authored clips on the floor collider, else the fallback. surface reports the collider-name class so callers
        // without authored clips can pick a pool (AudioRules.SurfaceFor).
        public static AudioClip ClipAt(Vector3 position, int step, AudioClip fallback, out StepSurface surface)
        {
            surface = StepSurface.Wood;
            if (Physics.Raycast(position + Vector3.up * .25f, Vector3.down, out RaycastHit hit,
                .85f, 1 << 8, QueryTriggerInteraction.Ignore))
            {
                surface = AudioRules.SurfaceFor(hit.collider.name);
                FootstepSurface authored = hit.collider.GetComponent<FootstepSurface>();
                if (authored != null && authored.clips.Length > 0)
                    return authored.clips[step % authored.clips.Length] ?? fallback;
            }
            return fallback;
        }
    }
}
