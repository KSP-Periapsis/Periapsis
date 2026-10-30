#!/usr/bin/env bash
# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
# Plan 759: run the test suite with the trx logger into a fresh temp folder and print the slowest tests,
# per-class totals and the overall wall time.
# Usage: tools/test-timings.sh [solution] [filter] [top]
sol="${1:-Periapsis.sln}"; filter="${2:-}"; top="${3:-100}"
out="$(mktemp -d "${TMPDIR:-/tmp}/periapsis-timings-XXXXXXXX")"
args=(test "$sol" --logger trx --results-directory "$out")
[ -n "$filter" ] && args+=(--filter "$filter")
start=$(date +%s)
dotnet "${args[@]}"
wall=$(( $(date +%s) - start ))
# one line per result: ms, class-less test name, outcome (trx keeps each element's attributes on one line)
rows="$(cat "$out"/*.trx | grep '<UnitTestResult ' | awk '{
  d=""; n=""; o="";
  if (match($0, /testName="[^"]*"/)) n=substr($0, RSTART+10, RLENGTH-11);
  if (match($0, / duration="[^"]*"/)) d=substr($0, RSTART+11, RLENGTH-12);
  if (match($0, / outcome="[^"]*"/)) o=substr($0, RSTART+10, RLENGTH-11);
  split(d, p, ":"); ms=(p[1]*3600+p[2]*60+p[3])*1000;
  printf "%.0f\t%s\t%s\n", ms, o, n }')"
echo; echo "Slowest $top tests (ms):"
echo "$rows" | sort -t$'\t' -k1,1nr | head -n "$top" | awk -F'\t' '{printf "%10s  %s\n", $1, $3}'
echo; echo "Per-class totals (ms, tests), class = test name up to the last dot:"
echo "$rows" | awk -F'\t' '{n=$3; sub(/\.[^.(]*(\(.*)?$/, "", n); s[n]+=$1; c[n]++} END{for(k in s) printf "%10.0f  %5d  %s\n", s[k], c[k], k}' | sort -nr | head -n "$top"
echo; echo "Outcomes:"; echo "$rows" | cut -f2 | sort | uniq -c
echo "Sum of test durations (s): $(echo "$rows" | awk -F'\t' '{t+=$1} END{printf "%.1f", t/1000}')"
echo "Wall time (s): $wall"
echo "Results: $out"
