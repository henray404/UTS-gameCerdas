using System;

namespace SneakHouse
{
    public enum AudioBus { Sfx = 0, Ambience = 1, Music = 2 }

    // What a cue tells the player. Warnings are mandatory information (an attack is coming) and are never
    // stolen, never shared with a scare, and always captioned.
    public enum CueRole { Warning = 0, Threat = 1, Info = 2, Interaction = 3, Step = 4, Ambient = 5, Scare = 6 }

    public enum MonsterVoiceKind { Warden = 0, Hare = 1, Glutton = 2, Crawler = 3, Bull = 4, Hollow = 5 }
    public enum MonsterSoundState { Idle = 0, Suspicious = 1, Aggro = 2, WindUp = 3, Lost = 4, Silent = 5 }
    public enum StepSurface { Wood = 0, Stair = 1, Porch = 2, Grass = 3 }

    public sealed class CueDef
    {
        public readonly string Id;
        public readonly string[] Clips;      // Resources paths under AudioRules.Root, no extension, lower-case
        public readonly CueRole Role;
        public readonly AudioBus Bus;
        public readonly float LevelDb;       // source gain; chosen from each clip's measured loudness (ffmpeg ebur128)
        public readonly float MinDistance;   // MaxDistance 0 = 2D
        public readonly float MaxDistance;
        public readonly float Cooldown;
        public readonly string Caption;      // null = no caption

        public CueDef(string id, string[] clips, CueRole role, AudioBus bus, float levelDb,
            float minDistance, float maxDistance, float cooldown, string caption)
        {
            Id = id; Clips = clips; Role = role; Bus = bus; LevelDb = levelDb;
            MinDistance = minDistance; MaxDistance = maxDistance; Cooldown = cooldown; Caption = caption;
        }

        public bool Spatial => MaxDistance > 0f;
        public int Priority => AudioRules.PriorityOf(Role);
    }

    // Pure audio rules: no UnityEngine dependency, covered by Tests/AudioRulesTests.cs.
    public static class AudioRules
    {
        public const string Root = "Horror/Audio/";
        // GuardBrain.Hear (SenseRules.WallMuffle) shrinks a footstep's noise radius by this factor when architecture
        // blocks the line. Monster sounds reaching the player through a wall use the same constant, so "it can hear me
        // through this wall" and "I can hear it through this wall" share one range.
        public const float WallHearingFactor = SoundPropagation.WallFactor;
        public const float OccludedCutoffHz = 1100f, OpenCutoffHz = 22000f;
        public const float SliderRangeDb = 40f;
        public const float JumpscareHeadroomDb = 6f;
        // Loudness references (integrated LUFS measured with ffmpeg ebur128 on the shipped clips, after Unity's import
        // peak-normalisation, at the code volumes in ChaseAtmosphere and MissionMusic).
        public const float ChaseBedLufs = -25f, ExplorationBedLufs = -31.6f, JumpscareClipLufs = -12.3f;
        public const int VoiceCap = 14;

        public static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : (float.IsNaN(value) ? 0f : value);
        public static float DbToGain(float db) => (float)Math.Pow(10.0, db / 20.0);
        public static float GainToDb(float gain) => gain <= 1e-5f ? -100f : (float)(20.0 * Math.Log10(gain));

        // A slider position (0..1) to a linear gain over a 40 dB range: half way is -20 dB, which sounds about half
        // as loud. Zero is true silence.
        public static float SliderToGain(float slider)
        {
            slider = Clamp01(slider);
            return slider <= .001f ? 0f : DbToGain((slider - 1f) * SliderRangeDb);
        }

        public static int PriorityOf(CueRole role)
        {
            switch (role)
            {
                case CueRole.Warning: return 100;
                case CueRole.Threat: return 80;
                case CueRole.Info: return 60;
                case CueRole.Interaction: return 50;
                case CueRole.Step: return 30;
                case CueRole.Ambient: return 20;
                default: return 10;
            }
        }

