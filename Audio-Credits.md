# Hollow House audio credits

The shipped credits file is `Assets/StreamingAssets/Audio-Credits.txt` (it is copied into every build). It lists
every earlier third-party sound, its author, source and licence. This file is the repository-side record of the
expedition audio pass. The same new entries were appended to the shipped file.

All sounds added in this pass are original syntheses or edits of CC0 material. None needs attribution, and all may be
redistributed in a free or paid itch.io build. Credit is still given for traceability. No endorsement by any original
creator is implied.

## New third-party source (CC0 1.0)

| Asset(s) | Source | Author | Licence (verified) | Edits |
|---|---|---|---|---|
| `Resources/Horror/Audio/Steps/porch-0..2`, `stair-0..2`, `wood-3`, `Cues/loot-drop`, `Cues/battery`, `Cues/pills`, `Cues/monster-arrives` (door layer) | "50 RPG sound effects", https://opengameart.org/content/50-rpg-sound-effects (`RPGsounds_Kenney.zip`) | Kenney (www.kenney.nl) | CC0. The page's licence field reads "CC0", and the zip's `license.txt` reads "License (CC0) http://creativecommons.org/publicdomain/zero/1.0/". Checked 2026-12-15. | Trimmed, downmixed to mono, resampled to 22.05 kHz, pitch-shifted (stair 0.82x, wood-3 0.92x), low-passed, with an added tread resonance (stairs). `monster-arrives` is low-passed and mixed with a synthesized thump. Peak-normalised to -1 dBTP; OGG Vorbis q4. |

## Edits of CC0 sources already credited in Audio-Credits.txt

| New asset(s) | Original | Licence | Edits |
|---|---|---|---|
| `Steps/wood-0..2`, `Steps/grass-0..2` | Kenney "Impact Sounds" (`Audio/Footsteps/*.wav`) | CC0 (Kenney; see `Assets/SneakHouse/Licenses/Kenney/kenney-impact-sounds-CC0.txt`). kenney.nl refuses automated fetches, so the page was not re-fetched. | Trimmed, 22.05 kHz mono, -1 dBTP, OGG |
| `Steps/monster-heavy-0..2` | "Mech stomp step" by hc (collab. qubodup), https://opengameart.org/content/mech-stomp-step-sound (`Audio/chase-footstep.wav`) | CC0, page re-checked 2026-12-15 | Pitch 0.80x / 0.90x / 0.72x, low-passed at 2.6 kHz, -1 dBTP, OGG |
| `Audio/chase-drone.wav` (replaced in place) | "Dark Cavern Ambient" by Paul Wortmann, https://opengameart.org/content/dark-cavern-ambient | CC0 (as already listed) | 120 s cut down to a 24 s seamless loop (2 s crossfade), 22.05 kHz mono, -1.5 dBFS peak |

## Original sounds (made for Hollow House; no recordings or samples)

Generated deterministically by `Art/Audio/build_hollow_audio.py` with numpy/scipy (fixed seed). The script uses
glottal pulse trains through formant filters, filtered noise, additive bell partials, and decaying sine thumps.
The script is kept in the repository at that path, so every clip can be rebuilt from it.

- `Monsters/{warden,hare,glutton,crawler,bull,hollow}-{idle-0,idle-1,alert-0,aggro-0,windup-0,lost-0}`: 36 monster voices.
- `Steps/ghost-0..2` (haunt steps), `Steps/monster-light-*`, `Steps/monster-skitter-*` and `Steps/monster-drag-*`.
- `Ambience/interior-tone` (room tone), `Cues/ritual-done`, `Cues/memorial-bell`, `Cues/extract-ready` and `Cues/low-battery`.

These are released with the game under the project's own terms. No third-party licence applies.

## Park recordings

[Park ambiences](https://opengameart.org/content/park-ambiences) by Thimras, recorded in a public park
in Adelaide, South Australia. The uploader lists [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/).
Both edits start six seconds into the named source, downmix to mono, high-pass at 110 Hz and low-pass at 5.2 kHz.

| Game asset (under `Resources/Horror/Audio/`) | Source | Edit and measured output |
|---|---|---|
| `Ambience/exterior-wind.ogg` | `park_ambience_wind.wav` | +17 dB, 1.5 s overlap; 22.5 s, 22.05 kHz mono Vorbis, −32.0 LUFS-I, −14.9 dBTP |
| `estate-birdbath.wav` | `park_ambience_river.wav` | +11 dB, 1 s overlap; 10 s, 16 kHz mono PCM, −29.5 LUFS-I, −15.0 dBTP |

The rebuild script below does not touch these recordings.

## Rebuild

```
python3 -I Art/Audio/build_hollow_audio.py <repo> <dir with the RPGsounds_Kenney.zip OGG/ files>
```

The script keeps existing `.meta` GUIDs. It only shortens `chase-drone.wav` while the file is longer than 40 s.
