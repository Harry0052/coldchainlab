#!/usr/bin/env bash
# Run the tests with coverage and print the line-coverage percentage of the whole solution.
# Usage: scripts/coverage.sh   (writes artifacts/coverage/*, prints "COVERAGE_PCT=<n>")
set -euo pipefail
cd "$(dirname "$0")/.."
rm -rf artifacts/coverage
dotnet test ColdChainLab.slnx --configuration Release --no-restore \
  --collect:"XPlat Code Coverage" --results-directory artifacts/coverage >&2
report=$(find artifacts/coverage -name coverage.cobertura.xml | head -n1)
[ -n "$report" ] || { echo "no coverage report found" >&2; exit 1; }
rate=$(grep -o -m1 '<coverage[^>]*line-rate="[0-9.]*"' "$report" | grep -o 'line-rate="[0-9.]*"' | cut -d'"' -f2)
awk -v r="$rate" 'BEGIN{printf "COVERAGE_PCT=%.1f\n", r*100}'