        // ---------------------------------------------------------------- player noise alignment
        // PlayerMotor emits walkingNoiseRadius / runningNoiseRadius to the guards and nothing while sneaking.
        // The step volume follows the same radius so a step that carries twice as far also sounds louder.
        // Running lands at about -29 LUFS (PlayerStepLevelDb on the peak-normalised pools), walking scales with
        // walkRadius / runRadius (-5.5 dB at the defaults 3.2 / 6), sneaking sits 14 dB under running and emits no noise.
        public const float PlayerStepLevelDb = -6.2f, SneakStepDb = -14f;
        public static float PlayerStepGain(bool sneaking, bool running, float walkRadius, float runRadius)
        {
            float run = DbToGain(PlayerStepLevelDb), sneak = run * DbToGain(SneakStepDb);
            if (sneaking) return sneak;
            float reference = Math.Max(.01f, runRadius);
            float radius = running ? runRadius : walkRadius;
            return Math.Max(sneak * 1.5f, run * Clamp01(radius / reference));
        }

        // ---------------------------------------------------------------- distance + occlusion
        public static float AudibleRange(float maxDistance, bool blocked) => blocked ? maxDistance * WallHearingFactor : maxDistance;

        // Linear rolloff to the audible range (Unity's Linear curve); a blocked line shortens the range like AI hearing.
        public static float DistanceGain(float distance, float minDistance, float maxDistance, bool blocked)
        {
            if (maxDistance <= 0f) return 1f;
            float range = AudibleRange(maxDistance, blocked);
            if (distance <= minDistance) return blocked ? .7f : 1f;
            if (distance >= range) return 0f;
            float g = 1f - (distance - minDistance) / Math.Max(.01f, range - minDistance);
            return Clamp01(g) * (blocked ? .7f : 1f);
        }

        public static float OcclusionCutoff(bool blocked) => blocked ? OccludedCutoffHz : OpenCutoffHz;

        // Smoothly approach a target without overshoot (used for occlusion so a doorway does not click).
        public static float Approach(float current, float target, float maxStep)
        {
            if (Math.Abs(target - current) <= maxStep) return target;
            return current + Math.Sign(target - current) * maxStep;
        }

        // ---------------------------------------------------------------- voice cap
        // Returns the voice to use for a new cue, or -1 to drop it. Free voices first; otherwise steal the lowest-priority
        // voice whose priority is below or equal to the request (oldest first). A warning is never replaced by anything
        // lower, and a request never steals a higher priority voice.
        public static int PickVoice(bool[] busy, int[] priority, float[] startedAt, int request)
        {
            int best = -1;
            for (int i = 0; i < busy.Length; i++)
                if (!busy[i]) return i;
            for (int i = 0; i < busy.Length; i++)
            {
                if (priority[i] > request) continue;
                if (best < 0 || priority[i] < priority[best] || (priority[i] == priority[best] && startedAt[i] < startedAt[best]))
                    best = i;
            }
            return best;
        }

        // Next clip in a pool that is not the previous one (no immediate repeats). roll in [0,1).
        public static int NextClip(int count, int previous, double roll)
        {
            if (count <= 0) return -1;
            if (count == 1) return 0;
            int pick = (int)(Math.Max(0, Math.Min(.999999, roll)) * (count - 1));
            if (previous >= 0 && previous < count && pick >= previous) pick++;
            return pick;
        }

        // ---------------------------------------------------------------- surfaces
        public static StepSurface SurfaceFor(string colliderName)
        {
            if (string.IsNullOrEmpty(colliderName)) return StepSurface.Wood;
            string n = colliderName.ToLowerInvariant();
            if (n.Contains("stair")) return StepSurface.Stair;
            if (n.Contains("courtyard") || n.Contains("garden") || n.Contains("lawn") || n.Contains("grass") || n.Contains("ground"))
                return StepSurface.Grass;
            if (n.Contains("porch") || n.Contains("deck")) return StepSurface.Porch;
            return StepSurface.Wood;
        }

