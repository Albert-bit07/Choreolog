#!/usr/bin/env bash
set -euo pipefail
binary=$1
output=$2
rounds=${3:-30}
mkdir -p "$output"
for ((i=0; i<rounds; i++)); do
    seed=$((18+31*i))
    for engine in legacy transition; do
        python3 scripts/demo/elections.py "$binary" "$engine" --seed "$seed" > "$output/$engine-$seed.jsonl"
        tail -1 "$output/$engine-$seed.jsonl"
    done
done
