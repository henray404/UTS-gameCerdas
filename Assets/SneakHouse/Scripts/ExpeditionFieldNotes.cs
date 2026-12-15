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

    // Display view of the AI area's MonsterFieldNotes (the single source of truth): Tell = Entry.Tell,
    // Counter = Entry.Short. Built once from that table, so menus, the briefing and the Workshop can never drift
    // from the behaviour notes, even before a GameSession exists.
    internal static class ExpeditionFieldNotes
    {
        internal const string LampRule = MonsterFieldNotes.LampRule;

        private static readonly FieldNote[] rows = Build();

        internal static IReadOnlyList<FieldNote> All => rows;

        private static FieldNote[] Build()
        {
            var notes = new FieldNote[MonsterFieldNotes.Count];
            for (int i = 0; i < notes.Length; i++)
            {
                MonsterFieldNotes.Entry entry = MonsterFieldNotes.Get(i);
                notes[i] = new FieldNote(entry.Name, entry.Tell, entry.Short);
            }
            return notes;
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