        public static string StepPool(StepSurface surface)
        {
            switch (surface)
            {
                case StepSurface.Stair: return "Steps/stair";
                case StepSurface.Porch: return "Steps/porch";
                case StepSurface.Grass: return "Steps/grass";
                default: return "Steps/wood";
            }
        }

        public static int StepPoolSize(StepSurface surface) => surface == StepSurface.Wood ? 4 : 3;

        // ---------------------------------------------------------------- monsters
        // State from what the AI is doing. Attack = wind-up (the attack telegraph); chase = aggro; investigating,
        // searching or checking a hiding spot = suspicious; anything else = idle. Backing off after a hit (Retreat) is silent.
        public static MonsterSoundState Classify(bool attacking, bool chasing, bool tracking, bool retreating, float suspicion)
        {
            if (attacking) return MonsterSoundState.WindUp;
            if (retreating) return MonsterSoundState.Silent;
            if (chasing) return MonsterSoundState.Aggro;
            if (tracking || suspicion >= .5f) return MonsterSoundState.Suspicious;
            return MonsterSoundState.Idle;
        }

        // Adapter for GuardBrain.Cue (enum MonsterCue in Scripts/Adaptive/AI/MonsterRules.cs). Values are the enum
        // order: Idle, Suspicious (patrol stare), Alerted (investigate/search/check spot), Aggro (chase/charge run),
        // WindUp (attack wind-up or Bull plant), Strike (hit landed), Recover (retreat/stagger), Signature.
        public const int AiCueIdle = 0, AiCueSuspicious = 1, AiCueAlerted = 2, AiCueAggro = 3, AiCueWindUp = 4,
            AiCueStrike = 5, AiCueRecover = 6, AiCueSignature = 7;

        public static MonsterSoundState FromAiCue(int aiCue, MonsterSoundState current)
        {
            switch (aiCue)
            {
                case AiCueIdle: return MonsterSoundState.Idle;
                case AiCueSuspicious: case AiCueAlerted: return MonsterSoundState.Suspicious;
                case AiCueAggro: return MonsterSoundState.Aggro;
                case AiCueWindUp: return MonsterSoundState.WindUp;
                case AiCueStrike: return current;                       // the hit itself is the HUD/jumpscare's job
                case AiCueRecover: return MonsterSoundState.Silent;     // backing off after a hit: quiet
                // Signature = Bull charging, Hollow glare-staggered, inspecting a hiding spot, Hare listening.
                // Mid-pursuit it stays aggro (the Bull's run); otherwise it reads as searching.
                case AiCueSignature:
                    return current == MonsterSoundState.Aggro || current == MonsterSoundState.WindUp
                        ? MonsterSoundState.Aggro : MonsterSoundState.Suspicious;
                default: return MonsterSoundState.Idle;
            }
        }

        // Low-information transitions (curious, lost you) may not repeat within this window, so a suspicion value
        // hovering around a threshold cannot spam grunts. Aggro and wind-up are never held back.
        public const float SoftCueCooldown = 5f;
        public static bool IsSoftCue(MonsterSoundState cue) => cue == MonsterSoundState.Suspicious || cue == MonsterSoundState.Lost;

        // Which one-shot (if any) a state change deserves. Aggro -> Suspicious/Idle = "lost you".
        public static MonsterSoundState TransitionCue(MonsterSoundState from, MonsterSoundState to)
        {
            if (from == to) return MonsterSoundState.Silent;
            if (to == MonsterSoundState.WindUp) return MonsterSoundState.WindUp;
            if (to == MonsterSoundState.Aggro && from != MonsterSoundState.WindUp) return MonsterSoundState.Aggro;
            if (from == MonsterSoundState.Aggro && (to == MonsterSoundState.Suspicious || to == MonsterSoundState.Idle))
                return MonsterSoundState.Lost;
            if (to == MonsterSoundState.Suspicious && from == MonsterSoundState.Idle) return MonsterSoundState.Suspicious;
            return MonsterSoundState.Silent;
        }

