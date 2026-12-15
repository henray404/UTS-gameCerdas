using System;
using System.Collections.Generic;

namespace SneakHouse
{
    // One monster in the Workshop field notes and the expedition briefing: what you notice, what to do.
    internal sealed class FieldNote
    {
        internal readonly string Name, Tell, Counter;
        internal FieldNote(string name, string tell, string counter) { Name = name; Tell = tell; Counter = counter; }
    }

    // Display table only; the AI area owns the behaviour and its MonsterFieldNotes text.
    internal static class ExpeditionFieldNotes
    {
        // Mirrors MonsterFieldNotes (AI area): Tell = Entry.Tell, Counter = Entry.Short. Keep in sync until the
        // integrator switches this table to read MonsterFieldNotes directly (see REPORT "Requests").
        internal const string LampRule =
            "No monster fears your lamp. A monster that sees it, facing you with a clear line, comes to look where it was.";

        private static readonly FieldNote[] Defaults =
        {
            new FieldNote("The Warden", "Steady patrol loop. Stops and stares when something catches its eye.",
                "Rarely rests; narrow gaze. Pass at its side, lamp off in its corridor."),
            new FieldNote("The Hare", "Rushes to a sound, then freezes there for two seconds to listen.",
                "Goes to the exact spot of your last noise and listens. Sneak, or throw a can."),
            new FieldNote("The Glutton", "Low growl; the slowest wind-up of any monster.",
                "Slow, hits hard, lunges late. Back away when the jaw opens."),
            new FieldNote("The Crawler", "A long sniff at furniture before it opens it; you are warned when it is your spot.",
                "Sniffs hiding spots near fresh evidence. Break its trail before you hide."),
            new FieldNote("Sentry Bull", "Stops dead and winds up before every charge.",
                "Plants, locks a heading, then charges straight. Sidestep or turn a corner."),
            new FieldNote("The Hollow Man", "Wears your shape. Faster than you expect in the dark.",
                "Drawn to lamps from far away. A beam staggers it once, then it adapts.")
        };

        private static FieldNote[] rows = Defaults;

        internal static IReadOnlyList<FieldNote> All => rows;

        internal static void Replace(FieldNote[] notes)
        {
            rows = notes != null && notes.Length > 0 ? (FieldNote[])notes.Clone() : Defaults;
        }

        internal static FieldNote Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (FieldNote note in rows)
                if (string.Equals(note.Name, name, StringComparison.OrdinalIgnoreCase)) return note;
            return null;
        }
    }
}
