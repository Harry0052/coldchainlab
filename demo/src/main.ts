import './style.css';
import {
  Chart,
  Legend,
  LineController,
  LineElement,
  LinearScale,
  PointElement,
  ScatterController,
  Tooltip,
} from 'chart.js';
import { fetchJson, fmtInt, fmtNum, h, mountShell, seriesColors, cssVar } from './ui';

Chart.register(Legend, LineController, LineElement, LinearScale, PointElement, ScatterController, Tooltip);

type Ev = {
  kind: string;
  faultId?: string;
  status: string;
  startMinute?: number;
  endMinute?: number;
  detectedMinute?: number;
  delayMinutes?: number;
};
type Run = {
  cadence: number;
  high: number;
  dropStart: number | null;
  dropLength: number | null;
  observations: [number, number][];
  segments: number;
  events: Ev[];
};
type TraceRow = { minute: number; clock: string; measured: number; predicted: number; holdout: boolean };
type Threshold = { thresholdCelsius: number; measuredMinute: number | null; predictedMinute: number | null; errorMinutes: number | null };
type Mc = { cadenceMinutes: number; trials: number; seed: number; meanDelayMinutes: number; ciLowMinutes: number; ciHighMinutes: number; closedFormMinutes: number; missedFraction: number };
type Data = {
  limitation: string;
  source: { name: string; license: string; url: string; commit: string; file: string; sha256: string; note: string };
  fit: { coefficientPerMinute: number; ambientCelsius: number; initialCelsius: number; calibrationMinutes: number; calibrationRmse: number; holdoutRmse: number; holdoutMaxAbsError: number; thresholds: Threshold[] };
  trace: TraceRow[];
  axes: { cadences: number[]; highLimits: number[]; dropoutStarts: number[]; dropoutLengths: number[]; lowCelsius: number; durationMinutes: number };
  runs: Run[];
  monteCarlo: Mc[];
};

const app = mountShell({
  title: 'ColdChainLab',
  pitch: 'Would your temperature logger notice a refrigerator failure? Replay a measured warm-up, set the logger, and see what it catches and what it misses.',
  repo: 'Harry0052/coldchainlab',
  datasets: [
    {
      name: 'IoT-Tracer cold-chain validation data (breach trial, 2026-11-03)',
      license: 'MIT',
      url: 'https://github.com/proffatih/iot-tracer-cold-chain-validation',
    },
  ],
  notice:
    'Research software, not advice. Synthetic demonstration thresholds; no vaccine viability, disposition or compliance judgment. Simulated results are labelled "simulated".',
});

const csvEscape = (v: string | number): string => `"${String(v).replace(/"/g, '""')}"`;
const download = (name: string, rows: (string | number)[][]): void => {
  const blob = new Blob([`${rows.map((r) => r.map(csvEscape).join(',')).join('\n')}\n`], { type: 'text/csv' });
  const a = h('a', { href: URL.createObjectURL(blob), download: name });
  document.body.append(a);
  a.click();
  a.remove();
};

const eventLabel: Record<string, string> = {
  'true-excursion': 'True excursion (simulated)',
  'excursion-alert': 'Alert raised',
  'missed-excursion': 'Missed excursion',
  'gap-alert': 'Data-gap alert',
};
const eventIcon: Record<string, [string, string]> = {
  'excursion-alert': ['good', '✓'],
  'missed-excursion': ['bad', '✕'],
  'gap-alert': ['warn', '!'],
  'true-excursion': ['warn', '●'],
};
const mm = (v: number | undefined | null): string => (v === undefined || v === null ? '—' : fmtNum(v, 2));

