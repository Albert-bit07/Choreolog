#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "$root/results/demo"
python3 "$root/scripts/demo/elections.py" "${1:-$root/build/linux-gcc/cpp-runtime}" "${2:-transition}" |
  tee "$root/results/demo/$(date -u +%Y%m%dT%H%M%SZ)-$$.jsonl"
