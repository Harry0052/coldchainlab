# Findings

All numbers come from `demo-data.json` produced by the engine on 2026-12-04 (see `docs/validation.md` for how far the model can be trusted). They are results under the model's assumptions for one measured jar warm-up, not statements about any clinic refrigerator.

1. Interval sets the average wait. With the power loss starting at a random moment, mean time from true crossing to alert equals half the logger interval: 0.495 min at 1 min, 2.51 min at 5 min, 9.98 min at 20 min (4000 trials each, closed form inside the 95% interval for all six).
2. In the fixed 16 C case the true crossing is at 7.70 min. A 5 minute logger alerts at minute 10 (2.30 min later); a 20 minute logger alerts at minute 20 (12.30 min later).
3. A dropout does not delay the temperature, only what the logger knows. In the 28 dropout placements per interval (start 5 to 35 min, length 5 to 20 min, 16 C limit): intervals of 1, 2, 5 and 10 minutes missed the excursion in 0 of 28; the 15 minute logger in 3 of 28; the 20 minute logger in 1 of 28. Missed means no valid sample after the crossing before the run ended at 40 minutes, so this depends on the 40 minute window.
4. Where the excursion is still caught, a dropout can push the alert later: with a 5 minute logger and a dropout over minutes 5 to 15, the alert moves from minute 10 to minute 20 (delay 12.30 min), and a separate gap alert is raised at minute 10.
5. Evidence is segmented by gaps: a dropout leaves two evidence segments, so a recovered logger does not hide that its record was interrupted.

The page offers every table as CSV (drill and Monte Carlo).
