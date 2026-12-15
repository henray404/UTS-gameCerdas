#!/usr/bin/env bash
# Repeatable DDA player simulation (novice / stable / skilled / zigzag / learner / farmers; DDA off vs ec4240b vs new).
# usage: MONO_BIN_DIR=<Unity MonoBleedingEdge/bin> ml/sim/run-dda-sim.sh [out_dir] [seeds] [runs]
# Same seeds in every condition (common random numbers). Pure C#: Tests/DdaPlayerSim.cs + runtime DDA sources.
set -euo pipefail
project_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)"
out="${1:-$project_dir/ml/results/sim}"; seeds="${2:-500}"; runs="${3:-40}"
mono_dir="${MONO_BIN_DIR:?set MONO_BIN_DIR to the Unity MonoBleedingEdge bin dir}"
tmp="$(mktemp -d "${TMPDIR:-/tmp}/dda-sim.XXXXXX")"; trap 'rm -rf -- "$tmp"' EXIT
dda="$project_dir/Assets/SneakHouse/Scripts/Adaptive/Dda"
"$mono_dir/mono" "$mono_dir/../lib/mono/4.5/mcs.exe" -langversion:latest -out:"$tmp/dda-sim.exe" \
    "$project_dir/Assets/SneakHouse/Scripts/Adaptive/Pcg/ExpeditionRules.cs" \
    "$dda/RunConfig.cs" "$dda/DifficultyProfile.cs" "$dda/PlayerPerformance.cs" "$dda/SkillModel.cs" \
    "$dda/DifficultyDirector.cs" "$dda/SkillPredictor.cs" "$dda/EndlessDifficulty.cs" "$dda/DdaExplanation.cs" \
    "$project_dir/Tests/DdaPlayerSim.cs" "$project_dir/Tests/DdaPolicyTests.cs"
"$mono_dir/mono" "$tmp/dda-sim.exe" --report "$out" "$seeds" "$runs"
echo "wrote $out/dda_sim_summary.md and trace_*.csv"
