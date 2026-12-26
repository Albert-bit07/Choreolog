#!/usr/bin/env bash
# Compile the real translation unit with optimized, fatal diagnostics.
set -euo pipefail
compiler=${CXX:-g++-15}
scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT
flags=(-Icpp-runtime/include -std=c++20 -O3 -DNDEBUG -Wall -Wextra -Wpedantic -Wconversion -Wshadow -Werror)
source_file=cpp-runtime/src/storage/wal.cpp
"$compiler" --version

# A PR touching this file can compare its first parent under identical flags.
# The parent is diagnostic evidence only. Never allow a failing current build.
if [[ -n ${1:-} ]] && ! git diff --quiet "$1" HEAD -- "$source_file"; then
  git show "$1:$source_file" >"$scratch/parent.cpp"
  if "$compiler" "${flags[@]}" -c "$scratch/parent.cpp" -o "$scratch/parent.o" 2>"$scratch/parent.log"; then
    echo "Parent compiled successfully"
  else
    grep -m1 -F '[-Werror=maybe-uninitialized]' "$scratch/parent.log" || {
      cat "$scratch/parent.log"
      exit 1
    }
    echo "Reproduced parent maybe-uninitialized diagnostic"
  fi
fi
"$compiler" "${flags[@]}" -c "$source_file" -o "$scratch/wal.o"
echo "Optimized WAL compilation passed"
