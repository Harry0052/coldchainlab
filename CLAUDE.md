# ColdChainLab: agent notes

C# / .NET 10 rehearsal tool: simulate a fridge failure, score whether a logger notices. Training drill only.

## Commands
- Install: `dotnet restore ColdChainLab.slnx --locked-mode` and `cd demo && npm ci`
- Lint: `dotnet format ColdChainLab.slnx --verify-no-changes --no-restore` (apply with `dotnet format ColdChainLab.slnx`)
- Test: `dotnet test ColdChainLab.slnx -c Release`; coverage: `scripts/coverage.sh`
- Build: `dotnet build ColdChainLab.slnx -c Release`
- Fetch/verify data: `scripts/fetch_data.sh` (SHA-256 in `data/real/SHA256SUMS`)
- Demo data (engine output): `make demo-data`; site: `make demo-build`; serve: `make demo`
- E2E: `make e2e` (set `DEMO_PORT`; `BASE_URL=<live url> npm run e2e` in `demo/` tests the live site)
- Screenshot: `make screenshot` then copy `docs/assets/demo.png` (see demo/scripts/screenshot.mjs)
- CLI: `dotnet run --project src/ColdChainLab.Cli -- <demo|run|validate|validate-real|montecarlo|demo-data>`

## Layout
`src/ColdChainLab.Core` (pure engine), `src/ColdChainLab.Cli`, `tests/`, `fixtures/` (synthetic, closed-form), `data/real/` (real trace), `demo/` (Vite + Chart.js), `docs/`, `examples/`.

## Conventions
- Time is minutes, temperature is C, everywhere including exports.
- No fake data: the demo uses the real trace and engine output; `demo/public/data/` is generated, never hand-edited or committed.
- Anything simulated is labelled "simulated". Door-open and cooling models are not validated; keep them out of the demo.
- No live alarms, inventory, viability or compliance judgments, no refrigerator control.
- Warnings are errors; core library stays dependency-free.
- Conventional Commits (`feat:`, `fix:`, `docs:`, `test:`, `chore:`, `ci:`, `build:`). No secrets; run `gitleaks detect --no-banner`.
- Version lives in `Directory.Build.props`; release is a `v*.*.*` tag pushed by the owner (`release.yml`).
