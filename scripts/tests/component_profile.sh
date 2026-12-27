#!/usr/bin/env bash
# Profile only harnesses that check their timed operations.
set -euo pipefail
binary=$1
reports=$2
mkdir -p "$reports"
export TMPDIR
TMPDIR=$(mktemp -d)
trap 'rm -rf "$TMPDIR"' EXIT
for suite in apply codec wal; do
    "$binary/choreoos-bench-$suite" --benchmark_min_time=0.1s \
        --benchmark_repetitions=5 --benchmark_out_format=json \
        --benchmark_out="$reports/$suite.json"
    python3 - "$reports/$suite.json" <<'PY'
import collections
import json
import sys

with open(sys.argv[1]) as source:
    rows = json.load(source)["benchmarks"]
counts = collections.Counter()
for row in rows:
    if row.get("error_occurred") or row.get("skipped"):
        raise SystemExit(row)
    if row["run_type"] == "iteration":
        if row["iterations"] < 1 or row["real_time"] <= 0:
            raise SystemExit(row)
        counts[row["name"]] += 1
if not counts or set(counts.values()) != {5}:
    raise SystemExit(f"incomplete profile: {counts}")
PY
done
