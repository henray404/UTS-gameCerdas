# Campaign verification

## Pure campaign rules

Run from project root on Linux/macOS with Unity Mono installed:

```bash
Tests/run-campaign-rules.sh
# Or choose editor explicitly:
Tests/run-campaign-rules.sh /path/to/Editor/Unity
```

Without Unity, point `MONO_BIN_DIR` at a Mono `bin` folder that has `mono` and `../lib/mono/4.5/mcs.exe` (for example a conda-forge `mono` env).

This compiles the real `CampaignLevels.cs`, `PatrolPlans.cs`, `ScoreRules.cs`, and `ScoreData.cs` into two test executables. No Unity process, external test package, or game save is needed. Expected result:

```
PASS: 426 campaign assertions
PASS: 55 score assertions
```

The campaign tests also cover guard balance: time to detect falls every level (at least 1 s at 3 m, and several seconds on level 1), sneaking always delays detection, idle posts shorten, hearing sharpens, alerts carry further, chasers persist longer, one patrol beat per active guard, home loops keep each level's clearance from every pickup, and some guard's peek trip passes every pickup.

On Windows, PowerShell can run the same compile directly with Unity's Mono (`Editor\Data\MonoBleedingEdge\bin\mono.exe` and `lib\mono\4.5\mcs.exe`) when bash is unavailable.

The score tests cover the formula bounds, top-five score and speed boards, tie-breaks, legacy migration (legacy entries never enter speed boards), corrupt-data normalization, profile name fallback, and score/speed totals.

`.gitattributes` keeps `*.sh` files LF so Windows Git Bash can run the script after a fresh checkout. An existing checkout may need `git rm --cached -r . && git reset --hard` (or re-cloning) to pick up the line-ending change.

## Unity integration

Create a disposable project copy below the system temp directory (`/tmp` on Linux, `%TEMP%` on Windows) containing `Assets`, `Packages`, and `ProjectSettings`. In **the copy only**, set `companyName` to `SneakHouse Validation` and `productName` to `Campaign Validation` in `ProjectSettings/ProjectSettings.asset`. Campaign, Adaptive, Expedition Play Mode and telemetry collection require this isolated profile.

```bash
/path/to/Editor/Unity -batchmode -nographics \
  -projectPath /tmp/sneakhouse-level-validation \
  -executeMethod SneakHouseEditor.CampaignValidation.Run \
  -logFile /tmp/sneakhouse-campaign-validation.log
```

Do not pass `-quit`: the runner enters Play Mode, survives reload, runs all six levels, and exits with 0 only after all assertions pass. Timeout or game runtime errors return 1. Campaign progress, score keys, and telemetry are reset only under the isolated player identity.

On Windows, pass the isolated project's absolute path to `Unity.exe`. Do not change the isolation check or open the source project in batch mode.

## Verified run — 20 October 2026

- Unity 6000.6.0f1, Windows, isolated copy, batch mode, re-run after the difficulty-curve and target-highlight changes.
- 123 pure-rule assertions and 434 Play Mode assertions passed.
- Guard parameters now also verify that `SuspicionRate`, `ChaseSpeed`, `HearingSuspicion`, and `LoseSightSeconds` reach every guard.
- Physical interactions at validated target approaches and extraction succeeded on all six maps.
- Failure, replay, locked launch, sequential unlock, target activation, guard parameters, cans, save/reload, and distinct per-level records checked.
- Guards were disabled after roster/parameter assertions to isolate progression. Teleporting to target approaches tests interaction and NavMesh validation, not manual route completion or AI difficulty.
- Earlier GameView inspection covered the menus and level selection, including a locked level's details and disabled Play button: [level-selection.png](screenshots/level-selection.png). The new 3D target highlight has not yet been visually inspected, and human balance testing remains pending.
- The source project remains Unity 6000.2.10f1. That exact editor is not installed on this machine, so execution on it is still unverified.
- Unity 6000.6 emitted an editor-only `UnityEditor.Search.SearchDatabase` / `SearchInit` startup exception. The runner explicitly excludes that stack from game failures, logs its exclusion, and fails on other Play Mode errors. Existing API deprecation warnings were retained.

