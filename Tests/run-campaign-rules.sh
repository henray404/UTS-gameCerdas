#!/usr/bin/env bash
set -euo pipefail

project_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
editor="${1:-${UNITY_EDITOR:-}}"
mono_dir=""

if [[ -n "$editor" ]]; then
    if [[ ! -f "$editor" ]]; then
        printf 'Unity editor not found: %s\n' "$editor" >&2
        exit 1
    fi
    editor_dir="$(cd -- "$(dirname -- "$editor")" && pwd)"
    for candidate in "$editor_dir/Data/MonoBleedingEdge/bin" "$editor_dir/../MonoBleedingEdge/bin" \
        "$editor_dir/../Resources/Scripting/MonoBleedingEdge/bin"; do
        if [[ -x "$candidate/mono" && -f "$candidate/../lib/mono/4.5/mcs.exe" ]]; then
            mono_dir="$candidate"
            break
        fi
    done
else
    shopt -s nullglob
    candidates=(
        ${MONO_BIN_DIR:+"$MONO_BIN_DIR"}
        "$HOME"/Unity/Hub/Editor/*/Editor/Data/MonoBleedingEdge/bin
        /opt/unity/Editor/Data/MonoBleedingEdge/bin
        /opt/Unity/Hub/Editor/*/Editor/Data/MonoBleedingEdge/bin
        /Applications/Unity/Hub/Editor/*/Unity.app/Contents/MonoBleedingEdge/bin
        /Applications/Unity/Hub/Editor/*/Unity.app/Contents/Resources/Scripting/MonoBleedingEdge/bin
    )
    for candidate in "${candidates[@]}"; do
        if [[ -x "$candidate/mono" && -f "$candidate/../lib/mono/4.5/mcs.exe" ]]; then
            mono_dir="$candidate"
            break
        fi
    done
fi

if [[ -z "$mono_dir" ]]; then
    printf '%s\n' 'Unity Mono compiler unavailable. Pass Unity editor path or set UNITY_EDITOR.' >&2
    exit 1
fi

test_dir="$(mktemp -d "${TMPDIR:-/tmp}/sneakhouse-rules.XXXXXX")"
trap 'rm -rf -- "$test_dir"' EXIT
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/campaign-rules.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/CampaignLevels.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/PatrolPlans.cs" \
    "$project_dir/Tests/CampaignRulesTests.cs"
"$mono_dir/mono" "$test_dir/campaign-rules.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/score-rules.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/ScoreRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/ScoreData.cs" \
    "$project_dir/Tests/ScoreRulesTests.cs"
"$mono_dir/mono" "$test_dir/score-rules.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/hunter-rules.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/RL/HunterContract.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/RL/ThiefPolicy.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/RL/QLearningHunter.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/RL/HunterArgs.cs" \
    "$project_dir/Tests/HunterRulesTests.cs"
"$mono_dir/mono" "$test_dir/hunter-rules.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/modular-grid-tests.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/ModularGrid.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/WeightedPicker.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/GridSpawnPlan.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/EstateLayoutRules.cs" \
    "$project_dir/Tests/ModularGridTests.cs"
"$mono_dir/mono" "$test_dir/modular-grid-tests.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/adaptive-pcg-tests.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/DifficultyProfile.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/LevelMetrics.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/WeightedPicker.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/ExpeditionRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/ResourceSpawnRules.cs" \
    "$project_dir/Tests/AdaptivePcgRulesTests.cs"
"$mono_dir/mono" "$test_dir/adaptive-pcg-tests.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/dda-rules.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/RunConfig.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/DifficultyProfile.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/PlayerPerformance.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/SkillModel.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/DifficultyDirector.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/SkillPredictor.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/RubberBandRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/AdaptationSummary.cs" \
    "$project_dir/Tests/DdaRulesTests.cs"
"$mono_dir/mono" "$test_dir/dda-rules.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/telemetry-rules.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/RunConfig.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/DifficultyProfile.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/PlayerPerformance.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Telemetry/PlayerProfile.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Telemetry/TelemetryCsv.cs" \
    "$project_dir/Tests/TelemetryRulesTests.cs"
"$mono_dir/mono" "$test_dir/telemetry-rules.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/monster-tactics-rules.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/DifficultyProfile.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/PlayerPerformance.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Telemetry/PlayerProfile.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/RL/HunterContract.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/AI/MonsterTactics.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/AI/MonsterRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/AI/SignatureRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/SoundPropagation.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/AI/MonsterFieldNotes.cs" \
    "$project_dir/Tests/MonsterTacticsRulesTests.cs"
"$mono_dir/mono" "$test_dir/monster-tactics-rules.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/hud-text.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/HudText.cs" \
    "$project_dir/Tests/HudTextTests.cs"
"$mono_dir/mono" "$test_dir/hud-text.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/audio-rules.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Audio/AudioRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/SoundPropagation.cs" \
    "$project_dir/Tests/AudioRulesTests.cs"
"$mono_dir/mono" "$test_dir/audio-rules.exe" "$project_dir"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/expedition-loop.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/ExpeditionLoop.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/ExpeditionFieldNotes.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/ExpeditionRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/DifficultyProfile.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/PlayerPerformance.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Telemetry/PlayerProfile.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/RL/HunterContract.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/AI/MonsterTactics.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/AI/MonsterRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/SoundPropagation.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/AI/MonsterFieldNotes.cs" \
    "$project_dir/Tests/ExpeditionLoopTests.cs"
"$mono_dir/mono" "$test_dir/expedition-loop.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/ui-layout.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/UiLayout.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/NoticeQueue.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/ExpeditionRules.cs" \
    "$project_dir/Tests/UiLayoutTests.cs"
"$mono_dir/mono" "$test_dir/ui-layout.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/estate-coverage.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/ModularGrid.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/WeightedPicker.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/GridSpawnPlan.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/EstateLayoutRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/ExpeditionRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/EstatePlan.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/EstateCoverage.cs" \
    "$project_dir/Tests/EstateCoverageTests.cs"
"$mono_dir/mono" "$test_dir/estate-coverage.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/dda-policy.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/ExpeditionRules.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/RunConfig.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/DifficultyProfile.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/PlayerPerformance.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/SkillModel.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/DifficultyDirector.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/SkillPredictor.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/EndlessDifficulty.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda/DdaExplanation.cs" \
    "$project_dir/Tests/DdaPlayerSim.cs" \
    "$project_dir/Tests/DdaPolicyTests.cs"
"$mono_dir/mono" "$test_dir/dda-policy.exe"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest \
    -out:"$test_dir/hunter-sim.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/RL/HunterContract.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/RL/ThiefPolicy.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/RL/QLearningHunter.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/ModularGrid.cs" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/WeightedPicker.cs" \
    "$project_dir/Tests/HunterSim.cs" \
    "$project_dir/Tests/HunterSimTests.cs"
"$mono_dir/mono" "$test_dir/hunter-sim.exe"
