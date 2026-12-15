#!/usr/bin/env bash
# Hunter decision-layer simulation (pure C#, CPU only): GoLastKnown vs FSM vs random vs Q-learning
# (several training seeds) vs the shipped Q-table on held-out ModularGrid layouts.
# Usage: ml/sim/run-hunter-sim.sh [out-dir] [train-seeds] [episodes-per-seed] [held-out-houses] [episodes-per-house]
# Needs mono + mcs (MONO_BIN_DIR, as in Tests/run-campaign-rules.sh).
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
out="${1:-$root/ml/results/sim}"
bin="${MONO_BIN_DIR:-}"
mono="${bin:+$bin/}mono"
if [ -n "$bin" ]; then mcs=("$mono" "$bin/../lib/mono/4.5/mcs.exe"); else mcs=(mcs); fi
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
a="$root/Assets/SneakHouse/Scripts/Adaptive"
"${mcs[@]}" -langversion:latest -out:"$tmp/hunter-sim.exe" \
  "$a/RL/HunterContract.cs" "$a/RL/ThiefPolicy.cs" "$a/RL/QLearningHunter.cs" \
  "$a/Pcg/ModularGrid.cs" "$a/Pcg/WeightedPicker.cs" \
  "$root/Tests/HunterSim.cs" "$root/Tests/HunterSimTests.cs"
"$mono" "$tmp/hunter-sim.exe" --report "$out" "$root/Assets/SneakHouse/Resources/Adaptive/hunter_qtable.json" \
  "${2:-5}" "${3:-3000}" "${4:-200}" "${5:-5}"