        // Seconds until a monster may repeat a state's cue while the state holds (0 = no repeat).
        public static float RepeatInterval(MonsterSoundState state, double roll)
        {
            float r = (float)Math.Max(0, Math.Min(1, roll));
            switch (state)
            {
                case MonsterSoundState.Idle: return 8f + 6f * r;
                case MonsterSoundState.Suspicious: return 6f + 4f * r;
                case MonsterSoundState.Aggro: return 6f + 3f * r;
                default: return 0f;
            }
        }

        public static string KindKey(MonsterVoiceKind kind)
        {
            switch (kind)
            {
                case MonsterVoiceKind.Hare: return "hare";
                case MonsterVoiceKind.Glutton: return "glutton";
                case MonsterVoiceKind.Crawler: return "crawler";
                case MonsterVoiceKind.Bull: return "bull";
                case MonsterVoiceKind.Hollow: return "hollow";
                default: return "warden";
            }
        }

        public static string StateKey(MonsterSoundState state)
        {
            switch (state)
            {
                case MonsterSoundState.Suspicious: return "alert";
                case MonsterSoundState.Aggro: return "aggro";
                case MonsterSoundState.WindUp: return "windup";
                case MonsterSoundState.Lost: return "lost";
                case MonsterSoundState.Idle: return "idle";
                default: return null;
            }
        }

        public static string DisplayName(MonsterVoiceKind kind)
        {
            switch (kind)
            {
                case MonsterVoiceKind.Hare: return "The Hare";
                case MonsterVoiceKind.Glutton: return "The Glutton";
                case MonsterVoiceKind.Crawler: return "The Crawler";
                case MonsterVoiceKind.Bull: return "The Sentry Bull";
                case MonsterVoiceKind.Hollow: return "The Hollow Man";
                default: return "The Warden";
            }
        }

        private static readonly float[,] MonsterLevels =
        {
            //  idle   alert  aggro  windup lost
            { -14.7f, -10.4f, -9.3f, -2.5f, -12.7f },  // Warden
            { -9.9f, -10.5f, -11.2f, -1.2f, -9.6f },   // Hare
            { -13.9f, -13.8f, -10.5f, -2.8f, -12.8f }, // Glutton
            { -7.4f, -6.4f, -9.0f, -6.6f, -2.3f },     // Crawler
            { -12.0f, -10.5f, -8.5f, -1.7f, -9.6f },   // Bull
            { -19.8f, -19.3f, -10.2f, -4.9f, -21.4f }, // Hollow Man
        };

        // Caption labels: at most MaxCaptionWords words so they read at a glance. Wind-ups (Warning) are upper case.
        private static readonly string[,] MonsterCaptions =
        {
            //  idle               alert                 aggro              windup                 lost
            { "Warden grunts", "Warden suspicious", "Warden chasing", "WARDEN ATTACKING!", "Warden lost you" },
            { "Hare sniffs", "Hare suspicious", "Hare chasing", "HARE ATTACKING!", "Hare lost you" },
            { "Glutton gurgles", "Glutton suspicious", "Glutton chasing", "GLUTTON ATTACKING!", "Glutton lost you" },
            { "Crawler clicks", "Crawler suspicious", "Crawler chasing", "CRAWLER ATTACKING!", "Crawler lost you" },
            { "Bull snorts", "Bull locking on", "Bull chasing", "BULL CHARGING!", "Bull lost you" },
            { "Hollow whistle", "Whistle searching", "Hollow Man chasing", "HOLLOW MAN ATTACKING!", "Whistle fades" },
        };

        public const int MaxCaptionWords = 3;

        public static int WordCount(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int words = 0;
            bool inWord = false;
            foreach (char c in text)
            {
                bool space = char.IsWhiteSpace(c);
                if (!space && !inWord) words++;
                inWord = !space;
            }
            return words;
        }

