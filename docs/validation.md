# Validation

Two parts. Part 1 (below) compares the engine's warm-up with a real measured trace. Part 2 is the original acceptance evidence on synthetic fixtures (checked 2026-11-23).

## Part 1. Real-data validation (2026-12-04)

Ground truth: IoT-Tracer breach trial, node temperature, one sample per minute, a sealed 1.7 L glass jar moved from a refrigerator into room air at 15:15 on 2026-11-03 (MIT, `docs/data-sources.md`, SHA-256 verified by a test).

Method (`WarmUpFit`, `coldchainlab validate-real`): the engine's unpowered warm-up (`SimulationEngine.TemperatureAt`, power-loss regime) starts at the first measured value, 11.9 C. Two parameters are fitted on the first 20 samples (minutes 0 to 19): the coefficient (golden-section search) and the room temperature (exact least squares). The 21 remaining samples (minutes 20 to 40) were never used in the fit.

| Metric | Value |
| --- | ---: |
| Fitted coefficient | 0.0725 per minute |
| Fitted room temperature | 21.49 C |
| RMSE on calibration samples (20) | 0.036 C |
| RMSE on held-out samples (21) | 0.379 C |
| Largest held-out absolute error | 0.639 C |
| Time to reach 14 C: measured / engine | 3.33 / 3.42 min (error +0.09) |
| Time to reach 16 C | 7.75 / 7.71 min (error -0.04) |
| Time to reach 18 C | 14.00 / 13.95 min (error -0.05) |
| Time to reach 20 C | 24.00 / 25.71 min (error +1.71) |

Tests: `RealDataTests.Engine_predicts_the_held_out_part_of_a_real_warm_up` (held-out RMSE under 0.5 C, max under 0.8 C, threshold times within 0.5 min up to 18 C).

What this does and does not show:

- It supports the first-order warm-up form for a small thermal mass in room air, over a 10 C rise. Error grows late in the rise (the measured curve flattens slower than a single exponential), visible at the 20 C crossing.
- It is one trace, one run, a jar rather than a clinic refrigerator. The coefficient (0.0725 per minute, a time constant of about 14 minutes) is NOT transferable to a refrigerator cabinet; the demo uses it only for this jar-like object. A user's real refrigerator needs its own coefficient.
- Not validated, and therefore not offered in the demo: the door-open regime, active cooling or pull-down (the trace has a pull-down phase, 16:00 to 16:45, not analysed here), and any sensor model beyond ideal periodic sampling.
- Dropout, gap, and delay logic are deterministic bookkeeping over the simulated series, covered by the unit tests in Part 2 and the Monte Carlo check below, not by measurement.

## Monte Carlo check against a closed form

Wait for the next sample after the true crossing, with the fault starting at a uniform phase against the logger grid, has mean cadence / 2. 4000 seeded trials per interval (seed 20261204, power-loss scenario with the fitted coefficient, 16 C limit), each trial a full engine run:

| Interval (min) | Mean delay | 95% CI | Closed form |
| ---: | ---: | --- | ---: |
| 1 | 0.495 | 0.486 to 0.504 | 0.5 |
| 2 | 0.988 | 0.970 to 1.006 | 1.0 |
| 5 | 2.510 | 2.466 to 2.554 | 2.5 |
| 10 | 4.963 | 4.873 to 5.052 | 5.0 |
| 15 | 7.517 | 7.383 to 7.650 | 7.5 |
| 20 | 9.978 | 9.801 to 10.155 | 10.0 |

The closed form lies inside every interval. Tests: `MonteCarloTests` (closed form in CI, spread equals cadence over root 12, half-width shrinking like one over root n, identical results for 1, 2, 4 and 8 workers).

## Part 2. Acceptance evidence on synthetic fixtures

Every result in this part is from the synthetic fixtures in this repository, not from a measurement.

## Environment

- OS: Linux 6.12.113+ x86_64
- SDK: .NET 10.0.115 (the 2026-11-23 run used 10.0.404)
- `dotnet format ColdChainLab.slnx --verify-no-changes`: exit 0
- `dotnet test ColdChainLab.slnx`: Passed, 38 tests, 0 failed (26 original, 12 added on 2026-12-04)
- `dotnet list ColdChainLab.slnx package --vulnerable --include-transitive`: no vulnerable packages for the CLI, core, or test projects

The test host prints a notice when `VSTEST_ARTIFACTS_DIRECTORY` is unset. Setting that variable removes the notice. It does not change the assertions.

## Tolerances

The power-loss curve is the closed form

`T(t) = 25 + (5 - 25) * exp(-0.013543244125 * t)`

with `t` in minutes. Tests compare engine temperatures with that expression within `1e-6` °C, and with the six-decimal CSV within `5e-7` °C. Event times in the frozen drill are whole minutes and match exactly (`delayMinutes` 3, detection at minute 15, gap alert at minute 20). This is a synthetic fixture, not a calibrated measurement.

