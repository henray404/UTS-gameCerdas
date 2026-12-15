namespace SneakHouse
{
    internal enum NoticeLevel { Tip = 0, Info = 1, Warning = 2, Danger = 3 }

    // The single notification channel of the HUD. One notice is visible at a time:
    // a more urgent notice takes over at once, a waiting notice cuts the visible one to MinSeconds,
    // repeats only refresh, and notices that waited too long are dropped instead of arriving out of context.
    // A tip is not cut short by another tip (TipMinSeconds): two tips in a row both get time to be read.
    // An optional tag (e.g. a LoopTip bit) and ShownFor let the caller see how long a notice was really on screen.
    // Allocation-free after construction; pure C# so Tests/UiLayoutTests.cs covers it.
    internal sealed class NoticeQueue
    {
        internal const float ShowSeconds = 3f, MinSeconds = 1.25f, StaleSeconds = 4.5f, TipMinSeconds = 2.5f;
        internal const int Capacity = 4;

        private struct Entry
        {
            internal string Text;
            internal NoticeLevel Level;
            internal float Queued;
            internal int Tag;
        }

        private readonly Entry[] waiting = new Entry[Capacity];
        private int count;
        private Entry current;
        private bool visible;
        private float shownAt, until;

        internal string Text => visible ? current.Text : null;
        internal NoticeLevel Level => current.Level;
        internal int Waiting => count;
        // Tag of the visible notice (0 = none or untagged) and how long it has been on screen.
        internal int VisibleTag => visible ? current.Tag : 0;
        internal float ShownFor(float now) => visible ? now - shownAt : 0f;

        internal void Clear()
        {
            visible = false;
            count = 0;
        }

        internal void Push(string text, NoticeLevel level, float now, int tag = 0)
        {
            if (string.IsNullOrEmpty(text)) return;
            Advance(now);
            if (visible && current.Text == text)
            {
                if (level > current.Level) current.Level = level;
                until = now + ShowSeconds;
                return;
            }
            for (int i = 0; i < count; i++)
            {
                if (waiting[i].Text != text) continue;
                if (level > waiting[i].Level) Remove(i);
                else return;
                break;
            }
            var entry = new Entry { Text = text, Level = level, Queued = now, Tag = tag };
            if (!visible) { Show(entry, now); return; }
            if (level > current.Level)
            {
                // A notice interrupted before it could be read goes back into the queue.
                if (now - shownAt < MinSeconds)
                {
                    Entry back = current;
                    back.Queued = now;
                    Insert(back);
                }
                Show(entry, now);
                return;
            }
            Insert(entry);
            Advance(now);
        }

        // Call once per frame (or before reading Text).
        internal void Advance(float now)
        {
            if (visible && count > 0) until = System.Math.Min(until, shownAt + CutAfter());
            while (visible && now >= until)
            {
                visible = false;
                while (count > 0)
                {
                    Entry next = waiting[0];
                    Remove(0);
                    if (now - next.Queued > StaleSeconds) continue;
                    Show(next, now);
                    if (count > 0) until = System.Math.Min(until, shownAt + CutAfter());
                    break;
                }
            }
        }

        // How long the visible notice stays once something is waiting: a tip followed by another tip keeps
        // TipMinSeconds, anything else MinSeconds.
        private float CutAfter() =>
            current.Level == NoticeLevel.Tip && waiting[0].Level == NoticeLevel.Tip ? TipMinSeconds : MinSeconds;

        private void Show(Entry entry, float now)
        {
            current = entry;
            visible = true;
            shownAt = now;
            until = now + ShowSeconds;
        }

        // Highest level first, first-in-first-out within a level. A full queue drops its least urgent, oldest entry.
        private void Insert(Entry entry)
        {
            if (count == Capacity)
            {
                int drop = 0;
                for (int i = 1; i < count; i++)
                    if (waiting[i].Level < waiting[drop].Level ||
                        (waiting[i].Level == waiting[drop].Level && waiting[i].Queued < waiting[drop].Queued)) drop = i;
                if (waiting[drop].Level > entry.Level) return;
                Remove(drop);
            }
            int at = count;
            while (at > 0 && waiting[at - 1].Level < entry.Level) at--;
            for (int i = count; i > at; i--) waiting[i] = waiting[i - 1];
            waiting[at] = entry;
            count++;
        }

        private void Remove(int index)
        {
            for (int i = index; i < count - 1; i++) waiting[i] = waiting[i + 1];
            count--;
            waiting[count] = default;
        }
    }
}