## Scoring / leaderboard update — 20 October 2026

- Pure rules: 123 campaign and 55 score assertions pass (Mono, Linux).
- Runtime scripts compiled against UnityEngine 2021.3 reference assemblies with a local shim for the Unity 6 `Rigidbody.linearVelocity` rename; `CampaignValidation.cs` compiled against a minimal `UnityEditor` stub. This proves the C# is consistent, not that it runs in Unity.
- `CampaignValidation` now reads the v2 store, checks that loss writes no record, that replays join the level leaderboard, and that each win stores a speed record. This updated harness has **not yet been run** in Unity.
- Main menu, Hall of Records, result breakdown, and level-detail layouts were checked only with offline mockups rendered from the game's TTF fonts at 1440x900 (no text overflow found). GameView inspection is still pending.

Measured walkable areas and complete balancing calculations are in [the level report](../LAPORAN-SISTEM-LEVEL.md).

## Level-card menu — 21 October 2026

- Unity6000.6.0f1 on Linux, isolated copy; current working-tree editor upgrade preserved.
- 123 pure-rule assertions and434 Play Mode assertions passed after the UI replacement.
- Six actual seeded map screenshots rendered at768x576 and loaded as runtime Resources. Upper floor/stairs visible in Loft preview. No image-generation service or new package used.
- Inspected GameView at1440x900 and960x540: all six cards fit, map images and guard counts visible, long mission names wrap, lock icons replace status words, and locked Play remains disabled.
- Fresh profile: [level-cards.png](screenshots/level-cards.png). Selected locked level: [level-cards-locked.png](screenshots/level-cards-locked.png). Earlier screenshots retained.
- The visual capture used private menu selection solely to inspect locked-card presentation; its launch was also rejected through GameSession.StartLevel. Full campaign regression checks the underlying unlock/save rules. Manual mouse/controller testing and human balance testing remain pending.

To regenerate previews, prepare the isolated copy described above, then run Unity with graphics enabled:

```bash
/path/to/Editor/Unity -batchmode -force-glcore \
  -projectPath /tmp/sneakhouse-level-validation \
  -executeMethod SneakHouseEditor.LevelMapPreviewBuilder.Run \
  -levelPreviewOutput /absolute/project/Assets/SneakHouse/Resources/SneakHouseUI/Levels \
  -logFile /tmp/sneakhouse-preview.log
```

The builder requires the isolated project identity, touches only that identity's progress, renders six fixed filenames under the explicit output directory, and exits itself. Existing texture import metadata is retained when regenerating PNGs.

## Missing-preview recovery — 21 October 2026

- Recaptured all six actual maps at768x576, preserving their existing texture GUIDs and import settings.
- Existing PNGs were already tracked and valid. That run reproduced a separate null-cache recovery weakness; the user's later Console evidence identified the actual import blocker: a malformed folder GUID, covered below.
- RED: clearing six menu cache references while keeping the real Resources assets loaded failed with `Open must reload missing preview for level 1`.
- GREEN:161 assertions passed in `SneakHouseEditor.MapPreviewValidation.Run`, using isolated Unity6000.6.0f1 with graphics enabled. Real resources, repeated opening, a single missing slot, return/reopen, and locked launch rejection checked.
- The timed stage cleared all6cached references while the menu stayed open, then drove actual GameView repaint/player-loop updates. All six recovered after1.5real seconds at `Time.timeScale=0`, without calling Open or refresh from the test.
- Runtime now retries missing entries immediately when the menu opens and once per real second while displayed. Valid cached textures stay shared and unchanged.
- Fresh captures at1440x900 and960x540 were inspected with all six recaptured maps visible. Snapshot: [level-previews-recovered.png](screenshots/level-previews-recovered.png).

Run the regression in the isolated copy configured above:

```bash
/path/to/Editor/Unity -batchmode -force-glcore \
  -projectPath /tmp/sneakhouse-level-validation \
  -executeMethod SneakHouseEditor.MapPreviewValidation.Run \
  -logFile /tmp/sneakhouse-map-preview-green.log
```