## Acceptance cases

| Case | Expected | Observed |
| --- | --- | --- |
| Stable hold, cooling on, no fault, initial = target = 5 °C | `T(t) = 5` for the whole run. No excursion alert. | `SimulationTests.Stable_hold_stays_at_the_target_and_raises_no_excursion`. Every truth and observed row is 5 °C. Event list empty. |
| Power loss, door closed | Temperature rises at every whole minute and stays below 25 °C. `T(12) = 8` °C. | Same test class, `Power_loss_matches_the_closed_form_and_warms_toward_ambient`. Monotonic, each row below ambient, minute 12 within `1e-6` of 8 °C. |
| Same truth, cadence 5 min vs 10 min | 5-minute logger detects at minute 15 (delay 3). 10-minute logger detects at minute 20 (delay 8). | `Slower_sampling_detects_the_same_excursion_later`. Delays 3 and 8. |
| Dropout of minutes 15 and 20 | Truth at minute 15 is unchanged. No excursion alert. Missed excursion uses fault `power-loss-1`. Gap alert uses fault `logger-dropout-1` at minute 20. | `Dropout_reports_a_missed_excursion_and_a_separate_gap`. |
| Logger recovery | Samples at 0, 5, 10, and 25. Two evidence segments. Late alert at minute 25 (delay 13) and a closed gap that keeps its own fault id. | `Logger_recovery_opens_a_second_evidence_segment`. |
| Clean 5 °C trace | No excursion alert. | Stable-hold result above. |
| Invalid coefficient | Reject `thermal.coefficientPerMinute` of `-0.2` before writing a report. | `validate` and `run` exit 2. Message: must be greater than 0 and at most 5 per minute. `examples/negative-coefficient.txt`. |
| Invalid timing and ids | Duration 1441 minutes rejected. Scenario id `../escape` rejected. Cadence 0 rejected. Files over 65536 bytes rejected. | `Unreasonably_long_runs_and_unsafe_ids_are_rejected`, `Non_positive_cadence_is_invalid_timing`, `Oversized_payload_is_rejected_before_it_is_treated_as_a_scenario`. |
| Units through export | Reports use `min` and `C`. CSV header is `minute_min,timestamp_utc,temperature_c`. | Event JSON and summary files under `examples/power-loss-drill/`. |
| Frozen metric | Delay 3 minutes on the observed drill, and the dropout replay separates the miss from the gap. | Fresh `demo` on 2026-11-23, warm `dotnet run --no-build`, exit 0 in 0.521 s. Stdout: `detection-delay-min 3 fault power-loss-1`. Dropout summary in `examples/power-loss-dropout/power-loss-dropout.summary.txt`. |

Detection uses logger samples in time order. It does not read a later sample to decide an earlier alert. A gap is raised when silence reaches `dropoutTimeoutMinutes`, not by changing the simulated temperature.

## Trust boundaries

- Input is a local scenario file. The parser requires schema version 1, rejects unknown fields, and stops at 65536 bytes.
- Scenario and fault ids are a short lowercase token, so output file names cannot leave the chosen directory.
- `ResultWriter` writes only paths whose full path is inside the `--out` directory.
- The program does not start a process, open a socket, or read a secret. There is no service account.
- Demo scenarios are embedded from `fixtures/valid/`. The engine does not fetch NIST, CDC, or any other remote data.
- Dependencies are the SDK plus test-only packages locked in `packages.lock.json`: xUnit 2.9.3 (Apache-2.0), xunit.runner.visualstudio 3.1.4 (Apache-2.0), Microsoft.NET.Test.Sdk 18.12.0 (MIT), coverlet.collector 6.0.4 (MIT). The shipped CLI and core projects have no package references. `dotnet list package --vulnerable` reported none.
- This repository is MIT. Fixture text is original. NIST IR 7656 and the CDC storage toolkit are linked from `fixtures/manifest.json` and are not copied.

## Performance

Supported demo: one refrigerator, 20 minutes, truth every minute, logger every 5 minutes. Fixture tree size on disk: 15680 bytes.

| Measurement | Result | Budget |
| --- | ---: | --- |
| 50 engine runs of `power-loss-drill`, including the delay assertion | 29 ms in `PerformanceTests` | under 2000 ms |
| Warm `dotnet run --no-build -- demo` writing a fresh directory | 0.521 s | under 5 s |

The budget is for an interactive rehearsal on a developer machine. It is not a claim about a multi-fridge fleet.

## Residual limitations

- Coefficients and the 2 °C / 8 °C thresholds are demonstration choices. They are not a fit to NIST IR 7656 and they are not a storage standard.
- The model is one lumped temperature. It has no product, no inventory, and no instruction to use or discard anything.
- An unresolved excursion or gap means the scenario ended, not that a real refrigerator was still warm.
- No hardware logger was attached. A real digital data logger is out of scope.
