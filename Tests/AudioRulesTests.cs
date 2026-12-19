using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SneakHouse;

// Pure audio rules (Scripts/Audio/AudioRules.cs). Optional argument: project directory, to check that every
// referenced Resources clip exists with exact (Linux) case and a valid .meta.
public static class AudioRulesTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }
    private static bool Near(float a, float b, float eps = 1e-3f) => Math.Abs(a - b) <= eps;

    private static IEnumerable<CueDef> MonsterCues()
    {
        foreach (MonsterVoiceKind kind in Enum.GetValues(typeof(MonsterVoiceKind)))
            foreach (MonsterSoundState state in Enum.GetValues(typeof(MonsterSoundState)))
            {
                CueDef cue = AudioRules.MonsterCue(kind, state);
                if (cue != null) yield return cue;
            }
    }

    private static IEnumerable<string> StepClips()
    {
        foreach (StepSurface surface in Enum.GetValues(typeof(StepSurface)))
            for (int i = 0; i < AudioRules.StepPoolSize(surface); i++) yield return AudioRules.StepPool(surface) + "-" + i;
        foreach (MonsterVoiceKind kind in Enum.GetValues(typeof(MonsterVoiceKind)))
            for (int i = 0; i < 3; i++) yield return AudioRules.MonsterStepPool(kind) + "-" + i;
    }

    private static IEnumerable<CueDef> AllCues() =>
        MonsterCues().Concat(AudioRules.Scares).Concat(AudioRules.Events)
            .Concat(new[] { AudioRules.GhostSteps, AudioRules.ExteriorBed });

    public static int Main(string[] args)
    {
        // ---- volume mapping
        Check(AudioRules.SliderToGain(0f) == 0f, "Slider 0 is silence");
        Check(Near(AudioRules.SliderToGain(1f), 1f), "Slider 1 is unity gain");
        Check(Near(AudioRules.SliderToGain(.5f), .1f), "Slider .5 is -20 dB");
        Check(AudioRules.SliderToGain(-3f) == 0f && Near(AudioRules.SliderToGain(4f), 1f), "Slider clamps");
        Check(AudioRules.SliderToGain(float.NaN) == 0f, "NaN slider is silence, not NaN volume");
        float last = -1f;
        for (int i = 0; i <= 20; i++)
        {
            float g = AudioRules.SliderToGain(i / 20f);
            Check(g >= last, "Slider mapping is monotonic at " + i);
            last = g;
        }
        Check(Near(AudioRules.GainToDb(AudioRules.DbToGain(-12f)), -12f), "dB round trip");

        // ---- player step loudness follows the AI noise radius
        float run = AudioRules.PlayerStepGain(false, true, 3.2f, 6f);
        float walk = AudioRules.PlayerStepGain(false, false, 3.2f, 6f);
        float sneak = AudioRules.PlayerStepGain(true, false, 3.2f, 6f);
        Check(sneak > 0f && sneak < walk && walk < run, "sneak < walk < run");
        Check(Near(walk / run, 3.2f / 6f), "walk/run gain equals walk/run noise radius");
        Check(Near(run, AudioRules.DbToGain(AudioRules.PlayerStepLevelDb)), "running uses the measured step level");
        Check(Near(AudioRules.GainToDb(sneak / run), AudioRules.SneakStepDb), "sneak sits 14 dB under running");
        Check(AudioRules.PlayerStepGain(false, false, 4.5f, 6f) > walk, "a louder walking radius (tuning) is audible too");
        Check(AudioRules.PlayerStepGain(false, false, 0f, 6f) >= sneak, "walking is never quieter than sneaking");

        // ---- distance + occlusion share the AI wall factor
        Check(AudioRules.WallHearingFactor == SoundPropagation.WallFactor, "same constant as GuardBrain.Hear (SenseRules.WallMuffle)");
        float walled = 14f * SoundPropagation.WallFactor;
        Check(AudioRules.DistanceGain(10f, 1f, 14f, false) > 0f, "open line: audible at 10 m of 14");
        Check(AudioRules.DistanceGain(walled + .1f, 1f, 14f, true) == 0f, "behind a wall: range is 14 * wall factor");
        Check(AudioRules.DistanceGain(walled - .1f, 1f, 14f, true) > 0f, "behind a wall: just inside the shortened range");
        Check(AudioRules.DistanceGain(.5f, 1f, 14f, false) == 1f && AudioRules.DistanceGain(.5f, 1f, 14f, true) < 1f,
            "a wall still muffles at point blank");
        Check(AudioRules.DistanceGain(100f, 1f, 0f, false) == 1f, "2D cues ignore distance");
        Check(AudioRules.OcclusionCutoff(true) < AudioRules.OcclusionCutoff(false), "occluded is low-passed");
        Check(AudioRules.Approach(0f, 10f, 3f) == 3f && AudioRules.Approach(9f, 10f, 3f) == 10f, "approach without overshoot");
        // A bell behind walls carries 24 m * wall factor for monsters (SenseRules) and for the player alike.
        float bellRange = AudioRules.EventCue("memorial-bell").MaxDistance;
        float bellWalled = bellRange * SoundPropagation.WallFactor;
        Check(Near(bellRange, 24f), "memorial bell audible range equals its 24 m AI noise radius");
        Check(AudioRules.DistanceGain(bellWalled + .5f, 3f, bellRange, true) == 0f && AudioRules.DistanceGain(bellWalled - .5f, 3f, bellRange, true) > 0f,
            "bell through walls: same wall cut-off as the guards");

        // ---- voice cap
        var busy = new bool[4]; var prio = new int[4]; var started = new float[4];
        Check(AudioRules.PickVoice(busy, prio, started, 30) == 0, "free voice first");
        for (int i = 0; i < 4; i++) { busy[i] = true; prio[i] = 30; started[i] = i; }
        prio[1] = 100; prio[2] = 20; started[2] = 5f;
        Check(AudioRules.PickVoice(busy, prio, started, 30) == 2, "steal the lowest priority voice");
        prio[2] = 30;
        Check(AudioRules.PickVoice(busy, prio, started, 30) == 0, "equal priority: oldest");
        Check(AudioRules.PickVoice(busy, prio, started, 10) == -1, "a scare never steals a footstep");
        for (int i = 0; i < 4; i++) prio[i] = 100;
        Check(AudioRules.PickVoice(busy, prio, started, AudioRules.PriorityOf(CueRole.Step)) == -1, "warnings are never stolen by steps");
        Check(AudioRules.PickVoice(busy, prio, started, AudioRules.PriorityOf(CueRole.Warning)) >= 0, "a new warning may replace an old one");
        Check(AudioRules.PriorityOf(CueRole.Warning) > AudioRules.PriorityOf(CueRole.Threat) &&
              AudioRules.PriorityOf(CueRole.Threat) > AudioRules.PriorityOf(CueRole.Info) &&
              AudioRules.PriorityOf(CueRole.Step) > AudioRules.PriorityOf(CueRole.Scare), "priority order");

        // ---- variation without immediate repeats
        var rng = new Random(7);
        int prev = -1; var seen = new HashSet<int>();
        for (int i = 0; i < 400; i++)
        {
            int pick = AudioRules.NextClip(4, prev, rng.NextDouble());
            Check(pick >= 0 && pick < 4 && pick != prev, "no immediate repeat (" + i + ")");
            seen.Add(pick); prev = pick;
        }
        Check(seen.Count == 4, "every clip of a pool is used");
        Check(AudioRules.NextClip(1, 0, .9) == 0 && AudioRules.NextClip(0, -1, .5) == -1, "single and empty pools");
        Check(AudioRules.NextClip(3, 2, .9999999) == 1 && AudioRules.NextClip(3, 0, 0) == 1, "pool edges");

        // ---- surfaces from collider names (Expedition and Campaign)
        Check(AudioRules.SurfaceFor("Floor") == StepSurface.Wood, "room floor");
        Check(AudioRules.SurfaceFor("Stair walking surface") == StepSurface.Stair, "annex stairs");
        Check(AudioRules.SurfaceFor("Entrance porch") == StepSurface.Porch, "porch");
        Check(AudioRules.SurfaceFor("Annex decking") == StepSurface.Porch, "annex decking boards");
        Check(AudioRules.SurfaceFor("Courtyard ground") == StepSurface.Grass, "campaign courtyard");
        Check(AudioRules.SurfaceFor("Living floor") == StepSurface.Wood && AudioRules.SurfaceFor(null) == StepSurface.Wood, "fallback wood");
        Check(AudioRules.SurfaceFor("STAIR") == StepSurface.Stair, "case-insensitive");

        // ---- monster states and transition cues
        Check(AudioRules.Classify(true, true, false, false, 1f) == MonsterSoundState.WindUp, "attack = wind-up");
        Check(AudioRules.Classify(false, true, false, false, 1f) == MonsterSoundState.Aggro, "chase = aggro");
        Check(AudioRules.Classify(false, false, true, false, 0f) == MonsterSoundState.Suspicious, "investigate = suspicious");
        Check(AudioRules.Classify(false, false, false, false, .6f) == MonsterSoundState.Suspicious, "high suspicion = suspicious");
        Check(AudioRules.Classify(false, false, false, true, 1f) == MonsterSoundState.Silent, "retreat after a hit is silent");
        Check(AudioRules.Classify(false, false, false, false, .1f) == MonsterSoundState.Idle, "patrol = idle");
        Check(AudioRules.TransitionCue(MonsterSoundState.Idle, MonsterSoundState.Aggro) == MonsterSoundState.Aggro, "spotted: roar");
        Check(AudioRules.TransitionCue(MonsterSoundState.Aggro, MonsterSoundState.WindUp) == MonsterSoundState.WindUp, "wind-up always cued");
        Check(AudioRules.TransitionCue(MonsterSoundState.WindUp, MonsterSoundState.Aggro) == MonsterSoundState.Silent, "no re-roar after each swing");
        Check(AudioRules.TransitionCue(MonsterSoundState.Aggro, MonsterSoundState.Suspicious) == MonsterSoundState.Lost, "chase ends: lost you");
        Check(AudioRules.TransitionCue(MonsterSoundState.Aggro, MonsterSoundState.Idle) == MonsterSoundState.Lost, "chase ends to patrol: lost you");
        Check(AudioRules.TransitionCue(MonsterSoundState.Idle, MonsterSoundState.Suspicious) == MonsterSoundState.Suspicious, "curious");
        Check(AudioRules.TransitionCue(MonsterSoundState.Suspicious, MonsterSoundState.Idle) == MonsterSoundState.Silent, "calming down is silent");
        Check(AudioRules.TransitionCue(MonsterSoundState.Silent, MonsterSoundState.Idle) == MonsterSoundState.Silent, "recovering is silent");
        Check(AudioRules.RepeatInterval(MonsterSoundState.WindUp, .5) == 0f && AudioRules.RepeatInterval(MonsterSoundState.Lost, .5) == 0f,
            "one-shot states never repeat");
        float idleMin = AudioRules.RepeatInterval(MonsterSoundState.Idle, 0), idleMax = AudioRules.RepeatInterval(MonsterSoundState.Idle, 1);
        Check(idleMin >= 8f && idleMax <= 14f, "idle tells leave 8-14 s of silence");
        Check(AudioRules.MonsterStepStateDb(MonsterSoundState.Idle) < AudioRules.MonsterStepStateDb(MonsterSoundState.Aggro), "patrol steps quieter than chase");
        Check(AudioRules.MonsterStepStateDb(MonsterSoundState.WindUp) <= -99f, "no steps over a wind-up");

        // ---- adapter for the AI area's GuardBrain.Cue (MonsterCue enum order)
        Check(AudioRules.FromAiCue(AudioRules.AiCueIdle, MonsterSoundState.Aggro) == MonsterSoundState.Idle, "ai idle");
        Check(AudioRules.FromAiCue(AudioRules.AiCueSuspicious, MonsterSoundState.Idle) == MonsterSoundState.Suspicious &&
              AudioRules.FromAiCue(AudioRules.AiCueAlerted, MonsterSoundState.Idle) == MonsterSoundState.Suspicious, "ai stare/alerted");
        Check(AudioRules.FromAiCue(AudioRules.AiCueAggro, MonsterSoundState.Idle) == MonsterSoundState.Aggro, "ai aggro");
        Check(AudioRules.FromAiCue(AudioRules.AiCueWindUp, MonsterSoundState.Aggro) == MonsterSoundState.WindUp, "ai wind-up / bull plant");
        Check(AudioRules.FromAiCue(AudioRules.AiCueStrike, MonsterSoundState.WindUp) == MonsterSoundState.WindUp, "strike keeps state");
        Check(AudioRules.FromAiCue(AudioRules.AiCueRecover, MonsterSoundState.Aggro) == MonsterSoundState.Silent, "recover is quiet");
        Check(AudioRules.FromAiCue(AudioRules.AiCueSignature, MonsterSoundState.WindUp) == MonsterSoundState.Aggro, "bull charge run stays aggro");
        Check(AudioRules.TransitionCue(MonsterSoundState.WindUp,
              AudioRules.FromAiCue(AudioRules.AiCueSignature, MonsterSoundState.WindUp)) == MonsterSoundState.Silent, "no roar on charge release");
        Check(AudioRules.FromAiCue(AudioRules.AiCueSignature, MonsterSoundState.Idle) == MonsterSoundState.Suspicious, "listening/inspecting reads as searching");
        Check(AudioRules.FromAiCue(99, MonsterSoundState.Aggro) == MonsterSoundState.Idle, "unknown cue -> idle");
        Check(AudioRules.IsSoftCue(MonsterSoundState.Suspicious) && AudioRules.IsSoftCue(MonsterSoundState.Lost) &&
              !AudioRules.IsSoftCue(MonsterSoundState.WindUp) && !AudioRules.IsSoftCue(MonsterSoundState.Aggro), "only soft cues are held back");

        // ---- no fake cue identical to a mandatory warning
        var warnings = new HashSet<string>(MonsterCues().Where(c => c.Role == CueRole.Warning).SelectMany(c => c.Clips));
        var others = new HashSet<string>(AllCues().Where(c => c.Role != CueRole.Warning).SelectMany(c => c.Clips).Concat(StepClips()));
        Check(warnings.Count == 6, "one distinct wind-up clip per monster (" + warnings.Count + ")");
        Check(!warnings.Overlaps(others), "no warning clip is reused by any other cue, scare or step");
        foreach (MonsterVoiceKind kind in Enum.GetValues(typeof(MonsterVoiceKind)))
        {
            CueDef windup = AudioRules.MonsterCue(kind, MonsterSoundState.WindUp);
            Check(windup.Role == CueRole.Warning && windup.Spatial && !string.IsNullOrEmpty(windup.Caption), "wind-up warning + caption: " + kind);
            Check(AudioRules.MonsterCue(kind, MonsterSoundState.Silent) == null, "silent has no cue: " + kind);
            Check(AudioRules.MonsterCue(kind, MonsterSoundState.Idle).Clips.Length == 2, "two idle variations: " + kind);
            foreach (MonsterSoundState state in Enum.GetValues(typeof(MonsterSoundState)))
                Check(ReferenceEquals(AudioRules.MonsterCue(kind, state), AudioRules.MonsterCue(kind, state)),
                    "monster cue is built once and reused (no allocation per Say): " + kind + " " + state);
        }
        Check(AudioRules.MonsterCue((MonsterVoiceKind)99, MonsterSoundState.Aggro) == null &&
              AudioRules.MonsterCue(MonsterVoiceKind.Warden, (MonsterSoundState)99) == null, "unknown kind or state has no cue");
        // ---- caption labels: short, and present for every cue the player must not miss
        foreach (MonsterVoiceKind kind in Enum.GetValues(typeof(MonsterVoiceKind)))
        {
            foreach (MonsterSoundState state in new[] { MonsterSoundState.Idle, MonsterSoundState.Suspicious,
                MonsterSoundState.Aggro, MonsterSoundState.WindUp, MonsterSoundState.Lost })
            {
                string label = AudioRules.MonsterCue(kind, state).Caption;
                Check(AudioRules.WordCount(label) >= 1 && AudioRules.WordCount(label) <= AudioRules.MaxCaptionWords,
                    "monster caption has 1-3 words: " + kind + " " + state + " '" + label + "'");
            }
            Check(AudioRules.MonsterCue(kind, MonsterSoundState.WindUp).Caption ==
                  AudioRules.MonsterCue(kind, MonsterSoundState.WindUp).Caption.ToUpperInvariant(), "wind-up caption is upper case: " + kind);
            string inspecting = AudioRules.SignatureCaption(kind, false, true);
            Check(inspecting != null && inspecting.EndsWith(" inspecting") && AudioRules.WordCount(inspecting) <= AudioRules.MaxCaptionWords,
                "inspecting caption: " + kind);
            Check(ReferenceEquals(inspecting, AudioRules.SignatureCaption(kind, true, true)), "inspecting wins and is cached: " + kind);
            Check(AudioRules.SignatureCaption(kind, false, false) == null, "no caption for other signatures: " + kind);
        }
        Check(AudioRules.SignatureCaption(MonsterVoiceKind.Hare, true, false) == "Hare listening", "Hare listening caption");
        Check(AudioRules.SignatureCaption(MonsterVoiceKind.Crawler, false, true) == "Crawler inspecting", "Crawler inspecting caption");
        Check(AudioRules.SignatureCaption((MonsterVoiceKind)99, true, true) == null, "unknown kind has no signature caption");
        Check(AudioRules.MonsterCue(MonsterVoiceKind.Bull, MonsterSoundState.Aggro).Role == CueRole.Threat &&
              AudioRules.MonsterCue(MonsterVoiceKind.Bull, MonsterSoundState.Aggro).Caption != null, "aggro onset is captioned");
        foreach (CueDef scare in AudioRules.Scares.Concat(new[] { AudioRules.GhostSteps }))
            Check(AudioRules.WordCount(scare.Caption) >= 1 && AudioRules.WordCount(scare.Caption) <= AudioRules.MaxCaptionWords,
                "scare caption has 1-3 words: " + scare.Id);
        Check(AudioRules.WordCount(AudioRules.HauntDoorCaption) <= AudioRules.MaxCaptionWords, "haunt door caption is short");
        Check(AudioRules.GhostSteps.Caption.StartsWith("Phantom"), "false footsteps say they are not real");
        Check(AudioRules.WordCount("  a  b\tc ") == 3 && AudioRules.WordCount(null) == 0, "word count");

        var ghost = new HashSet<string>(AudioRules.GhostSteps.Clips);
        Check(!ghost.Overlaps(StepClips()), "haunt steps never reuse player or monster footsteps");
        foreach (CueDef scare in AudioRules.Scares)
            foreach (string clip in scare.Clips)
                Check(!Regex.IsMatch(clip, "groan|howl|breath|floor-creak|Monsters/|Steps/"), "scare pool has no creature/step sound: " + clip);
        Check(AudioRules.Scares.All(c => c.Role == CueRole.Scare && c.Spatial), "scares are spatial scares");
        Check(AudioRules.Scares.Select(c => c.Id).Distinct().Count() == AudioRules.Scares.Length, "unique scare ids");
        Check(AudioRules.Events.Select(c => c.Id).Distinct().Count() == AudioRules.Events.Length, "unique event ids");
        Check(AudioRules.EventCue("nope") == null && AudioRules.EventCue("extract-ready").Spatial, "event lookup");
        var allClips = AllCues().SelectMany(c => c.Clips).Concat(StepClips()).ToList();
        Check(allClips.All(c => Path.GetFileName(c) == Path.GetFileName(c).ToLowerInvariant()), "file names are lower-case");

        // ---- jumpscare cap
        float jump = AudioRules.CappedGain(AudioRules.JumpscareClipLufs, 1f, AudioRules.ChaseBedLufs, AudioRules.JumpscareHeadroomDb);
        float landed = AudioRules.JumpscareClipLufs + AudioRules.GainToDb(jump);
        Check(landed <= AudioRules.ChaseBedLufs + AudioRules.JumpscareHeadroomDb + .01f, "jumpscare <= chase bed + 6 dB (" + landed + ")");
        Check(jump < 1f && jump > .3f, "jumpscare still clearly audible (" + jump + ")");
        Check(Near(AudioRules.CappedGain(-30f, .5f, -25f, 6f), .5f), "a quiet clip keeps its wanted gain");

        // ---- captions direction (Unity: +x right, +z forward)
        Check(AudioRules.Direction(0, 1, 0, 5) == "ahead", "ahead");
        Check(AudioRules.Direction(0, 1, 0, -5) == "behind", "behind");
        Check(AudioRules.Direction(0, 1, -5, 0) == "left", "left");
        Check(AudioRules.Direction(0, 1, 5, .5f) == "right", "right");
        Check(AudioRules.Direction(0, 0, 1, 1) == "close", "degenerate");

        // ---- cooldowns and quiet window
        var gate = new CueGate();
        Check(gate.TryPass("a", 0f, 2f) && !gate.TryPass("a", 1f, 2f) && gate.TryPass("a", 2f, 2f), "per-key cooldown");
        Check(gate.TryPass("b", 1f, 2f), "keys are independent");
        gate.Quiet(10f, 8f);
        Check(gate.IsQuiet(17.9f) && !gate.IsQuiet(18f), "quiet window after a monster cue");
        gate.Quiet(11f, 2f);
        Check(gate.IsQuiet(17f), "a shorter quiet never shortens the window");
        gate.Clear();
        Check(!gate.IsQuiet(0f) && gate.Ready("a", 0f), "clear resets");

        // ---- ambience and mix priority
        Check(AudioRules.ExteriorExposure(0f) == 1f && AudioRules.ExteriorExposure(1f) == 0f, "wind goes silent indoors");
        Check(AudioRules.ExteriorExposure(.5f) > 0f && AudioRules.ExteriorExposure(.5f) < .5f, "wind recedes before entering");
        Check(AudioRules.DucksBackground(AudioRules.EventCue("extract-ready")) &&
              AudioRules.DucksBackground(AudioRules.MonsterCue(MonsterVoiceKind.Bull, MonsterSoundState.WindUp)) &&
              !AudioRules.DucksBackground(AudioRules.MonsterCue(MonsterVoiceKind.Bull, MonsterSoundState.Idle)) &&
              !AudioRules.DucksBackground(AudioRules.GhostSteps), "exit and warning cues have space without ducking for idle or haunts");

        // ---- assets exist with exact case + meta (Linux build hosts are case-sensitive)
        int files = 0;
        if (args.Length > 0)
        {
            string root = Path.Combine(args[0], "Assets/SneakHouse/Resources/Horror/Audio");
            foreach (string clip in allClips.Distinct())
            {
                string dir = Path.GetDirectoryName(Path.Combine(root, clip));
                string name = Path.GetFileName(clip);
                string[] matches = Directory.Exists(dir) ? Directory.GetFiles(dir)
                    .Where(f => Path.GetFileNameWithoutExtension(f) == name && (f.EndsWith(".ogg") || f.EndsWith(".wav"))).ToArray() : new string[0];
                Check(matches.Length == 1, "exactly one clip file for " + clip);
                string meta = File.ReadAllText(matches[0] + ".meta");
                Check(Regex.IsMatch(meta, @"^fileFormatVersion: 2\r?\nguid: [0-9a-f]{32}(?:\r?\n|$)"), "valid meta for " + clip);
                files++;
            }
            Check(files >= 80, "checked every referenced clip (" + files + ")");
        }
        Console.WriteLine("PASS: " + checks + " audio rule assertions" + (files > 0 ? ", " + files + " clip files" : ""));
        return 0;
    }
}