## Actual import blocker: malformed folder metadata — 21 October 2026

- `Assets/SneakHouse/Resources/SneakHouseUI/Levels.meta` contained a33-character GUID. Unity reported that metadata invalid and ignored its corresponding asset. Restarting the editor could not repair that source file.
- The earlier validation clone already contained a different, valid Unity-generated folder GUID. Consequently its successful Resources tests did not validate the malformed source folder metadata.
- Replaced only the invalid folder GUID with the valid Unity-generated32-character ID and canonical DefaultImporter fields. The six texture GUIDs and import settings were preserved.
- Added `Tests/check-unity-metadata.sh`: RED flagged exactly the malformed folder among247metadata files. GREEN verified all247GUIDs are well-formed and unique. Separate temporary fixtures checked valid,33-character, duplicate, missing and empty metadata inventories.
- Preserved the previous validation clone as a temporary backup. Imported a new clone from exact corrected source files with no Library cache:161preview assertions passed, no invalid-GUID errors occurred, and the folder retained the exact source GUID after import.

Run this preflight **before** creating/opening a validation clone so editor repair cannot hide malformed source metadata:

```bash
Tests/check-unity-metadata.sh
```

The user subsequently reported that the original editor still showed missing previews after refreshing and reopening. The clean-clone result does not establish recovery in that editor.

## Original-editor import diagnosis — 21 October 2026

- The original project's report confirmed six valid TextureImporter assets: all six direct `AssetDatabase.LoadAssetAtPath<Texture2D>` calls succeeded, while all six `Resources.Load<Texture2D>` calls failed before and after targeted synchronous reimport. This narrows the failure to the original editor's Resources lookup; the underlying cache/index cause remains unproven.
- Added `Sneak House > Repair Map Previews`. It inspects direct AssetDatabase loads and Resources loads before and after a synchronous reimport of only the preview folder and six PNGs. It writes `Logs/MapPreviewImportReport.json`, without deleting caches, saving scenes, resetting progress, or closing the editor.
- The helper runs once after its scripts load in an interactive editor session. Import workers skip it. The menu allows a subsequent manual run.
- The helper compiled and reported six successful loads before/after import in the isolated validation copy. This validates the helper, not the unresolved original-editor failure.
- Added `LevelSelectionUI.LoadPreview`: retain Resources loading for players and healthy editors, with an `#if UNITY_EDITOR` direct AssetDatabase fallback when Resources returns null. The fallback returns the same shared imported PNG assets; no file decoding or duplicate textures are introduced.
- The v2 report records `menuLoaded` separately from `resourcesLoaded`; a menu recovery PASS does not claim the editor's Resources lookup recovered. The screenshot callback waits up to180 seconds for the user to open level selection without changing gameplay state.
- Updated isolated regression:167 assertions passed, including six checks that the loader preserves valid Resources assets, stale-menu recovery, timed Game View recovery, and locked-level rejection. Original-editor recovery with the new loader still requires its v2 report and menu inspection.
- Built a Linux Development player from the isolated project and ran a temporary player-only probe. All six previews loaded through `LevelSelectionUI.LoadPreview` as768x576 textures, then the probe exited with code0. `UnityEditor` is excluded in this build, so it verifies actual packaged Resources rather than editor fallback. The probe/build harness and player are temporary files under `/tmp/sneakhouse-level-validation` and `/tmp/sneakhouse-preview-player`; they are not part of the source project. Logs: `/tmp/sneakhouse-preview-player-build.log` and `/tmp/sneakhouse-preview-player-runtime.log`.

## Guard balance — 21 October 2026

