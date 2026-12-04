# Foundation research

Searched on 2026-12-04. Star counts and push dates are from `gh api search/repositories` on that date; licenses are as GitHub reports them.

| Candidate | Evidence | Decision |
| --- | --- | --- |
| xUnit (`xunit/xunit`) | 4616 stars, pushed 2026-12-01, Apache-2.0 packages (xunit 2.9.3) | Used for tests. |
| Blazor WebAssembly | Part of the .NET SDK | Not used. The demo is a small static Vite + TypeScript page over JSON produced by the real C# engine; a WASM runtime would add several MB for a page that only needs the precomputed grid. The CLI command `demo-data` runs the engine at build time, never by hand. |
| SimSharp (`heal-research/SimSharp`) | 163 stars, last push 2023-06-09, MIT | Not used. The model is one first-order state with closed-form segments; an event-queue simulator adds a dependency and no accuracy. Stale. |
| MathNet.Numerics (`mathnet/mathnet-numerics`) | 3774 stars, last push 2025-03-03, MIT | Not used. The only numerics are a golden-section search and Welford/Chan statistics, about 60 lines, tested directly. |
| Spectre.Console | Not evaluated in depth | Not used; the CLI prints plain text that is easy to grep in CI. |
| OpenModelica (`OpenModelica/OpenModelica`) | 1510 stars, pushed 2026-12-03 | Not used. A multi-zone fridge model is outside this tool's boundary (one lumped temperature) and could not be validated against data available here. Listed as roadmap. |
| EnergyPlus / Modelica Buildings Library | Not checked in this session (search was cut off) | Not used; not verified. |
| Chart.js 4.6.2 | MIT, npm | Used for the demo chart (bundled, no CDN). |
| Vite 8.4.1, TypeScript, Playwright 1.63.0 | MIT / Apache-2.0 | Demo build and end-to-end tests. |
| Real data: IoT-Tracer validation data | MIT, GitHub | Used for validation and the demo. See `docs/data-sources.md`. |

Earlier overlap review of existing cold-chain tools (reefer simulators, excursion engines): `docs/history/overlap.md`. None gave the clinic drill output (delay, missed excursion distinct from a gap), so the engine stays in this repository.

## Conclusion

Build on the .NET SDK and xUnit, keep the shipped libraries dependency-free, and validate the thermal model against a real measured trace rather than adopting a heavier simulation framework.
