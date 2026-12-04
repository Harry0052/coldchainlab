using System.Globalization;

namespace ColdChainLab.Core;

public sealed record WarmUpValidation(
    double CoefficientPerMinute,
    double AmbientCelsius,
    double InitialCelsius,
    int CalibrationSamples,
    int HoldoutSamples,
    double CalibrationRmse,
    double HoldoutRmse,
    double HoldoutMaxAbsError,
    IReadOnlyList<ThresholdCheck> Thresholds,
    IReadOnlyList<PredictionRow> Rows);

public sealed record ThresholdCheck(double ThresholdCelsius, double? MeasuredMinute, double? PredictedMinute, double? ErrorMinutes);

public sealed record PredictionRow(double Minute, string Clock, double Measured, double Predicted, bool Holdout);

/// <summary>
/// Calibrates the engine's first-order unpowered warm-up (coefficient and ambient) on the first part
/// of a measured warm-up and scores it on the remaining, unseen part. Every prediction is produced by
/// <see cref="SimulationEngine.TemperatureAt"/>, so the validated code is the shipped code.
/// </summary>
public static class WarmUpFit
{
    public static Scenario PowerLossScenario(double coefficient, double ambient, double initial, double durationMinutes) =>
        new(
            Limits.SchemaVersion,
            "warm-up-fit",
            "Unpowered warm-up fitted to a measured trace.",
            new TimeSpec(new DateTimeOffset(2026, 11, 3, 15, 16, 0, TimeSpan.Zero), durationMinutes),
            new ThermalSpec(coefficient, 0.08, initial, ambient, initial),
            new ControlSpec("hold-target", true),
            new LoggerSpec(1, 10, 2, 8),
            [new FaultSpec("power-loss-1", FaultKind.PowerLoss, 0, durationMinutes)]);

    /// <param name="warmUp">Samples of the warm-up, minute 0 = first sample of the warm-up.</param>
    /// <param name="calibrationMinutes">Samples with minute &lt;= this value are used for the fit.</param>
    public static WarmUpValidation Validate(IReadOnlyList<MeasuredSample> warmUp, double calibrationMinutes, IReadOnlyList<double> thresholds)
    {
        var calibration = warmUp.Where(s => s.Minute <= calibrationMinutes + 1e-9).ToList();
        var holdout = warmUp.Where(s => s.Minute > calibrationMinutes + 1e-9).ToList();
        if (calibration.Count < 5 || holdout.Count < 5)
        {
            throw new ArgumentException("Need at least 5 calibration and 5 hold-out samples.");
        }

        var initial = warmUp[0].TemperatureCelsius;
        var duration = warmUp[^1].Minute;

        // For a fixed coefficient the engine output is linear in the ambient temperature, so the
        // least-squares ambient is exact. The coefficient is found by golden-section search.
        double Predict(double k, double ambient, double minute) =>
            SimulationEngine.TemperatureAt(PowerLossScenario(k, ambient, initial, duration), minute);

        double BestAmbient(double k)
        {
            const double a1 = 10, a2 = 40;
            double num = 0, den = 0;
            foreach (var s in calibration)
            {
                var p1 = Predict(k, a1, s.Minute);
                var slope = (Predict(k, a2, s.Minute) - p1) / (a2 - a1);
                num += slope * (s.TemperatureCelsius - p1 + slope * a1);
                den += slope * slope;
            }

            return Math.Clamp(num / den, 0, Limits.MaxTemperatureCelsius);
        }

        double Sse(double k)
        {
            var ambient = BestAmbient(k);
            return calibration.Sum(s => Math.Pow(Predict(k, ambient, s.Minute) - s.TemperatureCelsius, 2));
        }

        double lo = 0.001, hi = 0.5;
        var phi = (Math.Sqrt(5) - 1) / 2;
        for (var i = 0; i < 80; i++)
        {
            var c = hi - phi * (hi - lo);
            var d = lo + phi * (hi - lo);
            if (Sse(c) < Sse(d))
            {
                hi = d;
            }
            else
            {
                lo = c;
            }
        }

        var kFit = (lo + hi) / 2;
        var aFit = BestAmbient(kFit);

        var rows = warmUp
            .Select(s => new PredictionRow(s.Minute, s.Clock, s.TemperatureCelsius, Predict(kFit, aFit, s.Minute), s.Minute > calibrationMinutes + 1e-9))
            .ToList();

        static double Rmse(IEnumerable<PredictionRow> r) =>
            Math.Sqrt(r.Average(x => Math.Pow(x.Predicted - x.Measured, 2)));

        var checks = new List<ThresholdCheck>();
        foreach (var threshold in thresholds)
        {
            var measured = Crossing(rows.Select(r => (r.Minute, r.Measured)).ToList(), threshold);
            var predicted = Crossing(rows.Select(r => (r.Minute, r.Predicted)).ToList(), threshold);
            checks.Add(new ThresholdCheck(threshold, measured, predicted, measured is null || predicted is null ? null : predicted - measured));
        }

        var holdRows = rows.Where(r => r.Holdout).ToList();
        return new WarmUpValidation(
            kFit,
            aFit,
            initial,
            calibration.Count,
            holdout.Count,
            Rmse(rows.Where(r => !r.Holdout)),
            Rmse(holdRows),
            holdRows.Max(r => Math.Abs(r.Predicted - r.Measured)),
            checks,
            rows);
    }

    /// <summary>First minute at which a rising series reaches the threshold (linear interpolation).</summary>
    public static double? Crossing(IReadOnlyList<(double Minute, double Value)> series, double threshold)
    {
        for (var i = 1; i < series.Count; i++)
        {
            var (m0, v0) = series[i - 1];
            var (m1, v1) = series[i];
            if (v0 < threshold && v1 >= threshold)
            {
                return m0 + (threshold - v0) / (v1 - v0) * (m1 - m0);
            }
        }

        return null;
    }

    public static string Describe(WarmUpValidation v) =>
        string.Create(CultureInfo.InvariantCulture,
            $"k={v.CoefficientPerMinute:F5}/min ambient={v.AmbientCelsius:F2}C calibration-rmse={v.CalibrationRmse:F3}C holdout-rmse={v.HoldoutRmse:F3}C holdout-max-abs={v.HoldoutMaxAbsError:F3}C");
}
