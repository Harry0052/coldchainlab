# Architecture

## Components and boundaries

```mermaid
flowchart LR
  scenario[Scenario JSON] --> validator[ScenarioValidator]
  validator --> engine[SimulationEngine<br/>truth, logger samples, alerts, gaps]
  engine --> writers[ResultWriter / SummaryWriter<br/>CSV, events JSON, text]
  trace[Real trace CSV<br/>data/real] --> fit[WarmUpFit<br/>calibrate and hold-out score]
  fit -->|k, ambient| engine
  engine --> mc[MonteCarlo<br/>seeded, parallel blocks]
  engine --> demodata[DemoData<br/>grid of drills + MC rows]
  mc --> demodata
  fit --> demodata
  demodata -->|demo-data.json| site[Static demo<br/>Vite, Chart.js]
  cli[CLI: run, validate, demo,<br/>validate-real, montecarlo, demo-data] --> validator
  cli --> fit
  cli --> mc
  cli --> demodata
```

- `src/ColdChainLab.Core`: pure library, no I/O except file readers/writers named above. Thermal state (`SimulationEngine.TemperatureAt`), sample observation, alert and gap rules, and metrics are separate private stages of `SimulationEngine.Run`, tested through its public surface.
- `src/ColdChainLab.Cli`: argument parsing and exit codes only (`CommandRunner`, `LabCommands`).
- `demo/`: static site. It never runs C#; it reads `demo-data.json`, which `make demo-data` regenerates from the real engine and the real trace. The file is git-ignored.

## Data flow

1. A scenario (or a fitted warm-up) goes in. The validator rejects bad coefficients, timing, ids and oversize files before anything is written.
2. The engine builds the true temperature (piecewise first-order regimes), the logger's samples (dropout removes samples, never changes temperature), and the report: true excursions, alerts, missed excursions, gap alerts, evidence segments.
3. Writers export scenario and result together (units: `min`, `C`).

## Concurrency model

Only Monte Carlo is parallel. Trials are grouped in fixed blocks of 256. `Parallel.For` runs blocks on at most `workers` threads; each block writes only its own slot of a result array (no shared mutable state, no locks). Trial i takes its random number from a stateless hash of (seed, i), not from a shared generator. The blocks are merged afterwards on one thread, in block order, with Chan's parallel-variance formula. Consequences: results are bit-identical for any worker count and any scheduling, and there is nothing for a race detector to find by construction. .NET has no ThreadSanitizer; the evidence is `MonteCarloTests` (1, 2, 4, 8 workers equal; 16 concurrent runs sharing a template equal).

## Failure modes

| Failure | Behaviour |
| --- | --- |
| Invalid scenario (negative coefficient, duration over 1440 min, cadence 0, unsafe id, file over 64 KiB) | Exit 2, field-level message, no files written. |
| Output directory unwritable or outside `--out` | Exit 1. |
| Trace file malformed or missing the warm-up | `FormatException` surfaced as exit 1 with a message. |
| Logger silent past the timeout | Gap alert, distinct from an excursion alert; a missed excursion is reported separately. |
| Demo data file missing | Page shows an error message, no chart. |

## Decisions (ADRs)

**ADR 1: One lumped first-order temperature.** Context: the boundaries rule out refrigerator control and viability judgments, and only a warm-up of a small mass could be validated. Decision: a single temperature relaxing exponentially towards the regime's equilibrium. Trade-off: cannot represent compressor cycling or shelf gradients; exact closed-form checks and cheap Monte Carlo. Revisit with real cabinet traces.

**ADR 2: Browser demo is precomputed engine output, not WebAssembly.** Context: the demo must run the real engine on real data and work offline. Decision: build-time JSON from the CLI over a grid (interval, limit, dropout start and length) plus Monte Carlo rows; static Vite page. Trade-off: parameters are on a grid rather than free; the page is about 60 KB gzipped plus 440 KB of JSON and needs no runtime download. Alternative (Blazor WebAssembly) keeps arbitrary inputs at a multi-megabyte cost.

**ADR 3: Deterministic, order-independent Monte Carlo.** Decision: stateless per-trial hashing plus block-ordered merge (see Concurrency). Trade-off: a little hashing cost per trial; reproducibility and trivially safe parallelism.

**ADR 4: Detection never looks ahead.** Alerts use samples in time order; a gap alert fires when silence reaches the timeout. This is what a real logger can know, and it keeps the missed-excursion versus gap distinction honest.

**ADR 5: Demo thresholds and coefficients are labelled, not authoritative.** Limits (2 C and 8 C in fixtures; 14 to 20 C in the demo) are demonstration values; the fitted coefficient applies to one jar. Everything simulated is labelled "simulated" in the UI and reports.
