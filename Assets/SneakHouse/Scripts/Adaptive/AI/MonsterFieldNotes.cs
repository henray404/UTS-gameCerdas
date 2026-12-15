namespace SneakHouse
{
    // Player-facing field notes, kept next to the rules they describe (MonsterRules.cs). Pure data for the UI.
    // Every line must stay true to GuardBrain + MonsterTraits; MonsterTacticsRulesTests checks the key claims.
    public static class MonsterFieldNotes
    {
        public struct Entry
        {
            public string Name, Short, Tell, Senses, Attack, Counterplay, Lamp;
        }

        // Order matches the Workshop field-notes list: Warden, Hare, Glutton, Crawler, Sentry Bull, Hollow Man.
        public const int Count = 6;

        public const string LampRule =
            "No monster fears your lamp. A monster that sees it, facing you with a clear line, comes to look where it was.";

        private static readonly Entry[] entries =
        {
            new Entry
            {
                Name = "The Warden",
                Short = "Rarely rests; narrow gaze. Pass at its side, lamp off in its corridor.",
                Tell = "Steady patrol loop. Stops and stares when something catches its eye.",
                Senses = "Narrow, long sight. Spots a lamp pointed its way from far off.",
                Attack = "Quick grab after a short wind-up.",
                Counterplay = "Slip past its side; it seldom pauses, but its loop is regular.",
                Lamp = "Notices a lamp aimed at it from about 1.5x its sight."
            },
            new Entry
            {
                Name = "The Hare",
                Short = "Goes to the exact spot of your last noise and listens. Sneak, or throw a can.",
                Tell = "Rushes to a sound, then freezes there for two seconds to listen.",
                Senses = "Sharp ears (1.4x), poor eyes. Always chases a can.",
                Attack = "Fast, light bite.",
                Counterplay = "Crouch to go silent; a can sends it to that exact spot.",
                Lamp = "Poor eyes: notices lamps only fairly close."
            },
            new Entry
            {
                Name = "The Glutton",
                Short = "Slow, hits hard, lunges late. Back away when the jaw opens.",
                Tell = "Low growl; the slowest wind-up of any monster.",
                Senses = "Ordinary sight and hearing.",
                Attack = "Long lunge with a long wind-up and a long recovery.",
                Counterplay = "Outrun it; step back during the wind-up; slip away while it recovers.",
                Lamp = "Ordinary."
            },
            new Entry
            {
                Name = "The Crawler",
                Short = "Sniffs hiding spots near fresh evidence. Break its trail before you hide.",
                Tell = "A long sniff at furniture before it opens it; you are warned when it is your spot.",
                Senses = "Dull hearing, low eyes. Checks hiding spots within about 3 m of fresh evidence.",
                Attack = "Low strike after a medium wind-up.",
                Counterplay = "Hide far from where it last saw or heard you, or wait until the trail is old.",
                Lamp = "Ordinary."
            },
            new Entry
            {
                Name = "Sentry Bull",
                Short = "Plants, locks a heading, then charges straight. Sidestep or turn a corner.",
                Tell = "Stops dead and winds up before every charge.",
                Senses = "Slightly narrow sight, slightly dull ears. Slow when not charging.",
                Attack = "Straight charge; it cannot steer once the heading is locked.",
                Counterplay = "Step out of the lane during the wind-up; it overshoots and needs time to recover.",
                Lamp = "Ordinary."
            },
            new Entry
            {
                Name = "The Hollow Man",
                Short = "Drawn to lamps from far away. A beam staggers it once, then it adapts.",
                Tell = "Wears your shape. Faster than you expect in the dark.",
                Senses = "Feels a beam on its body even from behind; sees lamps from twice its sight.",
                Attack = "Ordinary strike; fast in the dark.",
                Counterplay = "Keep the lamp off near it. In a chase, one held beam buys about 1.5 s; flicking it does not.",
                Lamp = "A held beam slows it for 1.5 s, then it ignores the beam for 5 s."
            }
        };

        public static Entry Get(int index) => entries[index < 0 ? 0 : index >= Count ? Count - 1 : index];

        // Field-notes order for each kind; Training (RL baseline) has no note.
        internal static int IndexOf(MonsterKind kind) => kind == MonsterKind.Training ? -1 : (int)kind;
    }
}
