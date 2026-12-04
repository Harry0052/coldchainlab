# Data sources

| Source | License | What is used | Size | Where |
| --- | --- | --- | --- | --- |
| IoT-Tracer cold-chain validation data, breach trial of 2026-11-03 (`proffatih/iot-tracer-cold-chain-validation`, commit `437b2706770d18ecfa53cf7ad4a3a7d529bd631f`) | MIT, Copyright (c) 2026 Fatih Gul (from the repository `LICENSE`) | `data/node_7CDFA1FE05B5_breach_2026-11-03.csv`: one temperature reading per minute from a battery node in a sealed 1.7 L glass jar, 165 rows | 5085 bytes | https://github.com/proffatih/iot-tracer-cold-chain-validation |

Attribution: data by Fatih Gul, MIT license. The file is committed unchanged as `data/real/breach-2026-11-03.node.csv` (small, license permits redistribution).

## What the data is

Run log (from the source repository): the jar was in a refrigerator from 14:10, taken into room air at 15:15 (the unpowered warm-up used here), and returned to the refrigerator at 16:00. Sampling interval 60 s, temperature resolution 0.1 C. The source file repeats the 16:50 row once.

## How it is used

- Warm-up window: the 41 samples from 15:16 (11.9 C) to 15:56 (21.6 C).
- First 20 samples calibrate the engine's two warm-up parameters; the other 21 are held out. See `docs/validation.md`.
- The browser demo overlays the measured points on the engine line.

## Reproduce

```bash
scripts/fetch_data.sh --force   # downloads from the pinned commit, verifies SHA-256 c3b15561f9eacbe25a56445eb44f9a0201cb82971ab750e005595873f5e615e8
```

The canonical host (raw.githubusercontent.com) is the only location; no mirror is needed. The checksum is in `data/real/SHA256SUMS` and is also asserted by a unit test.

## Not used

- The Extech SD800 reference-logger files in the same repository: that probe lagged the jar and is not a room-air measurement, so it is not treated as ambient. The model fits the room temperature instead.
- No individual-level, patient or inventory data anywhere. The 2 C and 8 C limits in the demo are demonstration values. NIST IR 7656 and the CDC Vaccine Storage and Handling Toolkit are linked from `fixtures/manifest.json` as method context only.
- Sources considered but not reachable from the build environment (NOAA NCEI web, Zenodo, Kaggle) were not used.