- Pure rules: 426 campaign and 55 score assertions pass (Unity 6000.6 Mono on Windows; Mono on Linux).
- Runtime scripts compiled against UnityEngine reference assemblies; `CampaignValidation.cs` compiled against a minimal `UnityEditor` stub. This proves consistency, not behavior.
- `CampaignValidation` now also checks the level tuning on every guard, that each mission uses its `PatrolPlans` beats (`beats=True` in the `CAMPAIGN PATROL` log line), and that home loops keep `PatrolClearance` from every pickup. This harness has **not yet been run** against the balance changes.
- Patrol coordinates were chosen from NavMesh dumps of each fixed level seed. If a layout changes, `GuardEncounter` falls back to the authored room routes and the validation fails on `UsingBeats`.
- Guards do not idle at peek waypoints, so each pickup keeps its safe windows.
- Manual playtesting of all six levels is still required. Detection times, idle durations, and patrol windows are design estimates.

## Modular grid

`Tests/run-campaign-rules.sh` compiles and runs `ModularGridTests.cs` and
`AdaptivePcgRulesTests.cs`. Grid tests cover deterministic connected maps,
matching openings, signatures, reserved exit lane, weighted growth/room roles,
dead-end loot, resource/enemy candidates, entrance safety, and at least 4 m
item-to-patrol candidate clearance across ten 12-room seeds. If no non-item
patrol room exists beyond the safe zone, one farthest reachable item room gets
a fallback patrol point while preserving that clearance. Adaptive tests cover
normalized L/C/H/T scoring, hiding/line-of-sight soft metrics, low/high-D layout
selection, invalid candidates, and seeded weighted selection. Pure tests do
not measure campaign NavMesh metrics.

Per-seed generator rules run over 150 seeds at 5–24 rooms: every map of 8+
rooms has an enemy nest away from the foyer (also with a near-zero nest
weight, which exercises the fallback), a nest weight of 0 never places one, and
the loop pass always leaves at least one dead-end room. `EstateLayoutRules`
holds the annex and gallery choices that `ModularGridView` used to make
inline. The tests check that the annex takes a doorless north, east or west
wall on the bounding edge, never the foyer, and that galleries only remove
real doors, open from both sides, skip the foyer, and number at most one L
plus one straight pair.
On Windows, compile and run the grid test with Unity's Mono:

```powershell
$mono = "C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Data\MonoBleedingEdge"
& "$mono\bin\mono.exe" "$mono\lib\mono\4.5\mcs.exe" -langversion:latest "-out:$env:TEMP\hollow-grid-tests.exe" Assets/SneakHouse/Scripts/Adaptive/Pcg/ModularGrid.cs Assets/SneakHouse/Scripts/Adaptive/Pcg/WeightedPicker.cs Assets/SneakHouse/Scripts/Adaptive/Pcg/GridSpawnPlan.cs Tests/ModularGridTests.cs
& "$mono\bin\mono.exe" "$env:TEMP\hollow-grid-tests.exe"
```

Compile and run the adaptive rules test:

```powershell
& "$mono\bin\mono.exe" "$mono\lib\mono\4.5\mcs.exe" -langversion:latest "-out:$env:TEMP\hollow-adaptive-pcg-tests.exe" Assets/SneakHouse/Scripts/Adaptive/Pcg/LevelMetrics.cs Assets/SneakHouse/Scripts/Adaptive/Pcg/WeightedPicker.cs Tests/AdaptivePcgRulesTests.cs
& "$mono\bin\mono.exe" "$env:TEMP\hollow-adaptive-pcg-tests.exe"
```

In Unity, use **Sneak House > PCG > Open Modular Grid Preview**, select the
preview object, and use its component menu to generate a grid or a different
grid. Inspector direction weights control growth preference; room-role weights
control Standard, LootCache, ResourceCache, and EnemyNest candidate distribution.
The generated seed and signature identify the exact result. `Generate Different
Grid` compares topology-only signatures; a role-only change does not count as
a new map. Enemy candidates must be beyond the configured entrance safe-zone
depth. Selected previews show loot (cyan), resource (amber), patrol (blue), and
enemy (red ring) candidate points. These are locations for integration, not
spawned gameplay objects or an enemy timer.
The optional `RenderBatch` uses a dark concrete schematic with cyan loot,
amber resources, blue patrols, red enemy markers, and a cream exit disc. It is
a graybox diagnostic, not production art or runtime spawning.