async function start(): Promise<void> {
  const data = await fetchJson<Data>('./data/demo-data.json');
  const ax = data.axes;

  const select = (id: string, label: string, values: (number | string)[], fmt: (v: number | string) => string, initial: number | string): HTMLLabelElement =>
    h('label', {}, label, h('select', { id }, ...values.map((v) => h('option', { value: String(v), selected: v === initial }, fmt(v)))));
  const cadence = select('cadence', 'Logger interval (min)', ax.cadences, (v) => `${v}`, 5);
  const high = select('high', 'High alert limit (°C)', ax.highLimits, (v) => `${v}`, 16);
  const dStart = select('drop-start', 'Logger dropout starts (min)', ['none', ...ax.dropoutStarts], (v) => (v === 'none' ? 'no dropout' : `${v}`), 'none');
  const dLen = select('drop-length', 'Dropout length (min)', ax.dropoutLengths, (v) => `${v}`, 10);

  const stats = h('div', { class: 'stats', id: 'stats', 'aria-live': 'polite' });
  const canvas = h('canvas', { role: 'img', 'aria-label': 'Temperature over time: engine simulation, measured trace, logger samples and the alert limit', id: 'chart' });
  const tbody = h('tbody', { id: 'events' });
  const samples = h('tbody', { id: 'samples' });
  const dl = h('button', { type: 'button', id: 'dl-run' }, 'Download this drill as CSV');

  app.append(
    h(
      'section',
      { class: 'card', id: 'drill' },
      h('h2', {}, 'Rehearse a power loss against your logger'),
      h('p', { class: 'sub' }, `Unpowered warm-up from ${fmtNum(data.fit.initialCelsius, 1)} °C towards ${fmtNum(data.fit.ambientCelsius, 1)} °C room air. The engine temperature uses coefficients fitted to a real trace. Alerts and gaps come from the same engine that ships in the CLI.`),
      h('div', { class: 'controls' }, cadence, high, dStart, dLen, dl),
      stats,
      h('div', { class: 'chart' }, canvas),
      h('p', { class: 'callout simulated' }, 'Simulated: the engine line, logger samples, alerts and gaps are model output. Only the dots labelled "Measured" are real readings.'),
      h('h3', {}, 'What the logger reported'),
      h('div', { class: 'table-scroll' }, h('table', { class: 'data' }, h('thead', {}, h('tr', {}, h('th', {}, 'Event'), h('th', {}, 'Fault'), h('th', {}, 'Status'), h('th', { class: 'num' }, 'Start (min)'), h('th', { class: 'num' }, 'Alert / end (min)'), h('th', { class: 'num' }, 'Delay (min)'))), tbody)),
      h('details', {}, h('summary', {}, 'Logger samples as a table'), h('div', { class: 'table-scroll' }, h('table', { class: 'data' }, h('thead', {}, h('tr', {}, h('th', { class: 'num' }, 'Minute'), h('th', { class: 'num' }, 'Reading (°C)'))), samples))),
    ),
  );

  let chart: Chart | undefined;
  let current: Run | undefined;
  const find = (): Run | undefined => {
    const c = Number((cadence.querySelector('select') as HTMLSelectElement).value);
    const hi = Number((high.querySelector('select') as HTMLSelectElement).value);
    const ds = (dStart.querySelector('select') as HTMLSelectElement).value;
    const dl2 = Number((dLen.querySelector('select') as HTMLSelectElement).value);
    return data.runs.find((r) => r.cadence === c && r.high === hi && (ds === 'none' ? r.dropStart === null : r.dropStart === Number(ds) && r.dropLength === dl2));
  };

  const paint = (): void => {
    const run = find();
    if (!run) return;
    current = run;
    (dLen.querySelector('select') as HTMLSelectElement).disabled = run.dropStart === null;
    const alert = run.events.find((e) => e.kind === 'excursion-alert');
    const missed = run.events.find((e) => e.kind === 'missed-excursion');
    const truth = run.events.find((e) => e.kind === 'true-excursion');
    const gaps = run.events.filter((e) => e.kind === 'gap-alert');
    const tile = (label: string, value: string, note: string): HTMLElement =>
      h('div', { class: 'stat' }, h('div', { class: 'label' }, label), h('div', { class: 'value' }, value), h('div', { class: 'note' }, note));
    stats.replaceChildren(
      tile('True excursion begins', `${mm(truth?.startMinute)} min`, `engine crosses ${run.high} °C (simulated)`),
      tile('Logger alert', alert ? `${mm(alert.detectedMinute)} min` : 'none', alert ? `${mm(alert.delayMinutes)} min after the true excursion` : 'the excursion was missed'),
      tile('Outcome', alert ? '✓ noticed' : missed ? '✕ missed' : '—', missed ? 'no valid sample after the crossing' : 'excursion alert raised'),
      tile('Data-gap alerts', fmtInt(gaps.length), `${run.segments} evidence segment${run.segments === 1 ? '' : 's'}`),
    );

    tbody.replaceChildren(
      ...run.events.map((e) => {
        const [cls, icon] = eventIcon[e.kind] ?? ['warn', '•'];
        const startEnd = e.kind === 'true-excursion' || e.kind === 'gap-alert';
        return h('tr', {}, h('td', {}, h('span', { class: `pill ${cls}` }, `${icon} ${eventLabel[e.kind] ?? e.kind}`)), h('td', {}, e.faultId ?? '—'), h('td', {}, e.status), h('td', { class: 'num' }, startEnd ? mm(e.startMinute) : '—'), h('td', { class: 'num' }, e.kind === 'excursion-alert' || e.kind === 'gap-alert' ? mm(e.detectedMinute) : mm(e.endMinute)), h('td', { class: 'num' }, mm(e.delayMinutes)));
      }),
    );
    samples.replaceChildren(...run.observations.map(([m, v]) => h('tr', {}, h('td', { class: 'num' }, fmtNum(m, 0)), h('td', { class: 'num' }, fmtNum(v, 2)))));
    drawChart(run);
  };

  const drawChart = (run: Run): void => {
    const [c1, c2, c3, c4] = seriesColors();
    const text = cssVar('--text-2');
    const alert = run.events.find((e) => e.kind === 'excursion-alert');
    const lo = Math.floor(Math.min(...data.trace.map((r) => r.measured)) - 1);
    const hiY = Math.ceil(Math.max(...data.trace.map((r) => r.measured)) + 1);
    const drop = run.dropStart === null ? [] : [{ x: run.dropStart, y: lo + 0.3 }, { x: run.dropStart + (run.dropLength ?? 0), y: lo + 0.3 }];
    const config = {
      datasets: [
        { type: 'line' as const, label: 'Engine temperature (simulated)', data: data.trace.map((r) => ({ x: r.minute, y: r.predicted })), borderColor: c1, backgroundColor: c1, borderWidth: 2, pointRadius: 0, tension: 0 },
        { type: 'scatter' as const, label: 'Measured (real trace)', data: data.trace.map((r) => ({ x: r.minute, y: r.measured })), borderColor: c3, backgroundColor: c3, pointRadius: 2.5 },
        { type: 'scatter' as const, label: 'Logger samples (simulated)', data: run.observations.map(([x, y]) => ({ x, y })), borderColor: c2, backgroundColor: c2, pointRadius: 6, pointStyle: 'rectRot' as const },
        { type: 'line' as const, label: `High limit ${run.high} °C`, data: [{ x: 0, y: run.high }, { x: ax.durationMinutes, y: run.high }], borderColor: c4, backgroundColor: c4, borderDash: [6, 4], borderWidth: 2, pointRadius: 0 },
        { type: 'line' as const, label: 'Logger dropout (simulated)', data: drop, borderColor: text, backgroundColor: text, borderWidth: 6, pointRadius: 0 },
        { type: 'scatter' as const, label: 'Alert raised', data: alert?.detectedMinute === undefined ? [] : [{ x: alert.detectedMinute, y: run.observations.find(([m]) => m === alert.detectedMinute)?.[1] ?? run.high }], borderColor: text, backgroundColor: text, pointRadius: 9, pointStyle: 'triangle' as const },
      ],
    };
    if (chart) chart.destroy();
    chart = new Chart(canvas, {
      type: 'scatter',
      data: config,
      options: {
        responsive: true,
        maintainAspectRatio: false,
        animation: false,
        interaction: { mode: 'nearest', intersect: true },
        plugins: { legend: { position: 'bottom', labels: { color: text, usePointStyle: true } }, tooltip: { callbacks: { label: (ctx) => `${ctx.dataset.label}: ${fmtNum(ctx.parsed.y ?? 0, 2)} °C at ${fmtNum(ctx.parsed.x ?? 0, 1)} min` } } },
        scales: {
          x: { type: 'linear', min: 0, max: ax.durationMinutes, title: { display: true, text: 'Minutes since power loss', color: text }, ticks: { color: text }, grid: { color: cssVar('--grid') }, border: { color: cssVar('--axis') } },
          y: { min: lo, max: hiY, title: { display: true, text: 'Temperature (°C)', color: text }, ticks: { color: text }, grid: { color: cssVar('--grid') }, border: { color: cssVar('--axis') } },
        },
      },
    });
  };

  for (const el of [cadence, high, dStart, dLen]) el.querySelector('select')!.addEventListener('change', paint);
  dl.addEventListener('click', () => {
    if (!current) return;
    download('coldchainlab-drill.csv', [
      ['record', 'minute_min', 'value_c', 'detail'],
      ...current.observations.map(([m, v]) => ['logger-sample (simulated)', m, v, `cadence ${current!.cadence} min`]),
      ...current.events.map((e) => [e.kind, e.detectedMinute ?? e.startMinute ?? '', '', `${e.status}; delay ${e.delayMinutes ?? 'n/a'} min`]),
    ]);
  });
  window.addEventListener('themechange', paint);
  paint();

  // Validation against the real trace
  const f = data.fit;
  app.append(
    h(
      'section',
      { class: 'card', id: 'validation' },
      h('h2', {}, 'Does the model match reality?'),
      h('p', { class: 'sub' }, `The engine's warm-up (coefficient and room temperature) was fitted on the first ${f.calibrationMinutes + 1} measured minutes. The remaining minutes were never seen by the fit.`),
      h('div', { class: 'stats', id: 'fit-stats' },
        h('div', { class: 'stat' }, h('div', { class: 'label' }, 'Held-out RMSE'), h('div', { class: 'value' }, `${fmtNum(f.holdoutRmse, 2)} °C`), h('div', { class: 'note' }, `max error ${fmtNum(f.holdoutMaxAbsError, 2)} °C`)),
        h('div', { class: 'stat' }, h('div', { class: 'label' }, 'Fit RMSE'), h('div', { class: 'value' }, `${fmtNum(f.calibrationRmse, 2)} °C`), h('div', { class: 'note' }, 'on the calibration minutes')),
        h('div', { class: 'stat' }, h('div', { class: 'label' }, 'Fitted coefficient'), h('div', { class: 'value' }, `${fmtNum(f.coefficientPerMinute, 4)}/min`), h('div', { class: 'note' }, `room ${fmtNum(f.ambientCelsius, 2)} °C`))),
      h('div', { class: 'table-scroll' }, h('table', { class: 'data' }, h('thead', {}, h('tr', {}, h('th', { class: 'num' }, 'Threshold (°C)'), h('th', { class: 'num' }, 'Measured crossing (min)'), h('th', { class: 'num' }, 'Engine crossing (min)'), h('th', { class: 'num' }, 'Error (min)'))), h('tbody', { id: 'thresholds' }, ...f.thresholds.map((t) => h('tr', {}, h('td', { class: 'num' }, fmtNum(t.thresholdCelsius, 0)), h('td', { class: 'num' }, mm(t.measuredMinute)), h('td', { class: 'num' }, mm(t.predictedMinute)), h('td', { class: 'num' }, t.errorMinutes === null ? '—' : `${t.errorMinutes > 0 ? '+' : ''}${fmtNum(t.errorMinutes, 2)}`)))))),
      h('p', { class: 'callout' }, `Real data: a 1.7 L sealed jar carried from a refrigerator into room air (${data.source.note}) Validated only for this unpowered warm-up of a small thermal mass. The door-open and active cooling paths are not validated and are not offered here. See docs/validation.md.`),
    ),
  );

  // Monte Carlo
  app.append(
    h(
      'section',
      { class: 'card', id: 'montecarlo' },
      h('h2', {}, 'How long does a logger take to notice, on average?'),
      h('p', { class: 'sub' }, 'Simulated: the power loss starts at a random moment between two logger samples. Mean wait for the next sample, 95% confidence interval, and the closed-form answer (interval / 2).'),
      h('div', { class: 'table-scroll' }, h('table', { class: 'data' }, h('thead', {}, h('tr', {}, h('th', { class: 'num' }, 'Logger interval (min)'), h('th', { class: 'num' }, 'Trials'), h('th', { class: 'num' }, 'Mean delay (min)'), h('th', { class: 'num' }, '95% CI (min)'), h('th', { class: 'num' }, 'Closed form (min)'), h('th', {}, 'Closed form inside CI'))), h('tbody', { id: 'mc' }, ...data.monteCarlo.map((m) => {
        const ok = m.closedFormMinutes >= m.ciLowMinutes && m.closedFormMinutes <= m.ciHighMinutes;
        return h('tr', {}, h('td', { class: 'num' }, fmtNum(m.cadenceMinutes, 0)), h('td', { class: 'num' }, fmtInt(m.trials)), h('td', { class: 'num' }, fmtNum(m.meanDelayMinutes, 3)), h('td', { class: 'num' }, `${fmtNum(m.ciLowMinutes, 3)} to ${fmtNum(m.ciHighMinutes, 3)}`), h('td', { class: 'num' }, fmtNum(m.closedFormMinutes, 3)), h('td', {}, h('span', { class: `pill ${ok ? 'good' : 'bad'}` }, ok ? '✓ yes' : '✕ no')));
      })))),
      h('button', { type: 'button', id: 'dl-mc' }, 'Download as CSV'),
    ),
  );
  document.getElementById('dl-mc')!.addEventListener('click', () =>
    download('coldchainlab-montecarlo.csv', [
      ['interval_min', 'trials', 'seed', 'mean_delay_min', 'ci_low_min', 'ci_high_min', 'closed_form_min'],
      ...data.monteCarlo.map((m) => [m.cadenceMinutes, m.trials, m.seed, m.meanDelayMinutes, m.ciLowMinutes, m.ciHighMinutes, m.closedFormMinutes]),
    ]),
  );
}

start().catch((error: unknown) => {
  app.append(h('p', { class: 'callout', role: 'alert' }, `Could not load the demo data: ${String(error)}`));
});
