#!/usr/bin/env bash
# Fetch the real warm-up trace used for validation and the demo, and verify its SHA-256.
# Canonical source: pinned commit of proffatih/iot-tracer-cold-chain-validation (MIT).
# Usage: scripts/fetch_data.sh [--force]   (writes data/real/, verifies data/real/SHA256SUMS)
set -euo pipefail
cd "$(dirname "$0")/.."
COMMIT=437b2706770d18ecfa53cf7ad4a3a7d529bd631f
BASE="https://raw.githubusercontent.com/proffatih/iot-tracer-cold-chain-validation/${COMMIT}"
FILE=node_7CDFA1FE05B5_breach_2026-11-03.csv
DEST=data/real/breach-2026-11-03.node.csv
EXPECT=$(awk -v f="$(basename "$DEST")" '$2==f{print $1}' data/real/SHA256SUMS)
[ -n "$EXPECT" ] || { echo "no checksum for $DEST in data/real/SHA256SUMS" >&2; exit 1; }
if [ "${1:-}" = "--force" ] || [ ! -f "$DEST" ]; then
  tmp=$(mktemp)
  trap 'rm -f "$tmp"' EXIT
  curl -fsSL --retry 3 -o "$tmp" "${BASE}/data/${FILE}"
  mv "$tmp" "$DEST"
  trap - EXIT
fi
ACTUAL=$(sha256sum "$DEST" | awk '{print $1}')
if [ "$ACTUAL" != "$EXPECT" ]; then
  echo "SHA-256 mismatch for $DEST: expected $EXPECT, got $ACTUAL" >&2
  exit 1
fi
echo "ok $DEST sha256=$ACTUAL"