To check the preview's generated geometry, select its root object and choose
**Sneak House > PCG > Validate Selected Grid Navigation**. This builds a
temporary NavMesh and checks the exterior entrance route, every room center,
and every loot/resource/patrol/enemy candidate for NavMesh coverage and
collision clearance against Architecture-layer colliders in the scene. NavMesh
sources come only from the preview root, but external blockers can reject a spawn.
Validation refuses to run while other NavMesh data or active links are present.

The Unity batch check `SneakHouse.EditorTools.ModularGridPreview.ValidateBatch`
uses a disposable scene only when loaded scenes are clean and empty. Mixed
saved/unsaved or multiple unsaved scenes are refused. Saved scene order and active
scene are restored; one original unsaved scene is recreated. Ten seeded 12-room
grids must pass; blocked-spawn, doorway, floor, porch, and exit cases are rejected.
The isolated batch also measures `LevelMetricsSampler`: L is the NavMesh route
from entrance through loot candidates in stable order and back; C-Los is the
fraction of 1 m route samples with an unobstructed line to a patrol candidate;
this geometry-only proxy does not model guard facing, field of view, or vision
range. H counts supplied, deduplicated hiding approaches within 5 m of that
route; soft-hide counts loot candidates with a hiding approach within 5 m;
route-los-gap reports whether any route sample lacks line of sight. T is the
closest loot-to-patrol candidate distance, not route proximity. Metrics are
soft candidate metrics, not playtest measurements or live campaign adaptation.
The modular preview has no authored hiding fixtures, so H and soft-hide are 0.

## Endless Expedition & Multi-Seed Unity Validation

- **Pure rules (Mono):** `ModularGridTests.cs` covers 250+ seeds across 12/16/24 rooms, stealth loop generation, 200 spawn-plan seeds, and 50 retry chains (`166188` assertions). `AdaptivePcgRulesTests.cs` also validates `ExpeditionRules` scaling and day resets (`234` assertions). `ExpeditionLoopTests.cs` covers the loop between days and the replayed house (see below).
- **Unity multi-seed batch (`SneakHouse.EditorTools.ExpeditionValidation.RunMultiSeedBatch`):** Tests 30 diverse seeds across Days 1, 3, and 5 through `ModularLayout.TryGenerate` (real `ModularHouseArt`, NavMesh, hiding/spawn/quota validation, retry topology change, low-D vs high-D score comparison, a pinned replay of seed 42 at another D and previous topology that must build the same house, and impossible-quota rejection).
- **Unity Play Mode batch (`SneakHouse.EditorTools.ExpeditionValidation.RunPlayModeBatch`):** 48 assertions on Windows before the same-house checks were added (not yet re-run in Unity). Starts from an empty profile inside the validation sandbox. Checks Low/High rebuild the same house on the same day with the layout target from `EndlessDifficulty.LayoutTarget` and distinct arrival timing, that a retreat saves and replays the same house, too-close spawn deferral, four slots and drop/re-pickup, Day 1 clear → Day 2, loss on Day 2 → Day 1, and Campaign re-entry. Saves showcase, entrance, and room dressing frames in `Tests/screenshots/`.

## Adaptive AI, Telemetry, Monster Tactics & Report Verification