        public static string ShortName(MonsterVoiceKind kind)
        {
            switch (kind)
            {
                case MonsterVoiceKind.Hare: return "Hare";
                case MonsterVoiceKind.Glutton: return "Glutton";
                case MonsterVoiceKind.Crawler: return "Crawler";
                case MonsterVoiceKind.Bull: return "Bull";
                case MonsterVoiceKind.Hollow: return "Hollow Man";
                default: return "Warden";
            }
        }

        private static readonly string[] ListeningCaptions = BuildSignature(" listening");
        private static readonly string[] InspectingCaptions = BuildSignature(" inspecting");
        private static string[] BuildSignature(string suffix)
        {
            var text = new string[6];
            for (int i = 0; i < text.Length; i++) text[i] = ShortName((MonsterVoiceKind)i) + suffix;
            return text;
        }

        // Caption for the AI's Signature cue (GuardBrain.Cue == Signature): the Hare freezing to listen at a noise,
        // any monster (the Crawler above all) inspecting a hiding spot. Null for signatures with no caption of their
        // own (the Bull's charge run and the Hollow Man's stagger are covered by the aggro/wind-up captions).
        // Cached strings: no allocation per call.
        public static string SignatureCaption(MonsterVoiceKind kind, bool listening, bool inspecting)
        {
            int k = (int)kind;
            if (k < 0 || k >= ListeningCaptions.Length) return null;
            return inspecting ? InspectingCaptions[k] : listening ? ListeningCaptions[k] : null;
        }

        // One immutable CueDef per (kind, state), built on first use: MonsterVoice.Say asks for one every few seconds
        // per monster and must not allocate a cue, its clip list and its id string each time.
        private static readonly CueDef[,] monsterCues = new CueDef[6, 5];

        public static CueDef MonsterCue(MonsterVoiceKind kind, MonsterSoundState state)
        {
            string key = StateKey(state);
            if (key == null) return null;
            int k = (int)kind, s = (int)state;
            if (k < 0 || k >= monsterCues.GetLength(0) || s < 0 || s >= monsterCues.GetLength(1)) return null;
            return monsterCues[k, s] ?? (monsterCues[k, s] = BuildMonsterCue(kind, state, key, k, s));
        }

        private static CueDef BuildMonsterCue(MonsterVoiceKind kind, MonsterSoundState state, string key, int k, int s)
        {
            string root = "Monsters/" + KindKey(kind) + "-" + key + "-";
            string[] clips = state == MonsterSoundState.Idle ? new[] { root + "0", root + "1" } : new[] { root + "0" };
            CueRole role = state == MonsterSoundState.WindUp ? CueRole.Warning
                : state == MonsterSoundState.Aggro ? CueRole.Threat : CueRole.Info;
            // Wind-ups carry far enough to matter in a corridor; idle tells are short-range so silence remains.
            float max = state == MonsterSoundState.Idle ? 12f : state == MonsterSoundState.Lost ? 14f : 18f;
            return new CueDef("monster-" + KindKey(kind) + "-" + key, clips, role, AudioBus.Sfx, MonsterLevels[k, s],
                1.2f, max, 0f, MonsterCaptions[k, s]);
        }

        // Footsteps per body: heavy (Warden, Glutton, Bull), light paws (Hare), chitin (Crawler), drag (Hollow Man).
        public static string MonsterStepPool(MonsterVoiceKind kind)
        {
            switch (kind)
            {
                case MonsterVoiceKind.Hare: return "Steps/monster-light";
                case MonsterVoiceKind.Crawler: return "Steps/monster-skitter";
                case MonsterVoiceKind.Hollow: return "Steps/monster-drag";
                default: return "Steps/monster-heavy";
            }
        }

        public static float MonsterStepPitch(MonsterVoiceKind kind) =>
            kind == MonsterVoiceKind.Glutton ? .82f : kind == MonsterVoiceKind.Bull ? 1.12f : 1f;

