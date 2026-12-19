using System;

namespace SneakHouse
{
    internal static class SignatureRules
    {
        internal static bool Prefer(bool strike, bool inspection, float distance, ref int rank, ref float nearest)
        {
            int priority = strike ? 3 : inspection ? 2 : 1;
            if (priority < rank || (priority == rank && distance >= nearest)) return false;
            rank = priority;
            nearest = distance;
            return true;
        }

        private static float Smooth(float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        internal static void Grade(float sanity, out float vignette, out float desaturation)
        {
            float mild = Smooth((.7f - sanity) / .3f);
            float severe = Smooth((.4f - sanity) / .25f);
            vignette = .08f * mild + .04f * severe + .03f * Smooth((.15f - sanity) / .15f);
            desaturation = .05f * (mild + severe);
        }

        internal static float Stomp(bool locked, float progress)
        {
            float elapsed = (progress - ChargeRules.LockAtFraction) * ChargeRules.WindupSec;
            return locked && elapsed > 0 && elapsed < .12f ? (float)Math.Sin(Math.PI * elapsed / .12f) : 0;
        }

        internal static float Ghost(bool glared, float now, GlareState glare) =>
            glared && now >= glare.AdaptedUntil ? .5f + .5f * Smooth(glare.LitSec / GlareRules.GlareMaxSec) : 0;
    }
}