- **Pure rules (Mono, `bash Tests/run-campaign-rules.sh`):**
  - `DdaRulesTests.cs`: `196` assertions (SkillModel, DifficultyDirector hysteresis/step/bounds, SkillPredictor weights/blend, RubberBandRules relief/pressure, AdaptationSummary diff).
  - `AdaptivePcgRulesTests.cs`: `234` assertions + 100-seed RoomRole & Monster weight frequency checks (`W0=47, W1=27, W2=12, W3=14`).
  - `TelemetryRulesTests.cs`: `19` assertions (CSV formatting, multi-label `PlayerProfile` EMA, `< 3` cold start, `StylePolicy` table).
  - `MonsterTacticsRulesTests.cs`: `183` assertions (HFSM/Utility action selection, role deduplication, DecoyMemory cooldown/ignore, lamp sighting with LOS/facing/occlusion, hearing and memory decay, witnessed vs unwitnessed hiding, shared wall factor with audio, strike gating: touch from behind, floor band, chain-hit grace, wind-up cancel, Sentry Bull locked charge, Hollow Man glare cap, no sight through floors).
  - `DdaPolicyTests.cs` + `DdaPlayerSim.cs`: `1175` assertions (Endless outcome classification, evidence weights for retreats and abandons including a run recovered after the game was closed, direction lock, two-loss ease, day credit, explanation text, simulated players and farming bots). `mono dda-policy.exe --report <dir>` writes the simulation tables.
  - `AudioRulesTests.cs`: `815` assertions over the cue catalogue, voice stealing, wind-up priority, captions, levels and `84` clip files checked on disk with exact case and `.meta`.
  - `ExpeditionLoopTests.cs`: `628` assertions (outcome → next day, marks, statistics and old-save repair, interrupted-run recovery with its time inside, house replay slot: same seed, same house, tips, auto-pause, field notes cross-checked against the AI table).
  - `UiLayoutTests.cs`: `32174` assertions (HUD layout over 8 resolutions × 16 states × 4 active slots: inside the screen, no overlaps, active slot larger and raised; `NoticeQueue` priority, stale drop and tip timing; menu focus).
  - `EstateCoverageTests.cs`: `319734` assertions (pure estate plan checker: void and mismatched openings, floor and roof gaps, exterior notches, reachability, annex; parity with the generated pieces; mutation self-tests; 612-house sweep).
  - `HunterSimTests.cs` + `HunterSim.cs`: `457` assertions (deterministic hunter simulation, action mask, non-degenerate rates, table round-trip; outcome numbers are printed, not asserted).
  - Also in the runner: `CampaignRulesTests.cs` (`426`), `ScoreRulesTests.cs` (`55`), `HunterRulesTests.cs` (`5107`), `ModularGridTests.cs` (`166188`), `HudTextTests.cs` (`9`). Counts are from `bash Tests/run-campaign-rules.sh` with fix A merged.
- **PCG Metrics CSV Builder (`SneakHouse.EditorTools.LevelMetricsReportBuilder.RunBatch`):** Exports `Tests/reports/level-metrics-27x4.csv` (108 combinations across 4 house shells, 95 valid, complexity `0.734..0.930`), `Tests/reports/modular-seed-metrics.csv` (20 seeds × Low `D=0.15` / High `D=0.85`), and `Tests/reports/weighted-frequency-100seeds.csv`.
- **Unity End-to-End Validation (`SneakHouse.EditorTools.AdaptiveValidation.Run`):** 26 assertions on Windows with the isolated profile. Two struggled losses drop `D` (`0.50→0.35→0.21`), two hits trigger relief, the ML JSON loads, and style adaptation starts after three missions. Briefing reload checks both F3 presets, that the learned Hunter stays off even at High D (it runs only in the lab with `-hunter` flags), and that a forced result leaves Auto D unchanged. A locked CSV reports partial erasure; retry removes the last file after unlock.
- **Full Campaign Validation (`SneakHouseEditor.CampaignValidation.Run`):** `677` assertions pass across all 6 Campaign levels (`beats=True` preserved alongside adaptive PCG candidates).
- **Visual pass (`SneakHouse.EditorTools.HorrorPreviewCapture.RunBatch`):** launches Campaign Level 1 in Play Mode and saves both first-person views and all four room-dressing subjects. Requires a graphics device; omit `-nographics` and `-quit`.
- **Windows player:** Win64 build and extraction from ZIP succeeded. The unpacked player reaches the main menu. `HollowHouse.exe -batchmode -nographics -hunter-ppo-eval -hunter-episodes 2 -hunter-level 1 -hunter-solo -thiefbot-skill 0.2` loaded the shipped ONNX and completed two missions with nonzero decisions. A separate controlled timeout completed its one-episode limit instead of restarting indefinitely.