        public static float MonsterStepLevelDb(MonsterVoiceKind kind)
        {
            switch (kind)
            {
                case MonsterVoiceKind.Hare: return -5.5f;
                case MonsterVoiceKind.Crawler: return -5.1f;
                case MonsterVoiceKind.Hollow: return -10.1f;
                default: return -7.7f;
            }
        }

        // Quieter while patrolling, full in a chase; silent while winding up or retreating (the vocal carries the wind-up).
        public static float MonsterStepStateDb(MonsterSoundState state)
        {
            switch (state)
            {
                case MonsterSoundState.Aggro: return 0f;
                case MonsterSoundState.Suspicious: case MonsterSoundState.Lost: return -4f;
                case MonsterSoundState.Idle: return -6f;
                default: return -100f;
            }
        }

        public const float MonsterStepMaxDistance = 14f;

        // ---------------------------------------------------------------- jumpscare
        // Linear gain for a clip of clipLufs so that it lands at most headroomDb above the bed.
        public static float CappedGain(float clipLufs, float wantedGain, float bedLufs, float headroomDb)
        {
            float wanted = GainToDb(Clamp01(wantedGain));
            float allowed = bedLufs + headroomDb - clipLufs;
            return DbToGain(Math.Min(wanted, allowed));
        }

        // ---------------------------------------------------------------- captions
        // Where a sound is relative to the player's facing, for caption text ("left", "behind" ...).
        public static string Direction(float forwardX, float forwardZ, float toX, float toZ)
        {
            double f = Math.Sqrt(forwardX * forwardX + forwardZ * forwardZ), d = Math.Sqrt(toX * toX + toZ * toZ);
            if (f < 1e-4 || d < 1e-4) return "close";
            double cos = (forwardX * toX + forwardZ * toZ) / (f * d);
            double cross = forwardX * toZ - forwardZ * toX; // > 0: to the left (Unity: x right, z forward)
            if (cos > .707) return "ahead";
            if (cos < -.707) return "behind";
            return cross > 0 ? "left" : "right";
        }

        // ---------------------------------------------------------------- catalog
        private static CueDef Def(string id, string clip, CueRole role, AudioBus bus, float db, float min, float max,
            float cooldown, string caption) => new CueDef(id, new[] { clip }, role, bus, db, min, max, cooldown, caption);

        // Ambient scares: house sounds only. No creature vocals, no footsteps, nothing a monster also makes.
        public static readonly CueDef[] Scares =
        {
            Def("scare-knocking", "Scares/knocking", CueRole.Scare, AudioBus.Ambience, -6f, 3f, 26f, 0f, "Distant knocking"),
            Def("scare-thuds", "Scares/thuds", CueRole.Scare, AudioBus.Ambience, -7f, 3f, 26f, 0f, "Distant heavy thud"),
            Def("scare-door", "Scares/door-creak", CueRole.Scare, AudioBus.Ambience, -7f, 3f, 24f, 0f, "Distant door creaks"),
            Def("scare-scrape", "Scares/scrape", CueRole.Scare, AudioBus.Ambience, -11f, 3f, 24f, 0f, "Furniture scraping"),
            Def("scare-music-box", "Scares/music-box", CueRole.Scare, AudioBus.Ambience, -16f, 3f, 24f, 0f, "Music box plays"),
            Def("scare-child-laugh", "Scares/child-laugh", CueRole.Scare, AudioBus.Ambience, -21f, 3f, 24f, 0f, "Child laughing"),
            Def("scare-scream", "Scares/distant-scream", CueRole.Scare, AudioBus.Ambience, -22f, 3f, 30f, 0f, "Distant scream"),
            Def("scare-whispers", "Scares/whispers", CueRole.Scare, AudioBus.Ambience, -12f, 3f, 20f, 0f, "Whispers"),
        };

