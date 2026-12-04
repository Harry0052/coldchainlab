[![Live demo](https://img.shields.io/badge/live%20demo-open-1f5fd1)](https://harry0052.github.io/coldchainlab/)
[![CI](https://github.com/Harry0052/coldchainlab/actions/workflows/ci.yml/badge.svg)](https://github.com/Harry0052/coldchainlab/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)
[![Release](https://img.shields.io/github/v/release/Harry0052/coldchainlab)](https://github.com/Harry0052/coldchainlab/releases)
[![Coverage](https://img.shields.io/endpoint?url=https://harry0052.github.io/coldchainlab/badges/coverage.json)](https://github.com/Harry0052/coldchainlab/actions/workflows/deploy-demo.yml)

# ColdChainLab

Simulate clinic refrigeration failures and score whether a monitoring setup notices excursions and missing data.

**Live demo: https://harry0052.github.io/coldchainlab/**

![Demo screenshot](docs/assets/demo.png)

A coordinator or trainer can see whether a logger configuration would notice a simulated power loss, how late the alert is, and whether missing samples hide the excursion. The browser demo replays a **real measured warm-up** (a sealed jar moved from a refrigerator into room air, MIT-licensed data) and lets you change the logger interval, the alert limit and a logger dropout.

This is a training drill. It does not alarm a live unit, track vaccine inventory, judge product viability, or tell anyone what to do with a product. `Synthetic demonstration only. Not a vaccine viability, disposition, or compliance judgment.` Limits (2 C and 8 C in the fixtures, 14 to 20 C in the demo) are demonstration values.

## Features

- One refrigerator, one configurable logger, three faults: power loss, door open, logger dropout.
- Simulated truth versus observed samples; detection delay, missed excursions, and gap alerts reported separately; evidence segments after logger recovery.
- Scenario and result exported together (JSON, CSV, text) for repeat drills; time in minutes, temperature in C.
- Validation of the warm-up against a real trace (held-out RMSE 0.38 C, see `docs/validation.md`).
- Seeded, parallel Monte Carlo with confidence intervals and a closed-form check.
- Interactive chart and tables in the browser with CSV download.

## Quickstart

```bash
git clone https://github.com/Harry0052/coldchainlab.git && cd coldchainlab
make demo        # builds the engine data from the real trace, builds the site, serves it (DEMO_PORT, default 4173)
```

Needs the .NET 10 SDK (`global.json` allows any 10.0 feature band from 10.0.100) and Node 22. Verified here with SDK 10.0.115.

## Architecture

```mermaid
flowchart LR
  scenario[Scenario JSON] --> validator[ScenarioValidator]
  validator --> engine[SimulationEngine]
  engine --> writers[ResultWriter / SummaryWriter]
  trace[Real trace CSV] --> fit[WarmUpFit]
  fit --> engine
  engine --> mc[MonteCarlo]
  engine --> demodata[DemoData]
  mc --> demodata
  fit --> demodata
  demodata --> site[Static demo]
```

Details, failure modes, concurrency model and ADRs: `docs/ARCHITECTURE.md`.

## Usage

### Bundled drill

One command runs the bundled drill:

```bash
dotnet run --project src/ColdChainLab.Cli -- demo --out artifacts/demo
```

Exit 0. The terminal line `detection-delay-min 3 fault power-loss-1` is the expected result. The human-readable report is `artifacts/demo/power-loss-drill.summary.txt`. It should contain `detection delay: 3 min, fault power-loss-1, detected at minute 15`. The machine-readable copy is `artifacts/demo/power-loss-drill.events.json`.

The export directory also contains:

- `power-loss-drill.scenario.json` — the scenario that was run
- `power-loss-drill.temperature.csv` — simulated ground truth, one row per minute
- `power-loss-drill.observations.csv` — samples the logger kept
- `power-loss-drill.events.json` — machine-readable findings
- `power-loss-drill.summary.txt` — human-readable table and findings

Inspect the summary. The detection delay for this drill is **3 minutes**: the continuous trace reaches 8.0 °C at minute 12, and the 5-minute logger first records that at minute 15. The finding names fault `power-loss-1`, which is the same id as in the exported scenario file.

Time fields are minutes. Temperatures are °C. The summary repeats the simulation label, the demonstration thresholds, and the limitation next to the findings.

The same drill with the minute-15 and minute-20 samples removed:

```bash
dotnet run --project src/ColdChainLab.Cli -- demo dropout --out artifacts/demo-dropout
```

That report has no excursion alert. It has a missed excursion for `power-loss-1` and a separate gap alert for `logger-dropout-1`. Gap minutes are marked `gap` in the timeline and have no observed temperature.

`--json` prints the event report on stdout and leaves diagnostic text off that stream. `--help` lists commands and exits 0.

### Run a scenario file

```bash
dotnet run --project src/ColdChainLab.Cli -- run fixtures/valid/stable-hold.scenario.json --out artifacts/stable-hold
```

`stable-hold` stays at 5.0 °C and raises no excursion alert. `validate` checks a file without simulating:

```bash
dotnet run --project src/ColdChainLab.Cli -- validate fixtures/valid/power-loss-drill.scenario.json
```

### When the input is rejected

A negative thermal coefficient is rejected before any report is written. Exit code 2. The message names the field and the allowed range:

```bash
dotnet run --project src/ColdChainLab.Cli -- run fixtures/invalid/negative-coefficient.scenario.json --out artifacts/rejected
```

Other usage errors also exit 2. Exit 1 means the scenario was valid and the output directory could not be written. Exit 0 means the command finished.

### Real-data validation and Monte Carlo

```bash
dotnet run --project src/ColdChainLab.Cli -- validate-real
dotnet run --project src/ColdChainLab.Cli -- montecarlo --cadence 10 --trials 4000 --seed 7 --workers 2
```

`validate-real` prints the fitted coefficient, held-out RMSE and threshold-time errors. `montecarlo` prints the mean detection delay, its 95% interval, the closed form (interval / 2) and the convergence of the interval width.

## Tests

```bash
dotnet test ColdChainLab.slnx -c Release     # 38 tests
scripts/coverage.sh                          # prints COVERAGE_PCT (80.3 when last run)
make e2e                                     # Playwright against the built demo (set DEMO_PORT)
```

The end-to-end tests assert the real values on the page (true excursion at 7.70 min, alert at 10.00 min, 12.30 min delay with a dropout, held-out RMSE, Monte Carlo rows) and run again against the live site after each deploy.

## What the numbers mean

The hand calculation, the closed-form coefficient, and the expected event files for the synthetic fixtures are in `fixtures/oracle/power-loss-drill.md`; checksums and method links are in `fixtures/manifest.json`. NIST IR 7656 and the CDC Vaccine Storage and Handling Toolkit are linked there as method context and are not copied. Real-data evidence and its limits (one jar, not a clinic refrigerator; door-open and cooling not validated) are in `docs/validation.md`; sources and licenses in `docs/data-sources.md`; findings in `docs/analysis.md`.

## Tech stack

C# / .NET 10 (pure core library, console CLI), xUnit, coverlet; demo: Vite, TypeScript, Chart.js, Playwright. Dependency licenses: `THIRD_PARTY_NOTICES.md`.

## Project layout

`src/` engine and CLI, `tests/`, `fixtures/` (synthetic, closed form), `data/real/` (real trace + checksum), `demo/` (site), `docs/`, `examples/` (sample drill output), `scripts/`.

## Roadmap

- Validate door-open and active pull-down against real refrigerator traces, then expose them in the demo.
- Fit the coefficient from a user's own logger export.
- Free-form inputs in the browser by running the engine in WebAssembly.

## Contributing

See `CONTRIBUTING.md` and `CODE_OF_CONDUCT.md`; security reports: `SECURITY.md`. Release history: `CHANGELOG.md`.

## License

MIT. See `LICENSE`.
