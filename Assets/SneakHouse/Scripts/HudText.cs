using System;

namespace SneakHouse
{
    // OnGUI runs at least twice a frame, so a HUD label built with $"..." allocates every pass.
    // HudText keeps the last string and rebuilds it only when one of the numbers it shows changes.
    // Pass a lambda that captures nothing: the compiler caches those, so a cache hit allocates nothing.
    internal sealed class HudText
    {
        private int a, b, c;
        private string text, prefix, separator, suffix;

        internal string Get(int x, Func<int, string> build)
        {
            if (text != null && x == a && b == 0 && c == 0) return text;
            a = x; b = c = 0;
            text = build(x);
            return text;
        }

        // head + gap + x + tail, for labels whose words come from an object (the lambda forms would capture it).
        // Pass literals or cached strings: the cache compares them by reference.
        internal string Get(string head, string gap, int x, string tail)
        {
            if (text != null && x == a && ReferenceEquals(head, prefix) && ReferenceEquals(gap, separator) &&
                ReferenceEquals(tail, suffix)) return text;
            a = x; prefix = head; separator = gap; suffix = tail;
            text = head + gap + x + tail;
            return text;
        }

        internal string Get(int x, int y, int z, Func<int, int, int, string> build)
        {
            if (text != null && x == a && y == b && z == c) return text;
            a = x; b = y; c = z;
            text = build(x, y, z);
            return text;
        }

        // Keep the scaled value single-precision: Mono may widen .345f * 100 to just below 34.5.
        internal static int Percent(float fraction) => (int)MathF.Round(fraction * 100f, MidpointRounding.AwayFromZero);
    }
}