        // False (haunt) footsteps and the haunt door: labelled as phantom so a caption reader is never misled.
        public static readonly CueDef GhostSteps = new CueDef("haunt-steps",
            new[] { "Steps/ghost-0", "Steps/ghost-1", "Steps/ghost-2" }, CueRole.Scare, AudioBus.Ambience, -8.4f, 2.2f, 14f, 0f,
            "Phantom footsteps");
        public const string HauntDoorCaption = "Door swings alone";

        public static readonly CueDef[] Events =
        {
            Def("loot-pick", "estate-satchel", CueRole.Interaction, AudioBus.Sfx, -14f, 0f, 0f, .1f, null),
            Def("loot-drop", "Cues/loot-drop", CueRole.Interaction, AudioBus.Sfx, -10f, 1f, 8f, .1f, "Relic set down"),
            Def("battery", "Cues/battery", CueRole.Interaction, AudioBus.Sfx, -8f, 0f, 0f, .1f, "Flashlight recharged"),
            Def("pills", "Cues/pills", CueRole.Interaction, AudioBus.Sfx, -5.4f, 0f, 0f, .1f, "Pills taken"),
            Def("exit-confirm", "estate-latch", CueRole.Info, AudioBus.Sfx, -12f, 0f, 0f, .5f, "Carriage latch: press E again to leave"),
            Def("ritual-done", "Cues/ritual-done", CueRole.Info, AudioBus.Sfx, -8.6f, 0f, 0f, 1f, "Rite fulfilled: two bright chimes"),
            Def("extract-ready", "Cues/extract-ready", CueRole.Info, AudioBus.Sfx, -12.2f, 4f, 40f, 2f, "Carriage bell: the way out is open"),
            Def("monster-arrives", "Cues/monster-arrives", CueRole.Info, AudioBus.Sfx, -7.3f, 4f, 30f, 2f, "A door slams: something entered the house"),
            Def("low-battery", "Cues/low-battery", CueRole.Info, AudioBus.Sfx, -12.6f, 0f, 0f, 8f, "Flashlight sputters: battery low"),
            // Range equals the bell's AI noise radius (ArchiveRite: 24 m).
            Def("memorial-bell", "Cues/memorial-bell", CueRole.Info, AudioBus.Sfx, -8.2f, 3f, 24f, 1f, "The memorial bell tolls: monsters heard it"),
        };

        public static CueDef EventCue(string id)
        {
            foreach (CueDef cue in Events) if (cue.Id == id) return cue;
            return null;
        }

        public static readonly CueDef InteriorBed = Def("interior-tone", "Ambience/interior-tone", CueRole.Ambient, AudioBus.Ambience, -18.9f, 0f, 0f, 0f, null);
        public static readonly CueDef ExteriorBed = Def("exterior-wind", "Ambience/exterior-wind", CueRole.Ambient, AudioBus.Ambience, -18.8f, 0f, 0f, 0f, null);
        // Indoors the wind drops to ~-14 dB (through walls), outdoors the room tone fades out completely.
        public static float BedGain(bool interior, float indoors01)
        {
            indoors01 = Clamp01(indoors01);
            return interior ? indoors01 : 1f - .8f * indoors01;
        }
    }

    // Per-key cooldowns plus a global quiet window (used to keep scares away from real cues). Pure, time is passed in.
    public sealed class CueGate
    {
        private readonly System.Collections.Generic.Dictionary<string, float> next = new System.Collections.Generic.Dictionary<string, float>();
        public float QuietUntil { get; private set; } = float.NegativeInfinity;

        public bool Ready(string key, float now)
        {
            float at;
            return !next.TryGetValue(key, out at) || now >= at;
        }

        public bool TryPass(string key, float now, float cooldown)
        {
            if (!Ready(key, now)) return false;
            next[key] = now + Math.Max(0f, cooldown);
            return true;
        }

        public void Quiet(float now, float seconds) { QuietUntil = Math.Max(QuietUntil, now + seconds); }
        public bool IsQuiet(float now) => now < QuietUntil;
        public void Clear() { next.Clear(); QuietUntil = float.NegativeInfinity; }
    }
}
