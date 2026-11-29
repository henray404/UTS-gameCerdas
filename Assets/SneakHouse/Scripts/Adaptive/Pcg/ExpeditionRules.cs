using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]

namespace SneakHouse.Pcg
{
    internal static class ExpeditionRules
    {
        internal const int SlotCount = 4;

        internal static int LootValue(int depth) => 24 + 6 * Math.Min(depth, 6);
        internal static int Quota(int day) => 96 + 12 * (Math.Min(day, 5) - 1);
        internal static int RoomCount(int day) => 12 + 2 * Math.Min(2, (day - 1) / 2);
        internal static float Difficulty(int day) => .22f + .13f * (Math.Min(day, 6) - 1);
        internal static int NextDay(int day, bool won) => won ? Math.Min(day, int.MaxValue - 1) + 1 : 1;
    }
}
