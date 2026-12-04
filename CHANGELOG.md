# Changelog

## 0.2.0 - 2026-12-04

- Live demo (GitHub Pages) that replays a real measured warm-up and lets the user change logger interval, alert limit and dropout. Data comes from the real engine.
- Real data: IoT-Tracer breach trial (MIT) with checksum, `scripts/fetch_data.sh`, `docs/data-sources.md`.
- Validation of the warm-up against that trace: held-out RMSE 0.38 C (`validate-real`, `docs/validation.md`).
- Seeded, parallel Monte Carlo with confidence intervals and a closed-form check (`montecarlo`).
- New commands `validate-real`, `montecarlo`, `demo-data`.
- CI with coverage, deploy-demo and release workflows; Dependabot; issue and PR templates; Makefile.
- Docs: ARCHITECTURE (with ADRs), foundation, data-sources, analysis, THIRD_PARTY_NOTICES, CLAUDE.md. Build history moved to `docs/history/`; sample output moved to `examples/`.
- `global.json` now accepts any 10.0 SDK from 10.0.100.

## 0.1.0

First rehearsal release.

- One synthetic refrigerator, a configurable logger, and three fault kinds: power loss, door open, and logger dropout.
- The bundled power-loss drill reports a 3 minute detection delay.
- The dropout replay reports an undetected excursion and a separate gap alert.
- Scenario and result export as JSON, CSV, and a text summary. Thresholds are demonstration values.
- Fixtures are original closed-form series. NIST IR 7656 and the CDC Vaccine Storage and Handling Toolkit are linked as method context and are not redistributed.
