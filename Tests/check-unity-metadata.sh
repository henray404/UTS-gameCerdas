#!/usr/bin/env bash
set -euo pipefail

project_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
assets_dir="${1:-$project_dir/Assets}"
if [[ ! -d "$assets_dir" ]]; then
    printf 'Asset directory not found: %s\n' "$assets_dir" >&2
    exit 1
fi

# Use validated hex keys for indirect lookup on macOS Bash 3.2.
checked=0
errors=0
while IFS= read -r -d '' metadata; do
    checked=$((checked + 1))
    guid="$(awk '/^guid:[[:space:]]/ {print tolower($2)}' "$metadata")"
    if [[ ! "$guid" =~ ^[0-9a-fA-F]{32}$ ]]; then
        printf 'FAIL: %s has an invalid GUID (%s characters; expected 32 hexadecimal characters)\n' \
            "$metadata" "${#guid}" >&2
        errors=$((errors + 1))
        continue
    fi
    key="seen_$guid"
    if [[ -n "${!key-}" ]]; then
        printf 'FAIL: duplicate GUID in %s and %s\n' "${!key}" "$metadata" >&2
        errors=$((errors + 1))
    else
        printf -v "$key" '%s' "$metadata"
    fi
done < <(rg --files --hidden --no-ignore -0 -g '*.meta' "$assets_dir")

if (( checked == 0 || errors > 0 )); then
    printf 'FAIL: checked %s metadata files; %s invalid or duplicate GUIDs\n' "$checked" "$errors" >&2
    exit 1
fi
printf 'PASS: %s metadata files have valid, unique GUIDs\n' "$checked"
